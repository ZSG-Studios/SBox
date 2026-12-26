<#
.SYNOPSIS
General 9's parts on moving builds: parts moved with the real Physgun on a frozen aircraft stay where put and welded,
and every part comes along when the hull goes free (grabbed, reloaded, flown, pasted).

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. One player: real Physgun input.
Not covered here: a chip, a press and the Wire panel in flight, the duplicator, Blueprint save and load.
Results and pictures go to Exports/Joint/parts.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
. "$root\tools\Workshop\Pictures.ps1"
. "$PSScriptRoot\Guest.ps1"
$script:PictureFolder = Join-Path $root 'Exports\Joint\parts'
$script:Lines = [Collections.Generic.List[string]]::new()
function Judge( [string] $Phase, [string] $What, [bool] $Ok ) {
	if ( $Ok ) { Say "PASS | $Phase | $What" } else { Say "FAIL | $Phase | $What"; $script:Failed.Add( "$Phase`: $What" ) }
}

# A frozen aircraft of three planks. Slots are places on an arc round the eye, so a yaw moves a part along the deck.
$build = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
void Weld( GameObject first, GameObject second )
{
	var anchor = new GameObject( second, false, "weld" ); anchor.Tags.Add( "constraint" );
	var holder = new GameObject( first, false, "weld" ); holder.Tags.Add( "constraint" );
	holder.AddComponent<FixedJoint>().Body = anchor;
	anchor.Enabled = true; holder.Enabled = true;
}
var hull = Box( "jm_hull", new Vector3( 220, 0, 14 ), new Vector3( 160, 200, 12 ), Color.White );
var left = Box( "jm_wing_left", new Vector3( 220, 130, 14 ), new Vector3( 160, 60, 12 ), Color.Green );
var right = Box( "jm_wing_right", new Vector3( 220, -130, 14 ), new Vector3( 160, 60, 12 ), Color.Green );
Weld( left, hull );
Weld( right, hull );
Vector3 At( float yaw, float reach, float z = 20 ) => new Vector3( 20, 0, z ) + Rotation.FromYaw( yaw ) * new Vector3( reach, 0, 0 );
CircuitComponent Put( string name, string id, Vector3 at, GameObject on )
{
	var part = Part( id, name, at, Vector3.Up, on );
	if ( part is not null ) part.GameObject.Name = name;
	return part;
}
var button = Put( "jm_button", "input.button", At( -40, 200 ), hull );
Put( "jm_keypad", "input.keypad", At( -20, 200 ), hull );
var lamp = Put( "jm_lamp", "display.lamp", At( 0, 200 ), hull );
Put( "jm_wheel", "physics.wheel", At( 40, 200 ), hull );
var sign = SignServerHost.Spawn( me, SignDesign.Default(), new Transform( At( 20, 200, 21 ), Rotation.LookAt( Vector3.Up, Vector3.Forward ) ), hull );
if ( sign is null ) problems.Add( "no sign" ); else { sign.Name = "jm_sign"; sign.Tags.Add( Mark ); }
Put( "jm_screen", "display.text_screen", At( -30, 250 ), hull );
Put( "jm_camera", "display.camera", At( -18, 250 ), hull );
Put( "jm_speaker", "display.sound_emitter", At( -6, 250 ), hull );
Put( "jm_gate", "gate.string_concat", At( 6, 250 ), hull );
var thruster = Put( "jm_thruster", "physics.vector_thruster", At( 18, 250 ), hull );
Put( "jm_hoverball", "physics.hoverball", At( 30, 250 ), hull );
var seat = Put( "jm_seat", "input.pod", new Vector3( 160, 0, 20 ), hull );
Put( "jm_stacked", "input.button", At( 18, 250, 30 ), thruster?.GameObject );
Wire( button, "Out", thruster, "On" );
// Two buttons on the floor, frozen by placing: one is moved onto the plane later, one stays.
Put( "jm_brought", "input.button", At( 60, 195, 0 ), null );
Put( "jm_floor", "input.button", At( -60, 195, 0 ), null );
Look( new Vector3( 20, 0, 0 ), At( 0, 200 ) );
return Done();
'@

# Everything about the build whose hull is nearest __Y__: where each part is on the hull, what holds it, whether it is free.
$state = @'
var scene = Game.ActiveScene;
var hull = scene.GetAllObjects( false ).Where( x => x.Name == "jm_hull" ).OrderBy( x => MathF.Abs( x.WorldPosition.y - __Y__ ) ).First();
var rows = new List<string>();
foreach ( var go in scene.GetAllObjects( false ).Where( x => x.Name.StartsWith( "jm_" ) && x.WorldPosition.Distance( hull.WorldPosition ) < 420 ) )
{
	var joint = CircuitPartMount.Mounted( go ) ?? SignPartMount.Mounted( go );
	var body = go.GetComponent<Rigidbody>();
	var local = hull.WorldTransform.PointToLocal( go.WorldPosition );
	rows.Add( $"{go.Name};{local.x:0.0};{local.y:0.0};{local.z:0.0};{(joint?.Body is { } on ? on.Root.Name : "")};{(body is { MotionEnabled: true } ? 1 : 0)};{go.WorldPosition.x:0.0};{go.WorldPosition.y:0.0};{go.WorldPosition.z:0.0}" );
}
return string.Join( "|", rows );
'@

