// DarkRP Next 64-player economy load harness (Ops & Performance). Design: Docs/Operations/LoadAndUpgrade.md.
// Drives the production Profiles service and LocalStore journal over a real data folder, simulating ticks at the
// server's tick rate, and reports DarkRP Next's server work per tick and per operation. No engine, physics or network.
//
//   dotnet run --project Tools/Ops/Load/Economy -c Release -- --data <empty folder> --out <result.json>
//     [--players 64] [--minutes 120] [--tickrate 50] [--seed 1] [--workload <json>] [--no-restart] [--trace-ticks]
//   ... -- --verify --data <existing folder> [--out <json>]   cold-open every account found and report (rehearsals)
//   ... --pace 1                                                 real time (for live-backup tests; 0 = as fast as possible)
//   ... -- --continue --data <existing folder> ...             keep writing to data an earlier run (or build) left
using System.Diagnostics;
using System.Text.Json;
using DarkRPNext;

var arg = ParseArgs( args );
string Get( string key, string fallback = null ) => arg.TryGetValue( key, out var v ) ? v : fallback;
var dataRoot = Get( "data" ) ?? Fail( "--data <folder> is required" );
dataRoot = Path.GetFullPath( dataRoot );
var outPath = Get( "out" );
FileSystem.Data = new DiskData( dataRoot );

if ( arg.ContainsKey( "verify" ) ) return Verify();

if ( !arg.ContainsKey( "continue" ) && Directory.Exists( dataRoot ) && Directory.EnumerateFileSystemEntries( dataRoot ).Any() )
	Fail( $"--data must be a new or empty folder (or pass --continue to keep writing to existing data): {dataRoot}" );
Directory.CreateDirectory( dataRoot );

var w = Workload.Load( Get( "workload" ) );
w.Players = int.Parse( Get( "players", w.Players.ToString() ) );
w.Minutes = double.Parse( Get( "minutes", w.Minutes.ToString( System.Globalization.CultureInfo.InvariantCulture ) ), System.Globalization.CultureInfo.InvariantCulture );
w.TickRate = int.Parse( Get( "tickrate", w.TickRate.ToString() ) );
w.Seed = int.Parse( Get( "seed", w.Seed.ToString() ) );
if ( arg.ContainsKey( "no-restart" ) ) w.RestartAtFraction = 0;
var pace = double.Parse( Get( "pace", "0" ), System.Globalization.CultureInfo.InvariantCulture );   // simulated seconds per wall second; 0 = as fast as possible

var rng = new Random( w.Seed );
var store = new LocalStore();
var profiles = new Profiles( store );
var sessions = new Guid[w.Players];
IBankLedger ledger = profiles;
long AccountOf( int p ) => 76561190000000000L + p + 1;   // fictional SteamID-shaped accounts
var stats = new Dictionary<string, OpStats>();
OpStats Op( string name ) => stats.TryGetValue( name, out var s ) ? s : stats[name] = new OpStats();
var errors = new List<string>();
var clock = Stopwatch.StartNew();
long transfers = 0;
// Optional diagnostics. Keep first calls in the measured distribution. Stream lifetimes can overlap GC pauses.
var traceTicks = arg.ContainsKey( "trace-ticks" );
OperationSample slowest = default;

