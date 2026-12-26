# Covers: safeguard
# Safeguard's step over __N__ loose boxes in front of the host's player, in ms a tick, settled and then nudged.
# Run on the host with Invoke-Script: CostSetup (replace __N__ with 91, then 300), wait 6 s, CostMeasure, then read
# Game.Scripting.Globals.Get<string>( "cost", "" ) until it is not empty. On 6d647f8 use CostMeasureLive instead.
# The boxes have an Ownable with no owner, so no per-player limit freezes them on either version. __NEAR__ puts them
# round the player, so that some are judged: read judged, which must be well above 0 there.
$script:CostSetup = @'
foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "cost_" ) ).ToArray() ) old.DestroyImmediate();
var me = Player.FindLocalPlayer();
var model = Model.Load( "models/dev/box.vmdl" );
for ( var i = 0; i < __N__; i++ )
{
	var go = new GameObject( true, "cost_" + i );
	// Round the player, rows on both sides from 26 units out; or all in front from 80.
	go.WorldPosition = me.WorldPosition + (__NEAR__
		? new Vector3( (i % 2 == 0 ? 1 : -1) * (26 + (i / 30) * 24), ((i / 2) % 15 - 7) * 24, 20 )
		: new Vector3( 80 + (i / 15) * 40, (i % 15 - 7) * 40, 20 ));
	go.WorldScale = 0.4f;
	go.AddComponent<ModelRenderer>().Model = model;
	go.AddComponent<BoxCollider>().Scale = new Vector3( 50, 50, 50 );
	go.AddComponent<Rigidbody>();
	go.AddComponent<Ownable>();
}
return "";
'@
# 100 ticks settled, then 100 with every box hopped again each half second. Parts are per tick; judged is builds a tick.
$script:CostMeasure = @'
var token = new GameObject( true, "cost_timer" );
var physics = SafeguardHost.For( Game.ActiveScene ).Physics;
var cost = new SafeguardCost();
var bodies = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "cost_" ) && x.Name != "cost_timer" ).Select( x => x.GetComponent<Rigidbody>() ).ToArray();
double sum = 0, most = 0;
var ticks = 0;
var said = "";
var culture = System.Globalization.CultureInfo.InvariantCulture;
Game.Scripting.Globals.Set( "cost", "" );
IDisposable hook = null;
hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -2000, () =>
{
	if ( !token.IsValid() ) { hook?.Dispose(); return; }
	if ( ticks >= 100 && ticks % 25 == 0 )
		foreach ( var body in bodies ) if ( body.IsValid() && body.MotionEnabled ) { body.Velocity = new Vector3( 0, 0, 60 ); body.AngularVelocity = new Vector3( 0, 0, 6 ); }
	physics.Cost = cost;
	var clock = DateTime.UtcNow;
	physics.FixedTick();
	var took = (DateTime.UtcNow - clock).TotalMilliseconds;
	physics.Cost = null;
	sum += took;
	most = Math.Max( most, took );
	if ( ++ticks % 100 != 0 ) return;
	said += (ticks == 100 ? "settled: " : " | moving: ") + (sum / 100).ToString( "0.000", culture ) + " ms, longest " + most.ToString( "0.000", culture );
	foreach ( var part in cost.Parts ) said += ", " + part.Key + " " + (part.Value / 100).ToString( "0.000", culture );
	cost.Close();
	said += ", worst step " + cost.WorstMs.ToString( "0.000", culture ) + " = " + cost.Worst;
	cost.WorstMs = 0;
	sum = 0;
	most = 0;
	cost.Parts.Clear();
	if ( ticks < 200 ) return;
	Game.Scripting.Globals.Set( "cost", said );
	hook?.Dispose();
	token.Destroy();
}, "cost", "cost" );
return "";
'@
$script:CostMeasureLive = @'
var token = new GameObject( true, "cost_timer" );
var physics = SafeguardHost.For( Game.ActiveScene ).Physics;
var bodies = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "cost_" ) && x.Name != "cost_timer" ).Select( x => x.GetComponent<Rigidbody>() ).ToArray();
double sum = 0, most = 0;
var ticks = 0;
var said = "";
var culture = System.Globalization.CultureInfo.InvariantCulture;
Game.Scripting.Globals.Set( "cost", "" );
IDisposable hook = null;
hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -2000, () =>
{
	if ( !token.IsValid() ) { hook?.Dispose(); return; }
	if ( ticks >= 100 && ticks % 25 == 0 )
		foreach ( var body in bodies ) if ( body.IsValid() && body.MotionEnabled ) { body.Velocity = new Vector3( 0, 0, 60 ); body.AngularVelocity = new Vector3( 0, 0, 6 ); }
	var clock = DateTime.UtcNow;
	physics.FixedTick();
	var took = (DateTime.UtcNow - clock).TotalMilliseconds;
	sum += took;
	most = Math.Max( most, took );
	if ( ++ticks % 100 != 0 ) return;
	said += (ticks == 100 ? "settled: " : " | moving: ") + (sum / 100).ToString( "0.000", culture ) + " ms, longest " + most.ToString( "0.000", culture );
	sum = 0;
	most = 0;
	if ( ticks < 200 ) return;
	Game.Scripting.Globals.Set( "cost", said );
	hook?.Dispose();
	token.Destroy();
}, "cost", "cost" );
return "";
'@

# Dot-source after tools/Joint/Guest.ps1 with a host game running. Prints both sizes: round the player, far from
# them, and round them measured from the moment of spawning. Every case is measured three times, each round in another
# order: single figures scatter by a quarter.
function Measure-SafeguardCost( [switch] $Live, [int] $Rounds = 3 ) {
	$cases = @( foreach ( $count in 91, 300 ) {
		foreach ( $case in @( @{ Is = "near"; Near = "true"; Wait = 6 }, @{ Is = "far"; Near = "false"; Wait = 6 }, @{ Is = "near, just spawned"; Near = "true"; Wait = 0 } ) ) {
			@{ Count = $count; Case = $case }
		}
	} )
	foreach ( $round in 1..$Rounds ) {
		$order = switch ( $round % 3 ) { 1 { 0..5 } 2 { 5..0 } 0 { 3, 4, 5, 0, 1, 2 } }
		foreach ( $at in $order ) {
			$count = $cases[$at].Count
			$case = $cases[$at].Case
			Invoke-Script $script:HostGame $script:CostSetup.Replace( "__N__", "$count" ).Replace( "__NEAR__", $case.Near ) | Out-Null
			Start-Sleep -Seconds $case.Wait
			if ( $Live ) { Invoke-Script $script:HostGame $script:CostMeasureLive | Out-Null } else { Invoke-Script $script:HostGame $script:CostMeasure | Out-Null }
			$limit = [Diagnostics.Stopwatch]::StartNew()
			do { Start-Sleep -Seconds 1; $got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "cost", "" );'; } while ( -not $got -and $limit.Elapsed.TotalSeconds -lt 30 )
			"COST | $count props, $( $case.Is ), round $round | $got"
		}
	}
}

function Test-JointSafeguardCostGuest {
	try { foreach ( $line in Measure-SafeguardCost ) { Say $line; Judge 'Safeguard cost' "measured ($line)" ( $line -notlike '*| ' ) } }
	finally { Invoke-Script $script:HostGame 'foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "cost_" ) ).ToArray() ) old.DestroyImmediate(); return "";' | Out-Null }
}
