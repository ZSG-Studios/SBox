/// <summary>A hinge or a slider copied while it was driven, without the part that drove it, is free again.</summary>
public static class CircuitMechanismCopyTests
{
	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			var at = new Vector3( 5200, -3400, 4500 );
			Hinge( check, rig, at );
			Slider( check, rig, at + Vector3.Up * 200 );
			Alone( check, rig, at + Vector3.Up * 400 );
		}
		finally { rig.Dispose(); }
		return check.Result();
	}

	static GameObject Body( GameObject root, string name, Vector3 at, bool movable )
	{
		var go = new GameObject( root, true, name );
		go.WorldPosition = at;
		go.AddComponent<BoxCollider>().Scale = Vector3.One * 4;
		go.AddComponent<Rigidbody>().MotionEnabled = movable;
		return go;
	}

	static void Drive( CircuitCheck check, CircuitTestRig rig, CircuitComponent control )
	{
		var dial = (CircuitConstant)rig.Spawn( "input.constant", control.WorldPosition );
		dial.Value = 1;
		dial.RunEvaluate();
		check.True( rig.Wire( dial, "Out", control, "On" ) is null, "On wired" );
		CircuitSystem.Step( 0 );
	}

	static void Hinge( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var root = rig.Object( "copied door", at );
		var arm = Body( root, "door arm", at + Vector3.Left * 10, true );
		var joint = arm.AddComponent<HingeJoint>();
		joint.Body = new GameObject( Body( root, "door base", at, false ), true, "door end" );
		var motor = arm.AddComponent<MotorEntity>( false );
		motor.Joint = joint;
		motor.StartActive = false;
		motor.Enabled = true;

		// The Servo stands apart, as on a wall, so copying the door leaves it behind.
		var servo = (CircuitServo)rig.Spawn( "physics.servo", at + Vector3.Up * 60 );
		check.True( servo.Toggle( joint ), "the first hinge links" );
		Drive( check, rig, servo );
		servo.RunThink( 0.1f );
		check.True( joint.Motor == HingeJoint.MotorMode.TargetAngle, "and is held" );

		var copy = rig.Keep( root.Clone( at + Vector3.Left * 100 ) );
		var other = copy.Components.Get<HingeJoint>( FindMode.EverythingInDescendants );
		check.True( other.IsValid() && other != joint && other.Motor == HingeJoint.MotorMode.TargetAngle, "the copy comes with the hold" );
		var second = (CircuitServo)rig.Spawn( "physics.servo", at + Vector3.Up * 80 );

		var foreign = Body( root, "other arm", at + Vector3.Right * 40, true ).AddComponent<HingeJoint>();
		foreign.Body = Body( root, "other base", at + Vector3.Right * 50, false );
		foreign.Motor = HingeJoint.MotorMode.TargetAngle;

		var sweep = new CircuitLeftHinges();
		sweep.Sweep( root.Scene );
		check.True( other.Motor == HingeJoint.MotorMode.TargetAngle, "a Servo pasted along gets time to claim it" );
		second.Driven.Add( other );
		sweep.Sweep( root.Scene );
		check.True( other.Motor == HingeJoint.MotorMode.TargetAngle, "one that a Servo claims keeps its hold" );
		second.Driven.Clear();
		sweep.Sweep( root.Scene );
		sweep.Sweep( root.Scene );
		check.True( other.Motor == HingeJoint.MotorMode.Disabled, "without a Servo the copy is let go" );
		check.True( other.Frequency == 1 && other.DampingRatio == 1, "and is not left stiff" );
		check.True( joint.Motor == HingeJoint.MotorMode.TargetAngle && servo.Targets.Contains( joint ), "the first one stays held" );
		check.True( foreign.Motor == HingeJoint.MotorMode.TargetAngle, "a hinge without Sandbox's motor is not ours to change" );
		check.True( second.Toggle( other ), "another Servo can take the copy" );
	}

	// Pasted where nobody has a Servo: the scene's runner frees it.
	static void Alone( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var root = rig.Object( "pasted door", at );
		var arm = Body( root, "pasted arm", at + Vector3.Left * 10, true );
		var joint = arm.AddComponent<HingeJoint>();
		joint.Body = new GameObject( Body( root, "pasted base", at, false ), true, "pasted end" );
		joint.Motor = HingeJoint.MotorMode.TargetAngle;
		joint.MaxTorque = 100000;
		var motor = arm.AddComponent<MotorEntity>( false );
		motor.Joint = joint;
		motor.StartActive = false;
		motor.Enabled = true;

		var runner = CircuitTickRunner.Ensure( root.Scene );
		var now = Time.NowDouble;
		runner.FreeHingesIfDue( now + 2 );
		runner.FreeHingesIfDue( now + 2.5 );
		check.True( joint.Motor == HingeJoint.MotorMode.TargetAngle, "a pasted hinge waits a second for its Servo" );
		runner.FreeHingesIfDue( now + 4 );
		check.True( joint.Motor == HingeJoint.MotorMode.Disabled, "and is let go without any Servo" );
	}

	static void Slider( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var root = rig.Object( "copied ram", at );
		var item = Body( root, "ram", at, false ).AddComponent<LengthConstraintEntity>( false );
		item.MinLength = 10;
		item.MaxLength = 110;
		item.Length = 0;
		var control = (CircuitHydraulicController)rig.Spawn( "physics.hydraulic", at + Vector3.Up * 60 );
		control.Speed = 0;
		check.True( control.Toggle( item ), "the first ram links" );
		Drive( check, rig, control );
		check.Equal( 1f, item.Length, "and is out" );

		var copy = rig.Keep( root.Clone( at + Vector3.Left * 100 ) );
		var other = copy.Components.Get<LengthConstraintEntity>( FindMode.EverythingInSelfAndDescendants );
		check.True( other.IsValid() && other != item && other.Length == 1 && !other.Animated, "a copied ram keeps only its length" );
		var second = (CircuitHydraulicController)rig.Spawn( "physics.hydraulic", at + Vector3.Up * 80 );
		check.True( second.Toggle( other ), "another controller can take it at once" );
		second.Speed = 0;
		second.Length = 10;
		second.RunEvaluate();
		check.True( other.Length == 0 && item.Length == 1, "and moves it alone" );
	}
}
