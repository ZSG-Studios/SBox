// DarkRP Next performance probe: a run_csharp method body (sbox-cli), run in an editor play session.
// Also run on a dedicated server and a game client of a two-player run (Invoke-DrnPerfClient.ps1).
// Owner: Ops & Performance. Budgets and procedure: Docs/Operations/Performance.md. Driver: Invoke-DrnPerf.ps1.
// Starts itself in the background and returns at once (a long run_csharp call would time out); it writes
// perf-status.txt while it runs and perf-result.json (or perf-error.txt) when done, in the folder its driver writes in place of the __PERF_DIR__ token
// (.data_drn/runs/ops/perf). Run without a driver it uses %TEMP%/drn-ops/perf/.
// Reads engine statistics only. Its one action is the console command rp_help (open/close the M menu), which
// any player can run. Writes perf-result.json to the exchange directory and returns a short summary.
// Engine members it can't find are reported as "n/a" (reflection), so an engine update can't break the run.

var settings = new Dictionary<string, int> { ["warm"] = 120, ["idle"] = 600, ["menu"] = 600, ["cycles"] = 10 };
var outDir = @"__PERF_DIR__";
if ( outDir.StartsWith( "__" ) ) outDir = System.IO.Path.Combine( System.IO.Path.GetTempPath(), "drn-ops", "perf" );
System.IO.Directory.CreateDirectory( outDir );
foreach ( var old in new[] { "perf-result.json", "perf-error.txt", "perf-status.txt" } ) System.IO.File.Delete( System.IO.Path.Combine( outDir, old ) );
var cfgPath = System.IO.Path.Combine( outDir, "perf-settings.txt" );
var cancel = new CancellationTokenSource( TimeSpan.FromMinutes( 15 ) ).Token;
void Status( string s ) => System.IO.File.WriteAllText( System.IO.Path.Combine( outDir, "perf-status.txt" ), DateTime.UtcNow.ToString( "u" ) + " " + s );
if ( System.IO.File.Exists( cfgPath ) )
	foreach ( var line in System.IO.File.ReadAllLines( cfgPath ) )
	{
		var kv = line.Split( '=' );
		if ( kv.Length == 2 && int.TryParse( kv[1].Trim(), out var v ) ) settings[kv[0].Trim()] = v;
	}

var result = new Dictionary<string, object>();
var notes = new List<string>();
var scene = Game.ActiveScene;
if ( !Game.IsPlaying || !scene.IsValid() ) return "Not playing: start play mode (and rp_dev_session 1) first.";

var perfType = AppDomain.CurrentDomain.GetAssemblies().Select( a => a.GetType( "Sandbox.Diagnostics.PerformanceStats" ) ).FirstOrDefault( t => t != null );
const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
object Stat( string name ) { try { return perfType?.GetProperty( name, Any )?.GetValue( null ); } catch { return null; } }
double Num( object o ) { try { return o is null ? double.NaN : Convert.ToDouble( o ); } catch { return double.NaN; } }
object Member( object o, string name ) { if ( o is null ) return null; var t = o.GetType(); try { return (object)t.GetProperty( name, Any )?.GetValue( o ) ?? t.GetField( name, Any )?.GetValue( o ); } catch { return null; } }

// Main-thread timing categories (Update, Physics, UI, ...). Names come from the engine.
var timingsType = perfType?.GetNestedType( "Timings", Any );
List<(string Name, object Scope)> Categories()
{
	var list = new List<(string, object)>();
	try
	{
		if ( timingsType?.GetMethod( "GetMain", Any )?.Invoke( null, null ) is System.Collections.IEnumerable main )
			foreach ( var t in main ) list.Add( ((Member( t, "Name" ) ?? t)?.ToString() ?? "?", t) );
	}
	catch { }
	return list;
}
var categories = Categories();
if ( categories.Count == 0 ) notes.Add( "PerformanceStats.Timings.GetMain unavailable: no per-category timings" );

