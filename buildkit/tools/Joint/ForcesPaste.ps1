# Covers: circuit, blueprint
<#
.SYNOPSIS
A pasted force part behaves as its original, and a Servo takes a hinge made with Sandbox's own Motor tool (finding 44).

.DESCRIPTION
Case functions for Run-Joint.ps1. Only definitions: Test-JointForcesPaste.
Paste: an old thruster (NewPush off, Thrust 0) and a new one, each on its own loose prop with a constant welded to the
prop and wired to On, are copied and pasted with Blueprint (real tool and real clicks) and with Sandbox's Duplicator
(the tool's own Copy and Duplicate, which its clicks call). Original and copy are lifted and their push is measured.
The thruster sits on top, so out of its nose is up (old, +1500) and into the surface is down (new, -1500).
Servo: the motor is made by two real clicks of Sandbox's Motor tool. Sandbox has no tool that makes a plain hinge, so
there is no other player-made hinge to try.
#>

$pasteClear = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && (x.Tags.Has( Mark ) || x.Name.StartsWith( "fp_" ) || x.Name.StartsWith( "fs_" ) ||
	x.GetComponent<CircuitComponent>() is { } part && (part.WireLabel == "fp_part" || part.WireLabel == "fp_const")) ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
return Done();
'@

$pasteBuild = @'
var prop = Box( "fp_prop", new Vector3( 220, 0, 24 ), new Vector3( 60, 60, 24 ), Color.White );
// Heavy, so the two parts on it change the old rule's number by next to nothing.
prop.GetComponent<Rigidbody>().MassOverride = 500;
var part = Part( "physics.vector_thruster", "fp_part", new Vector3( 220, 0, 36 ), Vector3.Up, prop );
var constant = Part( "input.constant", "fp_const", new Vector3( 220, 30, 24 ), new Vector3( 0, 1, 0 ), prop ) as CircuitConstant;
if ( part is null || constant is null ) return Done();
if ( "__OLD__" == "true" )
{
	var thrust = part as CircuitVectorThruster;
	thrust.NewPush = false;
	thrust.Thrust = 0;
}
constant.Value = 1;
constant.RunEvaluate();
Wire( constant, "Out", part, "On" );
Look( new Vector3( 0, 0, 0 ), new Vector3( 220, 0, 24 ) );
return Done();
'@

$pasteIds = 'return string.Join( ",", Game.ActiveScene.GetAllComponents<CircuitVectorThruster>().Select( x => x.GameObject.Id.ToString() ) );'

$pasteEquip = @'
player.GetComponent<PlayerInventory>().SetToolMode( "duplicator" );
return Done();
'@

# The tool's own two calls: the copy of the aimed prop with all that is joined to it, and one paste 600 to the left.
$pasteDupe = @'
var tool = HeldTool() as DuplicatorTool;
if ( tool is null ) return "FAILED the Duplicator is not held";
var prop = scene.GetAllObjects( false ).First( x => x.Name == "fp_prop" && x.Root == x );
var at = new Transform( prop.WorldPosition, Rotation.Identity );
tool.Copy( prop, at, false );
if ( tool.CopiedJson is null ) return "FAILED the Duplicator holds no copy";
tool.Duplicate( new Transform( at.Position + new Vector3( 0, 600, 0 ), at.Rotation ) );
return Done();
'@

$pasteForget = @'
if ( HeldTool() is DuplicatorTool tool ) tool.Load( null );
return Done();
'@

# Blueprint, driven as a player drives it. Editor script: aim, then the tool's own buttons.
$pasteInput = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
async Task<bool> Until( Func<bool> done, double seconds )
{
	var end = Time.NowDouble + seconds;
	while ( !done() )
	{
		if ( Time.NowDouble > end ) return false;
		await Task.Delay( 50, cancellationToken );
	}
	return true;
}
async Task Aim( Vector3 at )
{
	for ( var i = 0; i < 10; i++ )
	{
		controller.EyeAngles = Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
		await Task.Delay( 30, cancellationToken );
	}
}
async Task Tap( string action )
{
	var token = new GameObject( true, "joint_tap" );
	var began = Time.NowDouble;
	Action step = () =>
	{
		if ( !token.IsValid() ) return;
		var time = Time.NowDouble - began;
		Sandbox.Input.SetAction( action, time > 0.05 && time < 0.2 );
		if ( time > 0.3 ) token.Destroy();
	};
	Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "tap" );
	Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "tap" );
	await Until( () => !token.IsValid(), 3 );
}
'@

