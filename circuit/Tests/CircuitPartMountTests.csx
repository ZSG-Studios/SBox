/// <summary>
/// A part never stays behind its build: the physgun lifts it off a frozen one and welds it where it
/// is let go, and a frozen part unfreezes when something welded to it starts to move.
/// </summary>
public static class CircuitPartMountTests
{
	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			Physgun( check, rig, new Vector3( 6000, 0, 3000 ) );
			FromWorld( check, rig, new Vector3( 6000, 800, 3000 ) );
			Unfreeze( check, rig, new Vector3( 6000, 1600, 3000 ) );
			OnAPart( check, rig, new Vector3( 6000, 2400, 3000 ) );
			Protected( check, rig, new Vector3( 6000, 3200, 3000 ) );
			Catching( check, rig, new Vector3( 6000, 4000, 3000 ) );
			Filters( check, rig, new Vector3( 6000, 4400, 3000 ) );
			Dead( check, rig, new Vector3( 6000, 4800, 3000 ) );
			Passable( check, rig, new Vector3( 6000, 5200, 3000 ) );
			Resting( check, rig, new Vector3( 6000, 6000, 3000 ) );
		}
		finally { rig.Dispose(); }
		return check.Result();
	}

	static void Physgun( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var wall = Wall( rig, at, false );
		var part = Place( rig, check, at, wall );

		Pickup( part );
		Drop( part );
		check.True( Weld( part ) == wall, "a click that moves nothing puts the weld back" );
		check.Near( at, part.WorldPosition, 0.1f, "and leaves it in place" );

		Pickup( part );
		check.True( part.GetComponent<FixedJoint>() is null, "picking up lets go of a frozen build" );
		part.WorldPosition = at + Vector3.Up * 30;
		Drop( part );
		check.True( Weld( part ) == wall, "moved along the build, it is welded where it is let go" );

		Pickup( part );
		part.WorldPosition = at - Vector3.Forward * 300;
		Drop( part );
		check.True( part.GetComponent<FixedJoint>() is null, "let go in the air, it stays free" );

		var moving = Wall( rig, at + Vector3.Up * 300, true );
		var rider = Place( rig, check, at + Vector3.Up * 300, moving );
		Pickup( rider );
		check.True( Weld( rider ) == moving, "a build that can move keeps its part" );
	}

	static void FromWorld( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var part = Place( rig, check, at, null );
		check.True( !part.GetComponent<Rigidbody>().MotionEnabled, "placed on the world it is frozen" );
		var wall = Wall( rig, at + Vector3.Up * 200, false );

		Pickup( part );
		// The physgun frees what it holds.
		part.GetComponent<Rigidbody>().MotionEnabled = true;
		part.WorldPosition = at + Vector3.Up * 200;
		Drop( part );
		check.True( Weld( part ) == wall, "brought onto a build, it is welded to it" );
	}

	static void Unfreeze( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var wall = Wall( rig, at, false );
		var part = Place( rig, check, at, wall );
		var body = part.GetComponent<Rigidbody>();
		body.MotionEnabled = false;
		var circuit = part.GetComponent<CircuitComponent>();

		circuit.FollowBuild();
		check.True( !body.MotionEnabled, "frozen on a frozen build it stays frozen" );
		check.Near( 1, body.MassOverride, 0.01f, "a welded part weighs next to nothing" );

		wall.GetComponent<Rigidbody>().MotionEnabled = true;
		circuit.FollowBuild();
		check.True( body.MotionEnabled, "when the build starts to move the part comes with it" );

		body.MotionEnabled = false;
		circuit.FollowBuild();
		check.True( body.MotionEnabled, "frozen by hand on a moving build, it comes free again: a part is never the brake" );

		var loose = Place( rig, check, at + Vector3.Up * 200, null );
		loose.GetComponent<CircuitComponent>().FollowBuild();
		check.True( !loose.GetComponent<Rigidbody>().MotionEnabled, "a part frozen on the world stays put" );
	}

	static void OnAPart( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var wall = Wall( rig, at, false );
		var under = Place( rig, check, at, wall );
		var over = Place( rig, check, at - Vector3.Forward * 6, under );
		var lower = under.GetComponent<Rigidbody>();
		var upper = over.GetComponent<Rigidbody>();
		lower.MotionEnabled = false;
		upper.MotionEnabled = false;
		under.GetComponent<CircuitComponent>().FollowBuild();
		over.GetComponent<CircuitComponent>().FollowBuild();

		wall.GetComponent<Rigidbody>().MotionEnabled = true;
		under.GetComponent<CircuitComponent>().FollowBuild();
		over.GetComponent<CircuitComponent>().FollowBuild();
		check.True( lower.MotionEnabled && upper.MotionEnabled, "a part on a part comes too" );
	}

	static void Protected( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var wall = Wall( rig, at, false );
		var part = Place( rig, check, at, wall );
		var theirs = Wall( rig, at + Vector3.Up * 200, false );
		var guard = theirs.AddComponent<CircuitRefuseSelect>();

		Pickup( part );
		part.WorldPosition = at + Vector3.Up * 200;
		Drop( part );
		check.True( part.GetComponent<FixedJoint>() is null, "a build whose protection refuses takes no part" );
		var circuit = part.GetComponent<CircuitComponent>();
		check.True( !CircuitPhysics.MayJoin( circuit, theirs ), "nor a latch or socket weld" );

		guard.Enabled = false;
		guard.Destroy();
		Pickup( part );
		part.WorldPosition = at + Vector3.Up * 230;
		Drop( part );
		check.True( Weld( part ) == theirs, "allowed, it is welded there" );
	}

	// A latch or socket on the map that catches something stays on the map.
	static void Catching( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var part = Place( rig, check, at, null );
		var circuit = part.GetComponent<CircuitComponent>();
		var body = part.GetComponent<Rigidbody>();
		circuit.FollowBuild();
		var mass = body.MassOverride;

		var caught = Wall( rig, at, true );
		var holder = new GameObject( part, true, "circuit_weld" );
		holder.Flags |= GameObjectFlags.NotSaved;
		holder.AddComponent<FixedJoint>().Body = caught;
		circuit.FollowBuild();
		check.True( !body.MotionEnabled, "catching a loose prop doesn't pull it off the map" );
		check.Near( mass, body.MassOverride, 0.01f, "and leaves its mass" );
	}

	static void Filters( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var wall = Wall( rig, at, true );
		var part = Place( rig, check, at, wall );
		var circuit = part.GetComponent<CircuitComponent>();
		circuit.FollowBuild();

		// Touches the part, and is welded to the wall only afterwards.
		var beside = Wall( rig, at + Vector3.Left * 1, true );
		circuit.FollowBuild();
		check.Equal( 0, Passing( part ), "what isn't joined to its build still collides" );
		var weld = beside.AddComponent<FixedJoint>();
		weld.Body = wall;
		circuit.FollowBuild();
		check.Equal( 1, Passing( part ), "a later weld elsewhere in the build is seen" );

		weld.Destroy();
		circuit.FollowBuild();
		check.Equal( 0, Passing( part ), "and it collides again when that weld is gone" );
	}

	// Destroyed children stay until the frame ends, without their filter's object.
	static int Passing( GameObject part ) => part.Children.Count( x => x.IsValid() && !x.IsDestroyed && x.Name == "part_nocollide" );

	static void Dead( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var wall = Wall( rig, at, false );
		var part = Place( rig, check, at, wall );
		Pickup( part );
		part.WorldPosition = at + Vector3.Up * 20;
		Drop( part );
		var weld = part.GetComponent<FixedJoint>();
		check.True( weld is not null, "moved, it has its own weld" );
		if ( weld is null ) return;

		weld.Enabled = false;
		wall.DestroyImmediate();
		part.GetComponent<CircuitComponent>().FollowBuild();
		check.True( weld.IsValid(), "a weld held back by a paste is left" );
		weld.Enabled = true;
		CircuitPartMount.DropDead( part );
		check.True( part.GetComponent<FixedJoint>() is null, "a weld with no other end goes" );
		check.True( !part.GetComponent<Rigidbody>().MotionEnabled, "and the part stays where it is" );
	}

	static void Passable( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var craft = Wall( rig, at, true );
		var door = Wall( rig, at + Vector3.Up * 200, true );
		var other = Wall( rig, at + Vector3.Up * 400, true );
		var passage = new CircuitPassage( "test" );
		var second = new CircuitPassage( "second" );
		try
		{
			passage.Pass( door );
			check.True( !Moves( door ), "a free-standing open door is held where it is" );

			passage.Block();
			var weld = door.AddComponent<FixedJoint>();
			weld.Body = craft;
			passage.Pass( door );
			check.True( Moves( door ), "welded to a craft, it goes along" );

			passage.Block();
			weld.Body = other;
			passage.Pass( door );
			second.Pass( other );
			passage.Block();
			passage.Pass( door );
			check.True( !Moves( door ) && !Moves( other ), "two open doors welded together don't fall" );
		}
		finally
		{
			passage.Block();
			second.Block();
		}
	}

	static bool Moves( GameObject go ) => go.GetComponent<Rigidbody>().PhysicsBody.MotionEnabled;

	// Parts at rest cost a share of one call a tick, and no joint walks once each has been seen.
	static void Resting( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		const int Parts = 2000;
		const int Welded = 100;
		var wall = Wall( rig, at, false );
		var turns = new CircuitPartTurns();
		var probes = new List<CircuitConnectProbe>();
		for ( var i = 0; i < Parts; i++ )
		{
			var probe = CircuitConnectProbe.Make( rig );
			probe.WorldPosition = at + Vector3.Left * (i % 50 * 4) + Vector3.Up * (i / 50 * 4);
			var body = probe.GameObject.AddComponent<Rigidbody>();
			body.MotionEnabled = false;
			if ( i < Welded ) probe.GameObject.AddComponent<FixedJoint>().Body = wall;
			turns.Add( probe, probe.Follow, 1 );
			probes.Add( probe );
		}

		var round = Round( turns );
		check.Equal( Parts, round[0], "one round visits every part once" );
		check.Equal( Parts / CircuitPartTurns.Ticks, round[1], "a tick visits its share only" );

		var walks = probes.Sum( x => x.Follow.Walks );
		Round( turns );
		check.Equal( walks, probes.Sum( x => x.Follow.Walks ), "resting parts walk no joints" );

		wall.GetComponent<Rigidbody>().MotionEnabled = true;
		Round( turns );
		check.Equal( Welded, probes.Count( x => x.GameObject.GetComponent<Rigidbody>().MotionEnabled ), "one round frees every part on an unfrozen build" );
	}

	// Visits, then the most in one tick.
	static int[] Round( CircuitPartTurns turns )
	{
		var seen = new int[2];
		for ( var i = 0; i < CircuitPartTurns.Ticks; i++ )
		{
			var step = turns.Step();
			seen[0] += step;
			seen[1] = Math.Max( seen[1], step );
		}
		return seen;
	}

	// The events Sandbox's physgun sends to the held root.
	static void Pickup( GameObject part ) => part.RunEvent<IPhysgunEvent>( x => x.OnPhysgunPickup() );
	static void Drop( GameObject part ) => part.RunEvent<IPhysgunEvent>( x => x.OnPhysgunDrop() );

	static GameObject Weld( GameObject part ) => part.GetComponent<FixedJoint>()?.Body;

	static GameObject Wall( CircuitTestRig rig, Vector3 at, bool moving )
	{
		var wall = rig.Object( "circuit_mount_wall", at + Vector3.Forward * 4 );
		wall.AddComponent<BoxCollider>().Scale = new Vector3( 8, 120, 120 );
		var body = wall.AddComponent<Rigidbody>();
		body.Gravity = false;
		body.MotionEnabled = moving;
		Ownable.Set( wall, Connection.Local );
		return wall;
	}

	static GameObject Place( CircuitTestRig rig, CircuitCheck check, Vector3 at, GameObject on )
	{
		CircuitLimits.Reset();
		var result = CircuitSpawner.Spawn( new CircuitSpawnRequest
		{
			Caller = Connection.Local, Entry = "input.button", Surface = new Transform( at, Rotation.LookAt( -Vector3.Forward ) ), WeldTo = on
		} );
		check.True( result.Ok, "button placed: " + result.Reason );
		var part = rig.Keep( result.Object );
		Ownable.Set( part, Connection.Local );
		part.Enabled = true;
		return part;
	}
}

/// <summary>Answers the tool gun as build protection does to a stranger.</summary>
public sealed class CircuitRefuseSelect : Component, IToolgunEvent
{
	public void OnToolgunSelect( IToolgunEvent.SelectEvent e ) => e.Cancelled = true;
}