T Timed<T>( string name, Func<T> work, Func<T, bool> ok )
{
	var reads = FileSystem.Data.Reads; var listings = FileSystem.Data.Listings;
	var alloc = GC.GetAllocatedBytesForCurrentThread();
	var disk = (DiskData)FileSystem.Data; disk.FirstWriteOpenMs = -1; disk.LastWriteCloseMs = -1;
	var listMs0 = disk.ListingMs; var writeMs0 = disk.WriteMs; var probes0 = disk.Probes; var probeMs0 = disk.ProbeMs;
	var readMs0 = disk.ReadMs; var gc0 = GC.GetTotalPauseDuration().TotalMilliseconds;
	var t0 = clock.Elapsed.TotalMilliseconds;
	T result = default;
	try { result = work(); }
	catch ( Exception e ) { errors.Add( $"{name}: {e.GetType().Name}: {e.Message}" ); }
	var ms = clock.Elapsed.TotalMilliseconds - t0;
	var allocated = GC.GetAllocatedBytesForCurrentThread() - alloc;
	if ( traceTicks && ms > slowest.Ms )
		slowest = new OperationSample( name, !stats.ContainsKey( name ), ms, allocated,
			GC.GetTotalPauseDuration().TotalMilliseconds - gc0, disk.WriteMs - writeMs0,
			disk.ReadMs - readMs0, disk.ListingMs - listMs0, disk.ProbeMs - probeMs0 );
	Op( name ).Add( ms, FileSystem.Data.Reads - reads, allocated, result is not null && ok( result ) );
	Op( name ).Listings += FileSystem.Data.Listings - listings;
	Op( name ).ListingMs += disk.ListingMs - listMs0; Op( name ).WriteMs += disk.WriteMs - writeMs0;
	Op( name ).Probes += disk.Probes - probes0; Op( name ).ProbeMs += disk.ProbeMs - probeMs0;
	Op( name ).ReadMs += disk.ReadMs - readMs0; Op( name ).GcMs += GC.GetTotalPauseDuration().TotalMilliseconds - gc0;
	if ( disk.FirstWriteOpenMs >= 0 && disk.LastWriteCloseMs >= disk.FirstWriteOpenMs ) Op( name ).WriteSpan( disk.LastWriteCloseMs - disk.FirstWriteOpenMs );
	return result;
}

void OpenAll( string opName )
{
	for ( var p = 0; p < w.Players; p++ )
	{
		var id = Guid.NewGuid();
		if ( Timed( opName, () => profiles.Open( AccountOf( p ), id, w.StartingBalance ), r => r ) ) sessions[p] = id;
		else { sessions[p] = Guid.Empty; errors.Add( $"{opName}: player {p} not opened" ); }
	}
}

var layouts = new DrnRevisionStore( "drn_layouts", "DRN1", ".layout" );
var equipment = new DrnRevisionStore( "drn_equipment", "DRE1", ".equipment" );
bool Save( DrnRevisionStore saves, long account, int length ) =>
	saves.TryRead( account, out var revision, out _ ) && saves.TryCommit( account, revision, new string( (char)('a' + rng.Next( 26 )), length ), out _ );

// Event queue: (due tick, player, action). Player -1 is a server-wide event.
var queue = new PriorityQueue<(long Tick, int Player, string Action), long>();
var totalTicks = (long)(w.Minutes * 60 * w.TickRate);
long Next( double perMinute ) => perMinute <= 0 ? long.MaxValue : Math.Max( 1, (long)(-Math.Log( 1 - rng.NextDouble() ) / perMinute * 60 * w.TickRate) );
void Schedule( long now, int player, string action, double perMinute )
{
	var due = Next( perMinute );
	if ( due != long.MaxValue && now + due < totalTicks ) queue.Enqueue( (now + due, player, action), now + due );
}

var setupStart = clock.Elapsed.TotalMilliseconds;
OpenAll( arg.ContainsKey( "continue" ) ? "open-existing" : "open-new" );
var setupMs = clock.Elapsed.TotalMilliseconds - setupStart;
for ( var p = 0; p < w.Players; p++ )
	foreach ( var (action, rate) in w.Rates ) Schedule( 0, p, action, rate );
var salaryTicks = (long)(w.SalarySeconds * w.TickRate);
for ( var t = salaryTicks; t < totalTicks; t += salaryTicks ) queue.Enqueue( (t, -1, "salary"), t );
var restartTick = w.RestartAtFraction > 0 ? (long)(totalTicks * w.RestartAtFraction) : -1;
if ( restartTick > 0 ) queue.Enqueue( (restartTick, -1, "restart"), restartTick );
var segments = Math.Max( 1, w.GrowthSegments );
for ( var s = 1; s <= segments; s++ ) { var t = totalTicks * s / segments - 1; queue.Enqueue( (t, -1, "segment"), t ); }

var tickCosts = new List<double>();   // only ticks with DarkRP Next work; idle ticks cost 0
var growth = new List<object>();
var segmentPayments = new List<double>();
double restartMs = double.NaN;
var products = new[] { "drn.coffee", "drn.water", "drn.bread", "drn.apple", "drn.medkit", "drn.notebook" };

