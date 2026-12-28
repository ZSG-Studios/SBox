/// <summary>
/// With Freeze and a weld, copies of a loose prop stay loose and move with it; copies of a frozen prop,
/// and copies that are not welded, are frozen.
/// </summary>
public static class StackLooseWeldTests
{
	public static string Run()
	{
		var check = new StackCheck();
		var made = new List<GameObject>();

		try
		{
			var welds = new[] { StackWeld.Chain, StackWeld.Original, StackWeld.None, StackWeld.Chain };
			for ( var n = 0; n < welds.Length; n++ )
			{
				// The last case is the frozen original.
				var loose = n < 3;
				var weld = welds[n];
				var prop = StackFixture.Prop();
				made.Add( prop );
				var body = prop.GetComponent<Rigidbody>();
				body.MotionEnabled = loose;
				if ( loose ) body.Velocity = new Vector3( 0, 120, 0 );

				var request = StackFixture.Request( 2 );
				request.Freeze = true;
				request.Weld = weld;
				var job = StackFixture.Job( prop, request );
				StackFixture.Run( job );
				made.AddRange( job.Copies() );

				var moves = loose && weld != StackWeld.None;
				check.Equal( 2, job.Copies().Count, $"{weld}, {(loose ? "loose" : "frozen")}: placed" );
				foreach ( var copy in job.Copies() )
				{
					var theirs = copy.GetComponent<Rigidbody>();
					check.Equal( moves, theirs?.MotionEnabled, $"{weld}, {(loose ? "loose" : "frozen")} original: copy can move" );
					if ( moves && theirs is not null ) check.Near( new Vector3( 0, 120, 0 ), theirs.Velocity, 1f, $"{weld}: the copy has the original's motion" );
				}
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
