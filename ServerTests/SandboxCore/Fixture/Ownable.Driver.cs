// Patch 0001 (IOwnableAccessEvents.OnAccessDenied) scenarios. Compiled at test time with Stubs.cs and the real,
// patched Code/Components/Ownable.cs (or a mutant of it); Run() returns one row per check.
public sealed class AccessListener : IOwnableAccessEvents
{
	public bool GrantIt;
	public int Calls;
	public OwnableAccessEvent Last;
	public void OnAccessDenied( OwnableAccessEvent e ) { Calls++; Last = e; if ( GrantIt ) e.Grant(); }
}

public static class Fixture
{
	public static List<(bool Pass, string Label)> Run()
	{
		var rows = new List<(bool, string)>();
		void Check( bool pass, string label ) => rows.Add( (pass, label) );

		var checks = typeof( Ownable ).GetProperty( nameof( Ownable.OwnershipChecks ) );
		void SetChecks( bool on ) => checks.GetSetMethod( true ).Invoke( null, new object[] { on } );

		var scene = new Scene();
		Game.ActiveScene = scene;
		Networking.IsHost = true;
		var host = new Connection( host: true );
		var owner = new Connection();
		var stranger = new Connection();
		var admin = new Connection();
		Permissions.Admins.Add( admin );

		var prop = new GameObject( scene );
		var child = new GameObject( scene, prop );
		Ownable.Set( prop, owner );
		SetChecks( true );

		// No listener: exactly upstream.
		Check( !child.HasAccess( stranger ), "no listener: a stranger is refused" );
		Check( child.HasAccess( owner ), "no listener: the owner is allowed" );
		Check( child.HasAccess( admin ), "no listener: an admin is allowed" );
		Check( child.HasAccess( host ), "no listener: the host is allowed" );
		Check( !child.HasAccess( null ), "no listener: a null caller is refused" );

		// A listener that does nothing changes nothing, and is asked only after Sandbox refused.
		var quiet = new AccessListener();
		scene.Listeners.Add( quiet );
		Check( !child.HasAccess( stranger ) && quiet.Calls == 1, "a silent listener: the stranger is still refused, asked once" );
		Check( quiet.Last is { } q && q.Caller == stranger && q.Owner == owner && q.Target == prop,
			"the event carries the caller, the owner and the Ownable's GameObject (the root, not the child)" );
		quiet.Calls = 0;
		child.HasAccess( owner ); child.HasAccess( admin ); child.HasAccess( host );
		Check( quiet.Calls == 0, "owner, admin and host never raise the event" );

		// Grant only.
		var granter = new AccessListener { GrantIt = true };
		scene.Listeners.Add( granter );
		Check( child.HasAccess( stranger ), "a listener's Grant() allows the stranger" );
		var granted = typeof( OwnableAccessEvent ).GetProperty( nameof( OwnableAccessEvent.Granted ) );
		Check( granted.SetMethod is null || !granted.SetMethod.IsPublic, "Granted has no public setter, so no listener can revoke a grant" );
		Check( typeof( OwnableAccessEvent ).GetMethods().All( m => m.Name == "Grant" || !m.Name.StartsWith( "Revoke" ) && !m.Name.StartsWith( "Deny" ) ),
			"the event offers no revoke or deny call" );
		scene.Listeners.Remove( granter );

		// Ownership checks off: everyone, and no event.
		SetChecks( false );
		quiet.Calls = 0;
		Check( child.HasAccess( stranger ) && quiet.Calls == 0, "checks off: allowed without the event, as upstream" );
		SetChecks( true );

		// An unowned prop: allowed without the event.
		var loose = new GameObject( scene );
		Ownable.Set( loose, null );
		quiet.Calls = 0;
		Check( loose.HasAccess( stranger ) && quiet.Calls == 0, "an unowned prop: allowed without the event" );

		// Host only: on a client nothing is raised and the answer stays no.
		scene.Listeners.Add( granter );
		Networking.IsHost = false;
		granter.Calls = 0;
		Check( !child.HasAccess( stranger ) && granter.Calls == 0, "on a client the event is not raised and a stranger stays refused" );
		Networking.IsHost = true;

		// A player and what they carry answer only to that player: the hook can't open them.
		var playerOwner = new Connection();
		var pawn = new GameObject( scene );
		pawn.AddComponent<Player>().Network.Owner = playerOwner;
		var held = new GameObject( scene, pawn );
		Ownable.Set( held, playerOwner );
		granter.Calls = 0;
		Check( !held.HasAccess( stranger ) && granter.Calls == 0, "a player's own objects: the grant listener is never asked" );
		Check( held.HasAccess( playerOwner ), "a player's own objects: the player is allowed" );
		scene.Listeners.Clear();

		SetChecks( false );
		return rows;
	}
}