$pasteBlueprint = @'
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"blueprint\" ); return \"\";" );
body.WorldPosition = new Vector3( 0, 0, 0 );
await Until( () => Game.Scripting.Run<string>( "return (Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() is BlueprintTool).ToString();" ) == "True", 5 );
var was = Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); var was = t.AreaSelect + \"|\" + t.PasteFrozen + \"|\" + t.PasteAtOriginal + \"|\" + t.KeepConstraints; t.Clipboard.Clear(); t.AreaSelect = false; t.PasteFrozen = true; t.PasteAtOriginal = false; t.KeepConstraints = true; return was;" );
// A tool just switched to reads no button while it is still being drawn.
await Task.Delay( 1500, cancellationToken );
// The toolgun takes a moment to come out, and takes no click until it has.
await Task.Delay( 900, cancellationToken );
await Aim( new Vector3( 220, 0, 24 ) );
await Tap( "attack2" );
int Held() => int.Parse( Game.Scripting.Run<string>( "return ((BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode()).CopyCount.ToString();" ) );
await Until( () => Held() >= 3, 10 );
var held = Held();
body.WorldPosition = new Vector3( 0, 600, 0 );
await Task.Delay( 600, cancellationToken );
await Aim( new Vector3( 220, 600, 0 ) );
await Tap( "attack1" );
var arrived = await Until( () => Game.Scripting.Run<string>( "return Game.ActiveScene.GetAllComponents<CircuitVectorThruster>().Count().ToString();" ) == "2", 15 );
return new { held, arrived, was };
'@

# Only after a copy that held too little: whether the click reached the host, and what the host answers to the same copy.
$pasteWhy = @'
var prop = scene.GetAllObjects( false ).First( x => x.Name == "fp_prop" && x.Root == x );
var session = BlueprintCallers.For( me );
var since = RealTime.Now - session.LastCopy;
var active = player.GetComponent<PlayerInventory>().ActiveWeapon;
var held = active.IsValid() ? active.GameObject.Name : "nothing";
var result = BlueprintHost.Hooks().Copy( new BlueprintSelection { Caller = me, Target = prop, Point = prop.WorldPosition } );
var answer = result.Refused ? result.Reason : "accepted, " + result.Total + " objects";
session.CopyJob?.Stop();
return "in hand " + held + " | last copy the host took " + since.ToString( "0" ) + " s ago | the same copy asked of the host: " + answer;
'@

$pasteRestore = @'
var was = "__WAS__".Split( '|' );
player.GetComponent<PlayerInventory>().SetToolMode( "blueprint" );
if ( was.Length == 4 && HeldTool() is BlueprintTool t )
{
	t.Clipboard.Clear();
	t.AreaSelect = bool.Parse( was[0] ); t.PasteFrozen = bool.Parse( was[1] ); t.PasteAtOriginal = bool.Parse( was[2] ); t.KeepConstraints = bool.Parse( was[3] );
}
Look( new Vector3( 0, 0, 0 ), new Vector3( 220, 0, 0 ) );
return Done();
'@

