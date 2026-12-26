/// <summary>A screen comes with its build: moved by the physgun it is welded where it is let go.</summary>
public static class SignMountTests
{
	public static string Run()
	{
		var check = new SignCheck();
		SignFixture.Reset();
		var origin = SignFixture.Origin() + Vector3.Left * 600f;
		var first = SignFixture.Prop( origin );
		var second = SignFixture.Prop( origin + Vector3.Up * 200f );
		var sign = SignServerHost.Spawn( Connection.Local, SignFixture.Design( "Mounted" ),
			new Transform( origin + Vector3.Forward * (Model.Cube.Bounds.Maxs.x + 1f) ), first );
		try
		{
			sign.RunEvent<IPhysgunEvent>( x => x.OnPhysgunPickup() );
			sign.WorldPosition += Vector3.Up * 200f;
			sign.RunEvent<IPhysgunEvent>( x => x.OnPhysgunDrop() );
			check.True( sign.Components.Get<FixedJoint>( FindMode.EverythingInSelfAndDescendants )?.Body == second,
				"moved off a frozen prop onto another, it is welded there" );

			var body = sign.GetComponent<Rigidbody>();
			var screen = sign.GetComponent<SignScreen>();
			body.MotionEnabled = false;
			screen.FollowBuild();
			second.GetComponent<Rigidbody>().MotionEnabled = true;
			screen.FollowBuild();
			check.True( body.MotionEnabled, "when the build starts to move the screen comes with it" );
		}
		finally
		{
			SignFixture.Destroy( sign );
			SignFixture.Destroy( first );
			SignFixture.Destroy( second );
		}

		return check.Result();
	}
}
