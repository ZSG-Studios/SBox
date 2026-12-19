using DarkRPNext;
using DarkRPNext.Api;

internal static class ShareChecks
{
	const PropAction Locks = PropAction.AxisLocks;
	const PropAction Collisions = PropAction.Collisions;

	internal static void Run( Action<bool, string> check )
	{
		var shares = new PropShares( 1 );
		double now = 100;
		int cap = 1;
		ShareWindow Window() => new( now, 10, cap );
		bool Grant( long id, PropAction action = Locks ) => new ShareReply( shares.Set( 1, id, action, true, Window() ) ).Succeeded;
		bool Can( long id, PropAction action = Locks ) => shares.Allows( id, action, Window() );
		bool Revoke( long id, PropAction action = Locks ) => new ShareReply( shares.Set( 1, id, action, false, Window() ) ).Succeeded;

		check( !new ShareReply( shares.Set( 2, 3, Locks, true, Window() ) ).Succeeded && !Grant( 1 ) && !Grant( 0 ), "only owner grants to valid peers" );
		check( !Grant( 2, PropAction.Edit ) && !Grant( 2, PropAction.Delete ) && !Grant( 2, PropAction.Duplicate ), "inspector actions only" );
		check( Grant( 2 ) && Grant( 2 ) && Grant( 2, Collisions ) && !Grant( 3 ), "one slot covers both actions and retries" );
		check( !new ShareReply( shares.Set( 3, 2, Locks, false, Window() ) ).Succeeded && Can( 2 ), "foreign revoke denied" );
		now = 109;
		check( Grant( 2 ) && Can( 2, Collisions ), "renew at quota" );
		now = 110;
		check( Can( 2 ) && !Can( 2, Collisions ) && !Grant( 3 ), "independent expiry at boundary" );
		now = 119;
		check( !Can( 2 ) && Grant( 3 ), "renewal resets from now and expiration frees slot" );
		check( Grant( 3, Collisions ) && Revoke( 3 ) && Revoke( 3 ) && !Grant( 2 ), "partial revoke preserves slot" );
		check( Revoke( 3, Collisions ) && Grant( 2 ), "last action revoked frees slot" );
		var separate = new PropShares( 1 );
		check( new ShareReply( separate.Set( 1, 3, Locks, true, Window() ) ).Succeeded && !Can( 3 ), "separate per-object quotas" );
		shares.Clear();
		check( !Can( 2 ) && Grant( 3 ), "clear releases quota" );
		cap = 2;
		check( Grant( 2 ), "increased quota" );
		cap = 1;
		check( Can( 3 ) && !Can( 2 ), "lower cap preserves earliest active recipient" );
		cap = 0;
		check( !Can( 3 ) && !Grant( 3 ), "zero disables delegates" );
		cap = 1;
		check( !Can( 3 ), "raised quota does not restore revoked grants" );
		check( Grant( 2 ), "recipient before offline interval" );
		now = 124;
		check( Can( 2 ) && !Grant( 3 ), "offline time retains slot before deadline" );
		now = 130;
		check( Grant( 3 ) && !Can( 2 ), "idle recipient expires without polling" );
		now = 120;
		check( !Can( 3 ) && !Grant( 3 ) && Revoke( 3 ), "clock reversal fails closed but permits removal" );
		now = double.NaN;
		check( !Grant( 2 ) && !Can( 2 ), "invalid clock" );

		var scene = Game.ActiveScene = new Scene();
		var host = new PropProtection( scene );
		Global.IConnectionEvents events = host;
		const long localBase = 90071996842377216;
		var owner = new Connection( localBase + 1 );
		var guest = new Connection( localBase + 2 );
		Connection.All.AddRange( [owner, guest] );
		var target = new GameObject { Scene = scene };
		host.TrackSpawn( target, owner );
		RealTime.NowDouble = 200;
		var neighbor = new GameObject { Scene = scene };
		host.TrackSpawn( neighbor, owner );
		check( Rp.Props.SetGrant( owner, target, guest, Locks, true ), "online grant" );
		check( Rp.Props.Can( guest, target, Locks ) && !Rp.Props.Can( guest, neighbor, Locks )
			&& !Rp.Props.Can( guest, target, Collisions ), "indexed local grant scoped to object and action" );
		events.OnPlayerLeft( new PlayerData { Owner = guest } );
		Connection.All.Remove( guest );
		check( !Rp.Props.Can( guest, target, Locks ) && !Rp.Props.SetGrant( owner, target, guest, Locks, true ), "offline session cannot use or renew" );
		RealTime.NowDouble += 2;
		var back = new Connection( guest.SteamId );
		Connection.All.Add( back );
		events.OnPlayerJoined( new PlayerData { Owner = back } );
		check( Rp.Props.Can( back, target, Locks ) && !Rp.Props.Can( guest, target, Locks ), "same account, fresh connection only" );
		check( Rp.Props.SetGrant( owner, target, back, Locks, false ) && !Rp.Props.Can( back, target, Locks ), "revoke after reconnect" );

		var peer = new Connection( 303 );
		var admin = new Connection( 304 ) { IsHost = true };
		Connection.All.AddRange( [peer, admin] );
		var settings = RpConfig.Current;
		settings.PropShareSeconds = 5;
		settings.MaxPropRecipients = 1;
		bool Share( Connection to ) => Rp.Props.SetGrant( owner, target, to, Locks, true );
		bool Access( Connection who ) => Rp.Props.Can( who, target, Locks );

		check( Share( back ) && !Share( peer ), "host applies recipient cap" );
		RealTime.NowDouble = 206;
		check( Access( back ) && Share( back ), "host renews existing recipient" );
		events.OnPlayerLeft( new PlayerData { Owner = back } );
		check( !Access( back ) && !Share( back ), "leave callback closes access before removal" );
		Connection.All.Remove( back );
		RealTime.NowDouble = 210;
		check( !Share( peer ), "offline grant still counts before expiry" );
		RealTime.NowDouble = 211;
		check( Share( peer ) && Access( peer ), "host releases offline slot at exact expiry" );
		var returned = new Connection( back.SteamId );
		Connection.All.Add( returned );
		events.OnPlayerJoined( new PlayerData { Owner = returned } );
		check( !Access( returned ), "late reconnect cannot restore expired grant" );

		settings.MaxPropRecipients = 0;
		check( !Access( peer ) && !Share( peer ) && Access( owner ) && Access( admin ), "zero cap preserves owner and admin" );
		settings.MaxPropRecipients = 1;
		check( !Access( peer ) && Share( peer ), "reenabling does not resurrect old grants" );
		settings.PropShareSeconds = 0;
		check( !Share( peer ) && !Access( peer ) && Access( owner ), "invalid duration denies sharing" );
		settings.PropShareSeconds = 5;
		settings.MaxPropRecipients = 65;
		check( !Share( peer ) && !Access( peer ), "invalid recipient setting" );
		settings.MaxPropRecipients = 1;
		RpConfig.Loaded = false;
		check( !Share( peer ) && !Access( peer ) && !Access( admin ), "missing configuration" );
		RpConfig.Loaded = true;
		check( Share( peer ) && Rp.Props.MarkPaid( target ) && !Access( peer ) && !Share( peer ), "purchase clears temporary grants" );
		settings.PropShareSeconds = 600;
		settings.MaxPropRecipients = 8;

		// Keep both indexed civilians through departure, handover and disconnected cleanup.
		neighbor.SetParent( scene );
		var body = neighbor.AddComponent<Rigidbody>();
		body.MotionEnabled = true;
		var foreign = new GameObject { Scene = scene };
		foreign.SetParent( scene );
		host.TrackSpawn( foreign, returned );
		bool Allowed( PropAction action ) => Rp.Props.Can( returned, neighbor, action );
		check( !owner.IsHost && !returned.IsHost && Rp.Props.SetGrant( owner, neighbor, returned, Locks, true )
			&& Rp.Props.SetGrant( owner, neighbor, returned, Collisions, true )
			&& Allowed( Locks ) && Allowed( Collisions ) && !Allowed( PropAction.Edit )
			&& !Allowed( PropAction.Duplicate ) && !Allowed( PropAction.Delete ), "indexed civilian grants never confer ownership" );
		check( Rp.Props.SetGrant( owner, neighbor, returned, Locks, false ) && !Allowed( Locks )
			&& Allowed( Collisions ), "indexed action revocation preserves the other grant" );
		void Leave( Connection actor )
		{
			events.OnPlayerLeft( new PlayerData { Owner = actor } );
			Connection.All.Remove( actor );
		}
		Leave( owner );
		check( !body.MotionEnabled && !Allowed( Collisions ), "offline indexed owner freezes build and suspends access" );
		RealTime.NowDouble += 9;
		var rejoined = new Connection( owner.SteamId );
		Connection.All.Add( rejoined );
		events.OnPlayerJoined( new PlayerData { Owner = rejoined } );
		Leave( owner );
		RealTime.NowDouble += 2;
		host.Tick();
		check( !neighbor.Destroyed && body.MotionEnabled && neighbor.Item.Owner == rejoined && Allowed( Collisions )
			&& !Allowed( Locks ) && !Rp.Props.Can( owner, neighbor, PropAction.Edit ),
			"late leave and old grace deadline cannot reclaim indexed replacement" );
		Leave( rejoined );
		foreign.SetParent( neighbor );
		RealTime.NowDouble += 10;
		host.Tick();
		check( !neighbor.Destroyed && !foreign.Destroyed && !Allowed( Collisions ), "mixed ownership blocks grace cleanup" );
		foreign.SetParent( scene );
		RealTime.NowDouble += 2;
		host.Tick();
		check( neighbor.Destroyed && !foreign.Destroyed && !target.Destroyed && !Allowed( Collisions )
			&& Rp.Props.Can( returned, foreign, PropAction.Edit ), "detachment releases only unpaid departed build" );
		Leave( returned );
		Connection.All.Remove( peer );
		Connection.All.Remove( admin );
	}
}
