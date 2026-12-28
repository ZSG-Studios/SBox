namespace DarkRPNext;

/// <summary>
/// Editor-only dev session. When active, the editor host answers its own layout, inventory and
/// equipment requests and sends its own job title and wallet from a throwaway in-memory profile, so
/// UI can be seen in editor play mode without a dedicated server. Nothing is written to storage.
/// Turn it on in the editor console with <c>rp_dev_session 1</c>. It is always off on a dedicated
/// server, in any build compiled with SERVER and in a game that is not running in the editor.
/// </summary>
public static class DrnDevSession
{
	/// <summary>The console switch. It does nothing outside the editor.</summary>
	[ConVar( "rp_dev_session", Help = "Editor only: answer HUD, hotbar, inventory and equipment requests from a throwaway test profile." )]
	public static bool Enabled { get; set; }

#if SERVER
	/// <summary>Always false in the dedicated server build.</summary>
	public static bool Active => false;
#else
	/// <summary>True only in the editor, on the host, with <c>rp_dev_session 1</c>.</summary>
	public static bool Active => Enabled && Application.IsEditor && !Application.IsDedicatedServer && Networking.IsHost;
#endif
}

/// <summary>
/// Use this in place of <c>Application.IsFocused</c> in DarkRP Next code. It is the real window
/// focus, except in the editor-only dev session (<see cref="DrnDevSession.Active"/>), where editor
/// checks run with the window unfocused by rule. On a server, in a standalone game and in the
/// editor without <c>rp_dev_session 1</c>, it equals <c>Application.IsFocused</c>.
/// </summary>
public static class DrnFocus
{
	public static bool Has => Application.IsFocused || DrnDevSession.Active;
}
