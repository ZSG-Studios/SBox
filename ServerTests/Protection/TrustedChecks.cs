#if !ENGINE
using DarkRPNext;
using DarkRPNext.Api;

internal static class TrustedChecks
{
	internal static void Run( Action<bool,string> check )
	{
		const PropAction axis = PropAction.AxisLocks, collisions = PropAction.Collisions;
		var scene = Game.ActiveScene = new Scene();
		var system = new PropProtection( scene );
		Global.IConnectionEvents events = system;
		Connection Join( long account )
		{
			var actor = new Connection( account );
			Connection.All.Add( actor );
			events.OnPlayerJoined( new PlayerData { Owner = actor } );
			return actor;
		}
		GameObject Spawn( Connection actor )
		{
			var root = new GameObject { Scene = scene };
			root.SetParent( scene );
			if ( actor != null ) system.TrackSpawn( root, actor );
			return root;
		}
		void Link( GameObject from, GameObject to ) =>
			from.Components.Add( new ManualLink { GameObject = from, Body = to } );

		var owner = Join( 801 );
		var builder = Join( 802 );
		var peer = Join( 803 );
		var a = Spawn( owner );
		var foreign = Spawn( peer );
		var other = Spawn( builder );
		RealTime.NowDouble = 1000;
		var settings = RpConfig.Current;
		var duration = settings.PropShareSeconds;
		settings.PropShareSeconds = 10;
		bool Grant() => Rp.Props.GrantTrustedBuilder( owner, builder, axis );
		bool Can( GameObject root, params GameObject[] rest ) => Rp.Props.Can( builder, root, axis, rest );
		check( !Can( a ) && !Rp.Props.GrantTrustedBuilder( owner, owner, axis )
			&& !Rp.Props.GrantTrustedBuilder( owner, builder, PropAction.Delete ), "no implicit, self or delete delegation" );
		check( Grant() && Can( a ) && !Rp.Props.Can( builder, a, collisions )
			&& !Rp.Props.Can( builder, a, PropAction.Edit ), "existing build gets only requested action" );
		var next = Spawn( owner );
		Link( a, next );
		check( Can( a, next ) && Can( next, a ), "future linked builds covered in either order" );
		check( Rp.Props.SetGrant( peer, foreign, builder, axis, true ) && Can( foreign )
			&& !Can( foreign, a ) && !Can( a, foreign ), "direct and trusted permissions cannot combine" );
		check( Rp.Props.SetGrant( peer, foreign, builder, axis, false )
			&& Rp.Props.GrantTrustedBuilder( peer, builder, axis ) && Can( foreign )
			&& !Can( a, foreign ) && !Can( foreign, a ), "two trusted owners cannot combine" );
		var tail = Spawn( owner );
		Link( tail, next );
		check( Can( a, tail ), "same owner incoming chain" );
		foreign.Components.Add( new Joint { GameObject = foreign, AnchorBody = foreign, Body = tail } );
		check( !Can( a ) && !Can( next ) && !Can( tail ), "incoming foreign joint vetoes full chain" );
		foreign.Components.Clear();
		check( Can( a ), "detached joint restores eligibility" );
		var world = Spawn( null );
		Link( world, tail );
		check( !Can( a ), "incoming unowned link vetoes distant endpoint" );
		world.Components.Clear();
		check( Can( a ) && Rp.Props.MarkPaid( tail ) && !Can( a ) && !Can( tail ), "paid tail excludes complete linked build" );
		check( Rp.Props.SetGrant( owner, a, builder, axis, true ) && Can( a ) && !Can( a, next ),
			"independent direct grant survives trusted veto" );
		var clean = Spawn( owner );
		RealTime.NowDouble = 1009;
		check( Can( clean ) && Rp.Props.GrantTrustedBuilder( owner, builder, collisions ), "second right begins independently" );
		RealTime.NowDouble = 1010;
		check( !Can( clean ) && Rp.Props.Can( builder, clean, collisions ), "exact expiry preserves later right" );
		check( Grant() && Rp.Props.GrantTrustedBuilder( builder, owner, axis )
			&& Rp.Props.Can( owner, other, axis ), "reciprocal grants active" );
		var old = builder;
		RpConfig.Loaded = false;
		events.OnPlayerLeft( new PlayerData { Owner = old } );
		Connection.All.Remove( old );
		RpConfig.Loaded = true;
		builder = Join( 802 );
		check( !Can( clean ) && !Rp.Props.Can( builder, clean, collisions )
			&& !Rp.Props.Can( owner, other, axis ), "disconnect while settings unavailable clears both directions" );
		check( Grant() && Can( clean ), "new session requires new grant" );
		events.OnPlayerLeft( new PlayerData { Owner = old } );
		check( Can( clean ) && !Rp.Props.Can( old, clean, axis ), "late leave preserves replacement grant only" );
		// Fire from the component traversal after the host has already admitted the grant.
		bool During( Action action )
		{
			var called = false;
			clean.Components.OnNextScan = () => { called = true; action(); };
			var result = Can( clean );
			if ( !called ) throw new Exception( "trusted scan callback skipped" );
			return result;
		}
		bool nested = true;
		check( During( () => nested = Can( clean ) ) && !nested, "nested trusted scan denied without damaging outer scan" );
		var revoked = false;
		check( !During( () => revoked = Rp.Props.RevokeTrustedBuilder( owner, builder.SteamId, axis ) )
			&& revoked && !Can( clean ), "mid-scan revoke denies current and subsequent request" );
		check( Grant() && Can( clean ), "grant after interrupted scan" );
		var interrupted = false;
		try { During( () => throw new InvalidOperationException( "scan interrupted" ) ); }
		catch ( InvalidOperationException ex ) when ( ex.Message == "scan interrupted" ) { interrupted = true; }
		check( interrupted && Can( clean ), "failed enumeration releases scan guard and buffers" );
		Link( world, clean );
		check( !Can( clean ), "fresh scan observes new world edge after exception" );
		world.Components.Clear();
		check( Can( clean ), "denied graph does not persist after edge removal" );
		var disconnecting = builder;
		check( !During( () => events.OnPlayerLeft( new PlayerData { Owner = disconnecting } ) )
			&& !Can( clean ), "leave during enumeration cancels trusted result" );
		Connection.All.Remove( disconnecting );
		builder = Join( 802 );
		check( !Can( clean ) && Grant() && Can( clean ), "fresh session recovers after callback disconnect" );
		var converted = Spawn( owner );
		var marked = false;
		converted.Components.OnNextScan = () => marked = Rp.Props.MarkPaid( converted );
		check( !Can( converted ) && marked && !Can( converted ), "conversion during enumeration cancels stale eligibility" );
		check( !During( system.Dispose ), "teardown during scan cannot publish prior allow" );
		check( !Can( clean ) && !Grant() && !Rp.Props.RevokeAllTrustedBuilders( owner ), "disposed scene discards grants" );
		settings.PropShareSeconds = duration;
		foreach ( var actor in new[] { owner, builder, peer } ) Connection.All.Remove( actor );
	}
}
#endif
