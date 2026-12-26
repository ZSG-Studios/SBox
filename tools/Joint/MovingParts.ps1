<#
.SYNOPSIS
Parts on moving builds: one aircraft of 60 welded roots, used by every case, with Safeguard's rules on and off.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. Starts no editor and no guest.
Cases: a button brought onto the plane with the real Physgun; unfrozen and flown by its thrusters, without and with a
pilot; launched by hand; a forced lag spike in flight; a stranger's part (only when a guest is already connected, else
it says NOT RUN). Safeguard's rules are switched in the same session and put back after.
Every case prints every body: MotionEnabled, speed, offset from its place on the hull, and the worst of both.
Not covered here: a chip, a press and the Wire panel in flight, the duplicator, Blueprint.
Results go to Exports/Joint/parts.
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

# A frozen aircraft: hull, two wings and a tail, four thrusters, a button, a Sign screen, a seat, ten lamps and 38 ribs.
# With the button brought on later that is 60 welded roots. A loose box beside it shows what Safeguard does to a prop.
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
GameObject Slab( string name, Vector3 at, Vector3 size, float mass, GameObject on )
{
	var go = Box( name, at, size, on is null ? Color.White : Color.Green );
	go.GetComponent<Rigidbody>().MassOverride = mass;
	if ( on is not null ) Weld( go, on );
	return go;
}
var hull = Slab( "jm_hull", new Vector3( 220, 0, 14 ), new Vector3( 160, 200, 12 ), 400, null );
var left = Slab( "jm_s_wing_left", new Vector3( 220, 130, 14 ), new Vector3( 160, 60, 12 ), 20, hull );
var right = Slab( "jm_s_wing_right", new Vector3( 220, -130, 14 ), new Vector3( 160, 60, 12 ), 20, hull );
Slab( "jm_s_tail", new Vector3( 320, 0, 14 ), new Vector3( 40, 80, 12 ), 20, hull );
for ( var i = 0; i < 19; i++ )
{
	var x = 160 + i % 5 * 28;
	var y = 172 + i / 5 * 24;
	Slab( "jm_s_rib_l" + i, new Vector3( x, y, 14 ), new Vector3( 22, 20, 12 ), 1, left );
	Slab( "jm_s_rib_r" + i, new Vector3( x, -y, 14 ), new Vector3( 22, 20, 12 ), 1, right );
}
CircuitComponent Put( string name, string id, Vector3 at, GameObject on )
{
	var part = Part( id, name, at, Vector3.Up, on );
	if ( part is not null ) part.GameObject.Name = name;
	return part;
}
for ( var i = 0; i < 4; i++ )
	Put( "jm_p_thruster" + i, "physics.vector_thruster", new Vector3( i < 2 ? 155 : 285, i % 2 == 0 ? 85 : -85, 20 ), hull );
for ( var i = 0; i < 10; i++ )
	Put( "jm_p_lamp" + i, "display.lamp", new Vector3( 270, -63 + i * 14, 20 ), hull );
Put( "jm_p_button", "input.button", new Vector3( 161, -51, 20 ), hull );
var seat = Put( "jm_p_seat", "input.pod", new Vector3( 245, 0, 20 ), hull );
if ( seat is not null && !seat.GameObject.GetComponentInChildren<BaseChair>( true ).IsValid() ) problems.Add( "the pod has no chair" );
var sign = SignServerHost.Spawn( me, SignDesign.Default(), new Transform( new Vector3( 213, 52, 21 ), Rotation.LookAt( Vector3.Up, Vector3.Forward ) ), hull );
if ( sign is null ) problems.Add( "no sign" ); else { sign.Name = "jm_p_sign"; sign.Tags.Add( Mark ); }
Put( "jm_brought", "input.button", new Vector3( 117, -169, 0 ), null );
var loose = Box( "jm_loose", new Vector3( 220, 420, 14 ), new Vector3( 24, 24, 24 ), Color.Red );
loose.GetComponent<Rigidbody>().MotionEnabled = true;
Look( new Vector3( 20, 0, 0 ), new Vector3( 200, 0, 20 ) );
return Done();
'@

# The places every case starts from, taken once, with the button already on the plane.
$keep = @'
var scene = Game.ActiveScene;
var all = scene.GetAllObjects( false ).Where( x => x.Name.StartsWith( "jm_" ) && x.Root == x ).ToList();
Game.Scripting.Globals.Set( "joint.pose", all.ToDictionary( x => x, x => x.WorldTransform ) );
return all.Count( x => x.Name != "jm_loose" ).ToString();
'@