long currentTick = -1; double tickStart = 0;
var slowTicks = new List<TickSample>();
TickSample worst = default;
long tickAlloc = 0;
double tickGc = 0;
void CloseTick()
{
	if ( currentTick < 0 ) return;
	var ms = clock.Elapsed.TotalMilliseconds - tickStart;
	if ( traceTicks && (ms > worst.Ms || ms > 1000.0 / w.TickRate) )
	{
		var sample = new TickSample( currentTick, ms, GC.GetAllocatedBytesForCurrentThread() - tickAlloc,
			GC.GetTotalPauseDuration().TotalMilliseconds - tickGc, slowest );
		if ( ms > worst.Ms ) worst = sample;
		if ( ms > 1000.0 / w.TickRate && slowTicks.Count < 64 ) slowTicks.Add( sample );
	}
	tickCosts.Add( ms );
}

while ( queue.TryDequeue( out var ev, out _ ) )
{
	if ( ev.Tick != currentTick )
	{
		CloseTick();
		if ( pace > 0 ) { var due = ev.Tick * 1000.0 / w.TickRate / pace - clock.Elapsed.TotalMilliseconds; if ( due > 1 ) Thread.Sleep( (int)due ); }   // --pace: behave like a running server
		if ( traceTicks )
		{
			slowest = default;
			tickAlloc = GC.GetAllocatedBytesForCurrentThread();
			tickGc = GC.GetTotalPauseDuration().TotalMilliseconds;
		}
		currentTick = ev.Tick; tickStart = clock.Elapsed.TotalMilliseconds;
	}
	var p = ev.Player;
	switch ( ev.Action )
	{
		case "pay":
		{
			var q = rng.Next( w.Players - 1 ); if ( q >= p ) q++;
			var amount = rng.Next( 1, 51 );
			var stamped = rng.NextDouble() < w.FeeShare;
			var t0 = clock.Elapsed.TotalMilliseconds;
			if ( Timed( "pay", () => profiles.TryTransfer( sessions[p], sessions[q], amount, Guid.NewGuid(), stamped ? 1 : 0, stamped ? 1_766_000_000 + ev.Tick / w.TickRate : 0 ), r => r ) ) transfers++;
			segmentPayments.Add( clock.Elapsed.TotalMilliseconds - t0 );
			break;
		}
		case "purchase":
		{
			var product = products[rng.Next( products.Length )];
			Timed( "purchase", () => profiles.TryPurchase( sessions[p], product, rng.Next( 5, 41 ), 99, Guid.NewGuid() ), r => r );
			break;
		}
		case "pickup":
		{
			var before = profiles.Get( sessions[p] );
			var product = products[rng.Next( products.Length )];
			Timed( "pickup", () => profiles.TryCreditItem( sessions[p], before, product, rng.Next( 1, 4 ), Guid.NewGuid(), Guid.NewGuid() ), r => r > 0 );
			break;
		}
		case "withdraw":
		{
			// ATM: bank to carried cash, so players have cash to give.
			var before = profiles.Get( sessions[p] );
			if ( before is null ) { errors.Add( $"withdraw: player {p} has no ready profile" ); break; }
			var move = new CashMove( CashMoveKind.Withdraw, rng.Next( 10, 61 ), 0, Guid.NewGuid(), Guid.Empty );
			Timed( "withdraw", () => ledger.PostCash( sessions[p], before, move ), r => r is BankPostResult.Applied );
			break;
		}
		case "givecash":
		{
			// Give cash to another player: transfer intent v2, both profiles in one journal entry.
			var q = rng.Next( w.Players - 1 ); if ( q >= p ) q++;
			var from = profiles.Get( sessions[p] ); var to = profiles.Get( sessions[q] );
			if ( from is null || to is null ) { errors.Add( $"givecash: {p}->{q} has no ready profile" ); break; }
			var cash = ledger.Cash( sessions[p] ) ?? 0;
			if ( cash <= 0 ) { Op( "givecash-skipped-no-cash" ).Add( 0, 0, 0, true ); break; }
			if ( Timed( "givecash", () => ledger.GiveCash( sessions[p], from, sessions[q], to, rng.Next( 1, Math.Min( cash, 30 ) + 1 ), Guid.NewGuid() ), r => r is BankPostResult.Applied ) is BankPostResult.Applied ) transfers++;
			break;
		}
		// Hotbar layout and equipment saves go through the production two-slot revision store, as the RPCs do: read, then
		// commit over the revision read.
		case "layout-save":
			Timed( "layout-save", () => Save( layouts, AccountOf( p ), 600 ), r => r );
			break;
		case "equipment-save":
			Timed( "equipment-save", () => Save( equipment, AccountOf( p ), 300 ), r => r );
			break;
		case "delivery":
			Credit( p, "delivery", w.DeliveryPay );
			break;
		case "reconnect":
		{
			profiles.Close( AccountOf( p ), sessions[p] );
			var id = Guid.NewGuid();
			if ( Timed( "reconnect", () => profiles.Open( AccountOf( p ), id, w.StartingBalance ), r => r ) ) sessions[p] = id;
			else errors.Add( $"reconnect: player {p} not reopened" );
			break;
		}
		case "salary":
			// SalaryRotation settles at most one due salary per host update: stagger the players one tick apart.
			for ( var s = 0; s < w.Players; s++ ) if ( ev.Tick + s < totalTicks ) queue.Enqueue( (ev.Tick + s, s, "salary-one"), ev.Tick + s );
			continue;
		case "salary-one":
			Credit( p, "salary", w.SalaryAmount );
			continue;
		case "restart":
		{
			// A new process: fresh journal and session table over the same folder, then everyone rejoins.
			var t0 = clock.Elapsed.TotalMilliseconds;
			store = new LocalStore();
			profiles = new Profiles( store );
			ledger = profiles;
			OpenAll( "open-after-restart" );
			restartMs = clock.Elapsed.TotalMilliseconds - t0;
			currentTick = -1;   // a restart is reported on its own, not as a tick
			continue;
		}
		case "segment":
		{
			var sorted = segmentPayments.OrderBy( x => x ).ToList();
			growth.Add( new
			{
				minute = Math.Round( (double)ev.Tick / w.TickRate / 60, 1 ),
				transfers,
				payments = sorted.Count,
				paymentMedianMs = sorted.Count > 0 ? Math.Round( sorted[sorted.Count / 2], 3 ) : double.NaN,
				paymentP95Ms = sorted.Count > 0 ? Math.Round( sorted[Math.Min( sorted.Count - 1, (int)(sorted.Count * 0.95) )], 3 ) : double.NaN,
			} );
			Console.WriteLine( $"  {growth.Count * 100 / segments,3}%  minute {ev.Tick / w.TickRate / 60,5}  transfers {transfers,6}  payment median {(sorted.Count > 0 ? sorted[sorted.Count / 2] : double.NaN):F3} ms" );
			segmentPayments.Clear();
			continue;
		}
	}
	if ( p >= 0 && ev.Action != "salary" ) Schedule( ev.Tick, p, ev.Action, w.Rates[ev.Action] );
}
CloseTick();