# One Physgun action on a world point: drag it to another, drag and freeze, a click that moves nothing, or reload.
$hands = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
body.WorldPosition = new Vector3( 20, 0, 0 );
await Task.Delay( 900, cancellationToken );
var from = new Vector3( __FX__f, __FY__f, __FZ__f );
var to = new Vector3( __TX__f, __TY__f, __TZ__f );
var mode = "__MODE__";
Angles Toward( Vector3 at ) => Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
for ( var i = 0; i < 20; i++ ) { controller.EyeAngles = Toward( from ); await Task.Delay( 30, cancellationToken ); }
var start = Rotation.From( Toward( from ) );
var end = Rotation.From( Toward( to ) );
var token = new GameObject( true, "joint_hands" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = (float)(Time.NowDouble - began);
	if ( mode == "reload" ) Sandbox.Input.SetAction( "reload", time > 0.1f && time < 0.3f );
	else
	{
		Sandbox.Input.SetAction( "attack1", time > 0.1f && time < (mode == "click" ? 0.3f : 2.2f) );
		if ( mode != "click" ) controller.EyeAngles = Rotation.Slerp( start, end, Math.Clamp( (time - 0.5f) / 1.2f, 0f, 1f ) ).Angles();
		if ( mode == "freeze" ) Sandbox.Input.SetAction( "attack2", time > 1.9f && time < 2.1f );
	}
	if ( time > 2.6f ) token.Destroy();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "hands" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "hands" );
await Task.Delay( 4000, cancellationToken );
return new { text = "done" };
'@

# The hull is flown up and along for two seconds; how far any welded part strays from its place on it, tick by tick.
$fly = @'
var scene = Game.ActiveScene;
var hull = scene.GetAllObjects( false ).First( x => x.Name == "jm_hull" );
var parts = scene.GetAllObjects( false ).Where( x => x.Name.StartsWith( "jm_" ) && x != hull && x.Name is not ("jm_floor" or "jm_wing_left" or "jm_wing_right")
	&& (CircuitPartMount.Mounted( x ) ?? SignPartMount.Mounted( x )) is not null ).ToList();
var at = parts.ToDictionary( x => x, x => hull.WorldTransform.PointToLocal( x.WorldPosition ) );
foreach ( var name in new[] { "jm_hull", "jm_wing_left", "jm_wing_right" } )
	scene.GetAllObjects( false ).First( x => x.Name == name ).GetComponent<Rigidbody>().MotionEnabled = true;
var token = new GameObject( true, "joint_fly" );
var began = Time.NowDouble;
var worst = 0f;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var body = hull.GetComponent<Rigidbody>();
	body.Velocity = new Vector3( 60, 0, 120 );
	body.AngularVelocity = new Vector3( 0, 0, 0.3f );
	foreach ( var (part, was) in at ) worst = MathF.Max( worst, hull.WorldTransform.PointToLocal( part.WorldPosition ).Distance( was ) );
	if ( Time.NowDouble - began < 2 ) return;
	Game.Scripting.Globals.Set<string>( "joint.fly", $"{parts.Count};{worst:0.0};{hull.WorldRotation.Up.z:0.00}" );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "fly" );
return "";
'@

# The real Blueprint tool: copy the build by aiming at its hull, then paste it frozen or loose to the side.
$blueprint = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
void Aim( Vector3 at ) => controller.EyeAngles = Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
async Task Tap( string action )
{
	var token = new GameObject( true, "joint_tap" );
	var began = Time.NowDouble;
	Action step = () =>
	{
		if ( !token.IsValid() ) return;
		var time = Time.NowDouble - began;
		Sandbox.Input.SetAction( action, time > 0.1 && time < 0.3 );
		if ( time > 0.5 ) token.Destroy();
	};
	Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "tap" );
	Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "tap" );
	await Task.Delay( 900, cancellationToken );
}
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"blueprint\" ); return \"\";" );
body.WorldPosition = new Vector3( 20, 0, 0 );
await Task.Delay( 900, cancellationToken );
if ( __COPY__ )
{
	Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); t.Clipboard.Clear(); t.AreaSelect = false; return \"\";" );
	for ( var i = 0; i < 20; i++ ) { Aim( new Vector3( 150, 60, 20 ) ); await Task.Delay( 30, cancellationToken ); }
	await Tap( "attack2" );
	await Task.Delay( 2500, cancellationToken );
}
Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); t.PasteFrozen = __FROZEN__; t.PasteAtOriginal = false; t.KeepConstraints = true; return \"\";" );
body.WorldPosition = new Vector3( 20, __SIDE__, 0 );
await Task.Delay( 600, cancellationToken );
for ( var i = 0; i < 20; i++ ) { Aim( new Vector3( 220, __SIDE__, 0 ) ); await Task.Delay( 30, cancellationToken ); }
await Tap( "attack1" );
await Task.Delay( 5000, cancellationToken );
return new { text = Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); return t.CopyCount.ToString();" ) };
'@

