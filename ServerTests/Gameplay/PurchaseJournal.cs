using DarkRPNext;
using System.Text.Json;

static class PurchaseJournal
{
	internal static TestJournal Restart( TestJournal original )
	{
		var store = new TestJournal();
		foreach ( var row in original.Data ) store.Data.Add( row.Key, row.Value );
		return store;
	}

	private static void DebitItem( TestJournal legacy, Profile purchased, string id, Action<bool,string> check )
	{
		var journal = Restart( legacy );
		var pair = journal.TryPurchase( purchased, id, 25, 2, Guid.NewGuid() );
		var prior = journal.Data.ToArray();
		var receipt = Guid.NewGuid();
		var single = journal.TryDebitItem( pair, id, receipt );
		const string path = "drn_profiles/7/3.json";
		using var row = JsonDocument.Parse( journal.Data[path] );
		check( row.RootElement.GetProperty( "Version" ).GetInt32() == 4 && pair.Inventory[id] == 2
			&& single.Inventory[id] == 1 && single.Balance == pair.Balance && single.Receipt == receipt
			&& single.Sequence == pair.Sequence + 1 && prior.All( p => journal.Data[p.Key] == p.Value ),
			"v4 removes exactly one item without rewriting legacy rows or charging money" );
		var cold = Restart( journal );
		var current = cold.Load( 7 );
		check( current.Inventory[id] == 1 && current.Receipt == receipt && current.Balance == pair.Balance
			&& cold.TryDebitItem( current, id, receipt ) == null && cold.TryDebitItem( current, id, purchased.Receipt ) == null
			&& cold.Data.Count == 4, "replayed debit and legacy purchase receipts cannot consume the remaining unit" );
		var last = cold.TryDebitItem( current, id, Guid.NewGuid() );
		check( !last.Inventory.ContainsKey( id ) && Restart( cold ).Load( 7 ).Inventory.Count == 0
			&& cold.TryDebitItem( last, id, Guid.NewGuid() ) == null && cold.Data.Count == 5,
			"last unit disappears on replay and cannot underflow" );

		var lost = new TestJournal { FailReadAt = path };
		foreach ( var p in prior ) lost.Data.Add( p.Key, p.Value );
		// a885dbe (D-78 follow-up): the debit row is not read back after writing, so an unreadable new row does not refuse it.
		check( lost.TryDebitItem( pair, id, receipt ) is not null && lost.Data[path] == journal.Data[path],
			"a debit needs no read-back of its own row and persists the complete row" );
		var recovered = Restart( lost );
		var head = recovered.Load( 7 );
		check( head.Inventory[id] == 1 && head.Receipt == receipt && recovered.TryDebitItem( head, id, receipt ) == null
			&& recovered.Data.Count == 4, "lost acknowledgment cannot debit a second unit on retry" );
	}

	internal static void Run( Action<bool, string> check )
	{
		const string id = "retired.coffee_1";
		var journal = new TestJournal();
		var sessions = new Profiles( journal );
		var session = Guid.NewGuid();
		sessions.Open( 7, session, 500 );
		var before = sessions.Get( session );
		var receipt = Guid.NewGuid();
		var after = journal.TryPurchase( before, id, 75, 5, receipt );
		check( after is { Balance: 425, Sequence: 1 } && after.Inventory[id] == 1 && before.Inventory.Count == 0, "purchase snapshot" );
		const string path = "drn_profiles/7/1.json";
		using var row = JsonDocument.Parse( journal.Data[path] );
		var root = row.RootElement;
		check( journal.Data.Count == 2 && root.GetProperty( "Version" ).GetInt32() == 2
			&& root.GetProperty( "Debit" ).GetInt32() == 75 && root.GetProperty( "ProductId" ).GetString() == id
			&& root.GetProperty( "Receipt" ).GetGuid() == receipt, "one row stores debit receipt and product" );
		check( !journal.Data["drn_profiles/7/0.json"].Contains( "Debit" ) && !journal.Data["drn_profiles/7/0.json"].Contains( "ProductId" ), "unchanged v1 shape" );
		check( journal.TryPurchase( before, id, 75, 5, Guid.NewGuid() ) is null && journal.Data.Count == 2, "stale position" );
		DebitItem( journal, after, id, check );
		var reopened = Restart( journal );
		var restored = reopened.Load( 7 );
		check( restored.Inventory[id] == 1 && restored.Balance == 425 && restored.Receipt == receipt, "restore unmounted product" );
		reopened.Save( Rewards.Credit( restored, 75, Guid.NewGuid() ) );
		check( Restart( reopened ).Load( 7 ) is { Balance: 500, Sequence: 2 } credited && credited.Inventory[id] == 1, "v1 credit after purchase" );

		foreach ( var (oldText, newText) in new[] { ("\"Debit\":75", "\"Debit\":76"), (id, "bad id"), ("\"Version\":2", "\"Version\":1"),
			("\"Credit\":0", "\"Credit\":1"), ("\"Debit\":75,", ""), ("\"ProductId\":\"" + id + "\"", "\"ProductId\":null") } )
		{
			var damaged = Restart( journal );
			damaged.Data[path] = damaged.Data[path].Replace( oldText, newText );
			try { damaged.Load( 7 ); throw new Exception( "accepted corrupted purchase " + oldText ); }
			catch ( InvalidOperationException ) { check( true, "reject corrupted purchase " + oldText ); }
		}
	}
}
