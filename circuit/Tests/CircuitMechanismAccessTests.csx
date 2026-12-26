public static class CircuitMechanismAccessTests
{
	public static string Run()
	{
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			var at = new Vector3( 3600, -1800, 4500 );
			Hydraulic( check, rig, at );
			Servo( check, rig, at + Vector3.Up * 100 );
		}
		finally { rig.Dispose(); }
		return check.Result();
	}

	static GameObject Body( CircuitTestRig rig, string name, Vector3 position, bool movable )
	{
		var go = rig.Object( name, position );
		go.AddComponent<BoxCollider>().Scale = Vector3.One * 4;
		go.AddComponent<Rigidbody>().MotionEnabled = movable;
		return go;
	}

	static void Hydraulic( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var control = (CircuitHydraulicController)rig.Spawn( "physics.hydraulic", at );
		control.Speed = 0;
		var stand = Body( rig, "ram base", at, false );
		var load = Body( rig, "ram load", at + Vector3.Forward * 20, true );
		var pin = new GameObject( stand, true, "ram pin" );
		var tip = new GameObject( load, true, "ram end" );
		var joint = pin.AddComponent<SliderJoint>();
		joint.Body = tip;
		joint.MinLength = 20;
		joint.MaxLength = 20;
		var item = pin.AddComponent<LengthConstraintEntity>();
		item.Joint = joint;
		item.MinLength = 10;
		item.MaxLength = 50;
		item.Length = 0.25f;
		item.Animated = true;
		check.True( !control.Toggle( item ) && CircuitMechanism.Pick( control, stand, at ) is null, "stock animation excluded from pick and toggle" );
		item.Animated = false;
		check.True( control.Toggle( item ) && item.Length == 0.25f, "passive slider idle until driven" );
		control.Length = 40;
		control.RunEvaluate();
		check.Equal( 0.75f, item.Length, "permitted slider driven" );
		item.Animated = true;
		control.RunThink( 0.21f );
		check.True( control.Linked.Count == 0 && control.Output( "Count" ).Number == 0, "animation takeover revokes selection" );
		item.Length = 0.5f;
		control.Length = 50;
		control.RunEvaluate();
		check.Equal( 0.5f, item.Length, "no write through animation" );
		item.Animated = false;
		check.True( control.Toggle( item ) && item.Length == 1, "explicit reselection" );
		Ownable.Set( load, Connection.Local );
		check.True( CircuitPhysics.MayTouch( control, pin ) && !CircuitPhysics.MayTouch( control, tip ), "only remote end is protected" );
		control.Length = 10;
		control.RunEvaluate();
		check.True( item.Length == 1 && control.Linked.Count == 0 && !control.Toggle( item ), "revalidate before writing to protected far end" );
		check.True( CircuitMechanism.Pick( control, stand, at ) is null, "protected slider not highlighted" );
		Ownable.Set( control.GameObject, Connection.Local );
		control.RunThink( 0.21f );
		check.True( control.Linked.Count == 0 && item.Length == 1, "restoring access does not auto-relink" );
		check.True( control.Toggle( item ) && item.Length == 0, "authorized pair can relink" );
		joint.Body = null;
		control.RunThink( 0.21f );
		check.True( control.Linked.Count == 0 && !control.Eligible( item ), "lost endpoint drops slider" );
		RamStart( check, rig, at + Vector3.Up * 40, 0.2f, 0.2f, "a copied ram goes back to where the first one started" );
		RamStart( check, rig, at + Vector3.Up * 60, -1, 0.9f, "an older save goes back to where it was loaded, as before" );
		Face( check, rig, at + Vector3.Up * 80 );
	}

	// A wired number, as only a wire makes a part listen to On or Reverse.
	static CircuitConstant Dial( CircuitCheck check, CircuitTestRig rig, CircuitComponent control, string input, double value )
	{
		var dial = (CircuitConstant)rig.Spawn( "input.constant", control.WorldPosition );
		dial.Value = (float)value;
		dial.RunEvaluate();
		check.True( rig.Wire( dial, "Out", control, input ) is null, input + " wired" );
		CircuitSystem.Step( 0 );
		return dial;
	}

	static LengthConstraintEntity Ram( CircuitTestRig rig, Vector3 at, float length )
	{
		var item = Body( rig, "ram", at, false ).AddComponent<LengthConstraintEntity>( false );
		item.MinLength = 0;
		item.MaxLength = 100;
		item.Length = length;
		return item;
	}

	static void RamStart( CircuitCheck check, CircuitTestRig rig, Vector3 at, float start, float expected, string what )
	{
		var control = (CircuitHydraulicController)rig.Spawn( "physics.hydraulic", at );
		control.Speed = 0;
		var item = Ram( rig, at, 0.9f );
		control.Linked.Add( item );
		if ( start >= 0 ) control.LinkedStart.Add( start );
		control.Selected = true;
		Dial( check, rig, control, "On", 0 );
		check.Near( expected, item.Length, 0.001f, what );
		check.True( control.LinkedStart.Count == 1 && control.LinkedStart[0] == expected, "and the start is kept for the next copy" );
	}

	static void Face( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var control = (CircuitHydraulicController)rig.Spawn( "physics.hydraulic", at );
		control.Speed = 0;
		var item = Ram( rig, at, 0.1f );
		check.True( control.Toggle( item ), "a ram for the face" );
		control.Speed = 10;
		control.Length = 100;
		control.RunThink( 1 );
		check.Equal( "20", CircuitField.Reading( control ), "the face shows the length it has, not the one it is going to" );
	}

	static void Servo( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var control = (CircuitServo)rig.Spawn( "physics.servo", at );
		var stand = Body( rig, "hinge base", at, false );
		var arm = Body( rig, "hinge arm", at + Vector3.Left * 10, true );
		var pin = new GameObject( stand, true, "hinge end" );
		var joint = arm.AddComponent<HingeJoint>();
		joint.Body = pin;
		joint.Motor = HingeJoint.MotorMode.Disabled;
		joint.MaxTorque = 456;
		var source = (CircuitConstant)rig.Spawn( "input.constant", at );
		source.Value = 20;
		source.RunEvaluate();
		check.True( rig.Wire( source, "Out", control, "Angle" ) is null && control.Toggle( joint ), "select passive hinge" );
		control.RunThink( 0.1f );
		check.True( joint.Motor == HingeJoint.MotorMode.TargetAngle, "servo engaged" );
		Ownable.Set( stand, Connection.Local );
		control.RunThink( 0.1f );
		check.True( control.Targets.Count == 0 && joint.Motor == HingeJoint.MotorMode.Disabled && joint.MaxTorque == 456, "far-end revocation restores passive hinge" );
		check.True( !control.Toggle( joint ) && CircuitMechanism.Pick( control, arm, at ) is null, "protected hinge unavailable" );
		Ownable.Set( control.GameObject, Connection.Local );
		check.True( control.Toggle( joint ), "authorized hinge relink" );
		var motor = arm.AddComponent<MotorEntity>( false );
		motor.Joint = joint;
		motor.StartActive = false;
		motor.Enabled = true;
		motor.ForwardSignal( 1 );
		var velocity = joint.TargetVelocity;
		var torque = joint.MaxTorque;
		control.RunThink( 0.1f );
		check.True( control.Targets.Count == 0 && joint.Motor == HingeJoint.MotorMode.TargetVelocity &&
			velocity > 0 && joint.TargetVelocity == velocity && joint.MaxTorque == torque, "stock velocity and torque survive takeover" );
		check.True( joint.Frequency == 1 && joint.DampingRatio == 1, "and the hinge has its own spring back" );
		motor.ForwardSignal( 0 );
		check.True( joint.Motor == HingeJoint.MotorMode.Disabled && control.Toggle( joint ), "an idle Sandbox motor's hinge links" );
		control.RunThink( 0.1f );
		check.True( joint.Motor == HingeJoint.MotorMode.TargetAngle, "and is driven" );
		var turned = joint.TargetAngle;
		motor.ForwardSignal( 0 );
		check.True( joint.Motor == HingeJoint.MotorMode.Disabled, "with somebody seated the idle motor switches the hinge off" );
		control.RunThink( 0.1f );
		check.True( control.Targets.Count == 1 && joint.Motor == HingeJoint.MotorMode.TargetAngle && joint.TargetAngle > turned, "and the Servo carries on" );
		motor.ReverseSignal( 1 );
		control.RunThink( 0.1f );
		check.True( control.Targets.Count == 0 && joint.Motor == HingeJoint.MotorMode.TargetVelocity && joint.TargetVelocity == -velocity, "a held motor key takes the hinge" );
		motor.ReverseSignal( 0 );
		motor.StartActive = true;
		check.True( !control.Toggle( joint ), "a motor that starts by itself keeps its hinge" );
		motor.StartActive = false;
		Limits( check, rig, at + Vector3.Up * 100 );
		Starts( check, rig, at + Vector3.Up * 200 );
	}

	static HingeJoint Motored( CircuitTestRig rig, Vector3 at )
	{
		var stand = Body( rig, "motor base", at, false );
		var arm = Body( rig, "motor arm", at + Vector3.Left * 10, true );
		var joint = arm.AddComponent<HingeJoint>();
		joint.Body = new GameObject( stand, true, "motor end" );
		var motor = arm.AddComponent<MotorEntity>( false );
		motor.Joint = joint;
		motor.StartActive = false;
		motor.Enabled = true;
		return joint;
	}

	static void Limits( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		var control = (CircuitServo)rig.Spawn( "physics.servo", at );
		var joint = Motored( rig, at );
		var motor = joint.GetComponent<MotorEntity>();
		check.True( control.Toggle( joint ), "a placed motor that was never used links" );
		motor.ForwardSignal( 0 );
		check.True( joint.MaxAngle == 100000, "Sandbox writes 100000 degrees for no limits" );
		Dial( check, rig, control, "On", 1 );
		control.RunThink( 10 );
		check.Near( 90, joint.TargetAngle, 0.01f, "On without limits still turns 90 degrees" );
		motor.Limited = true;
		motor.MinAngle = -20;
		motor.MaxAngle = 35;
		control.RunThink( 10 );
		check.Near( 35, joint.TargetAngle, 0.01f, "the motor's own limit counts before the motor is used" );
	}

	// A copy or a load brings the lists and a hinge that is still switched on, but no memory of the first build.
	static void Starts( CircuitCheck check, CircuitTestRig rig, Vector3 at )
	{
		Copied( check, rig, at, 30, 30, "a copied Servo returns to where the first one started" );
		Copied( check, rig, at + Vector3.Up * 40, float.NaN, 0, "an older save returns to where it was loaded, as before" );
	}

	static void Copied( CircuitCheck check, CircuitTestRig rig, Vector3 at, float start, float expected, string what )
	{
		var control = (CircuitServo)rig.Spawn( "physics.servo", at );
		var joint = Motored( rig, at );
		joint.TargetAngle = 80;
		joint.MaxTorque = 200000;
		joint.Frequency = 10;
		joint.DampingRatio = 5;
		joint.Motor = HingeJoint.MotorMode.TargetAngle;
		control.Targets.Add( joint );
		control.Driven.Add( joint );
		var newer = float.IsFinite( start );
		if ( newer )
		{
			control.DrivenStart.Add( start );
			control.DrivenOwn.AddRange( new List<float> { 500, 12, 1, 1 } );
		}
		control.Selected = true;
		Dial( check, rig, control, "On", 0 );
		control.RunThink( 10 );
		check.Near( expected, joint.TargetAngle, 0.01f, what );
		check.True( control.Driven.Count == 1 && control.DrivenStart.Count == 1, "and the start is kept for the next copy" );
		if ( !newer ) return;

		check.True( control.DrivenOwn.Count == 4 && control.DrivenOwn[0] == 500 && control.DrivenOwn[2] == 1, "and so are the hinge's own values" );
		check.True( joint.Frequency == 10 && joint.DampingRatio == 5, "the copy is held as stiffly as the first" );
		check.True( control.Toggle( joint ), "the copied hinge is let go" );
		check.True( joint.MaxTorque == 500 && joint.TargetAngle == 12 && joint.Frequency == 1 && joint.DampingRatio == 1, "with its own torque and spring, not the hold's" );
	}
}