function Get-Parts( [float] $Side = 0 ) {
	$map = @{}
	foreach ( $row in ( Invoke-Script $script:HostGame $state.Replace( '__Y__', "$Side" ) ).Split( '|' ) ) {
		$f = $row.Split( ';' )
		$map[$f[0]] = [pscustomobject]@{ Local = [double[]]( $f[1], $f[2], $f[3] ); On = $f[4]; Free = $f[5] -eq '1'; World = [double[]]( $f[6], $f[7], $f[8] ) }
	}
	return $map
}
function Get-Gap( $a, $b ) { [math]::Sqrt( [math]::Pow( $a[0] - $b[0], 2 ) + [math]::Pow( $a[1] - $b[1], 2 ) + [math]::Pow( $a[2] - $b[2], 2 ) ) }
# A place on the arc round the eye: the same as At() in the build.
function Get-Slot( [float] $Yaw, [float] $Reach = 200, [float] $Height = 22 ) {
	$r = $Yaw * [math]::PI / 180
	return [double[]]( ( 20 + $Reach * [math]::Cos( $r ) ), ( $Reach * [math]::Sin( $r ) ), $Height )
}
function Use-Hands( [string] $Mode, $From, $To = $From ) {
	$with = @{ MODE = $Mode; FX = "$($From[0])"; FY = "$($From[1])"; FZ = "$($From[2])"; TX = "$($To[0])"; TY = "$($To[1])"; TZ = "$($To[2])" }
	Invoke-Code $script:HostGame $hands $with | Out-Null
}
# Welded parts of the build that moved from their place on the hull, or aren't free although the hull is.
function Test-Follows( [string] $Phase, $Before, $After ) {
	$behind = @( foreach ( $name in $Before.Keys | Where-Object { $_ -ne 'jm_hull' -and $Before[$_].On } ) {
		if ( -not $After.ContainsKey( $name ) ) { "$name missing" }
		elseif ( ( Get-Gap $Before[$name].Local $After[$name].Local ) -gt 3 -or -not $After[$name].Free ) { $name }
	} )
	Judge $Phase "every welded part comes with the hull (left behind: $( $behind -join ', ' ))" ( $After['jm_hull'].Free -and $behind.Count -eq 0 )
}