void Credit( int p, string name, int amount )
{
	var before = profiles.Get( sessions[p] );
	if ( before is null ) { errors.Add( $"{name}: player {p} has no ready profile" ); return; }
	var after = before with { Balance = before.Balance + amount, Sequence = before.Sequence + 1, Receipt = Guid.NewGuid() };
	Timed( name, () => profiles.Commit( sessions[p], before, after ), r => r );
}

// Hot loop: the same payment code back to back between two players on the grown history, outside the tick loop. Separates
// the production code's own cost from how operations land in the run (spread over ticks, cold caches, a loaded machine).
object hotLoop = null;
if ( sessions.Length >= 2 && profiles.Get( sessions[0] ) is not null && profiles.Get( sessions[1] ) is not null )
{
	var hot = new List<double>(); var hotReads = FileSystem.Data.Reads;
	for ( var i = 0; i < 200; i++ )
	{
		var t0 = clock.Elapsed.TotalMilliseconds;
		var okHot = i % 2 == 0 ? profiles.TryTransfer( sessions[0], sessions[1], 1, Guid.NewGuid() ) : profiles.TryTransfer( sessions[1], sessions[0], 1, Guid.NewGuid() );
		hot.Add( clock.Elapsed.TotalMilliseconds - t0 );
		if ( !okHot ) { errors.Add( "hot loop: payment refused" ); break; }
	}
	hot.Sort();
	hotLoop = new { payments = hot.Count, medianMs = Math.Round( hot[hot.Count / 2], 3 ), p99Ms = Math.Round( hot[Math.Min( hot.Count - 1, (int)(hot.Count * 0.99) )], 3 ), readsPerPayment = Math.Round( (double)(FileSystem.Data.Reads - hotReads) / hot.Count, 1 ) };
	Console.WriteLine( $"hot loop: {hot.Count} back-to-back payments, median {hot[hot.Count / 2]:F3} ms, p99 {hot[Math.Min( hot.Count - 1, (int)(hot.Count * 0.99) )]:F3} ms" );
}