var stopwatch = System.Diagnostics.Stopwatch.StartNew();
async Task NextFrame()
{
	// Time.Now advances once per frame; Task.Delay's continuation is posted to the main thread for a later frame.
	var now = Time.Now;
	for ( var i = 0; i < 200 && Time.Now == now; i++ )
	{
		cancel.ThrowIfCancellationRequested();
		await Task.Delay( 1 );
	}
}

(int Total, Dictionary<string, int> ByRoot) PanelCounts()
{
	var by = new Dictionary<string, int>();
	var total = 0;
	foreach ( var pc in scene.GetAllComponents<PanelComponent>() )
	{
		if ( !pc.IsValid() || !pc.Active ) continue;
		var root = pc.Panel;
		var n = root is null ? 0 : 1 + root.Descendants.Count();
		total += n;
		var key = pc.GetType().Name;
		by[key] = by.TryGetValue( key, out var k ) ? k + n : n;
	}
	return (total, by);
}

bool MenuOpen() => scene.GetAllComponents<PanelComponent>().Any( c => c.IsValid() && c.Active && c.GetType().Name is "DrnMenuShell" or "CityHelp" );   // shell renamed CityHelp -> DrnMenuShell (R-11)

long MessagesSent()
{
	long sum = 0;
	foreach ( var c in Connection.All ) { var v = Num( Member( c, "MessagesSent" ) ); if ( !double.IsNaN( v ) ) sum += (long)v; }
	return sum;
}

double Pct( List<double> xs, double p )
{
	if ( xs.Count == 0 ) return double.NaN;
	var s = xs.OrderBy( x => x ).ToList();
	return s[Math.Min( s.Count - 1, (int)Math.Ceiling( p / 100.0 * s.Count ) - 1 )];
}

// A statistic the engine no longer offers is written as null, never as 0: Show-DrnPerf.ps1 fails a budgeted null.
double? Known( double x ) => double.IsNaN( x ) ? null : x;

// The vitals card is on screen. Without it the idle window measured no HUD (dead, hidden, not spawned).
bool HudDrawn() => scene.GetAllComponents<PanelComponent>().Any( c => c.GetType().Name == "DrnPlayerHud" && c.Active && c.Panel is not null
	&& c.Panel.Descendants.Any( p => p.HasClass( "card" ) && p.IsVisible && p.Box.Rect.Width > 0 && p.Box.Rect.Height > 0 ) );

