/// <summary>
/// The entity library: entity(), owner(), noentity(), position and direction readers, physics
/// readers, toWorld/toLocal, and applyForce/applyOffsetForce/applyTorque capped by the policy,
/// refused on things the owner can't touch and on non-finite values.
/// </summary>
public static class CircuitChipEntityLibTests
{
	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitChipTestRig();
		var policy = CircuitChipPolicy.Current();
		var origin = new Vector3( -2500, 2500, 2400 );
		try
		{
			var chip = rig.Chip( "@persist R", origin );
			chip.GameObject.WorldRotation = Rotation.FromYaw( 90 );

			var here = rig.Chip( "@persist P:vector Y Valid Forward:vector Up:vector Right:vector World:vector Local:vector\nP = entity():pos()\nY = entity():ang():yaw()\nValid = entity():isValid() * 10 + noentity():isValid()\nForward = entity():forward()\nUp = entity():up()\nRight = entity():right()\nWorld = entity():toWorld(vec(10, 0, 0))\nLocal = entity():toLocal(entity():pos() + vec(0, 10, 0))", origin );
			here.GameObject.WorldRotation = Rotation.FromYaw( 90 );
			CircuitChipSystem.Restart( here );
			check.Near( origin, (Vector3)CircuitChipTestRig.Get( here, "P" ), 0.01f, "pos" );
			check.Near( 90f, (float)CircuitChipTestRig.Number( here, "Y" ), 0.01f, "ang" );
			check.Equal( 10.0, CircuitChipTestRig.Number( here, "Valid" ), "isValid, noentity" );
			check.Near( new Vector3( 0, 1, 0 ), (Vector3)CircuitChipTestRig.Get( here, "Forward" ), 0.001f, "forward" );
			check.Near( new Vector3( 0, 0, 1 ), (Vector3)CircuitChipTestRig.Get( here, "Up" ), 0.001f, "up" );
			check.Near( new Vector3( 1, 0, 0 ), (Vector3)CircuitChipTestRig.Get( here, "Right" ), 0.001f, "right" );
			check.Near( origin + new Vector3( 0, 10, 0 ), (Vector3)CircuitChipTestRig.Get( here, "World" ), 0.01f, "toWorld" );
			check.Near( new Vector3( 10, 0, 0 ), (Vector3)CircuitChipTestRig.Get( here, "Local" ), 0.01f, "toLocal" );

			var player = Player.FindLocalPlayer();
			check.Equal( 1.0, rig.Num( "owner():isPlayer()" ), "owner() is the owner's player" );
			check.Equal( 1.0, rig.Num( "entity():owner() == owner()" ), "entity:owner()" );
			check.Equal( 0.0, rig.Num( "entity():isPlayer()" ), "a chip isn't a player" );
			check.True( rig.Str( "entity():name()" ).Length > 0, "name" );
			check.Equal( "", rig.Str( "noentity():model()" ), "model of nothing" );
			check.True( player.IsValid(), "there is a local player" );

			var box = rig.Circuit.Object( "circuit_chip_test_box", origin + new Vector3( 100, 0, 0 ) );
			box.AddComponent<BoxCollider>().Scale = new Vector3( 32 );
			var body = box.AddComponent<Rigidbody>();
			body.Gravity = false;
			body.MassOverride = 10;
			Ownable.Set( box, Connection.Local );

			var reader = rig.Chip( "@inputs Target:entity\n@persist Label:string Uuid:string ObjectName:string\nLabel = Target:wireName()\nUuid = Target:wireUUID()\nObjectName = Target:name()", origin );
			check.Equal( "", CircuitChipTestRig.Error( reader ), "Wire readers compile" );
			check.Equal( "", (string)CircuitChipTestRig.Get( reader, "Label" ), "missing entity has no label" );
			check.Equal( "", (string)CircuitChipTestRig.Get( reader, "Uuid" ), "missing entity has no UUID" );
			var objectName = chip.GameObject.Name;
			var uuid = chip.WireUUID;
			chip.WireLabel = "North gate";
			rig.Circuit.Feed( reader, "Target", CircuitValue.Of( chip.GameObject ) );
			check.Equal( "North gate", (string)CircuitChipTestRig.Get( reader, "Label" ), "Wire label" );
			check.Equal( objectName, (string)CircuitChipTestRig.Get( reader, "ObjectName" ), "object name stays separate" );
			check.True( !string.IsNullOrEmpty( uuid ), "Wire UUID exists" );
			check.Equal( uuid, (string)CircuitChipTestRig.Get( reader, "Uuid" ), "Wire UUID" );
			rig.Circuit.Feed( reader, "Target", CircuitValue.Of( box ) );
			check.Equal( "", (string)CircuitChipTestRig.Get( reader, "Label" ), "ordinary prop has no label" );
			check.Equal( "", (string)CircuitChipTestRig.Get( reader, "Uuid" ), "ordinary prop has no Wire UUID" );
			chip.WireLabel = "";
			rig.Circuit.Feed( reader, "Target", CircuitValue.Of( chip.GameObject ) );
			check.Equal( "", (string)CircuitChipTestRig.Get( reader, "Label" ), "cleared label" );
			check.Equal( uuid, (string)CircuitChipTestRig.Get( reader, "Uuid" ), "clearing a label keeps the UUID" );

			var pusher = rig.Chip( "@inputs Target:entity Force:vector Mode\n@persist Mass\nMass = Target:mass()\nif (Mode == 1) { Target:applyForce(Force) }\nif (Mode == 2) { Target:applyOffsetForce(Force, Target:pos()) }\nif (Mode == 3) { Target:applyTorque(Force) }", origin );
			rig.Circuit.Feed( pusher, "Target", CircuitValue.Of( box ) );
			check.Near( 10f, (float)CircuitChipTestRig.Number( pusher, "Mass" ), 0.01f, "mass" );

			rig.Circuit.Feed( pusher, "Force", new Vector3( 100, 0, 0 ) );
			rig.Circuit.Feed( pusher, "Mode", 1.0 );
			check.Near( new Vector3( 100, 0, 0 ), CircuitChipTestRig.Runtime( pusher ).LastForce, 0.01f, "applyForce pushes" );

			rig.Circuit.Feed( pusher, "Force", new Vector3( 1e12f, 0, 0 ) );
			var cap = policy.MaxAcceleration * 10;
			check.Near( cap, CircuitChipTestRig.Runtime( pusher ).LastForce.x, 1f, "capped at MaxAcceleration × mass" );

			rig.Circuit.Feed( pusher, "Mode", 2.0 );
			rig.Circuit.Feed( pusher, "Force", new Vector3( 0, 50, 0 ) );
			check.Near( new Vector3( 0, 50, 0 ), CircuitChipTestRig.Runtime( pusher ).LastForce, 0.01f, "applyOffsetForce" );
			rig.Circuit.Feed( pusher, "Mode", 3.0 );
			rig.Circuit.Feed( pusher, "Force", new Vector3( 0, 0, 1e12f ) );
			check.Near( cap, CircuitChipTestRig.Runtime( pusher ).LastForce.z, 1f, "applyTorque, capped too" );

			// accelerate gives units/s² to everything joined, so the same number does the same to a light and a heavy build.
			var mate = rig.Circuit.Object( "circuit_chip_test_mate", box.WorldPosition + Vector3.Up * 60 );
			mate.AddComponent<BoxCollider>();
			mate.AddComponent<Rigidbody>().MassOverride = 30;
			Ownable.Set( mate, Connection.Local );
			var weld = box.AddComponent<FixedJoint>();
			weld.Body = mate;
			CircuitPhysics.Forget();
			var lifter = rig.Chip( "@inputs Target:entity Up:vector\nTarget:accelerate(Up)", origin );
			rig.Circuit.Feed( lifter, "Target", CircuitValue.Of( box ) );
			var build = CircuitPhysics.Joined( lifter, box.GetComponent<Rigidbody>() );
			rig.Circuit.Feed( lifter, "Up", new Vector3( 0, 0, 850 ) );
			check.Near( 850 * build.Mass, CircuitChipTestRig.Runtime( lifter ).LastForce.z, 1f, "accelerate is mass x units/s² over the whole build" );
			check.True( build.Mass > 0, "of what moves" );
			// Chips run after the parts' pushes are applied, so a push left waiting would come a tick late.
			CircuitPhysics.ApplyPushes();
			rig.Circuit.Feed( lifter, "Up", new Vector3( 0, 0, 851 ) );
			check.Near( 851 * build.Mass, CircuitChipTestRig.Runtime( lifter ).LastForce.z, 1f, "accelerate pushes again" );
			check.True( build.Sum.IsNearZeroLength && CircuitPhysics.ApplyPushes() == 0, "at once, with nothing left waiting" );
			rig.Circuit.Feed( lifter, "Up", new Vector3( 0, 0, 1e12f ) );
			check.Near( policy.MaxAcceleration * build.Mass, CircuitChipTestRig.Runtime( lifter ).LastForce.z, 5f, "accelerate is capped at MaxAcceleration" );
			var wild = rig.Chip( "@inputs Target:entity\nTarget:accelerate(vec(0 / 0, 0, 0))", origin );
			rig.Circuit.Feed( wild, "Target", CircuitValue.Of( box ) );
			check.True( CircuitChipTestRig.Runtime( wild ).LastForce == Vector3.Zero, "a non-finite acceleration pushes nothing" );
			var outsider = rig.Chip( "@inputs Target:entity Up:vector\nTarget:accelerate(Up)", origin, false );
			rig.Circuit.Feed( outsider, "Target", CircuitValue.Of( box ) );
			rig.Circuit.Feed( outsider, "Up", new Vector3( 0, 0, 850 ) );
			check.True( CircuitChipTestRig.Runtime( outsider ).LastForce == Vector3.Zero, "an unowned chip can't accelerate someone's prop" );

			var broken = rig.Chip( "@inputs Target:entity\nTarget:applyForce(vec(0 / 0, 0, 0))\nTarget:applyOffsetForce(vec(1, 0, 0), vec(0 / 0, 0, 0))", origin );
			rig.Circuit.Feed( broken, "Target", CircuitValue.Of( box ) );
			check.True( CircuitChipTestRig.Runtime( broken ).LastForce == Vector3.Zero, "a non-finite force or position pushes nothing" );
			check.Equal( "", CircuitChipTestRig.Error( broken ), "and doesn't halt" );

			var stranger = rig.Chip( "@inputs Target:entity Force:vector\nTarget:applyForce(Force)", origin, false );
			rig.Circuit.Feed( stranger, "Target", CircuitValue.Of( box ) );
			rig.Circuit.Feed( stranger, "Force", new Vector3( 100, 0, 0 ) );
			check.True( CircuitChipTestRig.Runtime( stranger ).LastForce == Vector3.Zero, "an unowned chip can't push someone's prop" );
		}
		finally
		{
			policy.Reset();
			rig.Dispose();
		}

		return check.Result();
	}
}
