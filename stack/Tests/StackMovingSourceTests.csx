/// <summary>
/// A welded stack on a prop that moves while it is placed keeps its spacing: later copies go where the
/// prop is now. On a frozen prop they keep the places worked out at the click.
/// </summary>
public static class StackMovingSourceTests
{
	public static string Run()
	{
		var check = new StackCheck();
		var made = new List<GameObject>();

		try
		{
			foreach ( var loose in new[] { true, false } )
			{
				var prop = StackFixture.Prop();
				made.Add( prop );
				prop.GetComponent<Rigidbody>().MotionEnabled = loose;
				var request = StackFixture.Request( 2 );
				request.Weld = StackWeld.Chain;
				var planned = StackServerHost.Placements( prop, request );
				var job = StackFixture.Job( prop, request );

				job.Step( 1 );
				var moved = new Vector3( 0, 300, 0 );
				prop.WorldPosition += moved;
				job.Step( 1 );
				made.AddRange( job.Copies() );

				check.Equal( 2, job.Copies().Count, $"{(loose ? "loose" : "frozen")}: placed" );
				if ( job.Copies().Count == 2 )
					check.Near( planned[1].Position + (loose ? moved : Vector3.Zero), job.Copies()[1].WorldPosition, 1f,
						loose ? "the second goes with the prop" : "the second is where the click put it" );
				StackFixture.Destroy( made );
				made.Clear();
			}
		}
		finally
		{
			StackFixture.Destroy( made );
		}

		return check.Result();
	}
}
