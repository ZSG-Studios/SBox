/// <summary>
/// Which copies count as inside a player: those reaching into its body, not the floor under it.
/// </summary>
public static class StackPlayerCopyTests
{
	public static string Run()
	{
		var check = new StackCheck();
		var prop = StackFixture.Prop();

		try
		{
			var at = prop.WorldPosition;
			var height = Model.Cube.Bounds.Size.z;
			check.True( StackCopier.Overlaps( prop, at + Vector3.Down * 36, 8, 72 ), "around the body" );
			check.True( !StackCopier.Overlaps( prop, at + new Vector3( 200, 0, -36 ), 8, 72 ), "beside it" );
			check.True( !StackCopier.Overlaps( prop, at + Vector3.Up * (height * 0.5f), 8, 72 ), "under its feet" );
		}
		finally
		{
			StackFixture.Destroy( prop );
		}

		return check.Result();
	}
}
