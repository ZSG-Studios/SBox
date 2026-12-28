using DarkRPNext;

// P-11 processing (Server v2 590b6623): profile journal row v9 (Core/Server/Accounts/ProfileJournal.Processing.Server.cs)
// and the session adapter (Modules/Characters/Server/Profiles.Processing.Server.cs), run as they are over TestJournal.
// Stage 0 takes every input in one row (canonical Items: sorted product*units joined by ','); stage 1 finishes no earlier
// than Due; stage 2 refunds at any time; a closed process never settles again or reopens; cold replay equals warm, and
// replay throws on a tampered row. Checks written by Server v2, adopted here.
static class ProcessingChecks
{
	static Guid R( int i ) => new( i, 0, 0, new byte[8] );
	static KeyValuePair<string, int> I( string p, int q ) => new( p, q );
	static TestJournal Restart( TestJournal j ) { var s = new TestJournal(); foreach ( var r in j.Data ) s.Data.Add( r.Key, r.Value ); return s; }

	internal static void Run( Action<bool, string> Check )
	{
		const string prefix = "processing: ";
		void check( bool ok, string name ) => Check( ok, prefix + name );
		var disk = new TestJournal();
		disk.Data.Add( "drn_profiles/7/0.json", """{"Version":1,"Account":7,"Sequence":0,"Receipt":"00000000-0000-0000-0000-000000000000","Balance":500,"Credit":500}""" );
		var p = disk.Load( 7 );
		p = disk.TryCreditItem( p, "food.flour", 5, R( 1 ), R( 101 ) );
		p = disk.TryCreditItem( p, "food.water", 2, R( 2 ), R( 102 ) );
		check( p.Inventory["food.flour"] == 5 && p.Processes.Count == 0, "setup" );
		var reread = Restart( disk );
		check( reread.HoldsReceipt( reread.Load( 7 ), R( 1 ) ) && !reread.HoldsReceipt( reread.Load( 7 ), R( 999 ) ), "a saved receipt is known after a restart, an unused one is not" );
		
		// Start: both inputs leave in one row; process opens.
		var proc = R( 500 );
		var s1 = disk.TryStartProcess( p, [I( "food.water", 1 ), I( "food.flour", 3 )], "food.bread", 2, 1000, R( 10 ), proc );
		check( s1 is not null && s1.Inventory["food.flour"] == 2 && s1.Inventory["food.water"] == 1 && s1.Processes.ContainsKey( proc )
			&& s1.Balance == 500 && s1.Sequence == p.Sequence + 1, "start takes all inputs in one row" );
		var row = disk.Data[$"drn_profiles/7/{s1.Sequence}.json"];
		check( row.Contains( "\"Items\":\"food.flour*3,food.water*1\"" ) && row.Contains( "\"Version\":9" ), "canonical items: " + row );
		
		// Repeats and second open of the same process refused.
		check( disk.TryStartProcess( s1, [I( "food.flour", 1 )], "food.bread", 1, 1000, R( 10 ), R( 501 ) ) is null, "repeated receipt refused" );
		check( disk.TryStartProcess( s1, [I( "food.flour", 1 )], "food.bread", 1, 1000, R( 11 ), proc ) is null, "same process id refused" );
		check( disk.TryStartProcess( s1, [I( "food.flour", 3 )], "food.bread", 1, 1000, R( 12 ), R( 502 ) ) is null, "not enough inputs refused" );
		check( disk.TryStartProcess( s1, [I( "food.flour", 1 ), I( "food.flour", 1 )], "food.bread", 1, 1000, R( 13 ), R( 503 ) ) is null, "duplicate input refused" );
		check( disk.TryStartProcess( s1, [I( "food.flour", 0 )], "food.bread", 1, 1000, R( 14 ), R( 504 ) ) is null, "zero units refused" );
		
		// Finish too early refused; on time credits output once.
		check( disk.TrySettleProcess( s1, proc, true, 999, R( 20 ) ) is null, "early finish refused" );
		var cold = Restart( disk );
		var c1 = cold.Load( 7 );
		check( c1.Processes.ContainsKey( proc ) && c1.Processes[proc].Due == 1000 && c1.Inventory["food.flour"] == 2, "cold replay keeps the open process" );
		var f = disk.TrySettleProcess( s1, proc, true, 1000, R( 20 ) );
		check( f is not null && f.Inventory["food.bread"] == 2 && f.Processes.Count == 0 && f.Inventory["food.flour"] == 2, "finish gives output" );
		check( disk.TrySettleProcess( f, proc, false, 1001, R( 21 ) ) is null && disk.TrySettleProcess( f, proc, true, 1001, R( 22 ) ) is null, "closed process cannot settle again" );
		check( disk.TryStartProcess( f, [I( "food.flour", 1 )], "food.bread", 1, 2000, R( 23 ), proc ) is null, "finished process id cannot reopen" );
		
		// Refund path.
		var proc2 = R( 600 );
		var s2 = disk.TryStartProcess( f, [I( "food.flour", 2 )], "food.dough", 1, 5000, R( 30 ), proc2 );
		check( s2 is not null && !s2.Inventory.ContainsKey( "food.flour" ), "last flour used" );
		var rf = disk.TrySettleProcess( s2, proc2, false, 10, R( 31 ) );
		check( rf is not null && rf.Inventory["food.flour"] == 2 && !rf.Inventory.ContainsKey( "food.dough" ) && rf.Processes.Count == 0, "refund gives inputs back, any time" );
		
		// Cold replay of everything matches.
		var cold2 = Restart( disk );
		var c2 = cold2.Load( 7 );
		check( c2.Inventory["food.flour"] == 2 && c2.Inventory["food.bread"] == 2 && c2.Inventory["food.water"] == 1 && c2.Processes.Count == 0
			&& c2.Sequence == rf.Sequence, "cold replay equals warm" );
		
		// Tamper: a finish row claiming more output fails replay.
		var finishPath = $"drn_profiles/7/{f.Sequence}.json";
		var bad = Restart( disk );
		bad.Data[finishPath] = bad.Data[finishPath].Replace( "\"Amount\":2", "\"Amount\":3" );
		var threw = false; try { bad.Load( 7 ); } catch ( Exception ) { threw = true; }
		check( threw, "tampered finish amount refused on replay" );
		// Tamper: a refund on a process that was already finished (rewrite refund ref to proc) fails.
		var bad2 = Restart( disk );
		var refundPath = $"drn_profiles/7/{rf.Sequence}.json";
		bad2.Data[refundPath] = bad2.Data[refundPath].Replace( proc2.ToString(), proc.ToString() );
		threw = false; try { bad2.Load( 7 ); } catch ( Exception ) { threw = true; }
		check( threw, "settle of an unopened process refused on replay" );
		// Non-canonical items spelling fails.
		var bad3 = Restart( disk );
		var startPath = $"drn_profiles/7/{s1.Sequence}.json";
		bad3.Data[startPath] = bad3.Data[startPath].Replace( "food.flour*3,food.water*1", "food.water*1,food.flour*3" );
		threw = false; try { bad3.Load( 7 ); } catch ( Exception ) { threw = true; }
		check( threw, "non-canonical items refused" );
		// Legacy v1 row with Stage field refused.
		var bad4 = Restart( disk );
		bad4.Data["drn_profiles/7/0.json"] = bad4.Data["drn_profiles/7/0.json"].Replace( "\"Credit\":500", "\"Credit\":500,\"Stage\":0" );
		threw = false; try { bad4.Load( 7 ); } catch ( Exception ) { threw = true; }
		check( threw, "legacy row with processing fields refused" );
		
		// Session adapter: one ready session; equipped units are reserved.
		var store = Restart( disk );
		var profiles = new Profiles( store );
		var sid = Guid.NewGuid();
		check( profiles.Open( 7, sid, 0 ), "open session" );
		var before = profiles.Get( sid );
		var seq = profiles.TryStartProcess( sid, before, [I( "food.flour", 1 )], "food.dough", 1, 100, R( 40 ), R( 700 ) );
		check( seq == before.Sequence + 1 && profiles.Get( sid ).Processes.ContainsKey( R( 700 ) ), "adapter start" );
		var mid = profiles.Get( sid );
		check( profiles.TrySettleProcess( sid, mid, R( 701 ), true, 100, R( 41 ) ) == 0, "adapter refuses unknown process" );
		check( profiles.TrySettleProcess( sid, mid, R( 700 ), true, 100, R( 41 ) ) == mid.Sequence + 1 && profiles.Get( sid ).Inventory["food.dough"] == 1, "adapter finish" );
		check( profiles.TrySettleProcess( sid, before, R( 700 ), true, 100, R( 42 ) ) == 0, "stale before refused" );
	}
}
