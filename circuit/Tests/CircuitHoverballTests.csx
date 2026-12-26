/// <summary>
/// The Hoverball's rules, for a ball made now and for one from an old save. Physics stands still here, so a
/// prop only moves when a test moves it; how a build flies is CircuitHoverballProof.ps1's.
/// </summary>
public static class CircuitHoverballTests
{
	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			Rules( check );
			Defaults( check, rig );
			Stops( check, rig );
			Speeds( check, rig );
			Offset( check, rig );
			Frozen( check, rig );
			Load( check, rig );
			Together( check, rig );
		}
		finally
		{
			rig.Dispose();
			CircuitPhysics.Forget();
		}
		return check.Result();
	}

	static void Rules( CircuitCheck check )
	{
		check.Near( 52.5f, (float)CircuitHoverHold.Lead( 100, 10, -850 ), 0.01f, "the lead at 100 units a second" );
		check.Near( 52.5f, (float)CircuitHoverHold.Lead( -100, 10, -850 ), 0.01f, "is the same going down" );
		check.Equal( 105.0, CircuitHoverHold.Ahead( 100, 105, 100, 10 ), "a free build is followed" );
		check.Equal( 110.0, CircuitHoverHold.Ahead( 105, 120, 100, 10 ), "a blocked one is led only so far" );
		check.Equal( 130.0, CircuitHoverHold.Ahead( 130, 135, 100, 10 ), "a target already past it waits" );
		check.Equal( 120.0, CircuitHoverHold.Ahead( 130, 120, 100, 10 ), "and may always come back" );
		check.Equal( 90.0, CircuitHoverHold.Ahead( 95, 80, 100, 10 ), "down is held back the same" );
	}

	static void Defaults( CircuitCheck check, CircuitTestRig rig )
	{
		var fresh = Ball( rig, true );
		check.True( fresh.NewPush && fresh.Strength == 10, "a new ball starts at 10" );
		var loaded = rig.Object( "loaded" ).AddComponent<CircuitHoverball>();
		check.True( !loaded.NewPush && loaded.Strength == 5, "an old save without the settings still reads 5" );
		rig.Feed( fresh, "ZVelocity", 0.0 );
		check.True( fresh.Output( "Active" ).IsOn, "ZVelocity alone switches a new ball on" );
		var old = Ball( rig, false );
		rig.Feed( old, "ZVelocity", 0.0 );
		check.True( !old.Output( "Active" ).IsOn, "but not an old one" );
		foreach ( var id in new[] { "Climb", "Offset" } )
		{
			var ball = Ball( rig, true );
			rig.Feed( ball, id, 0.0 );
			check.True( ball.Output( "Active" ).IsOn, id + " alone switches it on" );
		}
	}

	// Up into something solid, then let go: what is left to climb once the way is free.
	static void Stops( CircuitCheck check, CircuitTestRig rig )
	{
		foreach ( var made in new[] { true, false } )
		{
			var name = made ? "new" : "old";
			var ball = Ball( rig, made );
			var z = ball.WorldPosition.z;
			rig.Feed( ball, "On", true );
			rig.Feed( ball, "Up", true );
			rig.Run( 100, 0.05f );
			var lead = CircuitHoverHold.Lead( 100, ball.Strength,
				made ? CircuitPhysics.Gravity( ball.Scene ).z : CircuitHost.Limits().MaxAcceleration / CircuitHoverHold.Reserve );
			check.Near( z + (float)lead, (float)ball.Target, 0.1f, name + ": a blocked ball's target waits" );
			rig.Feed( ball, "Up", false );
			rig.Run( 1, 0.05f );
			check.Near( z, (float)ball.Target, 0.01f, name + ": let go, it stays where it got to" );
			// Hanging under a load it can't lift, a tap leaves the target alone.
			ball.WorldPosition += Vector3.Down * 500;
			rig.Feed( ball, "Up", true );
			rig.Run( 1, 0.05f );
			rig.Feed( ball, "Up", false );
			rig.Run( 1, 0.05f );
			check.Near( z, (float)ball.Target, 0.01f, name + ": a tap under a heavy load doesn't lower it" );
		}
	}

	static void Speeds( CircuitCheck check, CircuitTestRig rig )
	{
		var fresh = Ball( rig, true );
		var z = fresh.WorldPosition.z;
		rig.Feed( fresh, "Climb", 0.5 );
		rig.Run( 1, 0.1f );
		check.Near( z + 5, (float)fresh.Target, 0.01f, "Climb is a share of Speed" );
		rig.Feed( fresh, "Climb", -9.0 );
		rig.Run( 1, 0.1f );
		check.Near( z - 5, (float)fresh.Target, 0.01f, "and never more than all of it" );

		var old = Ball( rig, false );
		fresh = Ball( rig, true );
		foreach ( var ball in new[] { fresh, old } )
		{
			rig.Feed( ball, "On", true );
			rig.Feed( ball, "Speed", -100.0 );
			rig.Feed( ball, "Up", true );
		}
		rig.Run( 1, 0.1f );
		check.Near( z, (float)fresh.Target, 0.01f, "a Speed below 0 is 0" );
		check.Near( z + 10, (float)old.Target, 0.01f, "an old ball takes its size" );

		old = Ball( rig, false );
		fresh = Ball( rig, true );
		foreach ( var ball in new[] { fresh, old } ) rig.Feed( ball, "Height", (double)z + 10000 );
		rig.Run( 1, 0.01f );
		check.Near( z + 1, (float)fresh.Target, 0.01f, "Height is reached at Speed" );
		check.Near( z + CircuitHost.Limits().MaxHoverSpeed * 0.01f, (float)old.Target, 0.1f, "on an old ball at the policy's speed" );
	}

	static void Offset( CircuitCheck check, CircuitTestRig rig )
	{
		var ball = Ball( rig, true );
		var z = ball.WorldPosition.z;
		rig.Feed( ball, "Offset", 8.0 );
		rig.Run( 10, 0.05f );
		check.Near( z + 8, (float)ball.Target, 0.01f, "Offset counts from where it switched on" );
		check.Near( 8f, (float)ball.Raised, 0.01f, "and that is kept for a save" );

		var again = Ball( rig, true );
		again.WorldPosition = again.WorldPosition.WithZ( z + 8 );
		again.Raised = ball.Raised;
		rig.Feed( again, "Offset", 8.0 );
		rig.Run( 10, 0.05f );
		check.Near( z + 8, (float)again.Target, 0.01f, "so a loaded ball doesn't climb by it again" );
	}

	static void Frozen( CircuitCheck check, CircuitTestRig rig )
	{
		var ball = Ball( rig, true );
		rig.Feed( ball, "On", true );
		ball.GameObject.GetComponent<Rigidbody>().MotionEnabled = false;
		ball.WorldPosition += Vector3.Up * 50;
		rig.Run( 1, 0.05f );
		check.Near( ball.WorldPosition.z, (float)ball.Target, 0.01f, "frozen and moved, it holds the new height" );
		check.True( ball.LastForce == Vector3.Zero && ball.PushNow == Vector3.Zero, "and pushes nothing" );
	}

	static void Load( CircuitCheck check, CircuitTestRig rig )
	{
		foreach ( var made in new[] { true, false } )
		{
			var ball = Ball( rig, made );
			rig.Feed( ball, "On", true );
			ball.WorldPosition += Vector3.Down * 5;
			rig.Run( 1, 0.05f );
			var first = ball.LastForce.z;
			rig.Run( 10, 0.05f );
			if ( made ) check.True( ball.LastForce.z > first * 1.05f, "held down, a new ball leans into it" );
			else check.Near( first, ball.LastForce.z, 0.1f, "an old one gives the same push" );
			check.True( ball.PushNow.Length > 850, "the arrow shows the push" );
			if ( !made ) continue;
			ball.NewPush = false;
			rig.Run( 1, 0.05f );
			check.True( ball.LastForce.z <= first + 0.1f, "back on the old rules it forgets what it learned" );
		}

		var light = Ball( rig, true );
		light.GameObject.GetComponent<Rigidbody>().Gravity = false;
		rig.Feed( light, "On", true );
		rig.Run( 1, 0.05f );
		check.Near( 0f, light.LastForce.z, 0.1f, "a prop without gravity needs no lift" );
	}

	static void Together( CircuitCheck check, CircuitTestRig rig )
	{
		foreach ( var made in new[] { true, false } )
		{
			var mover = Ball( rig, made );
			var idle = Ball( rig, made );
			mover.GameObject.AddComponent<FixedJoint>().Body = idle.GameObject;
			CircuitPhysics.Forget();
			var z = idle.WorldPosition.z;
			rig.Feed( mover, "On", true );
			rig.Feed( idle, "On", true );
			rig.Feed( mover, "Climb", 1.0 );
			rig.Run( 2, 0.05f );
			// The order of the two decides whether the idle one has heard once or twice.
			if ( made ) check.True( idle.Target >= z + 4.9, "an idle ball goes along with the one that climbs" );
			else check.Near( z, (float)idle.Target, 0.01f, "an old one stays" );
		}
	}

	static CircuitHoverball Ball( CircuitTestRig rig, bool made )
	{
		CircuitPhysics.Forget();
		var ball = (CircuitHoverball)rig.Spawn( "physics.hoverball", new Vector3( 3000, -3000, 2000 ) );
		var body = ball.GameObject.GetComponent<Rigidbody>() ?? ball.GameObject.AddComponent<Rigidbody>();
		body.MassOverride = 10;
		if ( made ) return ball;

		// As an old save has it: the switch off and the old stiffness.
		ball.NewPush = false;
		ball.Strength = 5;
		return ball;
	}
}
