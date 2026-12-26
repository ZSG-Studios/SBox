<#
.SYNOPSIS
Blueprint's zone copy and pasted builds in play: what the box touches is taken, the paste lands at the right height,
one Physgun reload frees a frozen aircraft, and a build copied while moving pastes unfrozen in the same shape.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. One player, hosting nothing: the real tool,
real input. The zone has a wall whose centre is outside the box, a block 400 up, a small welded aircraft carrying two
wired Circuit parts, a block welded to the map, and a block out of reach.
Not covered here: a seated player, Sandbox thrusters and buttons, rope, no-collide, ragdoll, decal, save and load.
Results and pictures go to Exports/Joint/blueprint. Look at the pictures: outlines, the box on the floor, notices.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
. "$root\tools\Workshop\Pictures.ps1"
. "$PSScriptRoot\Guest.ps1"
$script:PictureFolder = Join-Path $root 'Exports\Joint\blueprint'
$script:Lines = [Collections.Generic.List[string]]::new()
function Judge( [string] $Phase, [string] $What, [bool] $Ok ) {
	if ( $Ok ) { Say "PASS | $Phase | $What" } else { Say "FAIL | $Phase | $What"; $script:Failed.Add( "$Phase`: $What" ) }
}

$build = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var away = new Vector3( -1, 0, 0 );
FixedJoint Weld( GameObject first, GameObject second )
{
	var anchor = new GameObject( second, false, "weld" ); anchor.Tags.Add( "constraint" );
	var holder = new GameObject( first, false, "weld" ); holder.Tags.Add( "constraint" );
	var joint = holder.AddComponent<FixedJoint>(); joint.Body = anchor;
	anchor.Enabled = true; holder.Enabled = true;
	return joint;
}
Box( "jz_wall", new Vector3( 300, 330, 25 ), new Vector3( 24, 200, 24 ), Color.Red );
Box( "jz_float", new Vector3( 300, 120, 400 ), new Vector3( 32, 32, 32 ), Color.Blue );
Box( "jz_outside", new Vector3( 800, 0, 16 ), new Vector3( 32, 32, 32 ), Color.Yellow );
var hull = Box( "jz_hull", new Vector3( 320, -80, 32 ), new Vector3( 96, 48, 16 ), Color.White );
var left = Box( "jz_wing_left", new Vector3( 320, -32, 32 ), new Vector3( 32, 48, 8 ), Color.Green );
var right = Box( "jz_wing_right", new Vector3( 320, -128, 32 ), new Vector3( 32, 48, 8 ), Color.Green );
Weld( left, hull );
Weld( right, hull );
var lamp = Part( "display.lamp", "JZ lamp", new Vector3( 300, -80, 40 ), Vector3.Up, hull );
var button = Part( "input.button", "JZ button", new Vector3( 340, -80, 40 ), Vector3.Up, hull );
Wire( button, "Out", lamp, "On" );
var pinned = Box( "jz_mapweld", new Vector3( 420, 120, 14 ), new Vector3( 28, 28, 28 ), Color.Black );
var ground = scene.Trace.Ray( new Vector3( 420, 120, -1 ), new Vector3( 420, 120, -500 ) ).IgnoreGameObjectHierarchy( pinned ).Run();
if ( ground.GameObject.IsValid() ) Weld( pinned, ground.GameObject ); else problems.Add( "no map floor to weld to" );
Look( new Vector3( 0, 0, 0 ), new Vector3( 300, 0, 0 ) );
return Done();
'@

# A shipped door with Circuit's keypad fitted, inside the zone and next to the other things.
$door = @'
var model = Model.Load( "models/sbox/doors/door_b/door_b.vmdl" );
var size = model.Bounds.Size;
var door = Stand( "models/sbox/doors/door_b/door_b.vmdl", 450, -170, size.x > size.y ? 90f : 0f );
door.Name = "jz_door";
CircuitLimits.Reset();
var fit = CircuitDoorInstall.Hooks().Fit( new CircuitDoorRequest { Caller = me, Target = door, Hardware = "keypad", Label = "Joint door", District = 1 } );
if ( fit is null || !fit.Ok || !door.GetComponent<CircuitDoorDevice>().IsValid() ) return "FAILED keypad: " + fit?.Reason;
return Done();
'@

# Shared by the bodies below: the player, the tool, one key press held for a moment, and what is on the screen.
$common = @'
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
IEnumerable<Sandbox.UI.Panel> Under( Sandbox.UI.Panel from ) => from.Children.SelectMany( x => Under( x ).Prepend( x ) );
string Drawn() => string.Join( " / ", Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( x => x.GetPanel() ).Where( x => x is not null )
	.SelectMany( x => Under( x ) ).OfType<Sandbox.UI.Label>().Select( x => x.Text ).Where( x => !string.IsNullOrEmpty( x ) ).Distinct() );
GameObject[] Named( string name ) => Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name == name ).ToArray();
'@

