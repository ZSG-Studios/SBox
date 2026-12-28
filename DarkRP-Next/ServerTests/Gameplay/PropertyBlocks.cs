using DarkRPNext;
using DarkRPNext.Api;

static class PropertyBlocks
{
	internal static void Run( Action<bool,string> check )
	{
		var disk = new TestJournal();
		var players = new Profiles( disk );
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var c = Guid.NewGuid();
		var id = Guid.NewGuid();
		bool Buy( Guid session ) => players.TryPurchase( session, "goods.apple", 25, 2, Guid.NewGuid() );
		bool Pay( Guid from, Guid to ) => players.TryTransfer( from, to, 10, Guid.NewGuid() );
		check( players.Open( 1, a, 500 ) && players.Open( 2, b, 100 ) && players.Open( 3, c, 100 ),
			"property buyer and independent accounts ready" );
		var buyer = players.Get( a );
		check( !players.TryBeginProperty( a, buyer with { }, id, out _ )
			&& !players.TryBeginProperty( b, buyer, id, out _ )
			&& !players.TryBeginProperty( a, buyer, Guid.Empty, out _ )
			&& !players.TryRestoreProperty( 1, id, out _ ), "block requires exact ready session and profile" );
		check( players.TryBeginProperty( a, buyer, id, out var block ) && block.Account == 1
			&& block.TransactionId == id && !block.Restored && players.IsPropertyBlocked( 1 ), "live property block" );
		check( !players.TryBeginProperty( a, buyer, id, out _ )
			&& !players.TryBeginProperty( a, buyer, Guid.NewGuid(), out _ )
			&& !players.TryBeginProperty( b, players.Get( b ), id, out _ )
			&& !players.TryRestoreProperty( 4, id, out _ ), "one account and transaction per live block" );

		// Any attempt to read the existing profile rows here would fault.
		disk.Corrupt = true;
		check( !Buy( a ) && !Pay( a, b ) && !Pay( b, a ), "competing purchase and both transfer directions refused" );
		check( !players.Commit( a, buyer, Rewards.Credit( buyer, 25, Guid.NewGuid() ) )
			&& !players.Commit( a, buyer, buyer with { Job = JobId.Courier } )
			&& ReferenceEquals( players.Get( a ), buyer ) && players.GetInventory( a ).Count == 0
			&& disk.Data.Count == 3, "blocked credits and job changes leave snapshot and storage intact" );
		disk.Corrupt = false;
		disk.WriteOverride = ( path, text ) =>
		{
			check( !players.TryReleaseProperty( block )
				&& !players.TryBeginProperty( c, players.Get( c ), Guid.NewGuid(), out _ )
				&& !players.TryRestoreProperty( 4, Guid.NewGuid(), out _ ), "transfer callback cannot change exclusions" );
			disk.Data.Add( path, text );
		};
		check( Pay( b, c ) && players.Get( b ).Balance == 90 && players.Get( c ).Balance == 110,
			"unrelated accounts progress while buyer frozen" );
		disk.WriteOverride = ( _, _ ) => throw new IOException();
		try { Buy( b ); throw new Exception( "expected purchase interruption" ); }
		catch ( IOException )
		{
			check( players.Get( b ) == null && players.IsPropertyBlocked( 1 ) && players.Get( a ) == buyer,
				"interrupted independent spend does not release buyer" );
		}
		disk.WriteOverride = null;
		players.Close( 1, a );
		var fresh = Guid.NewGuid();
		check( !players.Open( 1, fresh, 999 ) && !players.TryRestoreProperty( 1, id, out _ )
			&& !players.TryReleaseProperty( new Profiles.PropertyBlock( 1, id, false ) )
			&& players.IsPropertyBlocked( 1 ), "disconnect cannot surrender or recreate live token" );
		check( players.TryReleaseProperty( block ) && !players.TryReleaseProperty( block )
			&& players.Open( 1, fresh, 999 ) && players.Get( fresh ).Balance == 500
			&& !players.TryBeginProperty( fresh, buyer, Guid.NewGuid(), out _ ) && Buy( fresh ),
			"exact release allows fresh profile and spend only once" );

		var pending = Guid.NewGuid();
		check( players.TryBeginProperty( fresh, players.Get( fresh ), pending, out var interrupted ),
			"second transaction active before restart" );
		players = new Profiles( disk );
		check( !players.TryRestoreProperty( 0, pending, out _ ) && !players.TryRestoreProperty( 1, Guid.Empty, out _ ),
			"invalid recovery ownership denied" );
		check( players.TryRestoreProperty( 1, pending, out var recovered ) && recovered.Restored
			&& players.TryRestoreProperty( 1, pending, out var retry ) && ReferenceEquals( retry, recovered ),
			"identical pre-open restore returns original recovery token" );
		check( !players.TryRestoreProperty( 1, Guid.NewGuid(), out _ ) && !players.TryRestoreProperty( 2, pending, out _ )
			&& !players.TryReleaseProperty( interrupted ) && !players.TryReleaseProperty( null )
			&& !players.Open( 1, a, 0 ) && players.Open( 2, b, 0 ), "conflict and prior instance cannot unblock recovered buyer" );
		check( players.TryReleaseProperty( recovered ) && !players.IsPropertyBlocked( 1 )
			&& players.Open( 1, a, 0 ) && players.Get( a ).Balance == 475 && players.GetInventory( a )["goods.apple"] == 1
			&& Pay( b, a ) && Pay( a, b ) && players.Get( a ).Balance == 475,
			"recovery release restores both transfer directions without losing prior purchase" );
	}
}
