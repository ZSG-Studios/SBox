// DarkRP Next 64-player building load harness (Ops & Performance). Design: Docs/Operations/LoadAndUpgrade.md.
// Drives the production spawn audit (DrnSpawnAudit: paste policy, model policy, burst budget, attribution), prop
// protection (ownership ledger, access checks, grace sweep), Sandbox's UndoSystem with Protection's undo check, at the
// server's tick rate, and reports DarkRP Next's building work per tick and per operation.
// Not run: physics, Physics Safety's guards (engine components), networking, Sandbox's own spawning and LimitsSystem.
//
//   dotnet <Load.Building.dll> --out <result.json> [--players 64] [--minutes 20] [--tickrate 50] [--seed 1]
using System.Diagnostics;
using System.Text.Json;
using DarkRPNext;
using DarkRPNext.Api;
using Sandbox;

var arg = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
for ( var i = 0; i < args.Length; i++ )
	if ( args[i].StartsWith( "--" ) ) arg[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith( "--" ) ? args[++i] : "true";
string Get( string key, string fallback ) => arg.TryGetValue( key, out var v ) ? v : fallback;
var inv = System.Globalization.CultureInfo.InvariantCulture;
var players = int.Parse( Get( "players", "64" ) );
var minutes = double.Parse( Get( "minutes", "20" ), inv );
var tickRate = int.Parse( Get( "tickrate", "50" ) );
var seed = int.Parse( Get( "seed", "1" ) );
var outPath = Get( "out", null );
// Events per player per minute, and the per-player prop cap the harness respects (Sandbox's LimitsSystem enforces it
// on a real server; see Status H2-01).
var rates = new Dictionary<string, double> { ["spawn"] = 4, ["paste"] = 0.3, ["move"] = 20, ["undo"] = 1.5, ["reconnect"] = 1.0 / 30 };
const int propCap = 50, pasteMin = 2, pasteMax = 20, burstRoots = 50, burstWindow = 5;

// The host: scene, protection, building policy, spawn audit, undo.
var scene = Game.ActiveScene = new Scene();
var protection = new PropProtection( scene );
Global.IConnectionEvents connections = protection;
Application.IsDedicatedServer = true;
RealTime.NowDouble = 1000;
const string chair = """{"Components":[{"__type":"Prop","Model":"models/chair.vmdl"}]}""";
FileSystem.Data[BuildingModelConfig.Path] = """{"Allowed":["models/chair.vmdl"]}""";
FileSystem.Data[BuildingBurstConfig.Path] = $$"""{"MaxRoots":{{burstRoots}},"WindowSeconds":{{burstWindow}}}""";
var policy = new BuildingModels( scene );
((ISceneStartup)policy).OnHostInitialize();
var host = new Connection( 1 ) { IsHost = true };
BuildingModels.ReloadCommand( host );
Global.ISpawnEvents audit = new DrnSpawnAudit( scene );
var undo = new UndoSystem( scene );
var chairModel = Model.Load( "models/chair.vmdl" );
BuildingModels.RecordRefusals();

var rng = new Random( seed );
var actors = new Connection[players];
var pawns = new Player[players];
var props = new List<GameObject>[players];
var online = new bool[players];
long AccountOf( int p ) => 76561190000000000L + p + 1;
void Join( int p )
{
	var actor = new Connection( AccountOf( p ) );
	Connection.All.Add( actor );
	connections.OnPlayerJoined( new PlayerData { Owner = actor } );
	actors[p] = actor;
	pawns[p] = new Player { Owner = actor, GameObject = new GameObject { Scene = scene } };
	online[p] = true;
}
void Leave( int p )
{
	connections.OnPlayerLeft( new PlayerData { Owner = actors[p] } );
	Connection.All.Remove( actors[p] );
	online[p] = false;
}

var stats = new Dictionary<string, OpStats>();
OpStats Op( string name ) => stats.TryGetValue( name, out var s ) ? s : stats[name] = new OpStats();
var errors = new List<string>();
var clock = Stopwatch.StartNew();
var warmTick = false;
var tickOps = new List<string>();   // what ran in the current tick
T Timed<T>( string name, Func<T> work, Func<T, bool> ok )
{
	var alloc = GC.GetAllocatedBytesForCurrentThread();
	var t0 = clock.Elapsed.TotalMilliseconds;
	T result = default;
	var good = false;
	try { result = work(); good = ok( result ); }
	catch ( Exception e ) { errors.Add( $"{name}: {e.GetType().Name}: {e.Message}" ); }
	tickOps.Add( $"{name} {clock.Elapsed.TotalMilliseconds - t0:F1}" );
	var op = Op( name );
	if ( op.Count == 0 ) warmTick = true;   // first call of this operation: includes JIT compilation
	op.Add( clock.Elapsed.TotalMilliseconds - t0, GC.GetAllocatedBytesForCurrentThread() - alloc, good );
	return result;
}

// One spawn through the audit, as Sandbox's spawner raises it: OnSpawn (paste policy, burst probe), create, OnPostSpawn.
int SpawnRoots( int p, ISpawner spawner, int count )
{
	Player.Current = pawns[p];
	var pre = new Global.ISpawnEvents.SpawnData { Spawner = spawner, Player = actors[p] };
	audit.OnSpawn( pre );
	if ( pre.Cancelled ) return 0;
	var created = new List<GameObject>();
	for ( var i = 0; i < count; i++ )
	{
		var go = new GameObject( scene, true ) { WorldTransform = Transform.Zero };
		go.SetParent( scene );
		go.Components.Add( new Prop { GameObject = go, Model = chairModel } );
		created.Add( go );
	}
	audit.OnPostSpawn( new Global.ISpawnEvents.PostSpawnData { Player = actors[p], Objects = created } );
	var kept = created.Where( go => !go.IsDestroyed ).ToList();
	if ( kept.Count > 0 )
	{
		var entry = undo.For( AccountOf( p ) ).Create();
		foreach ( var go in kept ) { entry.Add( go ); props[p].Add( go ); }
	}
	return kept.Count;
}

// Event queue.
var queue = new PriorityQueue<(long Tick, int Player, string Action), long>();
var totalTicks = (long)(minutes * 60 * tickRate);
void Schedule( long now, int p, string action )
{
	var perTick = rates[action] / 60.0 / tickRate;
	var due = now + 1 + (long)(-Math.Log( 1 - rng.NextDouble() ) / perTick);
	if ( due < totalTicks ) queue.Enqueue( (due, p, action), due );
}
for ( var p = 0; p < players; p++ ) { props[p] = new(); Join( p ); foreach ( var a in rates.Keys ) Schedule( 0, p, a ); }

var tickCosts = new List<double>( (int)totalTicks );
var warmTicks = new HashSet<int>();
var slowTicks = new List<object>();   // over-budget steady ticks: what ran in them, and the GC count then   // ticks holding the first call of some operation (JIT), reported apart
var propsOverTime = new List<object>();
long tick = 0, refusedSpawns = 0, refusedMoves = 0;
var segment = totalTicks / 10;
while ( tick < totalTicks )
{
	RealTime.NowDouble = 1000 + (double)tick / tickRate;
	var t0 = clock.Elapsed.TotalMilliseconds;
	warmTick = false;
	// Every host update: Protection's sweep listener (it acts once per second: grace expiry, cleanup).
	Timed( "sweep", () => { protection.Tick?.Invoke(); return true; }, r => r );
	while ( queue.Count > 0 && queue.Peek().Tick == tick )
	{
		var ev = queue.Dequeue();
		var p = ev.Player;
		if ( ev.Action == "rejoin" ) { Timed( "rejoin", () => { Join( p ); return true; }, r => r ); continue; }
		if ( !online[p] ) { Schedule( tick, p, ev.Action ); continue; }
		props[p].RemoveAll( go => go.IsDestroyed );
		switch ( ev.Action )
		{
			case "spawn":
				if ( props[p].Count >= propCap ) break;
				if ( Timed( "spawn", () => SpawnRoots( p, new PropSpawner(), 1 ), n => n == 1 ) == 0 ) refusedSpawns++;
				break;
			case "paste":
			{
				var size = Math.Min( rng.Next( pasteMin, pasteMax + 1 ), propCap - props[p].Count );
				if ( size <= 0 ) break;
				var json = "[" + string.Join( ",", Enumerable.Repeat( chair, size ) ) + "]";
				if ( Timed( "paste", () => SpawnRoots( p, new DuplicatorSpawner( json ), size ), n => n == size ) == 0 ) refusedSpawns++;
				break;
			}
			case "move":
			{
				// Physgun grab: the access check on the grabbed prop. Mostly the player's own; 10% someone else's.
				GameObject target = null;
				if ( rng.NextDouble() < 0.1 ) { var q = rng.Next( players ); if ( props[q].Count > 0 ) target = props[q][rng.Next( props[q].Count )]; }
				else if ( props[p].Count > 0 ) target = props[p][rng.Next( props[p].Count )];
				if ( target is null || target.IsDestroyed ) break;
				if ( !Timed( "move", () => Rp.Props.Can( actors[p], target, PropAction.Edit ), r => r ) ) refusedMoves++;
				break;
			}
			case "undo":
				if ( props[p].Count == 0 ) break;
				Timed( "undo", () => { undo.For( AccountOf( p ) ).Undo(); return true; }, r => r );
				break;
			case "reconnect":
				Timed( "leave", () => { Leave( p ); return true; }, r => r );
				var back = tick + 5 * tickRate;   // back within the disconnect grace
				if ( back < totalTicks ) queue.Enqueue( (back, p, "rejoin"), back );
				break;
		}
		Schedule( tick, p, ev.Action );
	}
	tickCosts.Add( clock.Elapsed.TotalMilliseconds - t0 );
	if ( warmTick ) warmTicks.Add( tickCosts.Count - 1 );
	else if ( tickCosts[^1] > 1000.0 / tickRate ) slowTicks.Add( new { tick, ms = Math.Round( tickCosts[^1], 3 ), gen0 = GC.CollectionCount( 0 ), gen2 = GC.CollectionCount( 2 ), ops = tickOps.ToList() } );
	tickOps.Clear();
	if ( segment > 0 && (tick + 1) % segment == 0 )
	{
		var live = props.Sum( l => l.Count( go => !go.IsDestroyed ) );
		var tracked = protection.TrackedObjects().Count();
		var recent = tickCosts.Skip( tickCosts.Count - (int)segment ).OrderBy( x => x ).ToList();
		propsOverTime.Add( new { minute = Math.Round( (tick + 1.0) / tickRate / 60, 1 ), liveProps = live, tracked, tickP99Ms = Math.Round( recent[(int)(recent.Count * 0.99)], 3 ), tickMaxMs = Math.Round( recent[^1], 3 ) } );
		Console.WriteLine( $"  minute {(tick + 1.0) / tickRate / 60,5:F1}  props {live,5}  tracked {tracked,5}  tick p99 {recent[(int)(recent.Count * 0.99)]:F3} max {recent[^1]:F3} ms" );
	}
	tick++;
}

var steady = tickCosts.Where( ( _, i ) => !warmTicks.Contains( i ) ).ToList();
var sorted = steady.OrderBy( x => x ).ToList();
var warmMax = warmTicks.Count == 0 ? 0 : warmTicks.Max( i => tickCosts[i] );
double Pct( double q ) => sorted.Count == 0 ? 0 : sorted[Math.Min( sorted.Count - 1, (int)Math.Ceiling( q / 100 * sorted.Count ) - 1 )];
var refusals = BuildingModels.Refusals.GroupBy( r => r.Reason.ToString() ).ToDictionary( g => g.Key, g => g.Count() );
var result = new Dictionary<string, object>
{
	["format"] = "drn-ops-load/1",
	["lane"] = "building",
	["capturedUtc"] = DateTime.UtcNow.ToString( "u" ),
	["machine"] = new { Environment.ProcessorCount, os = Environment.OSVersion.VersionString, runtime = Environment.Version.ToString() },
	["workload"] = new { players, minutes, tickRate, seed, ratesPerPlayerMinute = rates, propCap, pasteMin, pasteMax, burstRoots, burstWindow },
	["simulatedTicks"] = totalTicks,
	["tickMs"] = new
	{
		average = Math.Round( tickCosts.Average(), 4 ), p50 = Math.Round( Pct( 50 ), 3 ), p99 = Math.Round( Pct( 99 ), 3 ), p999 = Math.Round( Pct( 99.9 ), 3 ), max = Math.Round( sorted[^1], 3 ),
		over20ms = steady.Count( x => x > 1000.0 / tickRate ), budgetTickMs = 1000.0 / tickRate,
		warmUpTicks = warmTicks.Count, warmUpMaxMs = Math.Round( warmMax, 3 ),
		note = "every tick runs Protection's sweep listener, so every tick counts; the ticks holding the first call of each operation (JIT compilation) are left out of p50/p99/max and reported as warmUp"
	},
	["operations"] = stats.ToDictionary( k => k.Key, k => k.Value.Summary() ),
	["growth"] = propsOverTime,
	["slowTicks"] = slowTicks.Take( 40 ).ToList(),
	["refusedSpawns"] = refusedSpawns,
	["refusedMoves"] = refusedMoves,
	["refusalReasons"] = refusals,
	["finalProps"] = props.Sum( l => l.Count( go => !go.IsDestroyed ) ),
	["gc"] = new { gen0 = GC.CollectionCount( 0 ), gen1 = GC.CollectionCount( 1 ), gen2 = GC.CollectionCount( 2 ), pauseMs = Math.Round( GC.GetTotalPauseDuration().TotalMilliseconds, 1 ) },
	["wallSeconds"] = Math.Round( clock.Elapsed.TotalSeconds, 1 ),
	["errors"] = errors.Take( 50 ).ToList(),
	["errorCount"] = errors.Count,
	["limits"] = "Not a substitute for the real 64-client run. Engine-free: QA's Protection doubles stand in for the scene and objects; no physics, so Physics Safety's guards (ghosting, throw limits, unfrozen caps, lag guard) are not run; Sandbox's own spawn path, LimitsSystem and networking are not run; one thread.",
};
var text = JsonSerializer.Serialize( result, new JsonSerializerOptions { WriteIndented = true } );
if ( outPath is not null ) File.WriteAllText( outPath, text );
Console.WriteLine( $"ticks {totalTicks:N0}: avg {tickCosts.Average():F4} p50 {Pct( 50 ):F3} p99 {Pct( 99 ):F3} max {sorted[^1]:F3} ms; over {1000.0 / tickRate} ms: {steady.Count( x => x > 1000.0 / tickRate )}; warm-up (first calls, JIT) {warmTicks.Count} ticks, max {warmMax:F1} ms" );
foreach ( var (name, s) in stats.OrderBy( x => x.Key ) ) Console.WriteLine( $"  {name,-10} {s.Line()}" );
Console.WriteLine( $"refused spawns {refusedSpawns} ({string.Join( ", ", refusals.Select( r => $"{r.Key} {r.Value}" ) )}); refused moves {refusedMoves}; props at end {result["finalProps"]}; errors {errors.Count}; wall {clock.Elapsed.TotalSeconds:F1} s" );
Console.WriteLine( $"gc: gen0 {GC.CollectionCount( 0 )} gen1 {GC.CollectionCount( 1 )} gen2 {GC.CollectionCount( 2 )}, total pause {GC.GetTotalPauseDuration().TotalMilliseconds:F1} ms" );
Console.WriteLine( "limits: DarkRP Next building code only, offline; no engine, physics (no Physics Safety guards), network or real clients. Not a substitute for the real 64-client run." );
return errors.Count == 0 ? 0 : 2;

sealed class OpStats
{
	readonly List<double> ms = new();
	long bytes; int ok, refused;
	internal int Count => ms.Count;
	internal void Add( double elapsed, long b, bool success ) { ms.Add( elapsed ); bytes += b; if ( success ) ok++; else refused++; }
	// The first call includes JIT compilation: reported as firstMs, left out of the percentiles and max.
	IEnumerable<double> Steady => ms.Count > 1 ? ms.Skip( 1 ) : ms;
	double Max => Steady.DefaultIfEmpty( 0 ).Max();
	double P( double q ) { if ( ms.Count == 0 ) return 0; var s = Steady.OrderBy( x => x ).ToList(); return s[Math.Min( s.Count - 1, (int)Math.Ceiling( q / 100 * s.Count ) - 1 )]; }
	internal object Summary() => new
	{
		count = ms.Count, ok, refused,
		medianMs = Math.Round( P( 50 ), 4 ), p95Ms = Math.Round( P( 95 ), 4 ), p99Ms = Math.Round( P( 99 ), 4 ), maxMs = Math.Round( Max, 4 ), firstMs = Math.Round( ms.DefaultIfEmpty( 0 ).First(), 3 ),
		allocKiBPerOp = ms.Count == 0 ? 0 : Math.Round( bytes / 1024.0 / ms.Count, 2 ),
	};
	internal string Line() => $"n {ms.Count,7} ok {ok,7} refused {refused,6}  median {P( 50 ),8:F4}  p99 {P( 99 ),8:F4}  max {Max,8:F3} ms  first {ms.DefaultIfEmpty( 0 ).First(),7:F1} ms";
}
