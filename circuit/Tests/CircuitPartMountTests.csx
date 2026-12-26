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
		check.True( !body.MotionEnabled, "frozen by hand on a moving build, it stays" );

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
