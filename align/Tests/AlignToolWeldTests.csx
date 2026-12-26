/// <summary>
/// A part held on by the Weld tool and by no weld of its own keeps that weld through an Align move: it is
/// the player's, and taking it apart would pin the part to the map.
/// </summary>
public static class AlignToolWeldTests
{
	public static string Run()
	{
		var check = new AlignCheck();
		var scene = new AlignTestScene();
		try
		{
			var support = scene.Box( new Vector3( 0, 0, 9000 ) );
			support.AddComponent<Rigidbody>().MotionEnabled = false;
			var part = scene.Box( new Vector3( 0, 0, 9050 ) );
			part.AddComponent<Rigidbody>();
			part.AddComponent<AlignTestPart>();

			// As Sandbox's Weld tool makes one: a weld object on each, the joint on the first.
			var near = new GameObject( part, true, "weld" );
			near.Tags.Add( "constraint" );
			var far = new GameObject( support, true, "weld" );
			far.Tags.Add( "constraint" );
			var joint = near.AddComponent<FixedJoint>();
			joint.Body = far;

			check.Equal( 0, AlignMover.Riders( support ).Count, "not a part on it" );
			AlignMover.Place( part, new Transform( new Vector3( 40, 0, 9050 ) ) );
			check.True( near.IsValid() && joint.IsValid() && joint.Body == far, "the player's weld is as it was" );
			check.True( !part.GetComponent<FixedJoint>().IsValid(), "and Align made none of its own" );
		}
		finally
		{
			scene.Clean();
		}

		return check.Result();
	}
}
