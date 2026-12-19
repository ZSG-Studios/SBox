namespace DarkRPNext;

/// <summary>
/// DarkRP Next's lobby policy (Docs/Plan.md, "Boundaries and hosting"), applied through Sandbox Core's patch 0002
/// (<see cref="IHostLobbyEvents"/>, raised just before Sandbox's own <c>OnHostInitialize</c> lobby):
/// <list type="bullet">
/// <item>Dedicated server: one lobby, destroyed when the host leaves (no migration); size and name come from the project.</item>
/// <item>Editor dev session (rp_dev_session 1, editor play only): a private, hidden, one-player lobby so the host's own
/// connection joins through the normal path. This is the only other lobby DarkRP Next ever makes.</item>
/// <item>Anything else (a player starting the game outside a dedicated server): no lobby. Players can't host a city.</item>
/// </list>
/// Sandbox's default (public, 32 players, "Sandbox", kept when the host leaves) is never used. Checked offline by
/// Tools/Release/Test-HostingContract.ps1, which PreReport runs.
/// </summary>
internal sealed class DrnHostLobby : GameObjectSystem<DrnHostLobby>, IHostLobbyEvents
{
	public DrnHostLobby( Scene scene ) : base( scene ) { }

	void IHostLobbyEvents.OnCreatingLobby( HostLobbyEvent e )
	{
#if SERVER
		if ( Application.IsDedicatedServer )
		{
			e.Config = new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = true };
			return;
		}
#else
		if ( DrnDevSession.Active && !Scene.IsEditor )
		{
			e.Config = DevSessionLobby();
			return;
		}
#endif
		e.Cancel();
	}

#if !SERVER
	/// <summary>The editor dev session's lobby: private, hidden, the host alone, gone when the host leaves. Client builds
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
