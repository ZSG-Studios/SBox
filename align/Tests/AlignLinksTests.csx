/// <summary>
/// An action reads the scene's joints once: what is welded afterwards is not in that read, and is in the next.
/// </summary>
public static class AlignLinksTests
{
	public static string Run()
	{
		var check = new AlignCheck();
		var scene = new AlignTestScene();
		try
		{
			var prop = scene.Box( new Vector3( 0, 0, 9000 ) );
			prop.AddComponent<Rigidbody>().MotionEnabled = false;
			Part( scene, prop, new Vector3( 30, 0, 9000 ) );

			var links = new AlignLinks( prop.Scene );
			check.Equal( 1, links.Riders( prop ).Count, "the part on it" );
			Part( scene, prop, new Vector3( -30, 0, 9000 ) );
			check.Equal( 1, links.Of( prop ).Count, "the joints are not walked again" );
			check.Equal( 1, links.Riders( prop ).Count, "nor the riders worked out again" );
			check.Equal( 2, new AlignLinks( prop.Scene ).Riders( prop ).Count, "the next action sees both" );
		}
		finally
		{
			scene.Clean();
		}

		return check.Result();
	}

	static void Part( AlignTestScene scene, GameObject support, Vector3 at )
	{
		var part = scene.Box( at );
		part.AddComponent<Rigidbody>();
		part.AddComponent<AlignTestPart>();
		part.AddComponent<FixedJoint>().Body = support;
	}
}