$reset = @'
var player = Player.FindLocalPlayer();
var poses = Game.Scripting.Globals.Get( "joint.pose", new Dictionary<GameObject, Transform>() );
foreach ( var go in poses.Keys )
{
	var chair = go.GetComponentInChildren<BaseChair>( true );
	if ( chair.IsValid() && chair.IsOccupied ) chair.Eject( player.Controller );
}
foreach ( var thruster in Game.ActiveScene.GetAllComponents<CircuitVectorThruster>() ) thruster.Thrust = 0;
foreach ( var (go, pose) in poses )
{
	var body = go.GetComponent<Rigidbody>();
	body.MotionEnabled = false;
	body.Velocity = Vector3.Zero;
	body.AngularVelocity = Vector3.Zero;
	go.WorldTransform = pose;
	go.Network.ClearInterpolation();
}
player.WorldPosition = new Vector3( 20, 0, 0 );
var loose = poses.Keys.First( x => x.Name == "jm_loose" );
loose.GetComponent<Rigidbody>().MotionEnabled = true;
return "";
'@

# Watches every body each tick from the hull's point of view. With __FLY__ it also unfreezes the structure (the parts
# must come by themselves) and runs the thrusters. It ends after __SECONDS__ and leaves a report.
$record = @'
var scene = Game.ActiveScene;
var player = Player.FindLocalPlayer();
var all = scene.GetAllObjects( false ).Where( x => x.Name.StartsWith( "jm_" ) && x.Root == x && x.Name != "jm_loose" ).OrderBy( x => x.Name ).ToList();
var hull = all.First( x => x.Name == "jm_hull" );
var base_ = hull.GetComponent<Rigidbody>();
var place = all.ToDictionary( x => x, x => hull.WorldTransform.PointToLocal( x.WorldPosition ) );
var off = all.ToDictionary( x => x, x => 0f );
var apart = all.ToDictionary( x => x, x => 0f );
var stayed = all.ToDictionary( x => x, x => 0 );
var high = hull.WorldPosition.z;
var began = Time.NowDouble;
double freed = -1, together = -1;
Game.Scripting.Globals.Set( "joint.report", "" );
if ( __PILOT__ ) all.First( x => x.Name == "jm_p_seat" ).GetComponentInChildren<BaseChair>( true ).Sit( player.Controller );
if ( __FLY__ )
{
	foreach ( var go in all.Where( x => x == hull || x.Name.StartsWith( "jm_s_" ) ) ) go.GetComponent<Rigidbody>().MotionEnabled = true;
	var mass = all.Sum( x => x.GetComponent<Rigidbody>().Mass );
	foreach ( var thruster in scene.GetAllComponents<CircuitVectorThruster>() )
		thruster.Thrust = mass * scene.PhysicsWorld.Gravity.Length * 1.25f / (4 * base_.Mass);
}
var token = new GameObject( true, "joint_record" );
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var now = Time.NowDouble;
	if ( freed < 0 && base_.MotionEnabled ) freed = now;
	if ( freed >= 0 && together < 0 && all.All( x => x.GetComponent<Rigidbody>().MotionEnabled ) ) together = now - freed;
	high = MathF.Max( high, hull.WorldPosition.z );
	// Half a second for the parts to come along, then everything counts.
	var counts = freed >= 0 && now - freed > 0.5;
	foreach ( var go in all )
	{
		var body = go.GetComponent<Rigidbody>();
		if ( !counts ) continue;
		off[go] = MathF.Max( off[go], hull.WorldTransform.PointToLocal( go.WorldPosition ).Distance( place[go] ) );
		if ( !body.MotionEnabled ) stayed[go]++;
		apart[go] = MathF.Max( apart[go], (body.Velocity - base_.GetVelocityAtPoint( body.MassCenter )).Length );
	}
	if ( now - began < __SECONDS__ ) return;
	var rows = all.Select( x =>
	{
		var body = x.GetComponent<Rigidbody>();
		return $"{x.Name};{(body.MotionEnabled ? 1 : 0)};{body.Velocity.Length:0};{hull.WorldTransform.PointToLocal( x.WorldPosition ).Distance( place[x] ):0.0};{off[x]:0.0};{apart[x]:0};{stayed[x]}";
	} );
	Game.Scripting.Globals.Set( "joint.report", $"{together:0.00};{high - place[hull].z:0};{hull.WorldRotation.Up.z:0.00}|" + string.Join( "|", rows ) );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "record" );
return Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_hull" ).WorldPosition.z.ToString( "0" );
'@

# One Physgun action on a world point, over as soon as it is done. "drag" carries it to another point, "throw" flicks it
# there and lets go, "reload" unfreezes the whole build.
$hands = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
body.WorldPosition = new Vector3( 20, 0, 0 );
await Task.Delay( 300, cancellationToken );
var from = new Vector3( __FX__f, __FY__f, __FZ__f );
var to = new Vector3( __TX__f, __TY__f, __TZ__f );
var mode = "__MODE__";
Angles Toward( Vector3 at ) => Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
for ( var i = 0; i < 10; i++ ) { controller.EyeAngles = Toward( from ); await Task.Delay( 30, cancellationToken ); }
var start = Rotation.From( Toward( from ) );
var end = Rotation.From( Toward( to ) );
var turn = mode == "throw" ? 0.2f : 0.8f;
var until = mode == "reload" ? 0.4f : mode == "throw" ? 0.8f : 1.6f;
var token = new GameObject( true, "joint_hands" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = (float)(Time.NowDouble - began);
	if ( mode == "reload" ) Sandbox.Input.SetAction( "reload", time > 0.1f && time < 0.3f );
	else
	{
		Sandbox.Input.SetAction( "attack1", time > 0.1f && time < until );
		controller.EyeAngles = Rotation.Slerp( start, end, Math.Clamp( (time - 0.6f) / turn, 0f, 1f ) ).Angles();
	}
	if ( time > until + 0.2f ) token.Destroy();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "hands" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "hands" );
while ( token.IsValid() ) await Task.Delay( 100, cancellationToken );
return new { text = "done" };
'@

# Eight real frames of a fifth of a second each, with the loose box thrown up so that it is awake for them.
$spike = @'
Game.Scripting.Run<string>( "var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == \"jm_loose\" ); go.GetComponent<Rigidbody>().Velocity = new Vector3( 0, 0, 250 ); return \"\";" );
var frames = 0;
var token = new GameObject( true, "joint_spike" );
Action step = () =>
{
	if ( !token.IsValid() ) return;
	System.Threading.Thread.Sleep( 200 );
	if ( ++frames >= 8 ) token.Destroy();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "spike" );
while ( token.IsValid() ) await Task.Delay( 100, cancellationToken );
return new { text = "done" };
'@

# Safeguard's rules and build protection, on or off, in the running host.
$rules = @'
var host = SafeguardHost.For( Game.ActiveScene );
var was = $"{host.Protection};{host.Physics.Rules.Enabled}";
host.Protection = __PROTECT__;
host.Physics.Rules.Enabled = __GUARD__;
SafeguardProtectionHost.Mark( Game.ActiveScene, host.Protection );
return was;
'@

# The guest's own button, dropped onto the hull with what the Physgun sends, raised on the host.
$stranger = @'
var guest = Connection.All.First( x => !x.IsHost );
var hull = scene.GetAllObjects( false ).First( x => x.Name == "jm_hull" );
var own = Part( "input.button", "Stranger button", new Vector3( 220, -320, 20 ), Vector3.Up );
if ( own is null ) return Done();
var go = own.GameObject;
Ownable.Set( go, guest );
go.RunEvent<IPhysgunEvent>( x => x.OnPhysgunPickup() );
go.WorldPosition = new Vector3( 189, -15, 20.5f );
go.RunEvent<IPhysgunEvent>( x => x.OnPhysgunDrop() );
var on = CircuitPartMount.Mounted( go )?.Body;
var welded = on.IsValid() && on.Root == hull;
go.Destroy();
return welded ? "welded" : "refused";
'@

