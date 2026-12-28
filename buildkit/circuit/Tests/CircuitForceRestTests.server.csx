/// <summary>
/// A force part that is off is left alone for most ticks, and still starts on the very tick its input, its wires, a
/// setting or its Enabled changes. The right to push is asked once per owner and prop in a tick, and again the next.
/// Everything runs inside one frame, so the clock stands still and only a change can wake a resting part.
/// </summary>
public static class CircuitForceRestTests
{
	// Written over the arrow: still there after a tick, the part was not looked at.
	static readonly Vector3 Mark = new( 1, 2, 3 );

	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			Thruster( check, rig, new Vector3( 6000, -6000, 4000 ) );
			Settings( check, rig, new Vector3( 6000, -5500, 4000 ) );
			Others( check, rig, new Vector3( 6000, -5000, 4000 ) );
			Rights( check, rig, new Vector3( 6000, -4000, 4000 ) );
			Turning( check, rig, new Vector3( 6000, -3500, 4000 ) );
		}
		finally { rig.Dispose(); }
		return check.Result();
	}

	static CircuitForcePart Part( CircuitTestRig rig, string id, Vector3 at )
	{
		var part = (CircuitForcePart)rig.Spawn( id, at );
		part.GameObject.AddComponent<BoxCollider>().Scale = new Vector3( 12 );
		part.GameObject.AddComponent<Rigidbody>().Gravity = false;
		Ownable.Set( part.GameObject, Connection.Local );
		return part;
	}

	static CircuitConstant Source( CircuitCheck check, CircuitTestRig rig, CircuitComponent target, string input, float value )
	{
		var source = (CircuitConstant)rig.Spawn( "input.constant", target.WorldPosition + Vector3.Up * 100 );
		source.Value = value;
		rig.Run( 2, 0.02f );
		check.True( rig.Wire( source, "Out", target, input ) is null, "wired " + input );
		return source;
	}

	// One tick, no more.
	static void Tick() => CircuitSystem.Step( 0.02f );

	static bool Rests( CircuitForcePart part )
	{
		Tick();
		part.PushIdle = Mark;
		Tick();
		return part.PushIdle == Mark;
	}

	static bool Pushes( CircuitVectorThruster part ) => !part.LastForce.IsNearZeroLength && CircuitTestRig.Bool( part, "Active" );

	static void Thruster( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var part = (CircuitVectorThruster)Part( rig, "physics.vector_thruster", at );
		check.True( Rests( part ) && !Pushes( part ), "an unwired thruster rests" );

		var on = Source( check, rig, part, "On", 0 );
		check.True( Rests( part ) && !Pushes( part ), "so does one with On off" );
		on.Value = 1;
		Tick();
		check.True( Pushes( part ), "On starts it on the same tick" );
		var full = CircuitTestRig.Number( part, "Thrust" );
		check.True( full > 0 && part.PushNow.x < 0 && part.PushIdle == Vector3.Zero, "with its number and arrow" );
		part.WorldRotation = new Angles( 0, 90, 0 ).ToRotation();
		Tick();
		check.True( Vector3.Dot( part.LastForce.Normal, part.WorldRotation.Backward ) > 0.99f, "turned, it pushes the new way on that tick" );
		check.Equal( full, CircuitTestRig.Number( part, "Thrust" ), "by the same number" );
		on.Value = 0;
		Tick();
		check.True( !Pushes( part ) && part.LastForce == Vector3.Zero && part.PushNow == Vector3.Zero, "off stops it on the same tick" );
		check.True( Rests( part ), "and it rests again" );

		on.Value = 1;
		Tick();
		part.Enabled = false;
		Tick();
		part.Enabled = true;
		Tick();
		check.True( Pushes( part ), "enabled again, it pushes on the first tick" );

		on.Value = 0;
		check.True( Rests( part ), "off again" );
		on.GameObject.DestroyImmediate();
		CircuitSystem.Prune();
		Source( check, rig, part, "Power", 1 );
		Tick();
		check.True( Pushes( part ), "a wire that says how much starts a resting one on its first tick" );
	}

	static void Settings( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var part = (CircuitVectorThruster)Part( rig, "physics.vector_thruster", at );
		check.True( Rests( part ), "a new one rests" );
		part.Thrust = 400;
		Tick();
		check.Near( Vector3.Backward * 400, part.PushIdle, 1f, "a new Thrust shows on its arrow on that tick" );
		check.True( Rests( part ), "then it rests" );
		part.NewPush = false;
		Tick();
		check.True( Pushes( part ), "switched to the old rules, an unwired one with a Thrust pushes on that tick" );
		part.Thrust = 0;
		Tick();
		check.True( part.LastForce == Vector3.Zero, "and stops on the tick its Thrust is 0" );

		part.NewPush = true;
		part.Thrust = 400;
		check.True( Rests( part ), "on the new rules it rests" );
		part.Multiplier = 1;
		Tick();
		check.True( Pushes( part ), "a stock wire into Multiplier starts it on that tick" );

		var fed = (CircuitVectorThruster)Part( rig, "physics.vector_thruster", at + Vector3.Up * 600 );
		Source( check, rig, fed, "On", 0 );
		fed.Multiplier = 2;
		check.True( Rests( fed ), "off with a Multiplier it rests" );
		fed.PushIdle = Mark;
		fed.Multiplier = 2;
		Tick();
		check.True( fed.PushIdle == Mark, "the same number written again does not wake it" );
		fed.Multiplier = 3;
		Tick();
		check.True( fed.PushIdle != Mark, "another one does" );

		var other = (CircuitVectorThruster)Part( rig, "physics.vector_thruster", at + Vector3.Up * 300 );
		var on = Source( check, rig, other, "On", 1 );
		other.ToggleOn = true;
		Tick();
		on.Value = 0;
		Tick();
		var latched = Pushes( other );
		other.ToggleOn = false;
		Tick();
		check.True( latched && !Pushes( other ), "a latched one stops on the tick Toggle is turned off" );
	}

	static void Others( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var ball = (CircuitHoverball)Part( rig, "physics.hoverball", at );
		var hover = Source( check, rig, ball, "On", 0 );
		check.True( Rests( ball ), "a hoverball that is off rests" );
		ball.WorldPosition = at + Vector3.Up * 7;
		Tick();
		check.Near( at.z + 7, (float)CircuitTestRig.Number( ball, "Z" ), 0.1f, "and still tells its height every tick" );
		hover.Value = 1;
		Tick();
		check.True( CircuitTestRig.Bool( ball, "Active" ), "it holds on the tick On comes" );

		var beam = (CircuitForcer)Part( rig, "physics.forcer", at + Vector3.Left * 300 );
		var box = rig.Object( "bk_rest_box", beam.WorldPosition + beam.WorldRotation.Forward * 60 );
		box.AddComponent<BoxCollider>().Scale = new Vector3( 32 );
		box.AddComponent<Rigidbody>().Gravity = false;
		var push = Source( check, rig, beam, "On", 0 );
		check.True( Rests( beam ), "a beam that is off rests" );
		push.Value = 1;
		Tick();
		check.True( beam.LastTarget == box && beam.LastForce.Length > 0, "it pushes on the tick On comes" );
		push.Value = 0;
		Tick();
		check.True( beam.LastTarget is null && !CircuitTestRig.Bool( beam, "Hit" ), "and lets go on the tick it goes" );

		var magnet = (CircuitMagnet)Part( rig, "physics.magnet", at + Vector3.Left * 700 );
		var pull = Source( check, rig, magnet, "On", 0 );
		check.True( Rests( magnet ) && !magnet.Powered, "a magnet that is off rests" );
		pull.Value = 1;
		Tick();
		check.True( magnet.Powered, "it is powered on the tick On comes" );
	}

	// The idle arrow of a resting part on a turning build.
	static void Turning( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var ball = Part( rig, "physics.hoverball", at );
		// Its arrow is the weight it would hold.
		ball.GameObject.GetComponent<Rigidbody>().Gravity = true;
		Tick();
		var up = ball.PushIdle.Length;
		check.True( up > 100, $"a ball that is off shows an idle arrow: {up:0}" );
		check.True( Rests( ball ), "and rests" );
		ball.WorldRotation = new Angles( 40, 25, 60 ).ToRotation();
		Tick();
		check.Near( Vector3.Up * up, ball.WorldRotation * ball.PushIdle, 2f, "turned, a resting ball's arrow still points up on that tick" );
		check.True( Rests( ball ), "and it goes on resting" );

		var jet = (CircuitVectorThruster)Part( rig, "physics.vector_thruster", at + Vector3.Left * 200 );
		jet.Relative = false;
		rig.Feed( jet, "Force", new Vector3( 0, 0, 500 ) );
		check.True( Rests( jet ), "a thruster given a world Force but not switched on rests" );
		jet.WorldRotation = new Angles( 40, 25, 60 ).ToRotation();
		Tick();
		check.Near( Vector3.Up * 500, jet.WorldRotation * jet.PushIdle, 2f, "and its arrow stays the world's too" );

		var own = (CircuitVectorThruster)Part( rig, "physics.vector_thruster", at + Vector3.Left * 400 );
		Tick();
		var idle = own.PushIdle;
		own.WorldRotation = new Angles( 40, 25, 60 ).ToRotation();
		Tick();
		check.True( !idle.IsNearZeroLength && own.PushIdle == idle, "one that pushes its own way turns its arrow with it" );
	}

	static void Rights( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var prop = rig.Object( "bk_rest_prop", at );
		prop.AddComponent<BoxCollider>().Scale = new Vector3( 40 );
		var body = prop.AddComponent<Rigidbody>();
		body.Gravity = false;
		body.MassOverride = 10;
		Ownable.Set( prop, Connection.Local );
		var parts = new List<CircuitVectorThruster>();
		for ( var i = 0; i < 2; i++ )
		{
			var part = (CircuitVectorThruster)rig.Spawn( "physics.vector_thruster", at + Vector3.Up * (30 + i * 20) );
			Ownable.Set( part.GameObject, Connection.Local );
			part.GameObject.AddComponent<FixedJoint>( false ).Body = prop;
			Source( check, rig, part, "On", 1 );
			parts.Add( part );
		}
		CircuitPhysics.Forget();
		Tick();
		check.True( Pushes( parts[0] ) && Pushes( parts[1] ), "two on one prop both push" );

		prop.Tags.Add( "player" );
		Tick();
		check.True( !Pushes( parts[0] ) && !Pushes( parts[1] ), "refused, both stop on the next tick" );
		prop.Tags.Remove( "player" );
		Tick();
		check.True( Pushes( parts[0] ) && Pushes( parts[1] ), "and both push on the tick it is allowed again" );

		CircuitMechanism.Begin();
		try
		{
			check.True( CircuitMechanism.Allowed( parts[0], prop ), "allowed" );
			prop.Tags.Add( "player" );
			check.True( CircuitMechanism.Allowed( parts[1], prop ), "one answer serves the rest of the pass" );
			CircuitSystem.OutputChanged( parts[0], parts[0].Ports.FindOutput( "Active" ) );
			check.True( !CircuitMechanism.Allowed( parts[1], prop ), "until an output changes in it" );
			prop.Tags.Remove( "player" );
		}
		finally { CircuitMechanism.End(); }
		prop.Tags.Add( "player" );
		check.True( !CircuitMechanism.Allowed( parts[0], prop ), "outside a pass every question is asked anew" );
	}
}
