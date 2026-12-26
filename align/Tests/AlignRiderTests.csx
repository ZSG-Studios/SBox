/// <summary>
/// Parts welded on a moved prop come along, parts on those too, and undo takes them back. A weld a player
/// made to something that stays refuses the move.
/// </summary>
public static class AlignRiderTests
{
	public static string Run()
	{
		var check = new AlignCheck();
		var scene = new AlignTestScene();
		try
		{
			var prop = Body( scene, new Vector3( 0, 0, 9000 ) );
			var button = Part( scene, prop, new Vector3( 30, 0, 9000 ) );
			var lamp = Part( scene, button, new Vector3( 30, 0, 9030 ) );
			var post = Body( scene, new Vector3( 0, 300, 9000 ) );
			var other = Part( scene, post, new Vector3( 30, 300, 9000 ) );
			check.Equal( 2, AlignMover.Riders( prop ).Count, "the part on it and the part on that" );
			check.True( !AlignMover.Held( prop ), "parts' own welds don't hold it" );

			var marker = AlignMover.Move( Guid.Empty, prop, new Transform( new Vector3( 100, 0, 9000 ), Rotation.FromYaw( 90 ) ) );
			check.Near( new Vector3( 100, 30, 9000 ), button.WorldPosition, 0.1f, "the button keeps its place on it" );
			check.Near( new Vector3( 100, 30, 9030 ), lamp.WorldPosition, 0.1f, "and the lamp on the button" );
			check.Near( new Vector3( 30, 300, 9000 ), other.WorldPosition, 0.1f, "a part on another prop stays" );
			Holds( check, button, prop, "moved" );
			Holds( check, lamp, button, "moved" );
			marker.Restore();
			check.Near( new Vector3( 30, 0, 9000 ), button.WorldPosition, 0.1f, "undo takes the button back" );
			check.Near( new Vector3( 30, 0, 9030 ), lamp.WorldPosition, 0.1f, "and the lamp" );
			Holds( check, button, prop, "undone" );

			var holder = new GameObject( button, true, "player weld" );
			var weld = holder.AddComponent<FixedJoint>();
			weld.Body = post;
			check.True( AlignMover.Held( prop ), "a weld from a part on it to something else holds it" );
			var request = new AlignActionRequest { Mode = AlignActionMode.Offset, Target = prop, Constructs = new AlignConstructSet(),
				OffsetPosition = new Vector3( 0, 0, 10 ), Space = AlignSpace.World };
			check.Equal( "align.refuse.joined", AlignHost.Hooks().Act( Connection.Local, request ).Reason, "refused, not pulled back" );
			check.Near( new Vector3( 0, 0, 9000 ), prop.WorldPosition, 0.01f, "nothing moved" );
			holder.DestroyImmediate();
			check.Equal( null, AlignHost.Hooks().Act( Connection.Local, request ).Reason, "moves once the weld is gone" );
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

	// Welded as Circuit welds a part it places.
	static GameObject Part( AlignTestScene scene, GameObject support, Vector3 at )
	{
		var part = scene.Box( at );
		part.AddComponent<Rigidbody>();
		part.AddComponent<AlignTestPart>();
		var joint = part.AddComponent<FixedJoint>();
		joint.Attachment = Joint.AttachmentMode.LocalFrames;
		joint.LocalFrame1 = new Transform();
		joint.LocalFrame2 = Joint.GetBodyLocalFrame( support, part.WorldTransform );
		joint.Body = support;
		return part;
	}

	static void Holds( AlignCheck check, GameObject part, GameObject support, string when )
	{
		var joint = part.GetComponent<FixedJoint>();
		check.True( joint.IsValid() && joint.Body == support, $"{when}: still welded to what it was on" );
		if ( joint.IsValid() ) check.Near( part.WorldPosition, support.WorldTransform.ToWorld( joint.LocalFrame2 ).Position, 0.1f, $"{when}: the weld holds it there" );
	}
}
