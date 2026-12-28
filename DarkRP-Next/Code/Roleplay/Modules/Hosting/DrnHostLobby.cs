namespace DarkRPNext;

/// <summary>
/// DarkRP Next's lobby policy (Docs/Plan.md, "Boundaries and hosting"), applied before Sandbox's
/// own <c>OnHostInitialize</c>, which makes no lobby once one is active:
/// <list type="bullet">
/// <item>Dedicated server: one lobby, destroyed when the host leaves (no migration); size and name come from the project.</item>
/// <item>Editor play, dev session or not: a private, hidden, one-player lobby so the host's own connection joins through
/// the normal path. This is the only other lobby DarkRP Next ever makes.</item>
/// <item>Anything else (a player starting the game outside a dedicated server): no lobby. Players can't host a city: the
/// project's LaunchMode is DedicatedServerOnly, so the engine refuses Sandbox's lobby too.</item>
/// </list>
/// Sandbox's default (public, 32 players, "Sandbox", kept when the host leaves) is never used. Checked offline by
/// Tools/Release/Test-HostingContract.ps1, which PreReport runs.
/// </summary>
internal sealed class DrnHostLobby : GameObjectSystem<DrnHostLobby>, ISceneStartup
{
	public DrnHostLobby( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostPreInitialize( SceneFile scene )
	{
		if ( Networking.IsActive ) return;
#if SERVER
		if ( Application.IsDedicatedServer ) Networking.CreateLobby( new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = true } );
#else
		if ( Application.IsEditor && !Scene.IsEditor ) Networking.CreateLobby( DevSessionLobby() );
#endif
	}

#if !SERVER
	/// <summary>The editor's lobby: private, hidden, the host alone, gone when the host leaves. Client builds
	/// only, like every Dev* name outside *.Server.cs.</summary>
	internal static Sandbox.Network.LobbyConfig DevSessionLobby() => new()
	{
		Name = "DarkRP Next dev session",
		Privacy = Sandbox.Network.LobbyPrivacy.Private,
		Hidden = true,
		MaxPlayers = 1,
		DestroyWhenHostLeaves = true,
	};
#endif
}