async Task<Dictionary<string, object>> Window( string label, int frames )
{
	var frameMs = new List<double>();
	var alloc = new List<double>();
	var cat = categories.ToDictionary( c => c.Name, c => new List<double>() );
	double gen0 = 0, gen1 = 0, gen2 = 0, exceptions = 0;
	var msgStart = MessagesSent();
	var t0 = stopwatch.Elapsed.TotalSeconds;
	var gcStart = GC.CollectionCount( 2 );
	for ( var i = 0; i < frames; i++ )
	{
		await NextFrame();
		frameMs.Add( Num( Stat( "FrameTime" ) ) * 1000.0 );
		alloc.Add( Num( Stat( "BytesAllocated" ) ) );
		gen0 += Num( Stat( "Gen0Collections" ) );
		gen1 += Num( Stat( "Gen1Collections" ) );
		gen2 += Num( Stat( "Gen2Collections" ) );
		exceptions += Num( Stat( "Exceptions" ) );
		foreach ( var c in categories ) cat[c.Name].Add( Num( Member( c.Scope, "CurrentMs" ) ) );
	}
	var seconds = stopwatch.Elapsed.TotalSeconds - t0;
	var panels = PanelCounts();
	var w = new Dictionary<string, object>
	{
		["label"] = label,
		["frames"] = frames,
		["seconds"] = Math.Round( seconds, 2 ),
		["frameMs"] = new { avg = Math.Round( frameMs.Average(), 3 ), p50 = Math.Round( Pct( frameMs, 50 ), 3 ), p95 = Math.Round( Pct( frameMs, 95 ), 3 ), p99 = Math.Round( Pct( frameMs, 99 ), 3 ), max = Math.Round( frameMs.Max(), 3 ) },
		["allocKBPerFrame"] = new { avg = Math.Round( alloc.Where( x => !double.IsNaN( x ) ).DefaultIfEmpty( double.NaN ).Average() / 1024, 2 ), p95 = Math.Round( Pct( alloc, 95 ) / 1024, 2 ) },
		["gc"] = new { gen0 = Known( gen0 ), gen1 = Known( gen1 ), gen2 = Known( gen2 ), processGen2Delta = GC.CollectionCount( 2 ) - gcStart },
		["exceptions"] = Known( exceptions ),
		["categoriesMs"] = cat.ToDictionary( k => k.Key, k => new { avg = Math.Round( k.Value.Where( x => !double.IsNaN( x ) ).DefaultIfEmpty( double.NaN ).Average(), 3 ), p95 = Math.Round( Pct( k.Value.Where( x => !double.IsNaN( x ) ).ToList(), 95 ), 3 ), max = Math.Round( k.Value.Where( x => !double.IsNaN( x ) ).DefaultIfEmpty( double.NaN ).Max(), 3 ) } ),
		["panels"] = panels.Total,
		["panelsByComponent"] = panels.ByRoot.OrderByDescending( x => x.Value ).Take( 25 ).ToDictionary( x => x.Key, x => x.Value ),
		["messagesSentPerSecond"] = Math.Round( (MessagesSent() - msgStart) / Math.Max( seconds, 0.001 ), 2 ),
	};
	return w;
}

async Task<(double FirstMs, double SettledMs, double WorstFrameMs)> ToggleMenu( bool open )
{
	var worst = 0.0;
	var t0 = stopwatch.Elapsed.TotalMilliseconds;
	ConsoleSystem.Run( "rp_help" );
	double first = double.NaN, settled = double.NaN;
	var last = -1; var stable = 0;
	for ( var i = 0; i < 300; i++ )
	{
		await NextFrame();
		worst = Math.Max( worst, Num( Stat( "FrameTime" ) ) * 1000.0 );
		if ( MenuOpen() != open ) continue;
		if ( double.IsNaN( first ) ) first = stopwatch.Elapsed.TotalMilliseconds - t0;
		var n = PanelCounts().Total;
		stable = n == last ? stable + 1 : 0;
		last = n;
		if ( stable >= 3 ) { settled = stopwatch.Elapsed.TotalMilliseconds - t0; break; }
	}
	return (first, settled, worst);
}

void Finish()
{
	try { result["hostStats"] = Json.Serialize( Networking.HostStats ); } catch ( Exception e ) { notes.Add( "HostStats: " + e.Message ); }
	try
	{
		result["connectionStats"] = Connection.All.Select( c => new { c.DisplayName, c.IsHost, stats = Json.Serialize( Member( c, "Stats" ) ) } ).ToList();
	}
	catch ( Exception e ) { notes.Add( "Connection stats: " + e.Message ); }
	result["processMemoryMB"] = Math.Round( Num( Stat( "ApproximateProcessMemoryUsage" ) ) / 1048576.0, 1 );
}

