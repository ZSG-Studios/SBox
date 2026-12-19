using System;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// The one key capture of Settings · Controls (DrnControlsSettings): while the player is choosing a new key, DarkRP Next
/// shortcuts ignore presses, and Escape ends the capture instead of closing the menu. Plain C#, no UI types, so
/// shortcut owners and test suites can use it without the Razor component.
/// </summary>
public static class DrnKeyCapture
{
	private static Func<bool> active;
	private static Action cancel;
	private static ulong endedFrame;
	private static bool ended;

	/// <summary>True while a capture is running (its screen still shown).</summary>
	public static bool Capturing
	{
		get
		{
			try { return active?.Invoke() == true; }
			catch ( Exception ) { return false; }
		}
	}

	/// <summary>
	/// True while capturing and for the frame after: the key that ended the capture must not also fire its old
	/// shortcut (M closing the menu). Shortcuts ignore presses while this is true.
	/// </summary>
	public static bool HoldsKeys => Capturing || (ended && Application.FrameCount <= endedFrame + 1);

	/// <summary>Starts a capture. <paramref name="isActive"/> says whether it is still live; <paramref name="stop"/> ends it.</summary>
	public static void Begin( Func<bool> isActive, Action stop )
	{
		active = isActive;
		cancel = stop;
	}

	/// <summary>Called by the capture's owner when it ends, whatever the reason.</summary>
	public static void End()
	{
		if ( active == null ) return;
		active = null;
		cancel = null;
		ended = true;
		endedFrame = Application.FrameCount;
	}

	/// <summary>Ends a running capture without changing anything. True when one was running (Escape uses this first).</summary>
	public static bool Cancel()
	{
		if ( !Capturing ) { End(); return false; }
		var stop = cancel;
		End();
		stop?.Invoke();
		return true;
	}
}
