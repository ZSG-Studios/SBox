/// <summary>
/// Undo of an aligned part whose craft has flown puts it back on the craft, not where the craft was. One
/// welded to something else since stays where it is.
/// </summary>
public static class AlignUndoCraftTests
{
	public static string Run()
	{
		var check = new AlignCheck();
		var scene = new AlignTestScene();
		try
		{
			var craft = Body( scene, new Vector3( 0, 0, 9000 ) );
			var post = Body( scene, new Vector3( 0, 300, 9000 ) );
			var part = scene.Box( new Vector3( 20, 0, 9050 ) );
			part.AddComponent<Rigidbody>();
			part.AddComponent<AlignTestPart>();
			var joint = part.AddComponent<FixedJoint>();
			joint.Attachment = Joint.AttachmentMode.LocalFrames;
			joint.LocalFrame1 = new Transform();
			joint.LocalFrame2 = Joint.GetBodyLocalFrame( craft, part.WorldTransform );
			joint.Body = craft;

			var marker = AlignMover.Move( Guid.Empty, part, new Transform( new Vector3( 60, 0, 9050 ) ) );
			// The craft flies and turns, the part with it.
			craft.WorldTransform = new Transform( new Vector3( 200, 100, 9070 ), Rotation.FromYaw( 90 ) );
			part.WorldTransform = new Transform( new Vector3( 200, 160, 9120 ), Rotation.FromYaw( 90 ) );
			marker.Restore();
			check.Near( new Vector3( 200, 120, 9120 ), part.WorldPosition, 0.1f, "back to its place on the craft" );
			check.Near( Rotation.FromYaw( 90 ).Forward, part.WorldRotation.Forward, 0.01f, "turned with the craft" );

			var again = AlignMover.Move( Guid.Empty, part, new Transform( new Vector3( 200, 140, 9120 ) ) );
			foreach ( var own in part.Components.GetAll<FixedJoint>().ToList() ) own.Body = post;
			again.Restore();
			check.Near( new Vector3( 200, 140, 9120 ), part.WorldPosition, 0.1f, "welded to something else since: it stays" );
		}
		finally
		{
			scene.Clean();
		}

		return check.Result();
	}

	static GameObject Body( AlignTestScene scene, Vector3 at )
	{
		var go = scene.Box( at );
		go.AddComponent<Rigidbody>().MotionEnabled = false;
		return go;
	}
}