async Task Run()
{
Status( "warming up" );
result["engine"] = new { Game.IsEditor, scene = scene.Name, Screen.Width, Screen.Height, connections = Connection.All.Count };
result["settings"] = settings;
if ( MenuOpen() ) { await ToggleMenu( false ); notes.Add( "menu was open at start; closed it" ); }
for ( var i = 0; i < settings["warm"]; i++ ) await NextFrame();

Status( "HUD idle window" );
var drawnBefore = Application.IsDedicatedServer || HudDrawn();
result["hudIdle"] = await Window( "HUD only, idle", settings["idle"] );
if ( !drawnBefore || !(Application.IsDedicatedServer || HudDrawn()) )
{
	System.IO.File.WriteAllText( System.IO.Path.Combine( outDir, "perf-error.txt" ), "The HUD was not drawn " + (drawnBefore ? "at the end" : "at the start") + " of the idle window, so nothing about it was measured." );
	Status( "failed: HUD not drawn" );
	return;
}
var baselinePanels = PanelCounts().Total;

// A dedicated server has no screen: its frame time is the tick cost.
if ( Application.IsDedicatedServer )
{
	notes.Add( "dedicated server: no menu windows; frameMs in hudIdle is server frame time" );
	Finish();
	result["notes"] = notes;
	System.IO.File.WriteAllText( System.IO.Path.Combine( outDir, "perf-result.json" ), Json.Serialize( result ) );
	Status( "done (server)" );
	return;
}

Status( "menu window" );
var open1 = await ToggleMenu( true );
result["menuOpenFirst"] = new { firstMs = Math.Round( open1.FirstMs, 1 ), settledMs = Math.Round( open1.SettledMs, 1 ), worstFrameMs = Math.Round( open1.WorstFrameMs, 2 ) };
if ( double.IsNaN( open1.FirstMs ) )
{
	notes.Add( "rp_help did not open the M menu within 300 frames (not seen: may need window focus); menu windows skipped" );
	result["notes"] = notes;
	System.IO.File.WriteAllText( System.IO.Path.Combine( outDir, "perf-result.json" ), Json.Serialize( result ) );
	Status( "done (menu not seen)" );
	return;
}
result["menuOpen"] = await Window( "M menu open (Home)", settings["menu"] );
var close1 = await ToggleMenu( false );
for ( var i = 0; i < 30; i++ ) await NextFrame();
result["afterClose"] = await Window( "after closing the menu", Math.Max( 60, settings["idle"] / 2 ) );

Status( "open/close cycles" );
// Open/close cycles: opening time spread and retained panels.
var opens = new List<double>(); var settles = new List<double>(); var worstFrames = new List<double>(); var after = new List<int>();
for ( var c = 0; c < settings["cycles"]; c++ )
{
	var o = await ToggleMenu( true );
	opens.Add( o.FirstMs ); settles.Add( o.SettledMs ); worstFrames.Add( o.WorstFrameMs );
	for ( var i = 0; i < 10; i++ ) await NextFrame();
	await ToggleMenu( false );
	for ( var i = 0; i < 10; i++ ) await NextFrame();
	after.Add( PanelCounts().Total );
}
result["menuCycles"] = new
{
	cycles = settings["cycles"],
	firstMs = new { p50 = Math.Round( Pct( opens, 50 ), 1 ), p95 = Math.Round( Pct( opens, 95 ), 1 ), max = Math.Round( opens.Max(), 1 ) },
	settledMs = new { p50 = Math.Round( Pct( settles.Where( x => !double.IsNaN( x ) ).ToList(), 50 ), 1 ), p95 = Math.Round( Pct( settles.Where( x => !double.IsNaN( x ) ).ToList(), 95 ), 1 ), notSettled = settles.Count( double.IsNaN ) },
	worstFrameMs = new { p50 = Math.Round( Pct( worstFrames, 50 ), 2 ), max = Math.Round( worstFrames.Max(), 2 ) },
	panelsBaseline = baselinePanels,
	panelsAfterEachClose = after,
	retainedPanelGrowth = after.Count > 0 ? after.Last() - baselinePanels : 0,
};
Finish();
result["notes"] = notes;
result["capturedUtc"] = DateTime.UtcNow.ToString( "u" );

System.IO.File.WriteAllText( System.IO.Path.Combine( outDir, "perf-result.json" ), Json.Serialize( result ) );
Status( "done" );
}

async Task Guarded()
{
	try { await Run(); }
	catch ( Exception e ) { System.IO.File.WriteAllText( System.IO.Path.Combine( outDir, "perf-error.txt" ), e.ToString() ); Status( "failed" ); }
}
_ = Guarded();
return $"Perf probe started; results in {outDir}";
