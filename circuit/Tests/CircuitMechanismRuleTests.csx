/// <summary>
/// The Servo and the Hydraulic Controller follow the new direction and power rules when they are new, and do
/// what they always did when they come from an older save.
/// </summary>
public static class CircuitMechanismRuleTests
{
	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			var at = new Vector3( 4400, -2600, 4500 );
			for ( var i = 0; i < 2; i++ )
			{
				var fresh = i == 0;
				var age = fresh ? "new: " : "old: ";
				var row = at + Vector3.Up * 400 * i;
				ServoAlone( check, rig, row, fresh, age );
				ServoAngle( check, rig, row + Vector3.Up * 60, fresh, age );
				ServoPower( check, rig, row + Vector3.Up * 120, fresh, age );
				RamAlone( check, rig, row + Vector3.Up * 180, fresh, age );
				RamLength( check, rig, row + Vector3.Up * 240, fresh, age );
				RamSpeed( check, rig, row + Vector3.Up * 300, fresh, age );
			}
			Defaults( check, rig, at + Vector3.Up * 800 );
		}
		finally { rig.Dispose(); }
		return check.Result();
	}

	static GameObject Body( CircuitTestRig rig, string name, Vector3 at, bool movable )
	{
		var go = rig.Object( name, at );
		go.AddComponent<BoxCollider>().Scale = Vector3.One * 4;
		go.AddComponent<Rigidbody>().MotionEnabled = movable;
		return go;
	}

	static CircuitServo Servo( CircuitTestRig rig, Vector3 at, bool fresh )
	{
		var control = (CircuitServo)rig.Spawn( "physics.servo", at );
		control.NewPush = fresh;
		return control;
	}

	static HingeJoint Hinge( CircuitTestRig rig, Vector3 at, bool limited )
	{
		var arm = Body( rig, "rule arm", at + Vector3.Left * 10, true );
		var joint = arm.AddComponent<HingeJoint>();
		joint.Body = new GameObject( Body( rig, "rule base", at, false ), true, "rule end" );
		joint.Motor = HingeJoint.MotorMode.Disabled;
		joint.LimitEnabled = limited;
		joint.MinAngle = limited ? -10 : 0;
		joint.MaxAngle = limited ? 90 : 0;
		return joint;
	}

	static CircuitHydraulicController Ram( CircuitTestRig rig, Vector3 at, bool fresh )
	{
		var control = (CircuitHydraulicController)rig.Spawn( "physics.hydraulic", at );
		control.NewPush = fresh;
		control.Speed = 0;
		return control;
	}

	static LengthConstraintEntity Slider( CircuitTestRig rig, Vector3 at )
	{
		var item = Body( rig, "rule ram", at, false ).AddComponent<LengthConstraintEntity>( false );
		item.MinLength = 10;
		item.MaxLength = 110;
		item.Length = 0.5f;
		return item;
	}

	// Only a wire makes a part listen to On or Reverse.
	static CircuitConstant Dial( CircuitCheck check, CircuitTestRig rig, CircuitComponent control, string input, float value )
	{
		var dial = (CircuitConstant)rig.Spawn( "input.constant", control.WorldPosition );
		check.True( rig.Wire( dial, "Out", control, input ) is null, input + " wired" );
		Turn( dial, value );
		return dial;
	}

	static void Turn( CircuitConstant dial, float value )
	{
		CircuitSystem.Step( 0 );
		dial.Value = value;
		dial.RunEvaluate();
		CircuitSystem.Step( 0 );
	}

	static void ServoAlone( CircuitCheck check, CircuitTestRig rig, Vector3 at, bool fresh, string age )
	{
		var control = Servo( rig, at, fresh );
		var joint = Hinge( rig, at, true );
		check.True( control.Toggle( joint ), age + "hinge linked" );
		var reverse = Dial( check, rig, control, "Reverse", 1 );
		control.RunThink( 10 );
		check.Equal( fresh, joint.Motor == HingeJoint.MotorMode.TargetAngle, age + "Reverse alone runs only a new Servo" );
		check.Equal( fresh, CircuitTestRig.Bool( control, "Active" ), age + "and Active says so" );
		check.Near( fresh ? -10 : 0, joint.TargetAngle, 0.01f, age + "to the hinge's lower limit" );
		Turn( reverse, 0 );
		control.RunThink( 10 );
		check.Near( 0, joint.TargetAngle, 0.01f, age + "and back when it goes off" );
		Turn( reverse, 1 );
		Dial( check, rig, control, "On", 0 );
		control.RunThink( 10 );
		check.Near( 0, joint.TargetAngle, 0.01f, age + "with On wired, Reverse only picks the direction" );
	}

	static void ServoAngle( CircuitCheck check, CircuitTestRig rig, Vector3 at, bool fresh, string age )
	{
		var control = Servo( rig, at, fresh );
		var joint = Hinge( rig, at, true );
		check.True( control.Toggle( joint ), age + "limited hinge linked" );
		Dial( check, rig, control, "Angle", 30 );
		Dial( check, rig, control, "Reverse", 1 );
		control.RunThink( 10 );
		check.Near( fresh ? 50 : -10, joint.TargetAngle, 0.01f, age + "Reverse with limits -10 to 90 and Angle 30" );

		var free = Servo( rig, at + Vector3.Up * 20, fresh );
		var loose = Hinge( rig, at + Vector3.Up * 20, false );
		check.True( free.Toggle( loose ), age + "free hinge linked" );
		Dial( check, rig, free, "Angle", 30 );
		Dial( check, rig, free, "Reverse", 1 );
		free.RunThink( 10 );
		check.Near( -30, loose.TargetAngle, 0.01f, age + "without limits Reverse is the opposite angle" );
	}

	static void ServoPower( CircuitCheck check, CircuitTestRig rig, Vector3 at, bool fresh, string age )
	{
		var control = Servo( rig, at, fresh );
		var joint = Hinge( rig, at, false );
		control.Torque = 500000;
		check.Equal( 200000f, control.Torque, age + "torque is clamped" );
		check.True( control.Toggle( joint ), age + "strong hinge linked" );
		var speed = Dial( check, rig, control, "Speed", 0 );
		Dial( check, rig, control, "Angle", 60 );
		control.RunThink( 1 );
		check.Near( fresh ? 0 : 1, joint.TargetAngle, 0.01f, age + "a wired Speed of 0 stops a new Servo; an old one still creeps" );
		check.Equal( fresh ? 200000f : 100000f, joint.MaxTorque, age + "the most torque it gives the hinge" );
		check.True( joint.Frequency == (fresh ? 10f : 1f) && joint.DampingRatio == (fresh ? 5f : 1f), age + "a new Servo holds its hinge stiffly, an old one as before" );
		Turn( speed, 20 );
		var before = joint.TargetAngle;
		control.RunThink( 1 );
		check.Near( before + 20, joint.TargetAngle, 0.01f, age + "Speed is degrees per second" );
		check.True( control.Toggle( joint ), age + "strong hinge let go" );
		check.True( joint.Frequency == 1 && joint.DampingRatio == 1, age + "a hinge let go has its own spring back" );
	}

	static void RamAlone( CircuitCheck check, CircuitTestRig rig, Vector3 at, bool fresh, string age )
	{
		var control = Ram( rig, at, fresh );
		var item = Slider( rig, at );
		check.True( control.Toggle( item ), age + "ram linked" );
		var reverse = Dial( check, rig, control, "Reverse", 1 );
		check.Near( fresh ? 0 : 0.5f, item.Length, 0.001f, age + "Reverse alone shortens only a new ram" );
		check.Equal( fresh, CircuitTestRig.Bool( control, "Active" ), age + "and Active says so" );
		Turn( reverse, 0 );
		check.Near( 0.5f, item.Length, 0.001f, age + "and it goes back when Reverse goes off" );
		Turn( reverse, 1 );
		Dial( check, rig, control, "On", 0 );
		check.Near( 0.5f, item.Length, 0.001f, age + "with On wired, Reverse only picks the direction" );
	}

	static void RamLength( CircuitCheck check, CircuitTestRig rig, Vector3 at, bool fresh, string age )
	{
		var control = Ram( rig, at, fresh );
		var item = Slider( rig, at );
		check.True( control.Toggle( item ), age + "ram with a length linked" );
		Dial( check, rig, control, "Length", 30 );
		check.Near( 0.2f, item.Length, 0.001f, age + "30 of 10 to 110" );
		Dial( check, rig, control, "Reverse", 1 );
		check.Near( fresh ? 0.8f : 0.2f, item.Length, 0.001f, age + "Reverse measures from the other end" );
	}

	static void RamSpeed( CircuitCheck check, CircuitTestRig rig, Vector3 at, bool fresh, string age )
	{
		var control = Ram( rig, at, fresh );
		var item = Slider( rig, at );
		check.True( control.Toggle( item ), age + "ram with a speed linked" );
		var speed = Dial( check, rig, control, "Speed", 0 );
		Dial( check, rig, control, "Length", 110 );
		control.RunThink( 0.1f );
		check.Near( fresh ? 0.5f : 1, item.Length, 0.001f, age + "a wired Speed of 0 stops a new ram; an old one jumps" );
		if ( !fresh ) return;
		Turn( speed, 20 );
		control.RunThink( 1 );
		check.Near( 0.7f, item.Length, 0.001f, "20 units a second" );
	}

	static void Defaults( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var servo = (CircuitServo)rig.Spawn( "physics.servo", at );
		check.True( servo.NewPush && servo.Torque == 100000 && servo.Speed == 90, "a placed Servo is new and strong" );
		var ram = (CircuitHydraulicController)rig.Spawn( "physics.hydraulic", at );
		check.True( ram.NewPush && ram.Speed == 50, "a placed Hydraulic Controller moves at 50 units a second" );
		var oldServo = rig.Object( "old servo", at ).AddComponent<CircuitServo>( false );
		check.True( !oldServo.NewPush && oldServo.Torque == 10000, "a Servo from an older save keeps its torque" );
		var oldRam = rig.Object( "old ram", at ).AddComponent<CircuitHydraulicController>( false );
		check.True( !oldRam.NewPush && oldRam.Speed == 0, "and a Hydraulic Controller its instant move" );
	}
}
