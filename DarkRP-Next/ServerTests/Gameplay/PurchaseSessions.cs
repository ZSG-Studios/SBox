using DarkRPNext;

static class PurchaseSessions
{
	private static void BuyThenDrinkWater( Action<bool, string> check )
	{
		const string item = "drn.water";
		const long account = 7;
		const int openingBalance = 100;
		const int price = 25;
		var disk = new TestJournal();
		var players = new Profiles( disk );
		var session = Guid.NewGuid();
		var purchase = Guid.NewGuid();
		var drink = Guid.NewGuid();

		check( players.Open( account, session, openingBalance ), "water test account is ready" );
		check( players.TryPurchase( session, item, price, 2, purchase ), "shop posts one water immediately before consumption" );
		var bought = players.Get( session );
		check( bought is { Sequence: 1 } && bought.Balance == openingBalance - price && bought.Receipt == purchase
			&& bought.Inventory.GetValueOrDefault( item ) == 1 && disk.Data.Count == 2,
			"the purchase is the current profile with one paid water" );
		var purchasedRows = disk.Data.ToArray();
		IInventoryDebitSession debit = players;
		var sequence = debit.TryDebitItem( session, bought, item, drink );
		var consumed = players.Get( session );
		check( sequence == 2 && consumed is { Sequence: 2 } && consumed.Receipt == drink
			&& consumed.Balance == bought.Balance && consumed.Cash == bought.Cash
			&& !consumed.Inventory.ContainsKey( item ) && disk.Data.Count == 3
			&& purchasedRows.All( row => disk.Data.TryGetValue( row.Key, out var json ) && json == row.Value ),
			"the same ready session debits water once without charging or changing the purchase rows" );

		var restarted = PurchaseJournal.Restart( disk );
		var reopened = new Profiles( restarted );
		var replacement = Guid.NewGuid();
		check( reopened.Open( account, replacement, openingBalance )
			&& reopened.Get( replacement ) is { Sequence: 2 } restored && restored.Receipt == drink
			&& restored.Balance == consumed.Balance && !restored.Inventory.ContainsKey( item ) && restarted.Data.Count == 3,
			"the ordinary water debit survives reopening with no second charge" );
		CheckWaterReceiptReplay( reopened, restarted, replacement, item, price, drink, check );
	}

	private static void CheckWaterReceiptReplay( Profiles players, TestJournal disk, Guid session, string item, int price,
		Guid originalDebit, Action<bool, string> check )
	{
		check( players.TryPurchase( session, item, price, 2, Guid.NewGuid() ), "reacquire water before testing debit deduplication" );
		var before = players.Get( session );
		var savedRows = disk.Data.ToArray();
		check( before.Inventory.GetValueOrDefault( item ) == 1
			&& players.TryDebitItem( session, before, item, originalDebit ) == 0
			&& ReferenceEquals( players.Get( session ), before ) && SameRows( disk, savedRows ),
			"a repeated debit cannot use a newly acquired water or write a row" );
	}

	private static bool SameRows( TestJournal disk, KeyValuePair<string, string>[] before ) =>
		disk.Data.Count == before.Length && before.All( row => disk.Data.TryGetValue( row.Key, out var json ) && json == row.Value );

