using DarkRPNext;
using DarkRPNext.Api;

// Protection v2 rows run against the real ledger: H2-02 Classify (57bfdab), H2-05 admin override and Reassign (964391b),
// H2-08 per-account prop counts (5cf2b11f).
internal static class ProtectionRowChecks
{
	internal static void Run( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new Scene();
		var system = new PropProtection( scene );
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
		var cityRule = PropProtection.IsCity;
		var overrideHook = PropProtection.AdminOverride;
		try
		{
			var owner = Join( 701 );
			var friend = Join( 702 );
			var admin = Join( 703, admin: true );

			// H2-02: Classify order.
			check( system.Classify( null ) == PropClass.Unowned, "classify: invalid is Unowned" );
			var world = Spawn( owner );
			world.Tags.Add( "world" );
			world.Tags.Add( "player" );
			check( system.Classify( world ) == PropClass.World, "classify: world wins over player" );
			var terrain = new GameObject { Scene = scene };
			terrain.Components.Add( new Terrain() );
			check( system.Classify( terrain ) == PropClass.World, "classify: terrain is World" );
			var pawn = new GameObject { Scene = scene };
			pawn.Tags.Add( "player" );
			pawn.Components.Add( new MapInstance() );
			check( system.Classify( pawn ) == PropClass.Player, "classify: player wins over property" );
			var marker = Spawn( owner );
			marker.Components.Add( new PropertyDoorMarker() );
			check( system.Classify( marker ) == PropClass.Property, "classify: a door marker is Property even when tracked" );
			var map = new GameObject { Scene = scene };
			map.Components.Add( new MapInstance() );
			check( system.Classify( map ) == PropClass.Property, "classify: a map instance is Property" );
			var city = Spawn( owner );
			PropProtection.IsCity = go => go == city || go == marker;
			check( system.Classify( city ) == PropClass.Server && system.Classify( marker ) == PropClass.Property,
				"classify: a city fixture is Server, after the property check" );
			PropProtection.IsCity = null;
			var build = Spawn( owner );
			var part = new GameObject { Scene = scene };
			part.SetParent( build );
			check( system.Classify( build ) == PropClass.Individual && system.Classify( part ) == PropClass.Individual,
				"classify: a player's build is Individual, judged at its root" );
			check( Rp.Props.SetGrant( owner, build, friend, PropAction.AxisLocks, true ) && system.Classify( build ) == PropClass.Shared && system.Classify( part ) == PropClass.Shared,
				"classify: a build with an active per-prop share is Shared" );
			var loose = new GameObject { Scene = scene };
			loose.Item = new Ownable { GameObject = loose };
			check( system.Classify( loose ) == PropClass.Untracked && system.Classify( new GameObject { Scene = scene } ) == PropClass.Unowned,
				"classify: an Ownable without a ledger policy is Untracked, otherwise Unowned" );

			// H2-05: admin override and Reassign.
			var overrides = new List<(Connection, GameObject, PropAction, long)>();
			PropProtection.AdminOverride = ( a, root, action, was ) => overrides.Add( (a, root, action, was) );
			check( system.Can( admin, build, PropAction.Edit ) && overrides.Count >= 1 && overrides.All( o => o.Item1 == admin && o.Item2 == build && o.Item3 == PropAction.Edit && o.Item4 == 701 ),
				"admin override: an admin acting on a player's prop is reported with its root and owner (Staff Admin throttles per admin, root and action)" );
			var reported = overrides.Count;
			var mine = Spawn( admin );
			check( system.Can( admin, mine, PropAction.Edit ) && overrides.Count == reported, "admin override: an admin's own prop is not reported" );
			var bought = Spawn( owner );
			Rp.Props.MarkPaid( bought );
			check( !system.Can( admin, bought, PropAction.Delete ) && overrides.Count == reported, "admin override: a paid prop is not overridden" );
			check( system.Can( owner, build, PropAction.Edit ) && overrides.Count == reported, "admin override: a non-admin owner is not reported" );

			var away = new Connection( 799 );
			check( system.Reassign( build, away, out _ ) == 0, "reassign: an inactive recipient changes nothing" );
			check( system.Reassign( loose, friend, out _ ) == 0 && system.Reassign( world, friend, out _ ) == 0 && system.Reassign( build, owner, out _ ) == 0,
				"reassign: untracked, protected or same-owner targets change nothing" );
			Rp.Props.MarkPaid( part );
			var tracked = new GameObject { Scene = scene };
			system.TrackSpawn( tracked, owner );
			tracked.SetParent( build );
			var moved = system.Reassign( part, friend, out var previous );
			check( moved >= 1 && previous == 701 && build.Item.Owner == friend && Rp.Props.Can( friend, build, PropAction.Edit )
				&& !Rp.Props.Can( owner, build, PropAction.Edit ),
				"reassign: the whole root moves to the recipient, who can edit it; the old owner cannot" );
			check( !Rp.Props.Can( owner, build, PropAction.AxisLocks ) && system.Classify( build ) == PropClass.Individual, "reassign: per-prop shares are dropped (Shared back to Individual)" );
			check( !Rp.Props.Can( friend, part, PropAction.Delete ) && !Rp.Props.Can( friend, part, PropAction.Duplicate ),
				"reassign: a paid part stays paid" );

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
			Rp.Props.MarkPaid( roots[2] );
			system.CountsChanged();
			check( system.LiveRoots( 704 ) == 2 && system.ReserveRoots( builder, 1 ) is { } paidFree && paidFree != null,
				"prop count: a bought root does not count" );
			settings.MaxProps = 2;
			check( system.Reassign( roots[0], friend, out _ ) >= 1 && system.LiveRoots( 704 ) == 1 && system.LiveRoots( 702 ) >= 1,
				"prop count: reassigning moves the count to the new owner" );
			roots[1].Destroy();
			system.RootGone( roots[1] );
			check( system.LiveRoots( 704 ) == 0, "prop count: a removed root stops counting" );
			check( system.ReserveRoots( builder, 0 ) is { } none && system.ReserveRoots( admin, 99 ) != null && system.ReserveRoots( away, 99 ) != null,
				"prop count: zero roots, the host and inactive actors get an empty claim" );
			check( system.Recount( true ) == 0, "prop count: a forced recount of clean counts finds no drift" );
		}
		finally
		{
			settings.MaxProps = 50;
			PropProtection.IsCity = cityRule;
			PropProtection.AdminOverride = overrideHook;
		}
	}
}
