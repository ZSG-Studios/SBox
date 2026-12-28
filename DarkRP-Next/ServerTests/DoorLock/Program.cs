// U6-37: the owner opens, locks and unlocks a property door; another player only with a grant, and not after it is revoked.
using DarkRPNext;
using DarkRPNext.Api;
using Door = Sandbox.Mapping.Door;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var scene = new Scene();
	Game.ActiveScene = scene;
	var manager = GameManager.Current = new GameManager { Scene = scene };
	Connection Join( long account )
	{
		var c = new Connection { SteamId = (account, 0) };
		Connection.All.Add( c );
		manager.sessions[c.Id] = new object();
		var player = new Player();
		player.Network.Owner = c;
		manager.players[c] = player;
		return c;
	}
	var owner = Join( 76561198000000001 );
	var friend = Join( 76561198000000002 );
	Rp.Property.MayUse.Add( owner );
	Rp.Property.MayLock.Add( owner );

	var house = new GameObject { Scene = scene };
	var door = new Door { GameObject = house };
	var marker = new PropertyDoorMarker { GameObject = house };
	var use = new PropertyDoorInteraction { GameObject = house };
	house.Components.All.AddRange( new Component[] { door, marker, use } );
	scene.Trace.Sees = house;

	use.Use( owner );
	Check( door.Toggled == 1, "the owner opens the door" );
	use.Lock( owner, true );
	Check( door.IsLocked && manager.Logged.Count == 1, "the owner locks it and the lock is logged" );
	use.Use( owner );
	Check( door.Toggled == 1, "a locked door does not open" );
	use.Lock( owner, false );
	Check( !door.IsLocked, "and unlocks it" );

	use.Use( friend );
	use.Lock( friend, true );
	Check( door.Toggled == 1 && !door.IsLocked, "without a grant another player can neither open nor lock" );
	Rp.Property.MayUse.Add( friend );
	use.Use( friend );
	use.Lock( friend, true );
	Check( door.Toggled == 2 && !door.IsLocked, "a Use grant opens but does not lock" );
	Rp.Property.MayLock.Add( friend );
	use.Lock( friend, true );
	Check( door.IsLocked, "a Lock grant locks" );
	Rp.Property.MayLock.Remove( friend );
	use.Lock( friend, false );
	Check( door.IsLocked, "after the Lock grant is revoked the next request is refused" );
	use.Lock( owner, false );
	Rp.Property.MayUse.Remove( friend );
	use.Use( friend );
	Check( door.Toggled == 2, "after the Use grant is revoked the door stays shut for them" );

	var player = manager.players[owner];
	foreach ( var (name, on, off) in new (string, Action, Action)[]
	{
		("standing far away", () => player.WorldPosition = new Vec( -200 ), () => player.WorldPosition = new Vec( 0 )),
		("aiming elsewhere", () => scene.Trace.Sees = new GameObject(), () => scene.Trace.Sees = house),
		("aiming from too far", () => scene.Trace.At = 130, () => scene.Trace.At = 60),
		("a dead player", () => player.Health = 0, () => player.Health = 100),
		("an open door", () => door.State = Door.DoorState.Open, () => door.State = Door.DoorState.Closed),
		("a door the engine lets anyone use", () => door.IsUsable = true, () => door.IsUsable = false),
		("a door with no key", () => marker.DoorKey = "", () => marker.DoorKey = "pack.house.front"),
		("a profile still loading", () => manager.sessions.Remove( owner.Id ), () => manager.sessions[owner.Id] = new object()),
		("a connection that left", () => Connection.All.Remove( owner ), () => Connection.All.Add( owner )),
		("a listen server", () => Application.IsDedicatedServer = false, () => Application.IsDedicatedServer = true),
	} )
	{
		var logged = manager.Logged.Count;
		on();
		use.Lock( owner, true );
		Check( !door.IsLocked && manager.Logged.Count == logged, $"{name}: the lock request is refused" );
		off();
		use.Lock( owner, true );
		Check( door.IsLocked, $"after {name} the owner can lock again" );
		use.Lock( owner, false );
	}

	Console.WriteLine( $"DoorLock passed {checks} checks" );
} );
