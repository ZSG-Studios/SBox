# Covers: safeguard
# Safeguard's step over __N__ loose boxes in front of the host's player, in ms a tick, settled and then nudged.
# Run on the host with Invoke-Script: CostSetup (replace __N__ with 91, then 300), wait 6 s, CostMeasure, then read
# Game.Scripting.Globals.Get<string>( "cost", "" ) until it is not empty. On 6d647f8 use CostMeasureLive instead.
# The boxes have an Ownable with no owner, so no per-player limit freezes them on either version.
$script:CostSetup = @'
foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "cost_" ) ).ToArray() ) old.DestroyImmediate();
var me = Player.FindLocalPlayer();
var model = Model.Load( "models/dev/box.vmdl" );
for ( var i = 0; i < __N__; i++ )
{
	var go = new GameObject( true, "cost_" + i );
	go.WorldPosition = me.WorldPosition + new Vector3( 80 + (i / 15) * 40, (i % 15 - 7) * 40, 20 );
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
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -2000, () =>
{
	if ( !token.IsValid() ) return;
	if ( ticks >= 100 && ticks % 25 == 0 )
		foreach ( var body in bodies ) if ( body.IsValid() && body.MotionEnabled ) body.Velocity = new Vector3( 0, 0, 60 );
	physics.Cost = cost;
	var clock = DateTime.UtcNow;
	physics.FixedTick();
	var took = (DateTime.UtcNow - clock).TotalMilliseconds;
	physics.Cost = null;
	sum += took;
	most = Math.Max( most, took );
	if ( ++ticks % 100 != 0 ) return;
	said += (ticks == 100 ? "settled: " : " | moving: ") + (sum / 100).ToString( "0.000", culture ) + " ms, longest " + most.ToString( "0.000", culture ) + " (" + string.Join( ", ", cost.Parts.Select( x => x.Key + " " + (x.Value / 100).ToString( "0.000", culture ) ) ) + ")";
	sum = 0;
	most = 0;
	cost.Parts.Clear();
	if ( ticks < 200 ) return;
	Game.Scripting.Globals.Set( "cost", said );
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
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -2000, () =>
{
	if ( !token.IsValid() ) return;
	if ( ticks >= 100 && ticks % 25 == 0 )
		foreach ( var body in bodies ) if ( body.IsValid() && body.MotionEnabled ) body.Velocity = new Vector3( 0, 0, 60 );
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
	token.Destroy();
}, "cost", "cost" );
return "";
'@

# Dot-source after tools/Joint/Guest.ps1 with a host game running. Prints both sizes.
function Measure-SafeguardCost( [switch] $Live ) {
	foreach ( $count in 91, 300 ) {
		Invoke-Script $script:HostGame $script:CostSetup.Replace( '__N__', "$count" ) | Out-Null
		Start-Sleep -Seconds 6
		if ( $Live ) { Invoke-Script $script:HostGame $script:CostMeasureLive | Out-Null } else { Invoke-Script $script:HostGame $script:CostMeasure | Out-Null }
		$limit = [Diagnostics.Stopwatch]::StartNew()
		do { Start-Sleep -Seconds 1; $got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "cost", "" );' } while ( -not $got -and $limit.Elapsed.TotalSeconds -lt 30 )
		"COST | $count props | $got"
	}
}

function Test-JointSafeguardCostGuest {
	try { foreach ( $line in Measure-SafeguardCost ) { Say $line; Judge 'Safeguard cost' "measured ($line)" ( $line -notlike '*| ' ) } }
	finally { Invoke-Script $script:HostGame 'foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "cost_" ) ).ToArray() ) old.DestroyImmediate(); return "";' | Out-Null }
}
