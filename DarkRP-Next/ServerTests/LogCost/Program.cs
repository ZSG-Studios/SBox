using System.Diagnostics;
using System.Text;
using System.Text.Json;
using DarkRPNext;

var fileCount = args.Length > 0 && int.TryParse( args[0], out var f ) ? Math.Clamp( f, 1, 200 ) : 8;
return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	static (double Ms, double Mb) Measure( Action work )
	{
		var bytes = GC.GetAllocatedBytesForCurrentThread();
		var watch = Stopwatch.StartNew();
		work();
		return (watch.Elapsed.TotalMilliseconds, (GC.GetAllocatedBytesForCurrentThread() - bytes) / 1048576.0);
	}

	const int players = 64;
	var now = new DateTimeOffset( 2026, 12, 23, 12, 0, 0, TimeSpan.Zero );
	var queue = new DrnLogQueue( () => now );
	// A mix in the shape the hooks write: chat, building tools, money, combat.
	void Add( int i )
	{
		var actor = 76561198000000000L + i % players;
		var name = "Player " + i % players;
		switch ( i % 4 )
		{
			case 0: queue.Add( DrnLogCategory.Chat, "local", actor, name, 0, "", "1234 -5678 90", "anyone selling a car near the bank? paying cash" ); break;
			case 1: queue.Add( DrnLogCategory.Building, "tool", actor, name, 0, "", "1234 -5678 90", "Remover (attack1) on wood_crate_01 owned by Player 7 (76561198000000007)" ); break;
			case 2: queue.Add( DrnLogCategory.Money, "purchase", actor, name, 0, "", "", "food.bread amount $25 bank $10450 cash $200 receipt 0123456789abcdef0123456789abcdef" ); break;
			default: queue.Add( DrnLogCategory.Combat, "damage", actor, name, actor + 1, "Player " + (i + 1) % players, "1234 -5678 90", "57 damage in 4 hit(s) with weapon_m4a1" ); break;
		}
	}

	// One flush: 2 seconds of a busy server, taken as 2 entries per player.
	var files = new MemoryLogFiles();
	var store = new DrnLogStore( files, () => now );
	for ( var i = 0; i < 2000; i++ ) { Add( i ); if ( i % 128 == 127 ) { store.Append( queue.Take() ); now = now.AddSeconds( 2 ); } }
	store.Append( queue.Take() );
	var perEntry = files.Files.Values.Sum( Encoding.UTF8.GetByteCount ) / 2000.0;
	Check( perEntry is > 100 and < 600, $"a typical entry stays between 100 and 600 bytes, was {perEntry:0}" );
	for ( var i = 0; i < 128; i++ ) Add( i );
	var take = Measure( () => store.Append( queue.Take() ) );
	Console.WriteLine( $"entry {perEntry:0} bytes; serialising and appending 128 entries {take.Ms:0.00} ms (worker thread)" );

	// Main thread: queueing, and the damage tally with every player hitting another ten times a second.
	now = now.AddMinutes( 1 );
	var add = Measure( () => { for ( var i = 0; i < 100_000; i++ ) { if ( i % 128 == 0 ) { now = now.AddSeconds( 2 ); queue.Take(); } Add( i ); } } );
	var tally = new DrnDamageTally( () => now );
	var hit = Measure( () => { for ( var i = 0; i < 100_000; i++ ) tally.Hit( i % players + 1, "a", (i + 1) % players + 1, "b", "weapon_m4a1", 9, "1 2 3" ); } );
	Console.WriteLine( $"queueing one entry {add.Ms / 100:0.00} us; counting one hit {hit.Ms / 100:0.00} us (main thread)" );

	// Retention: which limit binds first with the default 500 MB.
	var policy = new DrnLogPolicy();
	foreach ( var rate in new[] { 2, 10, 64 } )
		Console.WriteLine( $"at {rate} entries/s the default {policy.MaxMegabytes} MB holds {policy.MaxMegabytes * 1048576.0 / (rate * perEntry) / 86400:0.0} days (RetentionDays {policy.RetentionDays})" );

	// The queue while the worker is busy (a long search): how long before entries are lost.
	foreach ( var rate in new[] { 10, 64, 512 } )
		Console.WriteLine( $"at {rate} entries/s the queue of {DrnLogQueue.Capacity} fills after {DrnLogQueue.Capacity / rate} s of a busy worker" );

	// Search: full files, newest first. Text that is nowhere makes it read everything.
	var folder = new MemoryLogFiles();
	var full = new StringBuilder();
	queue.Take();
	for ( var i = 0; full.Length < DrnLogStore.SegmentBytes; i++ )
	{
		now = now.AddSeconds( 1 );
		Add( i );
		foreach ( var entry in queue.Take() ) full.Append( JsonSerializer.Serialize( entry ) ).Append( '\n' );
	}
	var segment = full.ToString();
	for ( var i = 0; i < fileCount; i++ ) folder.Files[$"20261223-{i:000000}-000.jsonl"] = segment;
	var search = new DrnLogStore( folder, () => now );
	foreach ( var (label, query) in new (string, DrnLogQuery)[]
	{
		("text found nowhere", new() { Text = "zzzz" }),
		("name found nowhere", new() { Player = "nobody" }),
		("account found nowhere", new() { Player = "76561190000000000" }),
		("category not present", new() { Categories = 1 << (int)DrnLogCategory.Staff }),
		("no filter, first page", new())
	} )
	{
		DrnLogPage page = null;
		var cost = Measure( () => page = search.Search( query, DrnLogSight.Messages | DrnLogSight.Staff | DrnLogSight.Reports ) );
		Check( page.Rows.Length == (label.StartsWith( "no filter" ) ? DrnLogQuery.PageSize : 0), label + ": expected rows" );
		Console.WriteLine( $"search, {label}: {cost.Ms:0} ms, {cost.Mb:0} MB allocated over {fileCount} files" );
	}

	Console.WriteLine( $"Log cost passed {checks} checks" );
}
