# Covers: safeguard
<#
.SYNOPSIS
The first phase of the joint run: a few seconds in which every addon ticks, so a script that throws is found before
anything else is run.

.DESCRIPTION
One loose prop, one welded build, one seat and a prop held with the Physgun and pulled up to the player. The runner
reads both engine logs afterwards and stops the whole run on any script exception; this function judges only that
the pieces were there.
#>

$smokeStage = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
GameObject Loose( string name, Vector3 at )
{
	var go = Box( name, at, new Vector3( 24, 24, 24 ), Color.White );
	foreach ( var body in go.GetComponentsInChildren<Rigidbody>( true ) ) { body.Gravity = true; body.MotionEnabled = true; }
	return go;
}
Loose( "sm_prop", new Vector3( 220, -90, 14 ) );
var first = Loose( "sm_build", new Vector3( 220, 90, 14 ) );
var second = Loose( "sm_welded", new Vector3( 220, 115, 14 ) );
var weld = new GameObject( second, false, "weld" );
weld.AddComponent<FixedJoint>().Body = first;
Ownable.Set( weld, Connection.Local );
weld.Enabled = true;
var chair = GameObject.Clone( "entities/sents/chairs/plastic-chair.prefab", new CloneConfig { Transform = new Transform( new Vector3( 220, -160, 1 ) ), StartEnabled = true } );
if ( !chair.IsValid() ) return "FAILED no chair";
chair.Name = "sm_seat";
Own( chair );
Loose( "sm_held", new Vector3( 180, 0, 14 ) );
return Done();
'@

# Input has to reach the tools before any other phase means anything: hold a prop, let go, hold it again, hold a second
# one, then one Tool Gun click. A later hold failing where the first worked is the game's own fault.
$smokeProps = @'
var who = __WHO__;
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Name.StartsWith( "sm_" ) && x.Root == x ).ToArray() )
	old.DestroyImmediate();
var at = new[] { new Vector3( 150, -40, 14 ), new Vector3( 150, 40, 14 ), new Vector3( 150, 110, 14 ) };
var names = new[] { "sm_a", "sm_b", "sm_c" };
for ( var i = 0; i < 3; i++ )
{
	var go = Box( names[i], at[i], new Vector3( 24, 24, 24 ), Color.White );
	Ownable.Set( go, who );
	foreach ( var body in go.GetComponentsInChildren<Rigidbody>( true ) ) { body.Gravity = true; body.MotionEnabled = true; }
}
return Done();
'@

# Editor script: take, aim from the camera, hold attack1 and read what the Physgun holds while it is down.
$smokeHands = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); __TAKE__ return \"\";" );
body.WorldPosition = new Vector3( 20, 0, 0 );
await Task.Delay( 1500, cancellationToken );
var target = Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == "__TARGET__" );
if ( target is null ) return new { text = "no target" };
for ( var i = 0; i < 20; i++ ) { controller.EyeAngles = Rotation.LookAt( target.WorldPosition - Game.ActiveScene.Camera.WorldPosition ).Angles(); await Task.Delay( 30, cancellationToken ); }
var apart = Vector3.DistanceBetween( Game.ActiveScene.Camera.WorldPosition, body.WorldPosition );
// A grab can only start once the Physgun hovers the prop: it is drawn, aimed, in reach and not still blocked from an
// earlier grip. Wait for that, not for a time, and say how long it took.
var hand = __SECONDS__ > 0.5;
var hovers = "foreach ( var g in Game.ActiveScene.GetAllComponents<Physgun>() ) if ( g._stateHovered.Body is not null && g._stateHovered.Body.GameObject.Root.Name == \"__TARGET__\" ) return \"yes\"; return \"no\";";
var asked = Time.NowDouble;
var hovered = "no";
while ( hand && hovered != "yes" && Time.NowDouble - asked < 5 )
{
	controller.EyeAngles = Rotation.LookAt( target.WorldPosition - Game.ActiveScene.Camera.WorldPosition ).Angles();
	await Task.Delay( 50, cancellationToken );
	hovered = Game.Scripting.Run<string>( hovers );
}
var waited = Time.NowDouble - asked;
var token = new GameObject( true, "joint_smoke_hands" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = Time.NowDouble - began;
	Sandbox.Input.SetAction( "attack1", time < __SECONDS__ );
	if ( time > __SECONDS__ + 0.2 ) token.Destroy();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "smoke hands" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "smoke hands" );
