using DarkRPNext;

static class PurchaseSessions
{
	internal static void Run( Action<bool, string> check )
	{
		const string item = "goods.apple";
		var store = new TestJournal();
		var players = new Profiles( store );
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		bool Buy( Guid player, string id, int cost = 25, int limit = 2 ) =>
			players.TryPurchase( player, id, cost, limit, Guid.NewGuid() );

		check( !Buy( a, item ) && players.GetInventory( a ).Count == 0 && store.Data.Count == 0, "inactive purchase session" );
		players.Open( 1, a, 100 );
		players.Open( 2, b, 100 );
		foreach ( var bad in new[] { null, "", "apple", "A.b", "a.1", "a.b.c", "a.b ", "a." + new string( 'x', 33 ) } )
			check( !Buy( a, bad ), "invalid product " + bad );
		check( !Buy( a, item, 0 ) && !Buy( a, item, -1 ) && !Buy( a, item, 1, 0 ) && !Buy( a, item, 1, -1 )
			&& !players.TryPurchase( a, item, 1, 2, Guid.Empty ) && store.Data.Count == 2, "invalid price cap receipt" );
		check( Buy( a, item ) && players.Get( a ).Balance == 75 && players.GetInventory( a )[item] == 1, "first unit" );
		var snapshot = players.GetInventory( a );
		try { ((IDictionary<string, int>)snapshot)[item] = 50; throw new Exception( "mutable snapshot" ); }
		catch ( NotSupportedException ) { check( snapshot[item] == 1, "read-only inventory" ); }
		check( Buy( a, item ) && snapshot[item] == 1 && players.GetInventory( a )[item] == 2, "immutable prior snapshot" );
		check( !Buy( a, item ) && !Buy( a, item, 1, 1 ) && players.Get( a ).Balance == 50, "limit and reduced limit" );
		check( Buy( b, item ) && players.GetInventory( b )[item] == 1, "independent account cap" );
		check( Buy( a, "goods.pear", 50, 1 ) && players.GetInventory( a ).Count == 2 && players.Get( a ).Balance == 0, "independent item cap and exact funds" );
		var retired = players.Get( a );
		players.Close( 1, a );
		check( players.GetInventory( a ).Count == 0 && !Buy( a, item ), "stale inventory hidden" );
		var fresh = Guid.NewGuid();
		check( players.Open( 1, fresh, 999 ) && players.GetInventory( fresh )[item] == 2
			&& players.GetInventory( fresh )["goods.pear"] == 1 && players.Get( fresh ).Balance == 0, "reconnect counts" );
		IInventoryDebitSession debit = players;
		var receipt = Guid.NewGuid();
		var current = players.Get( fresh );
		var rows = store.Data.Count;
		check( retired.Sequence == current.Sequence && retired.Receipt == current.Receipt
			&& debit.TryDebitItem( fresh, retired, item, receipt ) == 0
			&& debit.TryDebitItem( a, current, item, receipt ) == 0
			&& store.Data.Count == rows && ReferenceEquals( current, players.Get( fresh ) ),
			"matching persisted position cannot substitute for the exact ready profile and session" );
		check( debit.TryDebitItem( fresh, current, item, receipt ) == current.Sequence + 1
			&& players.GetInventory( fresh )[item] == 1 && players.GetInventory( fresh )["goods.pear"] == 1
			&& debit.TryDebitItem( fresh, current, item, Guid.NewGuid() ) == 0
			&& debit.TryDebitItem( fresh, players.Get( fresh ), item, receipt ) == 0 && store.Data.Count == rows + 1,
			"only fresh profile commits and neither stale before nor duplicate receipt removes another item" );
	}
}