// Rolling journal verifier (D-78, 4c48a3c on): GameManager re-reads verified rows (and, from facf3ac7, lists one folder)
// on the dedicated host's roleplay ticks. Found by reflection so older commits still build. Measured apart, after the run, over
// one simulated minute of ticks on the grown history: its cost adds to every tick, idle or not.
object verifier = null;
var verifyMethod = typeof( Profiles ).GetMethod( "VerifyJournalRolling", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public );
if ( verifyMethod is not null )
{
	// 4c48a3c: 32 rows every tick. From 24d0e778: 200 rows a second (credit, at most 16 a tick); from facf3ac7 also one
	// folder listing a second (VerifyJournalListing). Detected by which methods exist (GameManager is not compiled here).
	var listMethod = typeof( Profiles ).GetMethod( "VerifyJournalListing", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public );
	var paced = Environment.GetEnvironmentVariable( "DRN_VERIFIER_PER_TICK" ) is not { Length: > 0 } && (listMethod is not null || Array.IndexOf( args, "--verifier-paced" ) >= 0);
	var rowsPerSecond = paced ? 200.0 : 32.0 * w.TickRate;
	// Folder listings a second: 1 in facf3ac7, 4 from a885dbe0 (GameManager, not compiled here). --listings-per-second N.
	var listArg = Array.IndexOf( args, "--listings-per-second" );
	var listingsWanted = listArg >= 0 && listArg + 1 < args.Length ? int.Parse( args[listArg + 1] ) : 4;
	var listEvery = Math.Max( 1, w.TickRate / Math.Max( 1, listingsWanted ) );
	var vMs = new List<double>(); var vReads = 0L; var vListings = 0L; var intact = true; var credit = 0.0;
	var verifyTicks = 60 * w.TickRate;
	for ( var i = 0; i < verifyTicks; i++ )
	{
		credit = Math.Min( paced ? 16 : 32, credit + rowsPerSecond / w.TickRate );
		var budget = (int)credit; credit -= budget;
		var listing = listMethod is not null && i % listEvery == 0;
		var r0 = FileSystem.Data.Reads; var l0 = FileSystem.Data.Listings; var t0 = clock.Elapsed.TotalMilliseconds;
		if ( budget > 0 ) intact &= (bool)verifyMethod.Invoke( profiles, new object[] { budget } );
		if ( listing ) intact &= (bool)listMethod.Invoke( profiles, null );
		vMs.Add( clock.Elapsed.TotalMilliseconds - t0 ); vReads += FileSystem.Data.Reads - r0; vListings += FileSystem.Data.Listings - l0;
	}
	vMs.Sort();
	double V( double q ) => vMs[Math.Min( vMs.Count - 1, (int)Math.Ceiling( q / 100 * vMs.Count ) - 1 )];
	verifier = new { rowsPerSecond, listingCheck = listMethod is not null, ticks = verifyTicks, intact, readsPerTick = Math.Round( (double)vReads / verifyTicks, 1 ), listingsPerSecond = Math.Round( (double)vListings / 60, 2 ), averageMs = Math.Round( vMs.Average(), 4 ), p50Ms = Math.Round( V( 50 ), 4 ), p99Ms = Math.Round( V( 99 ), 4 ), maxMs = Math.Round( vMs[^1], 3 ) };
	Console.WriteLine( $"rolling verifier ({rowsPerSecond:F0} rows/s{(listMethod is not null ? $" + {listingsWanted} folder listings/s" : "")}, {verifyTicks} ticks): {(double)vReads / verifyTicks:F1} reads/tick, {(double)vListings / 60:F2} listings/s, avg {vMs.Average():F3} p99 {V( 99 ):F3} max {vMs[^1]:F3} ms per tick; intact {intact}" );
	if ( !intact ) errors.Add( "rolling verifier reported a changed row on untouched data" );
}