var holds = "var said = \"\"; foreach ( var g in Game.ActiveScene.GetAllComponents<Physgun>() ) if ( g._state.Active && g._state.Body is not null ) said += g._state.Body.GameObject.Root.Name + \" \"; return said.Trim();";
var held = "";
var ever = "";
// Read through the hold, so a grip that started and was taken back is told apart from one that never started.
while ( Time.NowDouble - began < __SECONDS__ * 0.7 )
{
	await Task.Delay( 40, cancellationToken );
	held = Game.Scripting.Run<string>( holds );
	if ( held.Length > 0 ) ever = held;
}
await Task.Delay( (int)(__SECONDS__ * 300) + 900, cancellationToken );
return new { text = (int)apart + "|" + held + "|" + hovered + "|" + waited.ToString( "0.0" ) + "|" + ever };
'@

# The games draw on a desktop nobody sees, so each camera has to give a real picture, not a black one.
$smokeShot = @'
var bitmap = new Bitmap( 640, 360 );
try
{
	Game.ActiveScene.Camera.RenderToBitmap( bitmap, false );
	System.IO.File.WriteAllBytes( @"__OUT__", bitmap.ToPng() );
}
finally { bitmap.Dispose(); }
return new { text = "ok" };
'@

function Test-SmokePicture( [int] $Game, [string] $Who ) {
	$path = Join-Path $script:PictureFolder "smoke-$Who.png"
	Invoke-Code $Game $smokeShot @{ OUT = $path } | Out-Null
	Add-Type -AssemblyName System.Drawing
	$bitmap = [Drawing.Bitmap]::new( $path )
	$levels = @()
	try {
		for ( $x = 10; $x -lt $bitmap.Width; $x += 40 ) {
			for ( $y = 10; $y -lt $bitmap.Height; $y += 40 ) { $c = $bitmap.GetPixel( $x, $y ); $levels += ( $c.R + $c.G + $c.B ) / 3 }
		}
	}
	finally { $bitmap.Dispose() }
	$range = $levels | Measure-Object -Minimum -Maximum -Average
	Judge "Smoke, $Who" "the camera's picture is not black (mean $([int]$range.Average), from $([int]$range.Minimum) to $([int]$range.Maximum): $path)" ( $range.Average -gt 8 -and $range.Maximum - $range.Minimum -gt 10 )
}

function Test-SmokeHands( [int] $Game, [string] $Who ) {
	Invoke-HostStage $smokeProps.Replace( '__WHO__', $(if ( $Who -eq 'guest' ) { 'Connection.All.First( x => !x.IsHost )' } else { 'Connection.Local' }) ) | Out-Null
	Start-Sleep -Seconds 2
	$gun = 'i.SwitchWeapon( i.GetWeapon<Physgun>() );'
	$holds = @( @( 'the first hold', 'sm_a' ), @( 'the same prop again', 'sm_a' ), @( 'a second prop', 'sm_b' ) )
	foreach ( $hold in $holds ) {
		$read = "$( ( Invoke-Code $Game $smokeHands @{ TAKE = $gun; TARGET = $hold[1]; SECONDS = '1.4' } ).text )".Split( '|' )
		Judge "Smoke, $Who" "the camera is on the player ($($read[0]) units away)" ( [int]$read[0] -lt 150 )
		Say "NOTE | Smoke, $Who | $($hold[0]): hovered the prop $($read[2]) after $($read[3]) s, held at any time '$($read[4])'"
		Judge "Smoke, $Who" "$($hold[0]): the Physgun holds $($hold[1]) (holds '$($read[1])')" ( $read[1] -eq $hold[1] )
	}
	Invoke-Code $Game $smokeHands @{ TAKE = 'i.SetToolMode( \"remover\" );'; TARGET = 'sm_c'; SECONDS = '0.15' } | Out-Null
	Start-Sleep -Seconds 1
	$left = Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Root == x && x.Name == "sm_c" ).ToString();'
	Judge "Smoke, $Who" "one Tool Gun click removes the third prop ($left left)" ( $left -eq '0' )
}

function Test-JointSmokeGuest {
	Invoke-HostStage 'player.WorldPosition = new Vector3( -200, -200, 0 ); return Done();' | Out-Null
	Test-SmokeHands $script:GuestGame 'guest'
	Test-SmokePicture $script:GuestGame 'guest'
}

function Test-JointSmoke {
	Invoke-HostStage $smokeStage | Out-Null
	# Up to the player, where Safeguard has to judge a held prop against a body.
	Use-Hands 'drag' @( 180, 0, 14 ) @( 40, 0, 40 )
	# What is measured is that nothing throws while they tick.
	Start-Sleep -Seconds 3
	$there = Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Root == x && x.Name.StartsWith( "sm_" ) ).ToString();'
	Judge 'Smoke' "the prop, the welded build, the seat and the held prop are there ($there of 5)" ( $there -eq '5' )
	Test-SmokeHands $script:HostGame 'host'
	Test-SmokePicture $script:HostGame 'host'
}
