/// <summary>
/// Host: frees a hinge that was copied or saved while a Servo held it, without that Servo. The hold is saved on
/// the hinge itself, so such a copy stays stiff and no Servo can take it. Sandbox's own motor never holds an
/// angle, so on its hinges the hold can only be a Servo's. Hinges without that motor are left alone.
/// </summary>
public sealed class CircuitLeftHinges
{
	// What the last sweep found. Null while no hinge is held without a Servo, which is nearly always.
	List<HingeJoint> waiting;

	/// <summary>Frees what the last sweep found too, so a Servo pasted with its hinge has time to claim it.</summary>
	public void Sweep( Scene scene )
	{
		List<HingeJoint> found = null;
		foreach ( var motor in scene.GetAll<MotorEntity>() )
		{
			var joint = motor.Joint;
			if ( motor.StartActive || !joint.IsValid() || joint.GameObject != motor.GameObject
				|| joint.Motor != HingeJoint.MotorMode.TargetAngle ) continue;
			found ??= new List<HingeJoint>();
			found.Add( joint );
		}

		if ( found is null )
		{
			waiting = null;
			return;
		}

		foreach ( var servo in scene.GetAll<CircuitServo>() )
			found.RemoveAll( x => servo.Targets.Contains( x ) || servo.Driven.Contains( x ) );

		foreach ( var joint in found )
		{
			if ( waiting is null || !waiting.Contains( joint ) ) continue;
			joint.Motor = HingeJoint.MotorMode.Disabled;
			// Sandbox's motor never sets these two, so a stiff hold can only be a Servo's. It sets its torque on use.
			joint.Frequency = 1;
			joint.DampingRatio = 1;
			// The linking tool picks on the player's side, which still has the mode the copy came with.
			if ( joint.GameObject.Network.Active ) joint.GameObject.Network.Refresh( joint );
		}
		waiting = found;
	}
}
