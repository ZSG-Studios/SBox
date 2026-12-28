using DarkRPNext;

static partial class JournalBenchmark
{
	// A test step size; the host paces the verifier at 200 rows a second, at most 16 a tick (pinned by source in Program.cs).
	private const int VerifyBudget = 32;
	// Transfers and profile rows each get about half the budget per step, so one lap over n rows takes at most 2n/budget + 2 steps.
	private static int Lap( int rows ) => 2 * rows / VerifyBudget + 2;

	private static void CheckFirstMutation( Action<bool, string> check, bool purchase )
	{
		const string product = "qa.bookmark";
		var label = purchase ? "purchase" : "credit";
		var disk = new Storage();
		disk.Seed( 1024 );
		var scans = 0;
		disk.Roster = () => { scans++; return ["1", "2"]; };
		var sessions = new Profiles( disk );
		var actor = Guid.NewGuid();
		bool Post( Guid receipt )
		{
			var before = sessions.Get( actor );
			return purchase ? sessions.TryPurchase( actor, product, 7, 4, receipt )
				: sessions.Commit( actor, before, Rewards.Credit( before, 89, receipt ) );
		}
		check( sessions.Open( 1, actor, 0 ) && scans == 0, label + " starts without roster verification" );
		var peer = disk.Data["drn_profiles/2"];
		var saved = peer["1023.json"];
		peer["1023.json"] = saved.Replace( "\"Credit\":2", "\"Credit\":3" );
		var first = Guid.NewGuid();
		int Rows() => disk.Data.Values.Sum( rows => rows.Count );
		// D-78 (4c48a3c, ruling "Transfer history cost"): a warm post no longer re-reads rows verified this session; the rolling
		// verifier re-reads them a budget at a time and, on the first changed row, fails every later post closed until restart.
		var steps = 0;
		while ( disk.VerifyRolling( VerifyBudget ) && ++steps <= 200 ) { }
		check( steps <= Lap( Rows() ) && disk.JournalTampered && !disk.VerifyRolling( VerifyBudget ),
			label + " rolling verifier finds the changed peer row within one lap of the verified rows (half the budget per kind) and stays tampered" );
		try { Post( first ); throw new Exception( label + " accepted a post after the journal was found changed" ); }
		catch ( InvalidOperationException )
		{
			check( sessions.Get( actor ) == null && Rows() == 3074, label + " tampered journal refuses before append and closes the session" );
		}
		peer["1023.json"] = saved;
		bool Reopened()
		{
			try { return sessions.Open( 1, actor, 0 ); }
			catch ( InvalidOperationException ) { return false; }
		}
		check( !Reopened() && sessions.Get( actor ) == null && Rows() == 3074, label + " restoring the row does not clear the tamper mark before restart" );
		disk = new Storage( disk ) { Roster = disk.Roster };
		sessions = new Profiles( disk );
		check( sessions.Open( 1, actor, 0 ), label + " restored opening after restart" );
		var last = Guid.NewGuid();
		foreach ( var receipt in new[] { first, last } )
		{
			disk.ReadPaths = new();
			disk.Listings = disk.Reads = 0;
			var expected = receipt == first ? 3075 : 3076;
			// D-78: rows verified this session are trusted (their names must still exist), so a warm post reads only what it adds.
			// D-78 step 4 (facf3ac): it also lists no folder; the writer keeps its own name sets and the verifier lists one folder a second.
			check( Post( receipt ) && scans == 2 && disk.Listings == 0 && Rows() == expected
				&& disk.Reads == 0 && disk.ReadPaths.Count == 0, label + " single replay " + expected + " reads and lists nothing (a885dbe: its own row is not read back)" );
			disk.ReadPaths = null;
		}
		bool Duplicate()
		{
			try { return Post( first ); }
			catch ( InvalidOperationException ) when ( !purchase ) { return false; }
		}
		check( !Duplicate() && Rows() == 3076, label + " earlier receipt cannot post twice" );
		var cold = new Storage( disk ).LoadMany( 1, 2 );
		check( cold[1].Balance == (purchase ? 1510 : 1702) && cold[1].Receipt == last && cold[1].Sequence == 2050
			&& cold[2].Balance == 3572 && cold[2].Inventory.Count == 0 && cold[1].Inventory.Count == (purchase ? 1 : 0)
			&& (!purchase || cold[1].Inventory[product] == 2), label + " cold balances, receipt and exact holdings" );
	}