# Area copy with the real tool, aimed at the floor in the middle of the zone.
$copy = @'
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"blueprint\" ); return \"\";" );
body.WorldPosition = new Vector3( 0, 0, 0 );
await Task.Delay( 900, cancellationToken );
Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); t.Clipboard.Clear(); t.AreaSelect = true; t.AreaSize = 512; t.AreaConnected = true; return \"\";" );
for ( var i = 0; i < 20; i++ ) { Aim( new Vector3( 300, 0, 0 ) ); await Task.Delay( 30, cancellationToken ); }
await Tap( "attack2" );
await Task.Delay( 2500, cancellationToken );
var held = Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); return t.CopyCount + \"|\" + (t.CopyText ?? \"\");" );
var split = held.IndexOf( '|' );
var text = held.Substring( split + 1 );
var names = new[] { "jz_wall", "jz_float", "jz_outside", "jz_hull", "jz_wing_left", "jz_wing_right", "jz_mapweld", "jz_door", "JZ lamp", "JZ button" };
return new { count = int.Parse( held.Substring( 0, split ) ), has = string.Join( ",", names.Where( x => text.Contains( x ) ) ), drawn = Drawn() };
'@

# One paste of what is held, then what arrived: heights, shape and which bodies are free, at once and 4 s later.
$paste = @'
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"blueprint\" ); return \"\";" );
body.WorldPosition = new Vector3( 0, __SIDE__, 0 );
await Task.Delay( 900, cancellationToken );
Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); t.PasteFrozen = __FROZEN__; t.PasteAtOriginal = false; t.KeepConstraints = true; return \"\";" );
for ( var i = 0; i < 20; i++ ) { Aim( new Vector3( 300, __SIDE__, 0 ) ); await Task.Delay( 30, cancellationToken ); }
var before = Game.ActiveScene.GetAllObjects( false ).Select( x => x.Id ).ToHashSet();
await Tap( "attack1" );
var names = new[] { "jz_wall", "jz_float", "jz_hull", "jz_wing_left", "jz_wing_right", "jz_mapweld", "jz_door" };
GameObject New( string name ) => Named( name ).FirstOrDefault( x => !before.Contains( x.Id ) );
GameObject Part( string label ) => Game.Scripting.Run<GameObject>( "return Game.ActiveScene.GetAllComponents<CircuitComponent>().Where( x => x.WireLabel == \"" + label + "\" && MathF.Abs( x.WorldPosition.y - __SIDE__ ) < 400 ).Select( x => x.GameObject ).LastOrDefault();" );
for ( var i = 0; i < 40 && names.Any( x => New( x ) is null ); i++ ) await Task.Delay( 100, cancellationToken );
var found = names.Select( x => (Name: x, Object: New( x )) ).Where( x => x.Object is not null ).ToList();
foreach ( var label in new[] { "JZ lamp", "JZ button" } )
	if ( Part( label ) is { } part && !before.Contains( part.Id ) ) found.Add( (label, part) );
string Offsets()
{
	var hull = found.FirstOrDefault( x => x.Name == "jz_hull" ).Object;
	if ( !hull.IsValid() ) return "";
	return string.Join( ",", found.Where( x => x.Name is "jz_wing_left" or "jz_wing_right" or "JZ lamp" or "JZ button" ).OrderBy( x => x.Name )
		.Select( x => x.Name + "=" + x.Object.WorldPosition.Distance( hull.WorldPosition ).ToString( "0.0" ) ) );
}
string Free() => string.Join( ",", found.Where( x => x.Object.IsValid() && x.Object.GetComponent<Rigidbody>() is { MotionEnabled: true } ).Select( x => x.Name ) );
var first = Offsets();
var wallAt = found.FirstOrDefault( x => x.Name == "jz_wall" ).Object;
var height = wallAt.IsValid() ? wallAt.WorldPosition.z : -9999f;
await Task.Delay( 4000, cancellationToken );
return new { got = string.Join( ",", found.Select( x => x.Name ) ), first, later = Offsets(), free = Free(), height, drawn = Drawn() };
'@

# One Physgun reload on the pasted hull.
$reload = @'
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
var hull = Named( "jz_hull" ).Last();
body.WorldPosition = hull.WorldPosition.WithZ( 0 ) + new Vector3( -220, 0, 0 );
await Task.Delay( 900, cancellationToken );
for ( var i = 0; i < 20; i++ ) { Aim( hull.WorldPosition ); await Task.Delay( 30, cancellationToken ); }
await Tap( "reload" );
await Task.Delay( 600, cancellationToken );
var near = Game.ActiveScene.GetAllObjects( false ).Where( x => x.GetComponent<Rigidbody>() is not null && x.WorldPosition.Distance( hull.WorldPosition ) < 90 ).ToArray();
return new { bodies = near.Length, still = string.Join( ",", near.Where( x => !x.GetComponent<Rigidbody>().MotionEnabled ).Select( x => x.Name ) ) };
'@