function Wait-State( [string] $What, [scriptblock] $Test, [int] $Seconds = 30 ) {
	$clock = [Diagnostics.Stopwatch]::StartNew()
	while ( $true ) {
		$value = & $Test
		if ( $value ) { return $value }
		if ( $clock.Elapsed.TotalSeconds -gt $Seconds ) { throw "No $What after $Seconds s." }
		Start-Sleep -Milliseconds 200
	}
}
function Invoke-Game( [string] $Code, [hashtable] $With = @{} ) {
	foreach ( $key in $With.Keys ) { $Code = $Code.Replace( "__${key}__", "$( $With[$key] )" ) }
	return Invoke-Script $script:HostGame $Code
}
function Use-Hands( [string] $Mode, $From, $To = $From ) {
	$with = @{ MODE = $Mode; FX = "$($From[0])"; FY = "$($From[1])"; FZ = "$($From[2])"; TX = "$($To[0])"; TY = "$($To[1])"; TZ = "$($To[2])" }
	Invoke-Code $script:HostGame $hands $with | Out-Null
}
# Back to where every case starts. The wait lets each part see itself frozen before the next case moves the build.
function Reset-Build {
	Invoke-Game $reset | Out-Null
	Start-Sleep -Milliseconds 500
}
function Start-Record( [bool] $Fly, [bool] $Pilot, [double] $Seconds ) {
	return Invoke-Game $record @{ FLY = "$Fly".ToLower(); PILOT = "$Pilot".ToLower(); SECONDS = "$Seconds" }
}
# Prints every body and judges them together. $Off is how far a part may be from its place.
function Read-Record( [string] $Case, [double] $Off = 3 ) {
	$report = Wait-State 'report' { Invoke-Game 'return Game.Scripting.Globals.Get( "joint.report", "" );' }
	$head, $rows = $report.Split( '|' )
	$together, $climbed, $upright = $head.Split( ';' )
	Say "NOTE | $Case | all free after $together s, hull climbed $climbed, upright $upright"
	Say "BODY | $Case | name | MotionEnabled | speed | offset | worst offset | worst speed apart from the hull | ticks frozen"
	$frozen = @(); $drifted = @(); $alone = @()
	foreach ( $row in $rows ) {
		$name, $free, $speed, $offset, $worst, $apart, $ticks = $row.Split( ';' )
		Say "BODY | $Case | $name | $free | $speed | $offset | $worst | $apart | $ticks"
		if ( $free -ne '1' -or [int]$ticks -gt 0 ) { $frozen += $name }
		if ( [double]$worst -gt $Off ) { $drifted += $name }
		if ( [double]$apart -gt 40 ) { $alone += $name }
	}
	Judge $Case "all $( $rows.Count ) bodies are there" ( $rows.Count -eq 60 )
	Judge $Case "none stays frozen ($( $frozen -join ', ' ))" ( $frozen.Count -eq 0 -and [double]$together -ge 0 -and [double]$together -lt 0.5 )
	Judge $Case "none is slowed alone ($( $alone -join ', ' ))" ( $alone.Count -eq 0 )
	Judge $Case "none drifts more than $Off from its place ($( $drifted -join ', ' ))" ( $drifted.Count -eq 0 )
	return [double]$climbed
}
function Invoke-Case( [string] $Name, [scriptblock] $Steps ) {
	$clock = [Diagnostics.Stopwatch]::StartNew()
	try { & $Steps }
	catch { $script:Failed.Add( "$Name`: $_" ); Say "FAIL | $Name | $_" }
	Say "TIME | $Name | $( '{0:0.0}' -f $clock.Elapsed.TotalSeconds ) s"
}