# Lifts one build clear of the ground, lets it go and reads the push along z, then freezes it again. The push is taken over
# the physics steps that ran, not the clock: in a slow frame Sandbox runs two steps at most and the clock goes on.
$pasteMeasure = @'
var thruster = scene.GetAllComponents<CircuitVectorThruster>().FirstOrDefault( x => x.GameObject.Id.ToString() == "__ID__" );
if ( thruster is null ) return "FAILED no thruster";
var hull = CircuitPartMount.Mounted( thruster.GameObject )?.Body;
if ( hull is null || !hull.IsValid() ) return "FAILED the thruster is welded to nothing";
var parts = scene.GetAllComponents<CircuitComponent>().Where( x => CircuitPartMount.Mounted( x.GameObject )?.Body == hull ).Select( x => x.GameObject ).ToList();
var all = parts.Append( hull ).ToArray();
var wired = thruster.Wires.Any( x => x.Input == "On" && x.Source is not null && parts.Contains( x.Source.GameObject ) );
if ( hull.WorldPosition.z < 300 ) foreach ( var go in all ) go.WorldPosition += new Vector3( 0, 0, 600 );
foreach ( var go in all ) { var body = go.GetComponent<Rigidbody>(); if ( body.IsValid() ) { body.Gravity = true; body.MotionEnabled = true; } }
var base_ = hull.GetComponent<Rigidbody>();
Game.Scripting.Globals.Set( "joint.paste", "" );
var token = new GameObject( true, "joint_paste" );
var started = Time.NowDouble;
double first = -1;
var from = Vector3.Zero;
var steps = 0;
var without = 0;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var now = Time.NowDouble;
	if ( now - started < 0.15 ) return;
	if ( first < 0 ) { first = now; from = base_.Velocity; return; }
	steps++;
	if ( thruster.LastForce.IsNearZeroLength ) without++;
	if ( steps < 20 ) return;
	var push = (base_.Velocity - from) / (steps * Time.Delta) - scene.PhysicsWorld.Gravity;
	var lost = (int)Math.Round( (now - first) / Time.Delta ) - steps;
	foreach ( var go in all ) { var body = go.GetComponent<Rigidbody>(); if ( body.IsValid() ) body.MotionEnabled = false; }
	var c = System.Globalization.CultureInfo.InvariantCulture;
	Game.Scripting.Globals.Set( "joint.paste", push.z.ToString( "0", c ) + ";" + thruster.NewPush + ";" + wired + ";" + thruster.Thrust.ToString( "0", c ) + ";" + without + ";" + lost );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "paste" );
return Done();
'@

