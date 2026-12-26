# The windows of the editors and games our tests start. Start-HarnessWindow puts them on a Windows desktop of their own,
# where Process.MainWindowHandle is 0 and CloseMainWindow finds nothing, so they are looked up on that desktop here.
# Dot-source it.

if ( -not ( 'BuildkitHarness.TestWindow' -as [type] ) ) {
	Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
namespace BuildkitHarness
{
	public static class TestWindow
	{
		[StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
		delegate bool Each(IntPtr window, IntPtr data);
		[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenDesktop(string name, int flags, bool inherit, uint access);
		[DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
		[DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
		[DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desktop, Each each, IntPtr data);
		[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
		[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
		[DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
		[DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint which);
		[DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr window, ref PLACEMENT place);
		[DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int show);
		[DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr a, IntPtr b);
		[StructLayout(LayoutKind.Sequential)] struct PLACEMENT { public int length, flags, showCmd, minX, minY, maxX, maxY; public RECT normal; }

		// Only a thread without windows can be moved to another desktop, so each call has a thread of its own.
		static T On<T>(string desktop, Func<IntPtr, T> act)
		{
			var answer = default(T);
			var opened = IntPtr.Zero;
			Exception failed = null;
			var thread = new Thread(() =>
			{
				// Listing, reading and writing its objects: what the calls below need.
				opened = OpenDesktop(desktop, 0, false, 0x00C1);
				if (opened == IntPtr.Zero) { failed = new Win32Exception(Marshal.GetLastWin32Error(), "The desktop " + desktop + " is not there: no test program runs on it."); return; }
				if (!SetThreadDesktop(opened)) failed = new Win32Exception();
				else try { answer = act(opened); } catch (Exception e) { failed = e; }
			});
			thread.Start(); thread.Join();
			// A desktop can't be closed while a thread is on it.
			if (opened != IntPtr.Zero) CloseDesktop(opened);
			if (failed != null) throw failed;
			return answer;
		}

		// The process's largest visible window that no other owns. A minimized one counts with the size it returns to.
		static IntPtr Find(IntPtr desktop, int process)
		{
			var found = IntPtr.Zero; long largest = 0;
			EnumDesktopWindows(desktop, (window, data) =>
			{
				int owner; GetWindowThreadProcessId(window, out owner);
				if (owner != process || !IsWindowVisible(window) || GetWindow(window, 4) != IntPtr.Zero) return true;
				var place = new PLACEMENT(); place.length = Marshal.SizeOf(place);
				if (!GetWindowPlacement(window, ref place)) return true;
				var size = (long)(place.normal.Right - place.normal.Left) * (place.normal.Bottom - place.normal.Top);
				if (size > largest) { largest = size; found = window; }
				return true;
			}, IntPtr.Zero);
			return found;
		}
		static IntPtr Need(IntPtr desktop, int process)
		{
			var window = Find(desktop, process);
			if (window == IntPtr.Zero) throw new InvalidOperationException("Process " + process + " has no window on the tests' desktop.");
			return window;
		}

		public static bool Minimize(string desktop, int process, bool down, int milliseconds)
		{
			return On(desktop, d =>
			{
				var window = Need(d, process);
				// 7 minimizes and 4 brings back; neither makes it the active window.
				ShowWindowAsync(window, down ? 7 : 4);
				for (var waited = 0; waited < milliseconds; waited += 50) { if (IsIconic(window) == down) return true; Thread.Sleep(50); }
				return IsIconic(window) == down;
			});
		}
		// What the window's own close button sends.
		public static bool Close(string desktop, int process) { return On(desktop, d => PostMessage(Need(d, process), 0x10, IntPtr.Zero, IntPtr.Zero)); }
	}
}
'@
}

# As in Start-HarnessWindow.
$script:TestDesktop = 'BuildkitTests'

# Minimizes a test program's window, or brings it back with -Restore. Fails when the window does not follow.
function Set-TestWindow( [int] $Process, [switch] $Restore ) {
	if ( -not [BuildkitHarness.TestWindow]::Minimize( $script:TestDesktop, $Process, -not $Restore, 5000 ) ) {
		throw "The window of process $Process was not $( if ( $Restore ) { 'brought back' } else { 'minimized' } )."
	}
}

# Asks a test program to close and waits. One that stays, or has no window, is stopped.
function Close-TestWindow( [int] $Process, [int] $Seconds = 60 ) {
	$running = Get-Process -Id $Process -ErrorAction SilentlyContinue
	if ( -not $running ) { return }
	try { $asked = [BuildkitHarness.TestWindow]::Close( $script:TestDesktop, $Process ) } catch { $asked = $false; Write-Host "note: $( $_.Exception.InnerException.Message )" }
	if ( -not $asked -or -not $running.WaitForExit( $Seconds * 1000 ) ) { Stop-Process -Id $Process -ErrorAction SilentlyContinue }
}