// Report.
var sortedTicks = tickCosts.OrderBy( x => x ).ToList();
double Pct( List<double> s, double q ) => s.Count == 0 ? 0 : s[Math.Min( s.Count - 1, (int)Math.Ceiling( q / 100 * s.Count ) - 1 )];
var allTickAvg = tickCosts.Sum() / Math.Max( 1, totalTicks );
var budgetTickMs = 1000.0 / w.TickRate;
var result = new Dictionary<string, object>
{
	["format"] = "drn-ops-load/1",
	["lane"] = "economy",
	["capturedUtc"] = DateTime.UtcNow.ToString( "u" ),
	["machine"] = new { Environment.ProcessorCount, os = Environment.OSVersion.VersionString, runtime = Environment.Version.ToString() },
	["workload"] = w,
	["simulatedTicks"] = totalTicks,
	["ticksWithWork"] = tickCosts.Count,
	["tickMs"] = new
	{
		averageOverAllTicks = Math.Round( allTickAvg, 4 ),
		p50 = Math.Round( Pct( sortedTicks, 50 ), 3 ), p99 = Math.Round( Pct( sortedTicks, 99 ), 3 ), max = Math.Round( sortedTicks.LastOrDefault(), 3 ),
		over20ms = tickCosts.Count( x => x > budgetTickMs ),
		budgetTickMs,
		note = "percentiles are over ticks that had DarkRP Next work; idle ticks cost 0"
	},
	["operations"] = stats.ToDictionary( k => k.Key, k => k.Value.Summary() ),
	["growth"] = growth,
	["setupOpenMs"] = Math.Round( setupMs, 1 ),
	["restartMs"] = Math.Round( restartMs, 1 ),
	["rollingVerifier"] = verifier,
	["hotLoop"] = hotLoop,
	["maxWriteSpanMs"] = Math.Round( stats.Values.Select( s => s.MaxWriteSpan ).DefaultIfEmpty( 0 ).Max(), 3 ),
	["transfers"] = transfers,
	["storage"] = new { FileSystem.Data.Reads, FileSystem.Data.Writes, FileSystem.Data.Listings, FileSystem.Data.BytesWritten, files = Directory.EnumerateFiles( dataRoot, "*", SearchOption.AllDirectories ).Count(), dataRoot = Shown( dataRoot ) },
	["wallSeconds"] = Math.Round( clock.Elapsed.TotalSeconds, 1 ),
	["errors"] = errors.Take( 50 ).ToList(),
	["errorCount"] = errors.Count,
	["limits"] = "Not a substitute for the real 64-client run. Engine-free: no scene, physics, networking or RPC layer; one thread stands in for the main thread; local disk, not s&box FileSystem.Data.",
};
if ( traceTicks ) result["tickTrace"] = new { worst, first64OverBudget = slowTicks };
var json = JsonSerializer.Serialize( result, new JsonSerializerOptions { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals } );
if ( outPath is not null ) File.WriteAllText( outPath, json );
Console.WriteLine( $"ticks with work {tickCosts.Count:N0}/{totalTicks:N0}; tick p50 {Pct( sortedTicks, 50 ):F3} p99 {Pct( sortedTicks, 99 ):F3} max {sortedTicks.LastOrDefault():F3} ms; over {budgetTickMs} ms: {tickCosts.Count( x => x > budgetTickMs )}" );
foreach ( var (name, s) in stats.OrderBy( x => x.Key ) ) Console.WriteLine( $"  {name,-20} {s.Line()}" );
Console.WriteLine( $"restart {restartMs:F1} ms; transfers {transfers}; errors {errors.Count}; wall {clock.Elapsed.TotalSeconds:F1} s" );
Console.WriteLine( $"longest write span (first file opened to last closed, one operation): {stats.Values.Select( s => s.MaxWriteSpan ).DefaultIfEmpty( 0 ).Max():F1} ms" );
{
	var d = (DiskData)FileSystem.Data;
	Console.WriteLine( $"reads, whole run: {d.Reads} reads, {d.ReadMs:F0} ms in all, of which {d.ReadOpenMs:F0} ms opening files (an on-access scanner shows up here)" );
}
Console.WriteLine( "limits: DarkRP Next economy code only, offline; no engine, physics, network or real clients. Not a substitute for the real 64-client run." );
return errors.Count == 0 ? 0 : 2;

