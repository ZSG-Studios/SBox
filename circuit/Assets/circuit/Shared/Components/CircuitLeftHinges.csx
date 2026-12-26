/// <summary>
/// Host: frees a hinge that was copied or saved while a Servo held it, without that Servo. The hold is saved on
/// the hinge itself, so such a copy stays stiff and no Servo can take it. Sandbox's own motor never holds an
/// angle, so on its hinges the hold can only be a Servo's. Hinges without that motor are left alone.
/// </summary>
public sealed class CircuitLeftHinges
{
	static readonly CircuitLeftHinges shared = new();

	List<HingeJoint> waiting = new();
	double next;

	/// <summary>Looks once a second, however many callers ask. Every Servo does.</summary>
	public static void Step( Scene scene )
	{
		var now = Time.NowDouble;
		// A new scene can start its clock again.
		if ( !Networking.IsHost || (now < shared.next && shared.next - now <= 1) ) return;
		shared.next = now + 1;
		shared.Sweep( scene );
	}

	/// <summary>Frees what the last sweep found too, so a Servo pasted with its hinge has time to claim it.</summary>
	public void Sweep( Scene scene )
	{
		var found = new List<HingeJoint>();
		foreach ( var motor in scene.GetAll<MotorEntity>() )
		{
			var joint = motor.Joint;
			if ( !motor.StartActive && joint.IsValid() && joint.GameObject == motor.GameObject
				&& joint.Motor == HingeJoint.MotorMode.TargetAngle ) found.Add( joint );
		}

		if ( found.Count > 0 )
			foreach ( var servo in scene.GetAll<CircuitServo>() )
				found.RemoveAll( x => servo.Targets.Contains( x ) || servo.Driven.Contains( x ) );

		foreach ( var joint in found )
		{
			if ( !waiting.Contains( joint ) ) continue;
			joint.Motor = HingeJoint.MotorMode.Disabled;
			// The linking tool picks on the player's side, which still has the mode the copy came with.
			if ( joint.GameObject.Network.Active ) joint.GameObject.Network.Refresh( joint );
		}
		waiting = found;
	}
}