function Measure-Pasted( [string] $Id ) {
	Invoke-HostStage $pasteMeasure.Replace( '__ID__', $Id ) | Out-Null
	$read = @{ got = '' }
	Wait-State -What 'the push of a thruster' -Seconds 10 { $read.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.paste", "" );'; $read.got }
	$n = $read.got.Split( ';' )
	return [pscustomobject]@{ Z = [double]::Parse( $n[0], [Globalization.CultureInfo]::InvariantCulture ); NewPush = $n[1]; Wired = $n[2]; Thrust = $n[3]; Ticks = "$($n[4]) of 20 steps without push, $($n[5]) steps lost to slow frames" }
}

function Test-PasteKeeps( [string] $With, [bool] $Old ) {
	$case = "$With, $( if ( $Old ) { 'old' } else { 'new' } ) thruster"
	$want = if ( $Old ) { 1500 } else { -1500 }
	$was = ''
	try {
		Invoke-HostStage $pasteClear | Out-Null
		Invoke-HostStage $pasteBuild.Replace( '__OLD__', "$Old".ToLowerInvariant() ) | Out-Null
		$source = Invoke-Script $script:HostGame $pasteIds
		# The wire takes a few ticks, and the tools aim at what physics already has.
		Start-Sleep -Milliseconds 500
		if ( $With -eq 'Blueprint' ) {
			$got = Invoke-Code $script:HostGame ( $pasteInput + "`n" + $pasteBlueprint )
			$was = $got.was
			Judge $case "the prop, the thruster and the constant are copied ($( $got.held )) and arrive" ( $got.held -eq 3 -and $got.arrived )
			if ( $got.held -ne 3 ) { Say "NOTE | $case | $( Invoke-HostStage $pasteWhy )" }
		}
		else {
			Invoke-HostStage $pasteEquip | Out-Null
			Wait-State -What 'the Duplicator held' { ( Invoke-Script $script:HostGame 'return (Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() is DuplicatorTool).ToString();' ) -eq 'True' }
			Invoke-HostStage $pasteDupe | Out-Null
		}
		Wait-State -What 'the pasted thruster' -Seconds 20 { @( ( Invoke-Script $script:HostGame $pasteIds ).Split( ',' ) | Where-Object { $_ } ).Count -eq 2 }
		$copy = @( ( Invoke-Script $script:HostGame $pasteIds ).Split( ',' ) | Where-Object { $_ -and $_ -ne $source } )[0]
		Start-Sleep -Seconds 1
		$original = Measure-Pasted $source
		$pasted = Measure-Pasted $copy
		Say "FORCE | paste, $case | original z $($original.Z), NewPush $($original.NewPush) | copy z $($pasted.Z), NewPush $($pasted.NewPush), wired $($pasted.Wired), Thrust $($pasted.Thrust) | original: $($original.Ticks) | copy: $($pasted.Ticks)"
		Judge $case "the original pushes $want (z $($original.Z), wired $($original.Wired))" ( [math]::Abs( $original.Z - $want ) -le 150 -and $original.Wired -eq 'True' )
		Judge $case "the copy keeps NewPush $($original.NewPush) ($($pasted.NewPush))" ( $pasted.NewPush -eq $original.NewPush -and $pasted.NewPush -eq "$( -not $Old )" )
		Judge $case "the copy's On is wired to its own constant ($($pasted.Wired))" ( $pasted.Wired -eq 'True' )
		Judge $case "the copy pushes as the original (z $($pasted.Z), original $($original.Z))" ( [math]::Abs( $pasted.Z - $want ) -le 150 -and [math]::Abs( $pasted.Z - $original.Z ) -le 75 )
	}
	catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
	finally {
		try {
			if ( $With -eq 'Blueprint' ) { Invoke-HostStage $pasteRestore.Replace( '__WAS__', "$was" ) | Out-Null }
			else { Invoke-HostStage $pasteForget | Out-Null }
			Invoke-HostStage $pasteClear | Out-Null
		}
		catch { Say "NOTE | $case | cleaning up: $_" }
	}
}

# A frozen base and a frozen 100 kg arm beside it, both low enough to click.
$motorBuild = @'
Box( "fs_base", new Vector3( 220, 0, 12 ), new Vector3( 40, 40, 24 ), Color.White );
var arm = Box( "fs_arm", new Vector3( 220, 75, 40 ), new Vector3( 20, 100, 10 ), Color.Green );
arm.GetComponent<Rigidbody>().MassOverride = 100;
player.GetComponent<PlayerInventory>().SetToolMode( "MotorTool" );
// A constraint tool keeps its first click. With that object gone it takes no left click until it is put away.
var stage = HeldTool()?.Description ?? "no tool in hand";
if ( HeldTool() is MotorTool held ) { held.Enabled = false; held.Enabled = true; }
Look( new Vector3( 0, 0, 0 ), new Vector3( 215, 0, 24 ) );
return problems.Count == 0 ? stage : Done();
'@

# The base's top, then the arm: the hinge's axis is the first surface's normal.
$motorClicks = @'
body.WorldPosition = new Vector3( 0, 0, 0 );
await Until( () => Game.Scripting.Run<string>( "return (Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() is MotorTool).ToString();" ) == "True", 5 );
var was = Game.Scripting.Run<string>( "var t = (MotorTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); var was = t.StartActive + \"|\" + t.FlipAxis + \"|\" + t.Reversed + \"|\" + t.Limited; t.StartActive = __ACTIVE__; t.FlipAxis = false; t.Reversed = false; t.Limited = false; return was;" );
await Task.Delay( 300, cancellationToken );
await Aim( new Vector3( 215, 0, 24 ) );
await Tap( "attack1" );
await Task.Delay( 400, cancellationToken );
await Aim( new Vector3( 210, 60, 40 ) );
await Tap( "attack1" );
var made = await Until( () => Game.Scripting.Run<string>( "return Game.ActiveScene.GetAllComponents<MotorEntity>().Any( x => x.Joint.IsValid() && x.Joint.GameObject.Parent?.Name == \"fs_base\" && x.Joint.Body.IsValid() && x.Joint.Body.Root.Name == \"fs_arm\" ).ToString();" ) == "True", 5 );
var hinges = made ? "" : Game.Scripting.Run<string>( "return string.Join( \", \", Game.ActiveScene.GetAllComponents<MotorEntity>().Where( x => x.Joint.IsValid() && x.Joint.GameObject.Parent?.Name == \"fs_base\" ).Select( x => x.Joint.Body.IsValid() ? x.Joint.Body.Root.Name : \"nothing\" ) );" );
return new { made, was, hinges };
'@

$motorRestore = @'
player.GetComponent<PlayerInventory>().SetToolMode( "MotorTool" );
var was = "__WAS__".Split( '|' );
if ( was.Length == 4 && HeldTool() is MotorTool t )
{
	t.StartActive = bool.Parse( was[0] ); t.FlipAxis = bool.Parse( was[1] ); t.Reversed = bool.Parse( was[2] ); t.Limited = bool.Parse( was[3] );
}
return Done();
'@

# Links the clicked motor to a new Servo. A motor the Servo refuses is only reported; one it takes is driven out and
# back, then run by the motor's own input, after which the Servo has to leave it alone.
# The motor starts slowly: about 1 degree in the first quarter second it is watched, 15 in one and a half.
$motorTrial = @'
var frame = scene.GetAllObjects( false ).First( x => x.Name == "fs_base" );
var arm = scene.GetAllObjects( false ).First( x => x.Name == "fs_arm" );
var motor = scene.GetAllComponents<MotorEntity>().First( x => x.Joint.IsValid() && x.Joint.GameObject.Parent == frame );
var joint = motor.Joint;
arm.GetComponent<Rigidbody>().MotionEnabled = true;
var part = Part( "physics.servo", "fs_servo", new Vector3( 220, -20, 12 ), new Vector3( 0, -1, 0 ), frame );
var on = Part( "input.constant", "fs_on", new Vector3( 300, -300, 20 ), Vector3.Up ) as CircuitConstant;
var servo = part as CircuitServo;
if ( servo is null || on is null ) return Done();
// The part may have linked the hinge by itself, and Toggle would then unlink it.
if ( !servo.Targets.Contains( joint ) ) servo.Toggle( joint );
var taken = servo.Targets.Contains( joint );
if ( !taken )
{
	arm.GetComponent<Rigidbody>().MotionEnabled = false;
	return "refused;" + motor.StartActive + ";" + joint.Motor;
}
on.Value = 0; on.RunEvaluate(); Wire( on, "Out", part, "On" );
if ( problems.Count > 0 ) return Done();
Game.Scripting.Globals.Set( "joint.motor", "" );
var token = new GameObject( true, "joint_motor" );
var began = Time.NowDouble;
var stage = 0;
var reached = -1.0;
var again = false;
var angle = 0f;
var read = new List<string>();
var c = System.Globalization.CultureInfo.InvariantCulture;
string Now() => "count " + servo.Output( "Count" ).Number.ToString( "0", c ) + " mode " + joint.Motor;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var t = Time.NowDouble - began;
	if ( stage == 0 && t > 0.5 ) { on.Value = 1; on.RunEvaluate(); stage = 1; }
	else if ( stage == 1 && reached < 0 && MathF.Abs( joint.Angle - 90 ) <= 1 ) reached = t - 0.5;
	if ( stage == 1 && t > 3.5 ) { read.Add( Now() ); read.Add( joint.Angle.ToString( "0", c ) ); on.Value = 0; on.RunEvaluate(); stage = 2; }
	else if ( stage == 2 && t > 6 ) { read.Add( joint.Angle.ToString( "0", c ) ); motor.ForwardSignal( 1 ); stage = 3; }
	else if ( stage == 3 && t > 6.5 ) { again = servo.Toggle( joint ); angle = joint.Angle; on.Value = 1; on.RunEvaluate(); stage = 4; }
	else if ( stage == 4 && t > 8 )
	{
		read.Add( Now() );
		read.Add( again.ToString() );
		read.Add( MathF.Abs( joint.Angle - angle ).ToString( "0", c ) );
		read.Add( "spring " + joint.Frequency.ToString( "0.##", c ) + " " + joint.DampingRatio.ToString( "0.##", c ) + " torque " + joint.MaxTorque.ToString( "0", c ) + " of the motor's " + (motor.Torque * 200000).ToString( "0", c ) );
		Game.Scripting.Globals.Set( "joint.motor", reached.ToString( "0.00", c ) + ";" + string.Join( ";", read ) );
		arm.GetComponent<Rigidbody>().MotionEnabled = false;
		token.Destroy();
	}
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "motor" );
return "taken";
'@

