# Opens the s&box editor on this project for the check scripts, or reuses the one an earlier run opened.
# The window opens visibly on the user's normal desktop without taking focus: never hidden, minimised or on a private
# desktop, and nothing here ever focuses it. Nothing is ever closed.
# Prints "PID <id>" on success; exit 1 otherwise.
param(
    [Parameter(Mandatory)][string]$PidFile,
    [string]$Engine = "$env:USERPROFILE\Documents\Codex\2026-12-21\gr\outputs\sbox\game"
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
$project = "$repo\darkrp_next.sbproj"
$cli = "$Engine\bin\managed\sbox-cli.exe"
function Test-Listed([int]$id) { (& $cli --list | Out-String) -match "`"pid`":\s*$id\b" }
function Get-ProjectEditors {
    @(Get-CimInstance Win32_Process -Filter "Name = 'sbox-dev.exe'" | Where-Object { $_.CommandLine -and $_.CommandLine.Replace("/", "\").ToLower().Contains($project.ToLower()) })
}

$open = @(Get-ProjectEditors)
$old = if (Test-Path $PidFile) { [int](Get-Content $PidFile -Raw) } else { 0 }
if ($old -and ($open.ProcessId -contains $old) -and (Test-Listed $old)) { "PID $old"; exit 0 }
if ($open.Count) {
    # Possibly someone's own editor: never drive it, and never open a second one beside it.
    "An editor this runner did not open already has the project (pid $($open.ProcessId -join ', ')). To use it: Run.sh --pid <id>"
    exit 1
}

Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class DrnShow {
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct SI { public int cb; public string r, desktop, title; public int x,y,xs,ys,xc,yc,fill,flags; public short show, cb2; public IntPtr r2,i,o,e; }
 [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr p,t; public int pid,tid; }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CreateProcessW(string app,string cmd,IntPtr a,IntPtr b,bool inherit,uint flags,IntPtr env,string dir,ref SI si,out PI pi);
 [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
 public static int Start(string exe,string args,string dir){ var si=new SI(); si.cb=Marshal.SizeOf(typeof(SI)); si.desktop="winsta0\\default"; si.flags=1; si.show=4; PI pi; // the user's own desktop, SW_SHOWNOACTIVATE
  if(!CreateProcessW(exe,"\""+exe+"\" "+args,IntPtr.Zero,IntPtr.Zero,false,0,IntPtr.Zero,dir,ref si,out pi)) throw new Exception("start failed "+Marshal.GetLastWin32Error());
  CloseHandle(pi.p); CloseHandle(pi.t); return pi.pid; }
}
'@
$env:FACEPUNCH_ENGINE = $Engine
$id = [DrnShow]::Start("$Engine\sbox-dev.exe", "-project `"$project`"", $Engine)
New-Item -ItemType Directory -Force (Split-Path $PidFile) | Out-Null
[IO.File]::WriteAllText($PidFile, "$id")
$clock = [Diagnostics.Stopwatch]::StartNew()
while ($clock.Elapsed.TotalSeconds -lt 240) {
    Start-Sleep -Seconds 2
    if (!(Get-Process -Id $id -ErrorAction SilentlyContinue)) { "The editor exited while starting (pid $id)"; exit 1 }
    if (Test-Listed $id) { "Editor listed after $([int]$clock.Elapsed.TotalSeconds) s"; "PID $id"; exit 0 }
}
"The editor (pid $id) was not listed after 240 s"
exit 1
