/// <summary>
/// The Force Beam and Magnet under the old rules (a part saved before them) and the new ones: the
/// whole joined build, the beam's own build, Reverse alone, the arrow's number and a throw.
/// </summary>
public static class CircuitForceBeamMagnetTests
{
	const float Step = 1f / 50f;

	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			Controls( check, rig, new Vector3( -5000, -5000, 4000 ) );
			var old = BeamSpeed( check, rig, new Vector3( -5000, -4000, 4000 ), false );
			var whole = BeamSpeed( check, rig, new Vector3( -5000, -3500, 4000 ), true );
			check.True( old > 0 && whole > old * 1.5f, $"a new beam pushes the whole joined build: {whole:0.0} against {old:0.0} u/s" );
			OwnBuild( check, rig, new Vector3( -5000, -3000, 4000 ) );
			old = MagnetSpeed( check, rig, new Vector3( -5000, -2000, 4000 ), false );
			whole = MagnetSpeed( check, rig, new Vector3( -5000, -1500, 4000 ), true );
			check.True( old > 0 && whole > old * 1.5f, $"a new magnet pulls the whole joined load: {whole:0.0} against {old:0.0} u/s" );
			BigProp( check, rig, new Vector3( -5000, -1000, 4000 ) );
			Throw( check, rig, new Vector3( -5000, 0, 4000 ) );
		}
		finally { rig.Dispose(); }
		return check.Result();
	}

	static Rigidbody Box( CircuitTestRig rig, Vector3 at, float size = 20 )
	{
		var go = rig.Object( "circuit_force_box", at );
		go.AddComponent<BoxCollider>().Scale = size;
		var body = go.AddComponent<Rigidbody>();
		body.MassOverride = 100;
		body.Gravity = false;
		return body;
	}

	static CircuitForcePart Part( CircuitTestRig rig, string id, Vector3 at, bool fresh )
	{
		var part = (CircuitForcePart)rig.Spawn( id, at );
		Ownable.Set( part.GameObject, Connection.Local );
		part.NewPush = fresh;
		CircuitPhysics.Forget();
		return part;
	}

	static void Controls( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var beam = (CircuitForcer)rig.Spawn( "physics.forcer", at );
		check.True( beam.NewPush, "a placed beam follows the new rules" );
		rig.Feed( beam, "Reverse", true );
		check.Equal( -1.0, beam.Wanted(), "Reverse alone pulls" );
		beam.NewPush = false;
		check.True( beam.Wanted() == 0, "an old beam does nothing on Reverse alone" );
		rig.Feed( beam, "Reverse", false );
		rig.Feed( beam, "Force", 5.0 );
		check.Equal( 5.0, beam.Wanted(), "an old beam takes any Force" );
		beam.NewPush = true;
		check.Equal( 1.0, beam.Wanted(), "a new one takes a share, 1 at most" );

		var magnet = (CircuitMagnet)Part( rig, "physics.magnet", at + Vector3.Left * 200, true );
		rig.Feed( magnet, "Reverse", true );
		magnet.RunThink( Step );
		check.True( magnet.Powered, "Reverse alone switches a new magnet on" );
		magnet.NewPush = false;
		magnet.RunThink( Step );
		check.True( !magnet.Powered, "an old magnet waits for On" );
	}

	// The speed the hit box gains in one step, with a second box of the same mass joined to it.
	static float BeamSpeed( CircuitCheck check, CircuitTestRig rig, Vector3 at, bool fresh )
	{
		var beam = (CircuitForcer)Part( rig, "physics.forcer", at, fresh );
		var hit = Box( rig, at + Vector3.Forward * 60 );
		var tail = Box( rig, at + Vector3.Forward * 100 );
		hit.GameObject.AddComponent<FixedJoint>().Body = tail.GameObject;
		CircuitPhysics.Forget();
		beam.Length = 200;
		rig.Feed( beam, "Force", 1.0 );
		beam.Push();
		Game.ActiveScene.PhysicsWorld.Step( Step, 4 );
		check.True( beam.LastTarget == hit.GameObject && beam.PushNow.x > 0, $"the beam touches the box and shows its push ({beam.PushNow.x:0})" );
		return hit.Velocity.x;
	}

	static void OwnBuild( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var beam = (CircuitForcer)Part( rig, "physics.forcer", at, true );
		var mount = Box( rig, at - Vector3.Forward * 30 );
		var ahead = Box( rig, at + Vector3.Forward * 60 );
		beam.GameObject.AddComponent<FixedJoint>().Body = mount.GameObject;
		mount.GameObject.AddComponent<FixedJoint>().Body = ahead.GameObject;
		CircuitPhysics.Forget();
		beam.Length = 200;
		rig.Feed( beam, "Force", 1.0 );
		beam.Push();
		check.True( beam.LastTarget is null && beam.LastForce == Vector3.Zero, "a new beam leaves its own build alone" );
		beam.NewPush = false;
		beam.Push();
		check.True( beam.LastTarget == ahead.GameObject, "an old one pushes it, as before" );
		rig.Feed( beam, "Force", -1.0 );
		beam.Push();
		check.True( beam.PushNow.x < 0, "a pull shows as a minus" );
	}

	static float MagnetSpeed( CircuitCheck check, CircuitTestRig rig, Vector3 at, bool fresh )
	{
		var magnet = (CircuitMagnet)Part( rig, "physics.magnet", at, fresh );
		var held = Box( rig, at + Vector3.Forward * 50 );
		// Past the magnet's reach, so only the joint brings it.
		var tail = Box( rig, at + Vector3.Forward * 130 );
		held.GameObject.AddComponent<FixedJoint>().Body = tail.GameObject;
		CircuitPhysics.Forget();
		rig.Feed( magnet, "On", true );
		magnet.RunThink( Step );
		Game.ActiveScene.PhysicsWorld.Step( Step, 4 );
		check.True( magnet.Holds( held ), "the magnet takes the near box" );
		return -held.Velocity.x;
	}

	static void BigProp( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var magnet = (CircuitMagnet)Part( rig, "physics.magnet", at, false );
		// Its near side is 50 units away, its origin 150: past the Range of 96.
		var wide = Box( rig, at + Vector3.Forward * 150, 200 );
		rig.Feed( magnet, "On", true );
		magnet.RunThink( Step );
		check.True( !magnet.Holds( wide ), "an old magnet measures to the middle" );
		rig.Feed( magnet, "On", false );
		magnet.RunThink( Step );
		magnet.NewPush = true;
		rig.Feed( magnet, "On", true );
		magnet.RunThink( 0.2f );
		check.True( magnet.Holds( wide ), "a new one reaches the nearest point" );
	}

	static void Throw( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var magnet = (CircuitMagnet)Part( rig, "physics.magnet", at, true );
		var own = magnet.GameObject.Components.GetOrCreate<Rigidbody>();
		own.Gravity = false;
		var load = Box( rig, at + Vector3.Forward * 40 );
		CircuitPhysics.Forget();
		rig.Feed( magnet, "On", true );
		magnet.RunThink( Step );
		own.Velocity = Vector3.Forward * 500;
		rig.Feed( magnet, "Throw", true );
		magnet.RunThink( Step );
		check.True( load.Velocity.x > 1400, $"a throw adds the magnet's own speed: {load.Velocity.x:0} u/s" );
	}
}