$failure = $null
try {
	Invoke-PictureSession 'joint-parts' {
		$script:Lines.Clear()
		$script:HostGame = $script:HarnessEditorId
		try {
			Invoke-HostStage $build | Out-Null
			Start-Sleep -Seconds 2
			Save-Picture 'parts-built'

			# 1: moved along the plane, each stays where put, welded. The keypad is frozen with a right click.
			foreach ( $move in @( @( 'jm_button', -40, -30, 'drag' ), @( 'jm_keypad', -20, -10, 'freeze' ), @( 'jm_lamp', 0, 10, 'drag' ), @( 'jm_sign', 20, 30, 'drag' ), @( 'jm_wheel', 40, 48, 'drag' ) ) ) {
				$name, $a, $b, $mode = $move
				$was = ( Get-Parts )[$name]
				Use-Hands $mode $was.World ( Get-Slot $b 200 $was.World[2] )
				$now = ( Get-Parts )[$name]
				Start-Sleep -Seconds 1
				$later = ( Get-Parts )[$name]
				Judge 'Move' "$name is moved, stays and is welded (moved $( '{0:0}' -f ( Get-Gap $was.Local $now.Local ) ), then $( '{0:0.0}' -f ( Get-Gap $now.Local $later.Local ) ), on '$( $later.On )')" (
					( Get-Gap $was.Local $now.Local ) -gt 10 -and ( Get-Gap $now.Local $later.Local ) -lt 1 -and $later.On -like 'jm_*' )
			}
			Save-Picture 'parts-moved'

			# 2: a click that moves nothing.
			$was = ( Get-Parts )['jm_gate']
			Use-Hands 'click' $was.World
			$now = ( Get-Parts )['jm_gate']
			Judge 'Click' "a click leaves the gate as it was (on '$( $now.On )')" ( ( Get-Gap $was.Local $now.Local ) -lt 1 -and $now.On -eq $was.On )

			# The floor button is brought onto the plane; the sound emitter is moved off into the air.
			$was = ( Get-Parts )['jm_brought']
			Use-Hands 'drag' $was.World ( Get-Slot -30 170 22 )
			$now = ( Get-Parts )['jm_brought']
			Judge 'Brought' "a button frozen on the floor, moved onto the plane, is welded to it (on '$( $now.On )')" ( $now.On -like 'jm_*' )
			$was = ( Get-Parts )['jm_speaker']
			Use-Hands 'drag' $was.World ( Get-Slot 0 250 220 )
			$now = ( Get-Parts )['jm_speaker']
			Judge 'Off' "a part moved into the air comes free (on '$( $now.On )')" ( -not $now.On )

			# 4 and 5: flown.
			$stay = ( Get-Parts )['jm_floor']
			Invoke-Script $script:HostGame $fly | Out-Null
			Start-Sleep -Seconds 4
			$flown = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.fly", "0;999;0" );'
			$count, $worst, $up = $flown.Split( ';' )
			Judge 'Fly' "$count welded parts stay on the flying hull (furthest off $worst, hull upright $up)" ( [int]$count -ge 12 -and [double]$worst -lt 3 -and [double]$up -gt 0.9 )
			Save-Picture 'parts-flown'
			Judge 'Floor' 'the button left on the floor stays there' ( ( Get-Gap $stay.World ( Get-Parts )['jm_floor'].World ) -lt 1 )

			# 3: one part frozen, then only the hull is grabbed; and again with reload.
			foreach ( $way in 'grab', 'reload' ) {
				Invoke-HostStage $build | Out-Null
				Start-Sleep -Seconds 2
				Invoke-Script $script:HostGame 'Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_lamp" ).GetComponent<Rigidbody>().MotionEnabled = false; return "";' | Out-Null
				$was = Get-Parts
				$spot = Get-Slot 30 160 20
				if ( $way -eq 'grab' ) { Use-Hands 'drag' $spot ( [double[]]( $spot[0], $spot[1], 45 ) ) } else { Use-Hands 'reload' $spot }
				Start-Sleep -Seconds 2
				Test-Follows "Hull $way" $was ( Get-Parts )
				Save-Picture "parts-$way"
			}

			# 6: pasted with Blueprint, frozen and loose, then grabbed by the hull.
			foreach ( $frozen in $true, $false ) {
				$side = if ( $frozen ) { 900 } else { -900 }
				$phase = if ( $frozen ) { 'Pasted frozen' } else { 'Pasted loose' }
				Invoke-HostStage $build | Out-Null
				Start-Sleep -Seconds 2
				$source = Get-Parts
				Invoke-Code $script:HostGame $blueprint @{ COPY = 'true'; FROZEN = "$frozen".ToLower(); SIDE = "$side" } | Out-Null
				$pasted = Get-Parts $side
				Judge $phase 'the paste is where it was aimed' ( [math]::Abs( $pasted['jm_hull'].World[1] - $side ) -lt 300 )
				if ( [math]::Abs( $pasted['jm_hull'].World[1] - $side ) -ge 300 ) { continue }
				$lost = @( $source.Keys | Where-Object { $source[$_].On -and -not $pasted.ContainsKey( $_ ) } )
				Judge $phase "every welded part arrives (missing: $( $lost -join ', ' ))" ( $lost.Count -eq 0 )
				if ( $frozen ) {
					$y = $pasted['jm_hull'].World[1]
					Invoke-Script $script:HostGame "var p = Player.FindLocalPlayer(); p.WorldPosition = new Vector3( 20, $y, 0 ); return `"`";" | Out-Null
					$key = @( 'jm_hull', 'jm_wing_left', 'jm_wing_right' )
					Invoke-Script $script:HostGame "foreach ( var n in new[] { `"$( $key -join '", "' )`" } ) Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name == n && MathF.Abs( x.WorldPosition.y - $y ) < 300 ).First().GetComponent<Rigidbody>().MotionEnabled = true; return `"`";" | Out-Null
					Start-Sleep -Seconds 2
				}
				Test-Follows $phase $pasted ( Get-Parts $side )
				Save-Picture "parts-pasted-$( if ( $frozen ) { 'frozen' } else { 'loose' } )"
			}
		}
		catch { $script:Failed.Add( "$_" ); Say "FAIL | run | $_" }
		finally { Invoke-PictureScene 'clear' | Out-Null }
	}
}
catch { $failure = "$_" }
if ( $failure ) { Say "RESULT: FAIL`n$failure" } else { Say 'RESULT: PASS' }
New-Item -ItemType Directory -Force $script:PictureFolder | Out-Null
[IO.File]::WriteAllLines( ( Join-Path $script:PictureFolder 'results.txt' ), $script:Lines )
if ( $failure ) { exit 1 }
