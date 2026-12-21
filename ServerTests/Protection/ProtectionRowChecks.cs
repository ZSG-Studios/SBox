using DarkRPNext;

// H2-08 per-account prop counts (5cf2b11f).
internal static class ProtectionRowChecks
{
	internal static void Run( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new Scene();
		var system = new BuildLedger( scene );
		Global.IConnectionEvents events = system;
		Connection Join( long id, bool admin = false )
		{
			var actor = new Connection( id ) { IsHost = admin };
			Connection.All.Add( actor );
			events.OnPlayerJoined( new PlayerData { Owner = actor } );
			return actor;
		}
		GameObject Spawn( Connection actor )
		{
			var go = new GameObject { Scene = scene };
			system.TrackSpawn( go, actor );
			return go;
		}
		var settings = RpConfig.Current;
		try
		{
			var admin = Join( 703, admin: true );
			var away = new Connection( 799 );
			// H2-08: per-account root counts.
			settings.MaxProps = 3;
			var builder = Join( 704 );
			var roots = new List<GameObject> { Spawn( builder ), Spawn( builder ) };
			check( system.LiveRoots( 704 ) == 2 && system.CountedRoots( 704 ) == 2, "prop count: tracked roots count under their owner" );
			var claim = system.ReserveRoots( builder, 1 );
			check( claim != null && system.CountedRoots( 704 ) == 3 && system.ReserveRoots( builder, 1 ) == null,
				"prop count: a reservation counts, and one more than MaxProps is refused" );
			claim.Release();
			claim.Dispose();
			check( system.CountedRoots( 704 ) == 2, "prop count: a claim releases exactly once" );
			using ( var two = system.ReserveRoots( builder, 1 ) ) check( two != null, "prop count: a released slot can be reserved again" );
			roots.Add( Spawn( builder ) );
			check( system.ReserveRoots( builder, 1 ) == null, "prop count: three live roots fill MaxProps 3" );
			system.MarkPaid( roots[2] );
			system.CountsChanged();
			check( system.LiveRoots( 704 ) == 2 && system.ReserveRoots( builder, 1 ) is { } paidFree && paidFree != null,
				"prop count: a bought root does not count" );
			settings.MaxProps = 2;
			roots[1].Destroy();
			system.RootGone( roots[1] );
			check( system.LiveRoots( 704 ) == 1, "prop count: a removed root stops counting" );
			check( system.ReserveRoots( builder, 0 ) is { } none && system.ReserveRoots( admin, 99 ) != null && system.ReserveRoots( away, 99 ) != null,
				"prop count: zero roots, the host and inactive actors get an empty claim" );
			check( system.Recount( true ) == 0, "prop count: a forced recount of clean counts finds no drift" );
		}
		finally
		{
			settings.MaxProps = 50;
		}
	}
}