	private static void BuySettleThenDrinkWater( bool staffed, Action<bool, string> check )
	{
		const string item = "drn.water";
		const long buyerAccount = 7, sellerAccount = 8, storeAccount = 1000;
		const int cityBase = 5, cityMarkupShare = 2, staffedPrice = 25;
		var price = staffed ? staffedPrice : cityBase + cityMarkupShare;
		const long timestamp = 1_800_000_000;
		var buyer = Guid.NewGuid();
		var seller = Guid.NewGuid();
		var purchase = Guid.Parse( "10000000-0000-4000-8000-000000000001" );
		var settlement = Guid.Parse( "20000000-0000-4000-8000-000000000001" );
		var drink = Guid.Parse( "30000000-0000-4000-8000-000000000001" );
		var disk = new TestJournal { PropertyRoster = () => staffed ? new[] { "7", "8" } : new[] { "7" } };
		var players = new Profiles( disk );
		check( players.Open( buyerAccount, buyer, 100 ), "store water buyer opens" );
		if ( staffed )
			check( players.Open( sellerAccount, seller, 40 ), "staffed water seller opens" );
		check( players.TryPurchase( buyer, item, price, 2, purchase ), "store water purchase posts before settlement" );
		var bought = players.Get( buyer );

		// Use explicit test receipts and the ledger payloads for City and staffed settlements.
		var entry = staffed
			? new BusinessEntry( settlement, BusinessEntryKind.Sale,
				[new( BusinessLegKind.Outside, 0, -price ), new( BusinessLegKind.Business, BusinessAccounts.Treasury, 5 ),
				 new( BusinessLegKind.Business, storeAccount, 15 ), new( BusinessLegKind.PlayerBank, sellerAccount, 5 )],
				"store.market", sellerAccount, timestamp )
			: new BusinessEntry( settlement, BusinessEntryKind.NpcSale,
				[new( BusinessLegKind.Outside, 0, -cityMarkupShare ), new( BusinessLegKind.Business, BusinessAccounts.Treasury, cityMarkupShare )],
				"", 0, timestamp );

		IBusinessLedger ledger = players;
		var rowsAfterBuy = disk.Data.Count;
		check( ledger.Post( entry ) == BankPostResult.Applied && disk.Data.Count == rowsAfterBuy + 1
			&& ReferenceEquals( players.Get( buyer ), bought ) && bought.Receipt == purchase
			&& bought.Balance == 100 - price && bought.Inventory.GetValueOrDefault( item ) == 1,
			"shop settlement adds a real business transfer and leaves the buyer's purchase profile ready" );
		var settledRows = disk.Data.ToArray();
		check( ledger.Post( entry ) == BankPostResult.Repeated && SameRows( disk, settledRows ),
			"same settlement receipt and request is acknowledged exactly once while warm" );
		check( players.TryDebitItem( buyer, bought, item, drink ) == bought.Sequence + 1
			&& players.Get( buyer ) is { } consumed && consumed.Receipt == drink && consumed.Balance == bought.Balance
			&& consumed.Cash == bought.Cash && !consumed.Inventory.ContainsKey( item ) && disk.Data.Count == settledRows.Length + 1,
			"distinct settlement lets the ready buyer drink exactly once" );

		var restoredDisk = PurchaseJournal.Restart( disk );
		CheckWaterReceiptReplay( players, disk, buyer, item, price, drink, check );
		var restored = new Profiles( restoredDisk );
		var replacement = Guid.NewGuid();
		check( restored.Open( buyerAccount, replacement, 100 ) && restored.Get( replacement ) is { } current
			&& current.Sequence == bought.Sequence + 1 && current.Receipt == drink && current.Balance == bought.Balance
			&& !current.Inventory.ContainsKey( item ), "the drink and purchase replay after restart" );
		IBusinessLedger restoredLedger = restored;
		var restoredRows = restoredDisk.Data.ToArray();
		check( restoredLedger.Balance( BusinessAccounts.Treasury ) == (staffed ? 5 : cityMarkupShare)
			&& restoredLedger.Post( entry ) == BankPostResult.Repeated && SameRows( restoredDisk, restoredRows ),
			"settlement balance and exactly-once receipt survive restart" );
		if ( staffed )
			check( restoredLedger.Balance( storeAccount ) == 15 && restoredDisk.Load( sellerAccount ).Balance == 45,
				"staffed sale restores the business and seller credits once" );
		CheckWaterReceiptReplay( restored, restoredDisk, replacement, item, price, drink, check );
		var restocked = restored.Get( replacement );
		var restockedRows = restoredDisk.Data.ToArray();
		check( restored.TryDebitItem( replacement, restocked, item, settlement ) == 0
			&& ReferenceEquals( restored.Get( replacement ), restocked ) && SameRows( restoredDisk, restockedRows ),
			"the journal refuses a settlement receipt presented as a new item debit even with stock available" );
	}

	internal static void Run( Action<bool, string> check )
	{
		BuyThenDrinkWater( check );
		BuySettleThenDrinkWater( staffed: false, check );
		BuySettleThenDrinkWater( staffed: true, check );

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