# The source aircraft goes free and drifts, so the second copy is of a moving build.
$fly = @'
foreach ( var name in new[] { "jz_hull", "jz_wing_left", "jz_wing_right" } )
{
	var go = scene.GetAllObjects( false ).First( x => x.Name == name && MathF.Abs( x.WorldPosition.y ) < 200 );
	foreach ( var part in go.GetComponentsInChildren<Rigidbody>( true ) ) { part.MotionEnabled = true; part.Velocity = new Vector3( 0, 0, 140 ); }
}
return Done();
'@

function Invoke-Zone( [string] $Body, [hashtable] $With = @{} ) { Invoke-Code $script:HostGame ( $common + "`n" + $Body ) $With }
function Test-Paste( [string] $Phase, [int] $Side, [bool] $Frozen, $Held ) {
	$got = Invoke-Zone $paste @{ SIDE = "$Side"; FROZEN = "$Frozen".ToLower() }
	Say "NOTE | $Phase | arrived: $( $got.got )"
	Say "NOTE | $Phase | from the hull at once: $( $got.first ); 4 s later: $( $got.later )"
	Say "NOTE | $Phase | free bodies: $( $got.free ); wall centre height $( $got.height )"
	Say "NOTE | $Phase | on screen: $( $got.drawn )"
	$missing = @( "$( $Held.has )".Split( ',' ) | Where-Object { $_ -and "$( $got.got )".Split( ',' ) -notcontains $_ } )
	Judge $Phase "everything copied arrives (missing: $( $missing -join ', ' ))" ( $missing.Count -eq 0 )
	Judge $Phase 'the aircraft keeps its shape' ( $got.first -and $got.first -eq $got.later )
	return $got
}

$failure = $null
try {
	Invoke-PictureSession 'joint-blueprint' {
		$script:Lines.Clear()
		$script:HostGame = $script:HarnessEditorId
		try {
			Invoke-HostStage $build | Out-Null
			$fitted = $true
			try { Invoke-HostStage $door | Out-Null } catch { $fitted = $false; $script:Failed.Add( "$_" ); Say "FAIL | Door | NOT TESTED, the keypad could not be fitted: $_" }
			$held = Invoke-Zone $copy
			Save-Picture 'zone-copied'
			Say "NOTE | Copy | $( $held.count ) objects held: $( $held.has )"
			Say "NOTE | Copy | on screen: $( $held.drawn )"
			foreach ( $name in 'jz_wall', 'jz_float', 'jz_hull', 'jz_wing_left', 'jz_wing_right', 'JZ lamp', 'JZ button' ) { Judge 'Copy' "the zone takes $name" ( "$( $held.has )".Split( ',' ) -contains $name ) }
			Judge 'Copy' 'the block out of reach is left' ( "$( $held.has )" -notmatch 'jz_outside' )

			$frozen = Test-Paste 'Paste frozen' 900 $true $held
			Save-Picture 'zone-pasted-frozen'
			if ( $fitted ) {
				$doors = Invoke-Script $script:HostGame 'return string.Join( ",", Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name == "jz_door" && x.WorldPosition.y > 500 ).Select( x => x.GetComponent<CircuitDoorDevice>( true ).IsValid() ? "locked" : "plain" ) );'
				Judge 'Door' "the door is copied and arrives without the lock ($doors)" ( "$( $held.has )".Split( ',' ) -contains 'jz_door' -and $doors -eq 'plain' )
				$told = @( "$( $held.drawn )" -split ' / ' | Where-Object { $_ -match 'door' } )
				Say "NOTE | Door | notices naming a door after the copy: $( $told -join ' // ' )"
				Judge 'Door' "one notice names the door ($( $told.Count ) texts)" ( $told.Count -eq 1 )
			}
			Judge 'Paste frozen' "it lands at the height it was copied at (wall centre $( $frozen.height ), built at 25)" ( [math]::Abs( $frozen.height - 25 ) -lt 4 )
			Judge 'Paste frozen' "it arrives frozen (free: $( $frozen.free ))" ( -not $frozen.free )
			$let = Invoke-Zone $reload
			Judge 'Paste frozen' "one Physgun reload frees the whole aircraft, $( $let.bodies ) bodies (still frozen: $( $let.still ))" ( $let.bodies -ge 3 -and -not $let.still )
			Save-Picture 'zone-reloaded'

			Invoke-HostStage $build | Out-Null
			Invoke-HostStage $fly | Out-Null
			$moving = Invoke-Zone $copy
			$loose = Test-Paste 'Paste moving, unfrozen' -900 $false $moving
			Save-Picture 'zone-pasted-moving'
			Judge 'Paste moving, unfrozen' "the aircraft comes free (free: $( $loose.free ))" ( "$( $loose.free )" -match 'jz_hull' )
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