function Test-ToolMotor( [bool] $Active ) {
	$case = "servo on a Motor tool hinge, Start Active $( if ( $Active ) { 'on' } else { 'off' } )"
	$was = ''
	try {
		Invoke-HostStage $pasteClear | Out-Null
		$stage = Invoke-HostStage $motorBuild
		Say "NOTE | $case | the Motor tool before it was put away: $stage (stage1: it was still waiting for a second click)"
		Start-Sleep -Milliseconds 500
		$got = Invoke-Code $script:HostGame ( $pasteInput + "`n" + $motorClicks.Replace( '__ACTIVE__', "$Active".ToLowerInvariant() ) )
		$was = $got.was
		if ( -not $got.made ) { Say "NOTE | $case | hinges on fs_base go to: [$( $got.hinges )] (empty: no hinge at all)" }
		if ( -not $got.made ) { throw 'two clicks of the Motor tool made no hinge from the base to the arm' }
		$first = Invoke-HostStage $motorTrial
		if ( $Active ) {
			Say "FORCE | $case | $first"
			Judge $case "a motor that runs by itself is not taken and its hinge is not touched ($first)" ( $first -eq 'refused;True;Disabled' )
			return
		}
		if ( $first -ne 'taken' ) { throw "Toggle does not take the idle motor ($first)" }
		$read = @{ got = '' }
		Wait-State -What 'the motor read' -Seconds 20 { $read.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.motor", "" );'; $read.got }
		# reached after; state and angle at 3.5 s; angle after off; state once the motor runs; taken again; degrees moved; its spring and torque.
		$n = @( $read.got.Split( ';' ) )
		Say "FORCE | $case | $($n -join ' | ')"
		Judge $case "the Servo takes it and moves it to 90 degrees in 1 to 2.5 s (reached $($n[0]) s, $($n[1]), angle $($n[2]))" ( [double] $n[0] -ge 0.8 -and [double] $n[0] -le 2.5 -and $n[1] -eq 'count 1 mode TargetAngle' )
		Judge $case "On off brings it back to where it started (angle $($n[3]))" ( [math]::Abs( [double] $n[3] ) -le 2 )
		Judge $case "a motor in use is left alone: it keeps running, Toggle refuses it ($($n[4]), taken again $($n[5]), moved $($n[6]) degrees)" ( $n[4] -eq 'count 0 mode TargetVelocity' -and $n[5] -eq 'False' -and [double] $n[6] -gt 5 )
		Judge $case "the motor runs on the hinge's own spring and its own torque ($($n[7]))" ( $n[7] -match '^spring 1 1 torque (\d+) of the motor.s (\d+)$' -and $Matches[1] -eq $Matches[2] )
	}
	catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
	finally {
		try {
			Invoke-HostStage $motorRestore.Replace( '__WAS__', "$was" ) | Out-Null
			Invoke-HostStage $pasteClear | Out-Null
		}
		catch { Say "NOTE | $case | cleaning up: $_" }
	}
}

function Test-JointForcesPaste {
	foreach ( $with in 'Blueprint', 'Duplicator' ) {
		foreach ( $old in $true, $false ) { Test-PasteKeeps $with $old }
	}
	foreach ( $active in $false, $true ) { Test-ToolMotor $active }
}
