/// <summary>
/// A part's own weld is made anew where Align sets it down, undo too; a prop's welds are left alone; and
/// a place a player's body is in counts as taken.
/// </summary>
public static class AlignWeldAndPlayerTests
{
	public static string Run()
	{
		var check = new AlignCheck();
		var scene = new AlignTestScene();
		try
		{
			var support = scene.Box( new Vector3( 0, 0, 9000 ) );
			support.AddComponent<Rigidbody>().MotionEnabled = false;

			var part = Welded( scene, support, new Vector3( 0, 0, 9050 ) );
			part.AddComponent<AlignTestPart>();
			var marker = AlignMover.Move( Guid.Empty, part, new Transform( new Vector3( 40, 0, 9050 ), Rotation.FromYaw( 90 ) ) );
			Holds( check, part, support, "moved" );
			check.Equal( 0, part.Children.Count( x => x.Name == "weld" ), "the old weld is gone" );
			marker.Restore();
			check.Near( new Vector3( 0, 0, 9050 ), part.WorldPosition, 0.01f, "undone to where it was" );
			Holds( check, part, support, "undone" );

			var prop = Welded( scene, support, new Vector3( 0, 0, 9100 ) );
			var weld = prop.Children.First( x => x.Name == "weld" );
			AlignMover.Place( prop, new Transform( new Vector3( 40, 0, 9100 ) ) );
			check.True( weld.IsValid() && weld.GetComponent<FixedJoint>().IsValid() && !prop.GetComponent<FixedJoint>().IsValid(), "a weld a player made is left alone" );

			var feet = new Vector3( 500, 0, 9000 );
			var wall = scene.Box( new Vector3( 800, 0, 9000 ) );
			wall.AddComponent<BoxCollider>().Scale = new Vector3( 50, 50, 50 );
			bool In( Vector3 at ) => AlignMover.Overlaps( wall, new Transform( at ), feet, 8, 72 );
			check.True( In( feet + Vector3.Up * 36 ), "around the body is taken" );
			check.True( In( feet + new Vector3( 28, 0, 36 ) ), "reaching into its side is taken" );
			check.True( !In( feet + new Vector3( 40, 0, 36 ) ), "beside it is free" );
			check.True( !In( feet + Vector3.Down * 25 ), "the floor under its feet is free" );
			check.True( !In( feet + Vector3.Up * 100 ), "above its head is free" );
			check.Near( new Vector3( 800, 0, 9000 ), wall.WorldPosition, 0.01f, "asking moves nothing" );
		}
		finally
		{
			scene.Clean();
		}

		return check.Result();
	}

	static GameObject Welded( AlignTestScene scene, GameObject support, Vector3 at )
	{
		var part = scene.Box( at );
		part.AddComponent<Rigidbody>();
		var holder = new GameObject( part, true, "weld" );
		var joint = holder.AddComponent<FixedJoint>();
		joint.Attachment = Joint.AttachmentMode.Auto;
		joint.Body = support;
		return part;
	}

	static void Holds( AlignCheck check, GameObject part, GameObject support, string when )
	{
		var joint = part.GetComponent<FixedJoint>();
		check.True( joint.IsValid() && joint.Body == support, $"{when}: welded to the same prop" );
		if ( !joint.IsValid() ) return;

		var held = support.WorldTransform.ToWorld( joint.LocalFrame2 );
		check.Near( part.WorldPosition, held.Position, 0.1f, $"{when}: the weld holds it where it is now" );
	}
}

/// <summary>Stands in for a Circuit part: the marker they all save.</summary>
public sealed class AlignTestPart : Component
{
	[Property] public int CircuitFormat { get; set; } = 2;
}
