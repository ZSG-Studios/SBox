/// <summary>
/// A weld whose other end was deleted holds nothing: the object still aligns, the dead weld goes so it
/// can't pin it to the map, and it stays where it was put. A weld switched off is left alone.
/// </summary>
public static class AlignDeadWeldTests
{
	public static string Run()
	{
		var check = new AlignCheck();
		var scene = new AlignTestScene();
		try
		{
			var support = scene.Box( new Vector3( 0, 0, 9000 ) );
			support.AddComponent<Rigidbody>().MotionEnabled = false;
			var prop = scene.Box( new Vector3( 0, 0, 9050 ) );
			var body = prop.AddComponent<Rigidbody>();
			var dead = prop.AddComponent<FixedJoint>();
			dead.Body = support;
			var off = prop.AddComponent<FixedJoint>();
			off.Body = support;
			off.Enabled = false;
			support.DestroyImmediate();

			check.True( !AlignMover.Held( prop ), "it is joined to nothing" );
			AlignMover.Place( prop, new Transform( new Vector3( 40, 0, 9050 ) ) );
			check.True( !dead.IsValid(), "the dead weld is removed" );
			check.True( off.IsValid(), "a switched-off one is left" );
			check.True( !body.MotionEnabled, "it stays where it was put" );
			check.Near( new Vector3( 40, 0, 9050 ), prop.WorldPosition, 0.01f, "there" );
		}
		finally
		{
			scene.Clean();
		}

		return check.Result();
	}
}