	internal static void CheckPair( Action<bool, string> check )
	{
		CheckFirstMutation( check, false );
		CheckFirstMutation( check, true );
		var disk = new Storage();
		disk.Seed( 1024 );
		var scans = 0;
		disk.Roster = () => { scans++; return ["1", "2"]; };
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var sessions = new Profiles( disk );
		var live = disk; // the store behind sessions (disk is replaced for the batch checks)
		var reads = new List<string>();
		void Measure( string operation, int limit, Func<bool> act )
		{
			disk.Reads = 0;
			check( act(), "paired history " + operation );
			reads.Add( $"{operation}={disk.Reads}" );
			check( disk.Reads <= limit, $"{operation} exceeded {limit} reads with {disk.Reads}" );
		}

		Measure( "first", 3074, () => sessions.Open( 1, a, 0 ) );
		Measure( "peer", 3074, () => sessions.Open( 2, b, 0 ) );
		check( sessions.Get( a ).Balance == 1524 && sessions.Get( b ).Balance == 3572, "paired seed balances" );
		var receipt = Guid.NewGuid();
		void ActiveTransfer( string name, int rows, Guid from, Guid to, Guid payment )
		{
			disk.ReadPaths = new();
			disk.Listings = 0;
			var decoded = disk.DecodedRows;
			Measure( name, rows, () => sessions.TryTransfer( from, to, 1, payment ) );
			check( disk.ReadPaths.Count == 0 && disk.DecodedRows == decoded + 1,
				name + " reads nothing and decodes only the new intent (D-78: verified rows are trusted; a885dbe: no read-back of the new file)" );
			disk.ReadPaths = null;
		}
		check( scans == 0, "opening the linked pair leaves roster unswept" );
		ActiveTransfer( "append", 1, a, b, receipt );
		check( scans == 1 && disk.Listings == 0, "first transfer scans the roster once and lists no folder (D-78 step 4: the opened pair seeded the name sets)" );
		check( sessions.Get( a ).Balance == 1523 && sessions.Get( b ).Balance == 3573, "paired append" );
		ActiveTransfer( "repeat", 1, b, a, Guid.NewGuid() );
		check( scans == 1 && disk.Listings == 0, "reverse transfer needs no roster scan or folder listing" );
		check( sessions.Get( a ).Balance == 1524 && sessions.Get( b ).Balance == 3572, "paired reverse" );

		var settlement = new SalarySettlement( sessions );
		var ids = new HashSet<string> { "drn.citizen" };
		var salary = SalaryPolicy.Parse( """{"PayAutomatically":true,"Amounts":{"drn.citizen":25}}""", ids );
		bool Pay( double now ) => settlement.TrySettle( 1, a, sessions.Get( a ), "drn.citizen", salary,
			SalaryTaxPolicy.Defaults, ids, true, now, out _ );
		Measure( "start", 0, () => !Pay( 0 ) );
		Measure( "salary", 1, () => Pay( 300 ) );
		Measure( "retry", 0, () => !Pay( 300 ) );
		var sender = sessions.Get( a );
		var peer = sessions.Get( b );
		check( sender.Balance == 1549 && sender.Sequence == 2051 && peer.Balance == 3572 && peer.Sequence == 2050,
			"single salary after reverse" );
		disk = new Storage( disk );
		sessions = new Profiles( disk );
		live = disk;
		Measure( "reopen", 6154, () => sessions.Open( 1, a, 0 ) && sessions.Open( 2, b, 0 ) );
		check( sessions.Get( a ) == sender && sessions.Get( b ) == peer, "paired restart retains receipts" );
		disk = new Storage( disk );
		Measure( "batch", 3077, () =>
		{
			var pair = disk.LoadMany( 2, 1 );
			return pair.Count == 2 && pair[1] == sender && pair[2] == peer;
		} );
		Console.WriteLine( "1024 paired reads " + string.Join( " ", reads ) );

		int Rows() => disk.Data.Values.Sum( rows => rows.Count );
		check( !sessions.TryTransfer( a, b, 1, receipt ) && Rows() == 3077, "old transfer receipt rejected after restart" );
		void Reject( Action act, string name )
		{
			try { act(); }
			catch ( InvalidOperationException ) { check( Rows() == 3077, name ); return; }
			throw new Exception( name );
		}

		void Damage( string directory, string file, Func<string,string> corrupt )
		{
			var rows = disk.Data[directory];
			var backup = rows[file];
			var warm = disk.LoadMany( 1, 2 );
			check( warm[1] == sender && warm[2] == peer, "paired recovery before corruption" );
			rows[file] = corrupt( backup );
			check( rows[file] != backup && rows[file].Length == backup.Length - (file == "1025.json" ? 1 : 0),
				"fixture changed expected bytes " + file );
			// D-78: the rolling verifier, not the next payment, finds the change; from then on everything fails closed.
			var steps = 0;
			while ( live.VerifyRolling( VerifyBudget ) && ++steps <= Lap( Rows() ) ) { }
			check( live.JournalTampered && steps <= Lap( Rows() ), "rolling verifier finds damaged " + file + " within one lap" );
			Reject( () => sessions.TryTransfer( a, b, 1, Guid.NewGuid() ), "damaged history blocks transfer " + file );
			Reject( () => live.Save( Rewards.Credit( sender, 25, Guid.NewGuid() ) ), "damaged history blocks salary " + file );
			check( sessions.Get( a ) is null && sessions.Get( b ) is null, "no stale pair after rejection" );
			Reject( () => live.LoadMany( 1, 2 ), "warm paired rejection " + file );
			Reject( () => new Storage( disk ).LoadMany( 2, 1 ), "cold paired rejection " + file );
			foreach ( var id in new long[] { 1, 2 } )
				Reject( () => new Storage( disk ).Load( id ), $"cold rejection {id}/{file}" );
			check( rows[file] == corrupt( backup ), "damaged row preserved" );
			rows[file] = backup;
			disk = new Storage( disk );
			sessions = new Profiles( disk );
			live = disk;
			check( sessions.Open( 1, a, 0 ) && sessions.Open( 2, b, 0 )
				&& sessions.Get( a ) == sender && sessions.Get( b ) == peer, "exact backup restores pair " + file );
		}

		Reject( () => disk.LoadMany( 1, 1 ), "duplicate batch account" );
		Reject( () => disk.LoadMany( 1, 0 ), "invalid batch account" );
		var subset = disk.LoadMany( 1, 3 );
		check( subset.Count == 2 && subset[1] == sender && subset[3] is null, "missing requested account excludes linked peer" );
		using var firstCredit = System.Text.Json.JsonDocument.Parse( disk.Data["drn_profiles/1"]["1.json"] );
		var oldCredit = firstCredit.RootElement.GetProperty( "Receipt" ).GetGuid();
		Reject( () => disk.Save( Rewards.Credit( sender, 25, oldCredit ) ), "old credit receipt cannot fund salary" );
		var replacement = Guid.NewGuid().ToString();
		Damage( "drn_profiles/2", "1023.json", row =>
		{
			using var json = System.Text.Json.JsonDocument.Parse( row );
			return row.Replace( json.RootElement.GetProperty( "Receipt" ).GetString(), replacement );
		} );
		// The last local credit still balances alone, but no longer matches transfer 1024's opening position.
		Damage( "drn_profiles/2", "2047.json", row =>
			row.Replace( "\"Balance\":3571,\"Credit\":2", "\"Balance\":3572,\"Credit\":3" ) );
		Damage( "drn_transfers", "512.json", row => row.Replace( "\"Delta\":-1", "\"Delta\":-2" ) );
		Damage( "drn_transfers", "1025.json", row => row[..^1] );
		check( sessions.TryTransfer( a, b, 1, Guid.NewGuid() ) && Rows() == 3078
			&& sessions.Get( a ).Balance == 1548 && sessions.Get( b ).Balance == 3573, "restored backup writable once" );
	}
}
