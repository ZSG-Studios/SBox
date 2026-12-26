/// <summary>
/// The physics parts' everyday controls (item 103): On, Power and Reverse on real wires, the toggle
/// setting, the Force Beam's and Magnet's Filter, the Magnet's release and throw, and Prop Control
/// putting a prop back.
/// </summary>
public static class CircuitBasicControlTests
{
	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			Switch( check );
			Thruster( check, rig );
			Forcer( check, rig );
			Weight( check, rig );
			Wheel( check, rig );
			Magnet( check, rig );
			PropControl( check, rig );
		}
		finally
		{
			rig.Dispose();
		}

		return check.Result();
	}

	// A constant wired into an input, and a way to change what it sends.
	static CircuitConstant Source( CircuitCheck check, CircuitTestRig rig, CircuitComponent target, string input, float value )
	{
		var source = (CircuitConstant)rig.Spawn( "input.constant", target.WorldPosition + Vector3.Up * 200 );
		Send( rig, source, value );
		check.True( rig.Wire( source, "Out", target, input ) is null, "wired " + input );
		rig.Run( 2, 0.02f );
		return source;
	}

	static void Send( CircuitTestRig rig, CircuitConstant source, float value )
	{
		source.Value = value;
		rig.Run( 3, 0.02f );
	}

	static Rigidbody Body( GameObject go )
	{
		go.AddComponent<BoxCollider>().Scale = new Vector3( 32 );
		var body = go.AddComponent<Rigidbody>();
		body.Gravity = false;
		body.MassOverride = 10;
		return body;
	}

	static void Switch( CircuitCheck check )
	{
		var held = new CircuitSwitch();
		check.True( held.Read( true, false ) && !held.Read( false, false ), "held: on only while pressed" );
		var toggled = new CircuitSwitch();
		check.True( toggled.Read( true, true ) && toggled.Read( false, true ), "toggle: a press stays on" );
		check.True( !toggled.Read( true, true ) && !toggled.Read( false, true ), "toggle: the next press is off" );
	}

	static void Thruster( CircuitCheck check, CircuitTestRig rig )
	{
		var thruster = (CircuitVectorThruster)rig.Spawn( "physics.vector_thruster", new Vector3( -2000, -3000, 2000 ) );
		var body = Body( thruster.GameObject );
		thruster.Push();
		check.True( thruster.NewPush && thruster.Thrust == CircuitVectorThruster.DefaultThrust, "a new one starts at its default Thrust" );
		check.True( thruster.LastForce == Vector3.Zero, "and waits for a wire" );

		var on = Source( check, rig, thruster, "On", 1 );
		thruster.Push();
		var full = CircuitPhysics.Cap( thruster.WorldRotation.Backward * CircuitVectorThruster.DefaultThrust ) * body.Mass;
		check.Near( full, thruster.LastForce, 1f, "On alone pushes away from its nozzle" );
		check.True( CircuitTestRig.Bool( thruster, "Active" ), "and says so" );

		var power = Source( check, rig, thruster, "Power", 0.5f );
		thruster.Push();
		check.Near( full * 0.5f, thruster.LastForce, 1f, "Power 0.5 is half" );
		var reverse = Source( check, rig, thruster, "Reverse", 1 );
		thruster.Push();
		check.Near( full * -0.5f, thruster.LastForce, 1f, "Reverse pushes backwards" );
		Send( rig, reverse, 0 );
		Send( rig, power, -0.5f );
		thruster.Push();
		check.Near( full * -0.5f, thruster.LastForce, 1f, "so does negative Power" );

		Send( rig, on, 0 );
		thruster.Push();
		check.True( thruster.LastForce == Vector3.Zero && !CircuitTestRig.Bool( thruster, "Active" ), "off stops it" );

		thruster.ToggleOn = true;
		Send( rig, on, 1 );
		Send( rig, on, 0 );
		thruster.Push();
		check.True( thruster.LastForce != Vector3.Zero, "in toggle mode one press keeps it flying" );
		thruster.ToggleOn = false;
		Send( rig, on, 0 );
		Send( rig, power, 4 );
		Send( rig, on, 1 );
		thruster.Push();
		check.Near( full, thruster.LastForce, 1f, "Power is kept between -1 and 1" );

		var amount = Source( check, rig, thruster, "Thrust", 0 );
		thruster.Push();
		check.True( thruster.LastForce == Vector3.Zero, "a wired Thrust of 0 is 0" );
		Send( rig, amount, 100 );

		thruster.Push();
		check.Near( thruster.WorldRotation.Backward * 100 * body.Mass, thruster.LastForce, 1f, "a wired Thrust of 100 pushes that" );
		check.Near( 100, (float)CircuitTestRig.Number( thruster, "Thrust" ), 1f, "and the number is the acceleration" );

		// An older thruster: out of its nose, its own prop only, and 1500 in place of a 0.
		thruster.NewPush = false;
		Send( rig, amount, 0 );
		Send( rig, power, 1 );
		thruster.Push();
		var old = CircuitPhysics.Cap( thruster.WorldRotation.Forward * CircuitVectorThruster.DefaultThrust ) * body.Mass;
		check.Near( old, thruster.LastForce, 1f, "an old one pushes out of its nose, by its own prop's mass" );

		// Many on one build: their pushes add up and each body is pushed once. The cap is on each, not the sum.
		var limits = CircuitHost.Limits();
		var max = limits.MaxAcceleration;
		try
		{
			limits.MaxAcceleration = 100;
			CircuitPhysics.ApplyPushes();
			CircuitPhysics.Forget();
			var build = CircuitPhysics.Joined( thruster, body );
			body.Velocity = Vector3.Zero;
			check.Near( Vector3.Forward * 100, CircuitPhysics.AddPush( build, Vector3.Forward * 500 ), 0.1f, "each share is capped" );
			CircuitPhysics.AddPush( build, Vector3.Forward * 500 );
			check.Equal( 1, CircuitPhysics.ApplyPushes(), "one push for the one body" );
			Game.ActiveScene.PhysicsWorld.Step( 0.02f, 1 );
			check.Near( 4, body.Velocity.x, 0.5f, "and both shares reach it" );
			check.Equal( 0, CircuitPhysics.ApplyPushes(), "nothing is left for the next tick" );
		}
		finally
		{
			limits.MaxAcceleration = max;
		}

		// On a frozen prop a new one moves nothing, what hangs loose on it included.
		thruster.NewPush = true;
		Send( rig, amount, 100 );
		body.MotionEnabled = false;
		thruster.Push();
		check.True( thruster.LastForce == Vector3.Zero && !CircuitTestRig.Bool( thruster, "Active" ), "a frozen prop is not pushed" );
		body.MotionEnabled = true;
		thruster.NewPush = false;

		// Past the walk's limit it is the light parts that are left out, not the props.
		var post = rig.Object( "bk_limit_post", new Vector3( -2000, -3600, 2000 ) );
		post.AddComponent<Rigidbody>().MassOverride = 100;
		for ( var i = 0; i < CircuitPhysics.MaxJoined; i++ )
		{
			var small = rig.Spawn( "input.constant", post.WorldPosition + Vector3.Up * (20 + i) ).GameObject;
			small.GetOrAddComponent<Rigidbody>();
			post.AddComponent<FixedJoint>().Body = small;
		}
		var far = rig.Object( "bk_limit_prop", post.WorldPosition + Vector3.Left * 100 );
		far.AddComponent<Rigidbody>().MassOverride = 100;
		post.AddComponent<FixedJoint>().Body = far;
		CircuitPhysics.Forget();
		var big = CircuitPhysics.Joined( thruster, post.GetComponent<Rigidbody>() );
		check.True( big.Members.Count == CircuitPhysics.MaxJoined && big.Members.Contains( far.GetComponent<Rigidbody>() ),
			$"a prop joined after {CircuitPhysics.MaxJoined} parts is still taken: {big.Members.Count} members" );

		var bare = (CircuitVectorThruster)rig.Spawn( "physics.vector_thruster", new Vector3( -2000, -3300, 2000 ) );
		var alone = Source( check, rig, bare, "Reverse", 1 );
		bare.Push();
		check.True( bare.LastForce.Length > 0 && Vector3.Dot( bare.LastForce, bare.WorldRotation.Forward ) > 0, "Reverse alone runs a new one backwards" );
		bare.NewPush = false;
		bare.Thrust = 0;
		bare.Push();
		check.True( bare.LastForce == Vector3.Zero, "and does nothing on an old one with no Thrust" );

		// Switched over by its owner, one placed before the rules goes on working, and switching back changes nothing.
		bare.MadeNew = false;
		bare.NewPush = true;
		bare.Push();
		check.True( bare.LastForce.Length > 0 && bare.Thrust == 0, "a switched one with no Thrust still pushes" );
		bare.MadeNew = true;
		bare.Push();
		check.True( bare.LastForce == Vector3.Zero, "on one made new, 0 is 0" );
		bare.NewPush = false;
		check.True( bare.Thrust == 0, "and switching leaves its Thrust alone" );

		// Copies of thrusters. The placing tool makes a new part, then applies the copy's ClientEditable settings;
		// a save, the Duplicator and a Blueprint write the whole object out and build it again.
		var at = new Vector3( -2000, -4200, 2000 );
		// Switched old, unswitched old, new.
		for ( var i = 0; i < 3; i++ )
		{
			var made = i == 2;
			var rules = i != 1;
			var original = (CircuitVectorThruster)rig.Spawn( "physics.vector_thruster", at += Vector3.Right * 100 );
			original.MadeNew = made;
			original.NewPush = rules;
			original.Thrust = 0;
			var settings = original.Serialize().ToJsonString();
			var what = made ? "a new one" : rules ? "a switched old one" : "an old one";

			var copy = (CircuitVectorThruster)rig.Spawn( "physics.vector_thruster", at += Vector3.Right * 100 );
			copy.NewPush = original.NewPush;
			copy.Thrust = original.Thrust;
			CircuitForcePart.CarryMark( copy, settings );
			check.True( copy.MadeNew == made && copy.NewPush == rules, $"the placing tool's copy of {what} keeps its rules" );

			var loaded = new GameObject( false, "bk_thruster_loaded" );
			try
			{
				loaded.Deserialize( System.Text.Json.Nodes.JsonNode.Parse( original.GameObject.Serialize().ToJsonString() ).AsObject() );
				var pasted = loaded.Components.Get<CircuitVectorThruster>( FindMode.EverythingInSelf );
				check.True( pasted is not null && pasted.MadeNew == made && pasted.NewPush == rules && pasted.Thrust == 0,
					$"a pasted copy of {what} keeps its rules" );
			}
			finally { loaded.Destroy(); }

			if ( !made )
			{
				copy.NewPush = true;
				Source( check, rig, copy, "On", 1 );
				copy.Push();
				check.True( copy.LastForce.Length > 0, $"a copy of {what}, switched, pushes" );
			}
		}

		// From a frozen post nothing is pushed, and what hangs on it still counts as its build.
		var anchor = rig.Object( "bk_frozen_post", new Vector3( -2000, -3900, 2000 ) );
		anchor.AddComponent<Rigidbody>().MotionEnabled = false;
		var door = rig.Object( "bk_frozen_door", anchor.WorldPosition + Vector3.Left * 50 );
		door.AddComponent<Rigidbody>().MassOverride = 20;
		anchor.AddComponent<HingeJoint>().Body = door;
		CircuitPhysics.Forget();
		var held = CircuitPhysics.Joined( thruster, anchor.GetComponent<Rigidbody>() );
		check.True( held.Bodies.Count == 0 && held.Mass == 0 && held.Members.Contains( door.GetComponent<Rigidbody>() ),
			$"a frozen start pushes nothing: {held.Bodies.Count} of {held.Members.Count} bodies" );
		check.True( CircuitPhysics.Joined( thruster, door.GetComponent<Rigidbody>() ).Bodies.Count == 1, "the door walks for itself" );
	}

	static void Forcer( CircuitCheck check, CircuitTestRig rig )
	{
		var forcer = (CircuitForcer)rig.Spawn( "physics.forcer", new Vector3( -2000, 3000, 2000 ) );
		check.True( forcer.Wanted() == 0, "unwired it is off, as before" );
		var on = Source( check, rig, forcer, "On", 1 );
		check.Equal( 1.0, forcer.Wanted(), "On alone is a Force of 1" );
		Source( check, rig, forcer, "Reverse", 1 );
		check.Equal( -1.0, forcer.Wanted(), "Reverse pulls" );
		Send( rig, on, 0 );
		check.Equal( 0.0, forcer.Wanted(), "off stops it" );
	}

	static void Weight( CircuitCheck check, CircuitTestRig rig )
	{
		var weight = (CircuitWeight)rig.Spawn( "physics.weight", new Vector3( 2000, 3000, 2000 ) );
		weight.BaseMass = 200;
		check.Near( 200f, weight.Wanted(), 0.01f, "unwired it weighs its Mass" );
		var on = Source( check, rig, weight, "On", 0 );
		check.Near( CircuitHost.Limits().MinMass, weight.Wanted(), 0.01f, "switched off it weighs the least allowed" );
		Send( rig, on, 1 );
		check.Near( 200f, weight.Wanted(), 0.01f, "and its Mass again when on" );
	}

	static void Wheel( CircuitCheck check, CircuitTestRig rig )
	{
		var wheel = (CircuitWheel)rig.Spawn( "physics.wheel", new Vector3( 2000, -3000, 2000 ) );
		check.Near( 0f, wheel.Drive(), 0.001f, "unwired it does not drive" );
		var on = Source( check, rig, wheel, "On", 1 );
		check.Near( 1f, wheel.Drive(), 0.001f, "On alone is full throttle" );
		Source( check, rig, wheel, "Reverse", 1 );
		check.Near( -1f, wheel.Drive(), 0.001f, "Reverse drives back" );
		Send( rig, on, 0 );
		check.Near( 0f, wheel.Drive(), 0.001f, "off stops driving" );
	}

	static void Magnet( CircuitCheck check, CircuitTestRig rig )
	{
		var at = new Vector3( 2000, 0, 3200 );
		var magnet = (CircuitMagnet)rig.Spawn( "physics.magnet", at );
		Ownable.Set( magnet.GameObject, Connection.Local );
		var box = rig.Object( "magnet_load", at + magnet.WorldRotation.Forward * 40 );
		var body = Body( box );

		rig.Feed( magnet, "On", true );
		magnet.RunThink( 0.02f );
		check.True( magnet.Holds( body ), "picks the box up" );

		var release = Source( check, rig, magnet, "Release", 1 );
		magnet.RunThink( 0.02f );
		check.True( !magnet.Holds( body ) && !magnet.Powered, "Release drops it" );
		Send( rig, release, 0 );
		rig.Feed( magnet, "On", true );
		rig.Run( 10, 0.05f );
		magnet.RunThink( 0.02f );
		if ( magnet.Holds( body ) )
		{
			rig.Feed( magnet, "Throw", true );
			magnet.RunThink( 0.02f );
			check.True( !magnet.Holds( body ) && Vector3.Dot( body.Velocity, magnet.WorldRotation.Forward ) > 100, "Throw sends it off" );
			rig.Feed( magnet, "Throw", false );
		}

		// A wired filter that brings nothing lets nothing through.
		var filter = rig.Spawn( "gate.latch", at + Vector3.Up * 300 );
		check.True( rig.Wire( filter, "Out", magnet, "Filter" ) is null, "wired Filter" );
		box.WorldPosition = at + magnet.WorldRotation.Forward * 40;
		rig.Run( 10, 0.05f );
		magnet.RunThink( 0.02f );
		check.True( !magnet.Holds( body ), "a Filter with no filter behind it holds nothing" );
		filter.GameObject.DestroyImmediate();
	}

	static void PropControl( CircuitCheck check, CircuitTestRig rig )
	{
		var at = new Vector3( 0, -3000, 2000 );
		var holder = rig.Object( "prop_control", at );
		var control = holder.AddComponent<CircuitPropControl>();
		Ownable.Set( holder, Connection.Local );

		var prop = rig.Object( "controlled", at + Vector3.Forward * 60 );
		var renderer = prop.AddComponent<ModelRenderer>();
		renderer.Model = Model.Load( "models/dev/box.vmdl" );
		renderer.Tint = Color.Green;
		var collider = prop.AddComponent<BoxCollider>();
		Ownable.Set( prop, Connection.Local );
		holder.AddComponent<FixedJoint>().Body = prop;

		control.Decide();
		check.True( !control.Shown.IsValid() && renderer.Tint == Color.Green, "with nothing asked it leaves the prop alone" );

		control.Colour = Color.Red;
		control.Solid = false;
		control.Decide();
		check.True( control.Shown == prop && renderer.Tint == Color.Red, "paints the welded prop" );
		check.True( collider.Tags.Has( "noclip" ), "and lets things through it" );

		control.Visible = false;
		control.Decide();
		check.Near( 0f, renderer.Tint.a, 0.001f, "hidden" );

		control.Enabled = false;
		check.True( renderer.Tint == Color.Green && !collider.Tags.Has( "noclip" ), "removed, the prop is as it was" );
	}
}
