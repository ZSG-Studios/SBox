/// <summary>
/// The Wire debug view through the drawer the held tool calls: every tracing part is drawn
/// without being aimed at, lines stop where the trace stops, and the finder's trace option.
/// </summary>
public static class CircuitDebugViewTests
{
	public static string Run()
	{
		var check = new CircuitCheck();
		Cover( check );
		Placed( check );
		var scene = Game.ActiveScene;
		if ( !scene.Camera.IsValid() ) return "A playing camera is required";
		var rig = new CircuitTestRig();
		var limits = CircuitHost.Limits();
		var queries = limits.FinderScansPerSecond;
		try
		{
			limits.FinderScansPerSecond = 0;
			var origin = scene.Camera.WorldPosition + Vector3.Up * 600;

			Pushes( check, rig, origin + Vector3.Left * 600 );
			Steered( check, rig, origin + Vector3.Left * 900 );

			var ranger = (CircuitRanger)rig.Spawn( "sensor.ranger", origin );
			ranger.Range = 200;
			Box( rig, origin + Vector3.Forward * 116 );

			var other = origin + Vector3.Right * 400;
			var finder = (CircuitTargetFinder)rig.Spawn( "sensor.target_finder", other );
			finder.Range = 200;
			var ahead = Box( rig, other + Vector3.Forward * 150 );
			var beside = Box( rig, other + Vector3.Right * 80 );

			rig.Run( 2, 0.25f );
			// Lines with no port cards, and with cards that are nowhere near them: drawing one once called itself
			// until the game closed.
			CircuitWireDrawer.DrawHeld( scene );
			CircuitWireDrawer.DrawHeld( scene, new CircuitDebugCover( origin, Rotation.Identity, origin - Vector3.Forward * 100, Rotation.Identity, 40, 20 ) );

			var beam = CircuitDebugView.Last().Lines.FirstOrDefault( x => x.Part == ranger );
			check.True( beam is not null && beam.Hit, "an unaimed ranger draws its beam" );
			if ( beam is not null )
				check.Near( origin + Vector3.Forward * 100, beam.To, 1f, "the beam stops on the box face" );

			check.True( CircuitDebugView.Last().Spheres.Any( x => x.Part == finder && x.To.x == 200 ), "the finder shows its range" );
			check.Equal( 2, CircuitDebugView.Last().Lines.Count( x => x.Part == finder ), "a sight line to each candidate" );
			check.Equal( 2.0, CircuitTestRig.Number( finder, "Count" ), "it counts all around by default" );

			finder.TraceOnly = true;
			rig.Run( 2, 0.25f );
			CircuitWireDrawer.DrawHeld( scene );
			check.Equal( 1.0, CircuitTestRig.Number( finder, "Count" ), "trace only sees what is straight ahead" );
			check.True( finder.Output( "Target" ).Entity == ahead && finder.Output( "Target" ).Entity != beside, "the box ahead" );
			var sight = CircuitDebugView.Last().Lines.FirstOrDefault( x => x.Part == finder );
			check.True( sight is not null && sight.Hit, "trace only draws a beam" );
			check.True( !CircuitDebugView.Last().Spheres.Any( x => x.Part == finder ), "and no range sphere" );
		}
		finally
		{
			limits.FinderScansPerSecond = queries;
			rig.Dispose();
		}
		return check.Result();
	}

	// The arrow follows what the host published, not the settings.
	static void Pushes( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var part = (CircuitVectorThruster)rig.Spawn( "physics.vector_thruster", at );
		part.WorldRotation = Rotation.FromYaw( 90 );
		var face = part.WorldRotation.Forward;

		Show( part, Vector3.Zero, Vector3.Zero );
		check.Equal( 0, CircuitDebugView.Last().Arrows.Count, "no push, no arrow" );

		Show( part, Vector3.Forward * 1500, Vector3.Forward * 1500 );
		var arrow = Arrow( check, "pushing out of its face" );
		if ( arrow is not null )
		{
			check.True( arrow.Hit && Vector3.Dot( arrow.To - arrow.From, face ) > 30, "a bright arrow out of the face" );
			check.Near( at, arrow.From, 0.1f, "from the part" );
		}

		Show( part, Vector3.Zero, Vector3.Backward * 1500 );
		arrow = Arrow( check, "idle, On would push into the surface" );
		if ( arrow is not null )
		{
			check.True( !arrow.Hit, "a faint arrow while idle" );
			check.True( Vector3.Dot( arrow.To - arrow.From, face ) < -30, "into the surface" );
			check.True( Vector3.Dot( arrow.From - at, face ) > 0 && Vector3.Dot( arrow.To - at, face ) > 0, "all of it in front of the part, not inside the prop" );
		}

		Show( part, Vector3.Left * 9000, Vector3.Zero );
		arrow = Arrow( check, "a sideways Force" );
		if ( arrow is not null )
			check.True( Math.Abs( Vector3.Dot( arrow.To - arrow.From, face ) ) < 0.1f && Math.Abs( arrow.To.Distance( arrow.From ) - 60 ) < 0.1f, "points sideways and stops growing" );
	}

	// Steered, one front wheel's face turns against the way it drives. Its arrow stays at the wheel.
	static void Steered( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var wheel = (CircuitWheel)rig.Spawn( "physics.wheel", at );
		foreach ( var degrees in new[] { -120f, -90f, -60f } )
		{
			// The push is given in the wheel's own space here, as it is on no prop.
			Show( wheel, Rotation.FromYaw( degrees ).Forward * 500, Vector3.Zero );
			var arrow = Arrow( check, "a wheel steered " + (degrees + 90) );
			if ( arrow is not null ) check.Near( at, arrow.From, 0.1f, "starts at the wheel, steered " + (degrees + 90) );
		}
	}

