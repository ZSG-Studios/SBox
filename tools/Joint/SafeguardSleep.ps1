# Covers: safeguard
# A prop Safeguard passes over because it sleeps must be looked at again in the step it starts to move. Each case
# waits until the prop is passed over, does one thing to it, and counts the steps in which it moved, or a player
# stood by it, while it was still passed over. A case where nothing moves says so: the engine did not wake it.
$script:SleepSetup = @'
var kind = "__CASE__";
foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "doze_" ) ).ToArray() ) old.DestroyImmediate();
var me = Player.FindLocalPlayer();
var model = Model.Load( "models/dev/box.vmdl" );
var at = me.WorldPosition + new Vector3( 700, 0, 120 );
GameObject Box( string name, Vector3 position, Vector3 scale, bool frozen )
{
	var go = new GameObject( true, name );
	go.WorldPosition = position;
	go.WorldScale = scale;
	go.AddComponent<ModelRenderer>().Model = model;
	go.AddComponent<BoxCollider>().Scale = new Vector3( 50, 50, 50 );
	var body = go.AddComponent<Rigidbody>();
	if ( frozen ) body.MotionEnabled = false;
	go.AddComponent<Ownable>();
	return go;
}
if ( kind == "weld removed" )
{
	var post = Box( "doze_floor", at + Vector3.Up * 40, new Vector3( 0.4f ), true );
	var hung = Box( "doze_prop", at, new Vector3( 0.4f ), false );
	var weld = hung.AddComponent<FixedJoint>();
	weld.LinearFrequency = 0;
	weld.AngularFrequency = 0;
	weld.Body = post;
}
else
{
	Box( "doze_floor", at + Vector3.Down * 15, new Vector3( 4, 4, 0.2f ), true );
	Box( "doze_prop", at + Vector3.Up * 6, new Vector3( 0.4f ), false );
}
return "";
'@

$script:SleepSlept = @'
var go = Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Root == x && x.Name == "doze_prop" );
if ( go is null ) return "gone";
var safety = go.GetComponent<SafeguardPropSafety>();
return safety.IsValid() && safety.Slept ? "yes" : "no";
'@

# The watch starts and the thing is done in one go, so no step falls between them.
$script:SleepAct = @'
var kind = "__CASE__";
var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Root == x && x.Name == "doze_prop" );
var floor = Game.ActiveScene.GetAllObjects( false ).First( x => x.Root == x && x.Name == "doze_floor" );
var safety = go.GetComponent<SafeguardPropSafety>();
var body = go.GetComponent<Rigidbody>();
var me = Player.FindLocalPlayer();
var stood = me.WorldPosition;
var token = new GameObject( true, "doze_watch" );
var from = go.WorldPosition;
var was = from;
var now = false;
var ticks = 0;
var moved = 0;
var missed = 0;
var furthest = 0f;
Game.Scripting.Globals.Set( "doze", "" );
IDisposable before = null;
IDisposable after = null;
before = Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -2000, () =>
{
	if ( !token.IsValid() ) { before?.Dispose(); return; }
	now = kind == "player comes" ? me.WorldPosition.Distance( go.WorldPosition ) < 60
		: body.Velocity.Length > 1 || go.WorldPosition.Distance( was ) > 0.5f;
	was = go.WorldPosition;
	if ( kind == "force" && ticks < 50 ) body.ApplyForce( new Vector3( body.Mass * 600, 0, body.Mass * 900 ) );
}, "doze", "doze" );
after = Game.ActiveScene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 2000, () =>
{
	if ( !token.IsValid() ) { after?.Dispose(); return; }
	if ( now ) { moved++; if ( safety.Slept ) missed++; }
	furthest = MathF.Max( furthest, go.WorldPosition.Distance( from ) );
	if ( ++ticks < 100 ) return;
	if ( kind == "player comes" ) me.WorldPosition = stood;
	Game.Scripting.Globals.Set( "doze", $"{moved};{missed};{furthest:0}" );
	before?.Dispose();
	after?.Dispose();
	token.Destroy();
}, "doze", "doze" );
if ( kind == "explosion" )
	Explosion.Spawn( new ExplosionEvent { Position = from + new Vector3( 40, 0, -10 ), Radius = 200, ForceScale = 1, Damage = 1 } );
if ( kind == "impulse" ) body.ApplyImpulse( new Vector3( body.Mass * 300, 0, body.Mass * 200 ) );
if ( kind == "velocity" ) body.Velocity = new Vector3( 300, 0, 100 );
if ( kind == "support removed" ) floor.Destroy();
if ( kind == "weld removed" ) go.GetComponent<FixedJoint>().Destroy();
if ( kind == "teleported" ) go.WorldPosition = from + Vector3.Up * 100;
if ( kind == "thrown into" || kind == "pasted onto" )
{
	var other = new GameObject( true, "doze_other" );
	other.WorldPosition = from + (kind == "thrown into" ? Vector3.Backward * 80 : Vector3.Up * 4);
	other.WorldScale = 0.4f;
	other.AddComponent<BoxCollider>().Scale = new Vector3( 50, 50, 50 );
	var hit = other.AddComponent<Rigidbody>();
	other.AddComponent<Ownable>();
	if ( kind == "thrown into" ) hit.Velocity = Vector3.Forward * 600;
}
if ( kind == "player comes" ) me.WorldPosition = from + new Vector3( -35, 0, -10 );
return "";
'@

# Dot-source after tools/Joint/Guest.ps1 with a host game running.
function Test-JointSafeguardSleepGuest {
	$case = 'Safeguard sleeping props'
	try {
		foreach ( $kind in 'explosion', 'impulse', 'force', 'velocity', 'thrown into', 'support removed', 'weld removed', 'teleported', 'pasted onto', 'player comes' ) {
			Invoke-Script $script:HostGame $script:SleepSetup.Replace( "__CASE__", $kind ) | Out-Null
			$limit = [Diagnostics.Stopwatch]::StartNew()
			do { Start-Sleep -Milliseconds 500; $slept = Invoke-Script $script:HostGame $script:SleepSlept } while ( $slept -ne 'yes' -and $limit.Elapsed.TotalSeconds -lt 12 )
			if ( $slept -ne 'yes' ) { Judge $case "$kind`: the prop is passed over before it starts (slept $slept)" $false; continue }
			Invoke-Script $script:HostGame $script:SleepAct.Replace( "__CASE__", $kind ) | Out-Null
			$limit.Restart()
			do { Start-Sleep -Milliseconds 500; $got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "doze", "" );' } while ( -not $got -and $limit.Elapsed.TotalSeconds -lt 20 )
			if ( -not $got ) { Judge $case "$kind`: the watch finished" $false; continue }
			$n = $got.Split( ';' )
			if ( [int] $n[0] -eq 0 ) { Say "NOTE | $case | $kind`: nothing moved, the engine did not wake it (moved $( $n[2] ) units)"; continue }
			Judge $case "$kind`: looked at in every step it counts ($( $n[0] ) steps, missed $( $n[1] ), moved $( $n[2] ) units)" ( [int] $n[1] -eq 0 )
		}
	}
	finally { Invoke-Script $script:HostGame 'foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "doze_" ) ).ToArray() ) old.DestroyImmediate(); return "";' | Out-Null }
}
