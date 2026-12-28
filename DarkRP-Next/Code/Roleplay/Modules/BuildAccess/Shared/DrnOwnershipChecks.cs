namespace DarkRPNext;

/// <summary>
/// Turns on Sandbox's own prop protection (<c>sandbox.ownership.checks</c>), whose code default is off.
/// ProjectSettings/GameSettings.config only reaches games started from the menu, so editor play and a dedicated
/// server started without the switch would otherwise run unprotected. Host only. Applied once per scene and once per
/// accepted configuration, so an admin's change in between stands. Modules.PropProtection false leaves it alone.
/// </summary>
internal sealed class DrnOwnershipChecks : GameObjectSystem<DrnOwnershipChecks>
{
	private object applied;

	public DrnOwnershipChecks( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, -95, Apply, "DarkRP prop protection default" );
	}

	private void Apply()
	{
		if ( !Networking.IsHost || Scene.IsEditor || Scene != Game.ActiveScene ) return;
#if SERVER
		// Never load here. Startup owns configuration, and a failed read must not retry every frame.
		if ( RpConfig.Current is not { } settings || ReferenceEquals( settings, applied ) ) return;
		applied = settings;
		if ( !settings.Enabled( "PropProtection" ) ) return;
#else
		// A menu-started game already received the host's choice. Only editor play misses it.
		if ( applied is not null || !Application.IsEditor ) return;
		applied = this;
#endif
		if ( !Ownable.OwnershipChecks ) ConsoleSystem.SetValue( "sandbox.ownership.checks", true );
	}
}
