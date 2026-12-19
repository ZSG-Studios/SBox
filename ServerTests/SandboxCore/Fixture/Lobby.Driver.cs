// Patch 0002 (IHostLobbyEvents.OnCreatingLobby) scenarios. Compiled at test time with Stubs.cs, the real patched
// GameManager.OnHostInitialize body (wrapped in a stand-in GameManager) and the patch's event types.
using Sandbox.Network;

public sealed class LobbyListener : IHostLobbyEvents
{
	public Func<HostLobbyEvent, bool> Act = _ => false;
	public int Calls;
	public void OnCreatingLobby( HostLobbyEvent e ) { Calls++; Act( e ); }
}

public static class Fixture
{
	static readonly LobbyConfig Upstream = new() { Privacy = LobbyPrivacy.Public, MaxPlayers = 32, Name = "Sandbox", DestroyWhenHostLeaves = false };

	public static List<(bool Pass, string Label)> Run()
	{
		var rows = new List<(bool, string)>();
		void Check( bool pass, string label ) => rows.Add( (pass, label) );

		(List<LobbyConfig> Created, int Calls) Start( Func<HostLobbyEvent, bool> act = null, bool active = false, bool listen = true )
		{
			Networking.Created.Clear();
			Networking.IsActive = active;
			var scene = new Scene();
			var listener = new LobbyListener();
			if ( act is not null ) listener.Act = act;
			if ( listen ) scene.Listeners.Add( listener );
			((ISceneStartup)new GameManager { Scene = scene }).OnHostInitialize();
			return (Networking.Created.ToList(), listener.Calls);
		}

		var none = Start( listen: false );
		Check( none.Created.Count == 1 && none.Created[0] == Upstream, "no handler: exactly upstream's lobby (public, 32, \"Sandbox\", kept when the host leaves)" );

		var silent = Start();
		Check( silent.Calls == 1 && silent.Created.Count == 1 && silent.Created[0] == Upstream, "a silent handler: asked once, upstream's lobby unchanged" );

		var policy = new LobbyConfig { Privacy = LobbyPrivacy.Private, MaxPlayers = 64, Name = "DarkRP Next", DestroyWhenHostLeaves = true, Hidden = true };
		var supplied = Start( e => { e.Config = policy; return true; } );
		Check( supplied.Created.Count == 1 && supplied.Created[0] == policy, "a handler can supply the lobby config" );

		var vetoed = Start( e => { e.Cancel(); return true; } );
		Check( vetoed.Calls == 1 && vetoed.Created.Count == 0, "a handler can veto: Cancel() creates no lobby" );

		var own = Start( e => { Networking.CreateLobby( policy ); return true; } );
		Check( own.Created.Count == 1 && own.Created[0] == policy, "a handler that opens its own lobby gets no second one" );

		var already = Start( active: true );
		Check( already.Calls == 0 && already.Created.Count == 0, "a lobby already active: no event, nothing created" );

		var cancelled = typeof( HostLobbyEvent ).GetProperty( nameof( HostLobbyEvent.Cancelled ) );
		Check( cancelled.SetMethod is null || !cancelled.SetMethod.IsPublic, "Cancelled has no public setter: a veto can't be undone by another handler" );

		Networking.IsActive = false;
		return rows;
	}
}