	static void Show( CircuitForcePart part, Vector3 now, Vector3 idle )
	{
		part.PushNow = now;
		part.PushIdle = idle;
		CircuitDebugView.Last().Clear();
		CircuitDebugView.Draw( part, false );
	}

	static CircuitDebugMark Arrow( CircuitCheck check, string what )
	{
		var found = CircuitDebugView.Last().Arrows.FirstOrDefault();
		check.True( found is not null, what + " draws an arrow" );
		return found;
	}

	// Before the click: the same rules as the part has after it.
	static void Placed( CircuitCheck check )
	{
		var fresh = new CircuitPushSettings();
		var up = Vector3.Up;
		check.Near( -up * 1500, CircuitPushArrow.Placed( "physics.vector_thruster", up, fresh.Read( null ), Rotation.Identity, false ), 0.1f, "a new thruster pushes into its surface" );
		check.Near( up * 700, CircuitPushArrow.Placed( "physics.vector_thruster", up, fresh.Read( "{\"Thrust\":-700}" ), Rotation.Identity, false ), 0.1f, "a negative Thrust turns it round" );
		check.Near( up * 900, CircuitPushArrow.Placed( "physics.vector_thruster", up, fresh.Read( "{\"NewPush\":false,\"Thrust\":900}" ), Rotation.Identity, false ), 0.1f, "a copied old thruster keeps its direction" );
		check.Near( up * 1500, CircuitPushArrow.Placed( "physics.vector_thruster", up, fresh.Read( "{\"NewPush\":false,\"Thrust\":0}" ), Rotation.Identity, false ), 0.1f, "where 0 stands for the default" );
		check.True( CircuitPushArrow.Placed( "physics.vector_thruster", up, fresh.Read( "{\"Thrust\":0}" ), Rotation.Identity, false ).IsNearZeroLength, "on a new one 0 is 0" );
		check.Near( -up * 1500, CircuitPushArrow.Placed( "physics.vector_thruster", up, fresh.Read( "{\"MadeNew\":false,\"Thrust\":0}" ), Rotation.Identity, false ), 0.1f, "a copy of a switched old one still pushes" );
		check.Near( -up * 1500, CircuitPushArrow.Placed( "physics.vector_thruster", up, fresh.Read( "not json" ), Rotation.Identity, false ), 0.1f, "unreadable settings are the defaults" );
		check.True( CircuitPushArrow.Placed( "physics.vector_thruster", up, fresh, Rotation.Identity, true ).IsNearZeroLength, "nothing moves a part frozen on the world" );
		var side = Vector3.Forward;
		check.True( Vector3.Dot( CircuitPushArrow.Placed( "physics.forcer", side, fresh, Rotation.Identity, true ), side ) > 0, "the beam pushes away from its face" );
		check.True( Vector3.Dot( CircuitPushArrow.Placed( "physics.magnet", side, fresh, Rotation.Identity, true ), side ) < 0, "the magnet pulls to its face" );
		check.True( CircuitPushArrow.Placed( "physics.hoverball", side, fresh, Rotation.Identity, false ).z > 0, "a hoverball goes up on any side" );
		check.True( CircuitPushArrow.Placed( "input.button", side, fresh, Rotation.Identity, false ).IsNearZeroLength, "a button has no arrow" );
		var turned = Rotation.FromYaw( 90 );
		check.Near( turned.Forward * 500, CircuitPushArrow.Placed( "physics.wheel", turned.Left, fresh.Read( null ), turned, false ), 0.1f, "a wheel on the side drives along the prop's forward" );
		check.Near( turned.Backward * 500, CircuitPushArrow.Placed( "physics.wheel", turned.Left, fresh.Read( "{\"Reversed\":true}" ), turned, false ), 0.1f, "Reversed turns it round" );
	}

	// Cards 40 wide and 20 high, 100 ahead of an eye at the origin.
	static void Cover( CircuitCheck check )
	{
		var cards = new CircuitDebugCover( Vector3.Zero, Rotation.Identity, Vector3.Forward * 100, Rotation.Identity, 40, 20 );
		var right = Rotation.Identity.Right;
		var across = Vector3.Forward * 200 - right * 80;
		check.True( cards.Hidden( across, across + right * 160, out var enter, out var leave ), "a line behind the cards is cut" );
		check.True( enter > 0.2f && enter < 0.26f && leave > 0.74f && leave < 0.8f, "at the cards' edges" );
		var over = Vector3.Forward * 200 + Vector3.Up * 60;
		check.True( !cards.Hidden( over - right * 80, over + right * 80, out _, out _ ), "a line past them stays whole" );
		check.True( !cards.Hidden( -Vector3.Forward * 50, -Vector3.Forward * 50 + right * 9, out _, out _ ), "so does one behind the eye" );
		check.True( cards.CoversText( Vector3.Forward * 100, 14 ), "a label on the cards is left out" );
		check.True( cards.CoversText( Vector3.Forward * 100 - right * 32, 14 ), "and one that reaches into them" );
		check.True( !cards.CoversText( Vector3.Forward * 100 + Vector3.Up * 20, 14 ), "a label above them shows" );
	}

	static GameObject Box( CircuitTestRig rig, Vector3 position )
	{
		var go = rig.Object( "circuit_debug_box", position );
		go.AddComponent<BoxCollider>().Scale = 32;
		go.AddComponent<Rigidbody>().MotionEnabled = false;
		return go;
	}
}
