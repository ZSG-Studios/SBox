using DarkRPNext;

static class PurchaseRecovery
{
	private const string Item = "archive.paper";

	internal static void Run( Action<bool, string> check )
	{
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var receipt = Guid.NewGuid();

		foreach ( var phase in new[] { "before", "partial", "after", "bad readback" } )
		{
			var store = new TestJournal();
			var sessions = new Profiles( store );
			sessions.Open( 1, a, 100 );
			sessions.Open( 2, b, 50 );
			store.WriteOverride = ( path, json ) =>
			{
				check( sessions.Get( a ).Balance == 100 && sessions.GetInventory( a ).Count == 0,
					"uncommitted purchase invisible " + phase );
				check( !sessions.TryPurchase( a, Item, 30, 2, Guid.NewGuid() )
					&& !sessions.TryTransfer( a, b, 10, Guid.NewGuid() ), "nested writes refused " + phase );
				if ( phase == "before" ) throw new IOException();
				store.Data.Add( path, phase == "after" ? json : json[..^1] );
				if ( phase != "bad readback" ) throw new IOException();
			};
			if ( phase == "bad readback" )
			{
				// a885dbe (D-78 follow-up): no reopen after a write, so a purchase row that lands damaged is acknowledged; the rolling
				// verifier finds it and a restart refuses it (below).
				check( sessions.TryPurchase( a, Item, 30, 2, receipt ), "a damaged purchase landing is acknowledged without a read-back" );
				store.WriteOverride = null;
				var steps = 0;
				while ( store.VerifyRolling( 32 ) && ++steps <= 64 ) { }
				check( store.JournalTampered && steps <= 64, "the rolling verifier finds the damaged purchase row" );
			}
			else
			{
				try { sessions.TryPurchase( a, Item, 30, 2, receipt ); throw new Exception( "acknowledged " + phase ); }
				catch ( Exception e ) when ( e is IOException or InvalidOperationException )
				{
					check( sessions.Get( a ) is null && sessions.GetInventory( a ).Count == 0 && sessions.Get( b ).Balance == 50,
						"only buyer evicted " + phase );
				}
			}

			var disk = PurchaseJournal.Restart( store );
			var fresh = new Profiles( disk );
			if ( phase is "partial" or "bad readback" )
			{
				try { fresh.Open( 1, a, 999 ); throw new Exception( "partial purchase loaded" ); }
				catch ( InvalidOperationException )
				{
					check( fresh.Get( a ) is null && disk.Data.SequenceEqual( store.Data ), "preserve incomplete purchase " + phase );
				}
				continue;
			}
			check( fresh.Open( 1, a, 999 ) && fresh.Get( a ).Balance == (phase == "before" ? 100 : 70)
				&& fresh.GetInventory( a ).GetValueOrDefault( Item ) == (phase == "before" ? 0 : 1), "restart pair " + phase );
			check( fresh.TryPurchase( a, Item, 30, 2, receipt ) == (phase == "before")
				&& fresh.Get( a ).Balance == 70 && fresh.GetInventory( a )[Item] == 1 && disk.Data.Count == 3,
				"exactly one grant after retry " + phase );
		}

		var disconnect = new TestJournal();
		var active = new Profiles( disconnect );
		active.Open( 1, a, 100 );
		disconnect.WriteOverride = ( path, json ) =>
		{
			active.Close( 1, a );
			check( !active.Open( 1, b, 0 ), "no reconnect during purchase" );
			disconnect.Data.Add( path, json );
		};
		check( active.TryPurchase( a, Item, 40, 1, receipt ) && active.Get( a ) is null
			&& active.Open( 1, b, 0 ) && active.Get( b ).Balance == 60 && active.GetInventory( b )[Item] == 1,
			"committed purchase survives disconnect without reviving old session" );

		var root = Directory.CreateTempSubdirectory( "drn-purchases-" );
		try
		{
			Profiles Restart() => new( new ProfileTransfers.DiskJournal( root.FullName ) );
			var players = Restart();
			players.Open( 1, a, 100 );
			players.Open( 2, b, 50 );
			var transfer = Guid.NewGuid();
			var reward = Guid.NewGuid();
			check( !players.TryPurchase( a, Item, 101, 2, receipt ) && players.GetInventory( a ).Count == 0,
				"insufficient funds without reserving receipt" );
			check( players.TryPurchase( a, Item, 40, 2, receipt ) && players.TryTransfer( a, b, 50, transfer )
				&& players.Get( a ).Balance == 10 && players.GetInventory( a )[Item] == 1, "outgoing transfer after purchase" );
			check( !players.TryPurchase( a, Item, 11, 2, Guid.NewGuid() )
				&& players.TryTransfer( b, a, 20, Guid.NewGuid() ), "incoming transfer after insufficient funds" );
			var actor = players.Get( a );
			check( players.Commit( a, actor, Rewards.Credit( actor, 10, reward ) )
				&& players.TryPurchase( a, Item, 15, 2, Guid.NewGuid() ), "second purchase after v1 reward" );
			players = Restart();
			check( players.Open( 2, b, 999 ) && players.Open( 1, a, 999 ) && players.Get( a ).Balance == 25
				&& players.Get( b ).Balance == 80 && players.GetInventory( a )[Item] == 2
				&& players.GetInventory( b ).Count == 0, "disk restart from peer first" );
			foreach ( var reused in new[] { receipt, transfer, reward } )
				check( !players.TryPurchase( a, "other.item", 1, 10, reused ), "reject historical receipt " + reused );
			check( !players.TryPurchase( a, Item, 1, 2, Guid.NewGuid() ) && players.Get( a ).Balance == 25
				&& players.GetInventory( a ).Count == 1, "cap survives disk reopen and rejected duplicates" );
			check( players.TryPurchase( b, Item, 80, 1, Guid.NewGuid() ) && players.Get( b ).Balance == 0
				&& players.GetInventory( a )[Item] == 2, "linked peer independently buys last affordable unit" );
		}
		finally { root.Delete( true ); }
	}
}