int Verify()
{
	// Cold-open every account in an existing data folder with this build's code (a new process's first joins).
	var accounts = Directory.Exists( Path.Combine( dataRoot, "drn_profiles" ) )
		? Directory.EnumerateDirectories( Path.Combine( dataRoot, "drn_profiles" ) ).Select( d => long.TryParse( Path.GetFileName( d ), out var a ) ? a : 0 ).Where( a => a > 0 ).ToArray()
		: [];
	var journal = new Profiles( new LocalStore() );
	var opened = 0; var failures = new List<string>();
	var sw = Stopwatch.StartNew();
	foreach ( var account in accounts )
	{
		try { if ( journal.Open( account, Guid.NewGuid(), 0 ) ) opened++; else failures.Add( $"{account}: refused" ); }
		catch ( Exception e ) { failures.Add( $"{account}: {e.GetType().Name}: {e.Message}" ); }
	}
	var report = new { format = "drn-ops-load-verify/1", accounts = accounts.Length, opened, ms = Math.Round( sw.Elapsed.TotalMilliseconds, 1 ), failures = failures.Take( 50 ).ToList(), failureCount = failures.Count, dataRoot = Shown( dataRoot ) };
	var text = JsonSerializer.Serialize( report, new JsonSerializerOptions { WriteIndented = true } );
	if ( outPath is not null ) File.WriteAllText( outPath, text );
	Console.WriteLine( $"verify: {opened}/{accounts.Length} accounts opened in {sw.Elapsed.TotalMilliseconds:F0} ms; {failures.Count} failures" );
	foreach ( var f in failures.Take( 10 ) ) Console.WriteLine( "  " + f );
	return failures.Count == 0 && accounts.Length > 0 ? 0 : 1;
}

// Evidence files are committed: start paths at .data_drn or %TEMP%, never the user's profile path.
static string Shown( string path )
{
	var at = path.IndexOf( ".data_drn", StringComparison.OrdinalIgnoreCase );
	return at >= 0 ? path[at..] : path.Replace( Path.GetTempPath().TrimEnd( Path.DirectorySeparatorChar ), "%TEMP%", StringComparison.OrdinalIgnoreCase );
}

static Dictionary<string, string> ParseArgs( string[] a )
{
	var d = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
	for ( var i = 0; i < a.Length; i++ )
	{
		if ( !a[i].StartsWith( "--" ) ) continue;
		var key = a[i][2..];
		d[key] = i + 1 < a.Length && !a[i + 1].StartsWith( "--" ) ? a[++i] : "true";
	}
	return d;
}

static string Fail( string message ) { Console.Error.WriteLine( "LOAD FAILED: " + message ); Environment.Exit( 1 ); return null; }

sealed class Workload
{
	public int Players { get; set; } = 64;
	public double Minutes { get; set; } = 120;
	public int TickRate { get; set; } = 50;
	public int Seed { get; set; } = 1;
	public int StartingBalance { get; set; } = 500;
	/// <summary>Events per player per minute.</summary>
	public Dictionary<string, double> Rates { get; set; } = new()
	{
		["pay"] = 0.33, ["purchase"] = 0.2, ["pickup"] = 0.1, ["delivery"] = 0.25, ["reconnect"] = 1.0 / 30,
		["withdraw"] = 0.1, ["givecash"] = 0.1, ["layout-save"] = 0.25, ["equipment-save"] = 0.25,
	};
	public double FeeShare { get; set; } = 0.3;
	public int DeliveryPay { get; set; } = 75;
	public double SalarySeconds { get; set; } = 300;
	public int SalaryAmount { get; set; } = 150;
	public double RestartAtFraction { get; set; } = 0.5;
	public int GrowthSegments { get; set; } = 10;

	internal static Workload Load( string path ) => path is null ? new Workload()
		: JsonSerializer.Deserialize<Workload>( File.ReadAllText( path ) ) ?? new Workload();
}

readonly record struct OperationSample( string Name, bool FirstCall, double Ms, long ThreadAllocatedBytes,
	double GcPauseMs, double WriteStreamMs, double ReadMs, double ListingMs, double ProbeMs );
