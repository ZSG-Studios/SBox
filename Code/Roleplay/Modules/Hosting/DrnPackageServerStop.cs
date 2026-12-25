namespace DarkRPNext;

/// <summary>
/// Stops a server that runs with Sandbox's own code beside ours. The published package references facepunch.sandbox so that
/// players get its content. A player joining a server never loads that code, but a dedicated server started on the package
/// does, and Sandbox's code would then open its public lobby. Such a server also lacks our server code.
/// Runs before Sandbox makes a lobby: takes the one lobby slot with a private, hidden lobby that lets nobody in, and closes.
/// Not a *.Server.cs file on purpose: those are not in the package, where this is needed.
/// </summary>
internal sealed class DrnPackageServerStop : GameObjectSystem<DrnPackageServerStop>, ISceneStartup, Component.INetworkListener
{
	private static bool stopped;

	public DrnPackageServerStop( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostPreInitialize( SceneFile scene )
	{
		if ( stopped || !Application.IsDedicatedServer || Fault() is not { } fault ) return;
		stopped = true;
		Log.Error( $"This server will not start: {fault} Use the DarkRP Next server bundle (Docs/Release/Hosting.md)." );
		// Closing takes effect after this load, and Sandbox makes its public lobby during it unless there is one.
		if ( !Networking.IsActive )
			Networking.CreateLobby( new Sandbox.Network.LobbyConfig { Name = "Closed", Privacy = Sandbox.Network.LobbyPrivacy.Private, Hidden = true, MaxPlayers = 1, DestroyWhenHostLeaves = true } );
		Game.Close();
	}

	bool Component.INetworkListener.AcceptConnection( Connection channel, ref string reason )
	{
		if ( !stopped ) return true;
		reason = "This server is not set up correctly and is closing.";
		return false;
	}

	private static string Fault()
	{
		// Sandbox's classes are compiled into our game, so a second GameManager is Sandbox's own assembly.
		if ( Game.TypeLibrary.GetTypes().Count( type => type.FullName == nameof( GameManager ) ) > 1 )
			return "Sandbox's own code is loaded beside DarkRP Next's.";
#if SERVER
		return null;
#else
		return "it runs the published package, which has no server code.";
#endif
	}
}