$failure = $null
$total = [Diagnostics.Stopwatch]::StartNew()
try {
	Invoke-PictureSession 'joint-parts' {
		$script:Lines.Clear()
		$script:HostGame = $script:HarnessEditorId
		$was = $null
		try {
			$script:was = $null
			Invoke-Case 'Build' {
				Invoke-HostStage $build | Out-Null
				$script:was = Invoke-Game $rules @{ PROTECT = 'true'; GUARD = 'true' }
				Wait-State 'weld on every part' { ( Invoke-Game 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Name.StartsWith( "jm_p_" ) && (CircuitPartMount.Mounted( x ) ?? SignPartMount.Mounted( x )) is not null ).ToString();' ) -eq '17' } | Out-Null
			}
			$was = $script:was

			Invoke-Case 'Physgun onto it' {
				# The target is as far from the eye as the button is, which is how the Physgun carries it.
				Use-Hands 'drag' @( 117, -169, 2 ) @( 215, -30, 22 )
				$on = Wait-State 'weld' { Invoke-Game 'var on = CircuitPartMount.Mounted( Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_brought" ) )?.Body; return on.IsValid() ? on.Root.Name : "";' } 5
				Judge 'Physgun onto it' "the button brought from the floor is welded to the plane (on '$on')" ( $on -like 'jm_*' )
			}
			Invoke-Case 'Keep' { Judge 'Keep' "60 welded roots ($( $script:count = Invoke-Game $keep; $script:count ))" ( $script:count -eq '60' ) }

			foreach ( $on in $true, $false ) {
				$state = if ( $on ) { 'rules on' } else { 'rules off' }
				$flag = "$on".ToLower()
				Invoke-Game $rules @{ PROTECT = $flag; GUARD = $flag } | Out-Null

				foreach ( $pilot in $false, $true ) {
					$case = "Flight$( if ( $pilot ) { ' with pilot' } ), $state"
					Invoke-Case $case {
						Reset-Build
						Start-Record $true $pilot 2 | Out-Null
						$climbed = Read-Record $case
						Judge $case "it flies (climbed $climbed)" ( $climbed -gt 100 )
					}
				}

				Invoke-Case "Launch by hand, $state" {
					Reset-Build
					Start-Record $false $false 7 | Out-Null
					Use-Hands 'reload' @( 168, 26, 20 )
					Use-Hands 'throw' @( 168, 26, 20 ) @( 168, 26, 110 )
					$climbed = Read-Record "Launch by hand, $state" 6
					Judge "Launch by hand, $state" "it left its place (climbed $climbed)" ( $climbed -gt 10 )
				}

				Invoke-Case "Lag spike, $state" {
					Reset-Build
					$start = [double]( Start-Record $true $false 4.5 )
					Wait-State 'take off' { [double]( Invoke-Game 'return Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_hull" ).WorldPosition.z.ToString( "0" );' ) -gt $start + 30 } | Out-Null
					Invoke-Code $script:HostGame $spike | Out-Null
					Read-Record "Lag spike, $state" | Out-Null
					$loose = Invoke-Game 'var b = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_loose" ).GetComponent<Rigidbody>(); return $"{(b.MotionEnabled ? 1 : 0)};{b.Velocity.Length:0}";'
					Say "NOTE | Lag spike, $state | the loose box afterwards (MotionEnabled;speed): $loose"
					Judge "Lag spike, $state" "the loose box is $( if ( $on ) { 'frozen, which shows the spike was seen' } else { 'left alone' } )" ( $loose.StartsWith( '0' ) -eq $on )
				}

				Invoke-Case "Stranger, $state" {
					Reset-Build
					if ( ( Invoke-Game 'return Connection.All.Any( x => !x.IsHost ).ToString();' ) -ne 'True' ) {
						Say "NOT RUN | Stranger, $state | no guest is connected; Extras.ps1 tries this with one"
						return
					}
					$kept = Save-Shares
					try {
						Invoke-Game 'SafeguardMenu.Request( "clear", Guid.Empty, Guid.Empty, "", 0 ); return "";' | Out-Null
						$got = Invoke-HostStage $stranger
						if ( $on ) { Judge "Stranger, $state" "a stranger's part does not weld to the protected build ($got)" ( $got -eq 'refused' ) }
						else { Judge "Stranger, $state" "without protection the same drop welds, so the try was real ($got)" ( $got -eq 'welded' ) }
					}
					finally { Restore-Shares $kept }
				}
			}
		}
		catch { $script:Failed.Add( "$_" ); Say "FAIL | run | $_" }
		finally {
			if ( $was ) {
				$protect, $guard = $was.Split( ';' )
				try { Invoke-Game $rules @{ PROTECT = $protect.ToLower(); GUARD = $guard.ToLower() } | Out-Null }
				catch { $script:Failed.Add( "Putting back Safeguard's rules: $_" ) }
			}
			Invoke-PictureScene 'clear' | Out-Null
		}
	}
}
catch { $failure = "$_" }
Say "TIME | whole run | $( '{0:0}' -f $total.Elapsed.TotalSeconds ) s"
if ( $failure ) { Say "RESULT: FAIL`n$failure" } else { Say 'RESULT: PASS' }
New-Item -ItemType Directory -Force $script:PictureFolder | Out-Null
[IO.File]::WriteAllLines( ( Join-Path $script:PictureFolder 'results.txt' ), $script:Lines )
if ( $failure ) { exit 1 }