readonly record struct TickSample( long Tick, double Ms, long ThreadAllocatedBytes, double GcPauseMs, OperationSample Slowest );

sealed class OpStats
{
	private readonly List<double> ms = new();
	private long reads, bytes; private int ok, refused;
	internal long Listings;
	internal double ListingMs, WriteMs, ProbeMs, ReadMs, GcMs; internal long Probes;   // time inside directory listings and inside writes, summed   // directory listings (FindFile/FindDirectory): what step 4 of the history-cost proposal removes
	readonly List<double> spans = new();
	/// <summary>First write opened to last write closed within one operation: how long a live backup could see it half-written.</summary>
	internal void WriteSpan( double ms ) => spans.Add( ms );
	internal double MaxWriteSpan => spans.DefaultIfEmpty( 0 ).Max();
	internal void Add( double elapsed, long r, long b, bool success ) { ms.Add( elapsed ); reads += r; bytes += b; if ( success ) ok++; else refused++; }
	private double P( double q ) { var s = ms.OrderBy( x => x ).ToList(); return s.Count == 0 ? 0 : s[Math.Min( s.Count - 1, (int)Math.Ceiling( q / 100 * s.Count ) - 1 )]; }
	internal object Summary() => new
	{
		count = ms.Count, ok, refused,
		medianMs = Math.Round( P( 50 ), 3 ), p95Ms = Math.Round( P( 95 ), 3 ), p99Ms = Math.Round( P( 99 ), 3 ), maxMs = Math.Round( ms.DefaultIfEmpty( 0 ).Max(), 3 ),
		readsPerOp = ms.Count == 0 ? 0 : Math.Round( (double)reads / ms.Count, 1 ),
		allocKiBPerOp = ms.Count == 0 ? 0 : Math.Round( bytes / 1024.0 / ms.Count, 1 ),
		writeSpanMaxMs = Math.Round( MaxWriteSpan, 3 ),
		listingsPerOp = ms.Count == 0 ? 0 : Math.Round( (double)Listings / ms.Count, 1 ),
		listingMsPerOp = ms.Count == 0 ? 0 : Math.Round( ListingMs / ms.Count, 3 ),
		writeMsPerOp = ms.Count == 0 ? 0 : Math.Round( WriteMs / ms.Count, 3 ),
		probesPerOp = ms.Count == 0 ? 0 : Math.Round( (double)Probes / ms.Count, 1 ),
		probeMsPerOp = ms.Count == 0 ? 0 : Math.Round( ProbeMs / ms.Count, 3 ),
		readMsPerOp = ms.Count == 0 ? 0 : Math.Round( ReadMs / ms.Count, 3 ),
		gcPauseMsPerOp = ms.Count == 0 ? 0 : Math.Round( GcMs / ms.Count, 3 ),
		otherMsPerOp = ms.Count == 0 ? 0 : Math.Round( (ms.Sum() - ListingMs - WriteMs - ProbeMs - ReadMs - GcMs) / ms.Count, 3 ),
	};
	internal string Line() => $"n {ms.Count,6} ok {ok,6} refused {refused,5}  median {P( 50 ),8:F3}  p99 {P( 99 ),8:F3}  max {ms.DefaultIfEmpty( 0 ).Max(),8:F3} ms  reads/op {(ms.Count == 0 ? 0 : (double)reads / ms.Count),8:F1}  lists/op {(ms.Count == 0 ? 0 : (double)Listings / ms.Count),6:F1}  avg ms: list {(ms.Count == 0 ? 0 : ListingMs / ms.Count),6:F2} write {(ms.Count == 0 ? 0 : WriteMs / ms.Count),6:F2} probe {(ms.Count == 0 ? 0 : ProbeMs / ms.Count),6:F2} ({(ms.Count == 0 ? 0 : (double)Probes / ms.Count):F0}) read {(ms.Count == 0 ? 0 : ReadMs / ms.Count),6:F2} gc {(ms.Count == 0 ? 0 : GcMs / ms.Count),6:F2} other {(ms.Count == 0 ? 0 : (ms.Sum() - ListingMs - WriteMs - ProbeMs - ReadMs - GcMs) / ms.Count),6:F2}";
}
