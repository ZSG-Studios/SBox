# Covers: circuit
<#
.SYNOPSIS
Drives Circuit's Wheel and Hydraulic Controller on real physics, and times 200 thrusters on one build.

.DESCRIPTION
Case functions for Run-Joint.ps1, made as Forces.ps1 is: each trial builds its things fresh, wires constants (or a Seat
Controller) into the parts, and a fixed-update hook measures and writes the result. Every value is printed as a FORCE
line. One case that stops does not stop the next.

Wheels: a car of four wheels, upright and lying on its back. Throttle 1 drives forward and Reverse alone backwards; Brake
stops it; the Seat Controller's Drive and Turn wired into Throttle and (front wheels) Steer drive forward and turn right.
The keys are given to the Seat Controller by its own Drive call; nobody sits in a chair.
Hydraulic: the default speed, speed 0, Reverse alone, and Reverse with a wired Length.
Cost: 200 new thrusters welded on one build, the time of a fixed tick with them off and on. Measured only, not judged.
Results go to Exports/Joint/forcesdrive.
#>

# A car: a box with a wheel at each corner of its sides, far to one side of the player. __FLIP__ lays it on its back.
$wheelTrial = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Name == "joint_wheel" ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var flip = "__FLIP__" == "true";
var mode = "__MODE__";
var at = new Vector3( 600, 1500, 30 );
var chassis = Frozen( "jf_car", Model.Load( "models/dev/box.vmdl" ), new Transform( at, Rotation.From( 0, 0, flip ? 180 : 0 ), new Vector3( 80, 40, 8 ) / 50f ), true );
chassis.GetComponent<Rigidbody>().MassOverride = 100;
var wheels = new List<CircuitWheel>();
var front = new List<CircuitWheel>();
foreach ( var x in new[] { 30f, -30f } )
	foreach ( var y in new[] { 1f, -1f } )
	{
		var made = Part( "physics.wheel", "jf_wheel" + wheels.Count, at + new Vector3( x, y * 20, 0 ), new Vector3( 0, y, 0 ), chassis );
		var wheel = made as CircuitWheel;
		if ( wheel is null ) return Done();
		wheel.TopSpeed = 200;
		wheels.Add( wheel );
		if ( x > 0 ) front.Add( wheel );
	}
CircuitConstant Feed( string label, int slot )
{
	var constant = Part( "input.constant", label, new Vector3( 300, -300 - 20 * slot, 20 ), Vector3.Up ) as CircuitConstant;
	if ( constant is null ) return null;
	constant.Value = 0;
	constant.RunEvaluate();
	return constant;
}
CircuitConstant drive = null;
CircuitConstant brake = null;
CircuitPodController pod = null;
if ( mode == "seat" )
{
	pod = Part( "input.pod", "jf_pod", at + new Vector3( -10, 0, 4 ), Vector3.Up, chassis ) as CircuitPodController;
	if ( pod is null ) return Done();
	foreach ( var wheel in wheels ) Wire( pod, "Drive", wheel, "Throttle" );
	foreach ( var wheel in front ) Wire( pod, "Turn", wheel, "Steer" );
}
else
{
	drive = Feed( "jf_drive", 0 );
	if ( drive is null ) return Done();
	foreach ( var wheel in wheels ) Wire( drive, "Out", wheel, mode == "reverse" ? "Reverse" : "Throttle" );
	if ( mode == "brake" )
	{
		brake = Feed( "jf_brake", 1 );
		if ( brake is null ) return Done();
		foreach ( var wheel in wheels ) Wire( brake, "Out", wheel, "Brake" );
	}
}
if ( problems.Count > 0 ) return Done();
var body = chassis.GetComponent<Rigidbody>();
var held = new HashSet<string>();
Game.Scripting.Globals.Set( "joint.wheel", "" );
var token = new GameObject( true, "joint_wheel" );
var began = Time.NowDouble;
var stage = 0;
var from = Vector3.Zero;
var moved = Vector3.Zero;
var yaw = 0f;
var turned = 0f;
var drift = 0f;
var speed = 0.0;
var rpm = 0.0;
var grounded = 0;
var rolling = 0f;
var c = System.Globalization.CultureInfo.InvariantCulture;
float Yaw() => MathF.Atan2( chassis.WorldRotation.Forward.y, chassis.WorldRotation.Forward.x ) * 180f / MathF.PI;
float Step()
{
	var now = Yaw();
	var by = now - yaw;
	while ( by > 180 ) by -= 360;
	while ( by < -180 ) by += 360;
	yaw = now;
	return by;
}
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var t = Time.NowDouble - began;
	if ( pod is not null ) pod.Drive( player.GameObject, ( string action ) => held.Contains( action ), Angles.Zero );
	if ( stage == 0 )
	{
		// The engine makes the wheel joints a moment after the parts.
		if ( t > 8 ) { Game.Scripting.Globals.Set( "joint.wheel", "UNMOUNTED " + wheels.Count( x => x.Joint.IsValid() ) ); token.Destroy(); return; }
		if ( t < 0.5 || !wheels.All( x => x.Joint.IsValid() ) ) return;
		body.Gravity = true;
		body.MotionEnabled = true;
		if ( pod is not null ) { var own = pod.GameObject.GetComponent<Rigidbody>(); if ( own.IsValid() ) own.MotionEnabled = true; }
		began = Time.NowDouble;
		stage = 1;
	}
	else if ( stage == 1 && t > 1.5 )
	{
		from = chassis.WorldPosition;
		yaw = Yaw();
		if ( pod is not null ) held.Add( "Forward" );
		else { drive.Value = 1; drive.RunEvaluate(); }
		stage = 2;
	}
	else if ( stage == 2 )
	{
		drift += Step();
		if ( t <= 3.5 ) return;
		moved = chassis.WorldPosition - from;
		rolling = body.Velocity.Length;
		speed = wheels[0].Output( "Speed" ).Number;
		rpm = wheels[0].Output( "Rpm" ).Number;
		grounded = wheels.Count( x => x.Output( "Grounded" ).IsOn );
		if ( brake is not null ) { brake.Value = 1; brake.RunEvaluate(); }
		if ( pod is not null ) held.Add( "Right" );
		stage = 3;
	}
	else if ( stage == 3 )
	{
		turned += Step();
		if ( t <= 5 ) return;
		var values = new[] { moved.x, moved.y, rolling, body.Velocity.Length, (float)speed, (float)rpm, grounded, drift, turned, chassis.WorldRotation.Up.z };
		Game.Scripting.Globals.Set( "joint.wheel", string.Join( ";", values.Select( x => x.ToString( "0.00", c ) ) ) );
		body.MotionEnabled = false;
		foreach ( var wheel in wheels ) wheel.GameObject.GetComponent<Rigidbody>().MotionEnabled = false;
		token.Destroy();
	}
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "wheel" );
return Done();
'@

# The ram of Forces.ps1's hydraulic case, 10 to 110 units. __SPEED__ below 0 leaves the part's own, __LENGTH__ below 0
# wires no Length. __ON__ and __REVERSE__ say which buttons are wired; they are pressed at 1.5 s and let go at 4.5 s.
$driveRamTrial = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Name == "joint_drive_ram" ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var c = System.Globalization.CultureInfo.InvariantCulture;
var frame = Box( "jf_ram_base", new Vector3( 300, -900, 300 ), new Vector3( 24, 24, 24 ), Color.White );
var load = Box( "jf_ram_load", new Vector3( 300, -900, 340 ), new Vector3( 24, 24, 24 ), Color.Green );
var axis = Rotation.LookAt( Vector3.Up, Vector3.Forward );
var first = new GameObject( false, "hydraulic_slider_a" );
first.Parent = frame; first.WorldPosition = new Vector3( 300, -900, 312 ); first.WorldRotation = axis;
var second = new GameObject( false, "hydraulic_slider_b" );
second.Parent = load; second.WorldPosition = new Vector3( 300, -900, 328 ); second.WorldRotation = axis;
var slider = first.AddComponent<SliderJoint>();
slider.Body = second;
slider.MinLength = 10; slider.MaxLength = 10;
slider.EnableCollision = true;
var ram = first.AddComponent<LengthConstraintEntity>();
ram.Kind = LengthConstraintEntity.ConstraintKind.Hydraulic;
ram.MinLength = 10; ram.MaxLength = 110; ram.Length = float.Parse( "__START__", c ); ram.Animated = false;
ram.Joint = slider;
Ownable.Set( first, me );
second.Enabled = true;
first.Enabled = true;
load.GetComponent<Rigidbody>().MotionEnabled = true;
var control = Part( "physics.hydraulic", "jf_hydraulic", new Vector3( 312, -900, 300 ), Vector3.Forward, frame ) as CircuitHydraulicController;
if ( control is null ) return Done();
var wanted = float.Parse( "__SPEED__", c );
if ( wanted >= 0 ) control.Speed = wanted;
// It has taken the only ram of its build already, and Toggle would let it go again.
if ( !control.Linked.Contains( ram ) ) control.Toggle( ram );
if ( !control.Linked.Contains( ram ) ) return "FAILED the ram could not be linked";
CircuitConstant Feed( string input, float value, int slot )
{
	var constant = Part( "input.constant", "jf_" + input, new Vector3( 300, -300 - 20 * slot, 20 ), Vector3.Up ) as CircuitConstant;
	if ( constant is null ) return null;
	constant.Value = value;
	constant.RunEvaluate();
	Wire( constant, "Out", control, input );
	return constant;
}
var length = float.Parse( "__LENGTH__", c );
if ( length >= 0 ) Feed( "Length", length, 0 );
var on = "__ON__" == "true" ? Feed( "On", 0, 1 ) : null;
var reverse = "__REVERSE__" == "true" ? Feed( "Reverse", 0, 2 ) : null;
if ( problems.Count > 0 ) return Done();
var goal = float.Parse( "__GOAL__", c );
Game.Scripting.Globals.Set( "joint.driveram", "" );
var token = new GameObject( true, "joint_drive_ram" );
var began = Time.NowDouble;
var stage = 0;
var there = -1.0;
var before = 0.0;
var held = 0.0;
var rose = 0f;
var low = 0f;
void Press( int value )
{
	if ( on is not null ) { on.Value = value; on.RunEvaluate(); }
	if ( reverse is not null ) { reverse.Value = value; reverse.RunEvaluate(); }
}
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var t = Time.NowDouble - began;
	var now = control.Output( "Length" ).Number;
	if ( stage == 0 && t > 1.5 )
	{
		before = ram.MinLength + ram.Length * (ram.MaxLength - ram.MinLength);
		low = load.WorldPosition.z;
		Press( 1 );
		stage = 1;
	}
	else if ( stage == 1 )
	{
		if ( there < 0 && Math.Abs( now - goal ) < 0.5 ) there = t - 1.5;
		if ( t <= 4.5 ) return;
		held = now;
		rose = load.WorldPosition.z - low;
		Press( 0 );
		stage = 2;
	}
	else if ( stage == 2 && t > 7.5 )
	{
		var values = new[] { (double)control.Speed, before, there, held, now, (double)rose };
		Game.Scripting.Globals.Set( "joint.driveram", string.Join( ";", values.Select( x => x.ToString( "0.00", c ) ) ) );
		load.GetComponent<Rigidbody>().MotionEnabled = false;
		token.Destroy();
	}
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "drive ram" );
return Done();
'@

# The cost case: a big slab and the constant that will switch every thruster.
$costBase = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Name == "joint_cost" ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var hull = Box( "jf_cost_hull", new Vector3( 1500, -1500, 20 ), new Vector3( 500, 260, 16 ), Color.White );
hull.GetComponent<Rigidbody>().MassOverride = 2000;
var on = Part( "input.constant", "jf_cost_on", new Vector3( 300, -300, 20 ), Vector3.Up ) as CircuitConstant;
if ( on is null ) return Done();
on.GameObject.Name = "jf_cost_on";
on.Value = 0;
on.RunEvaluate();
return Done();
'@

# Thrusters __FROM__ to before __TO__, in a grid of twenty by ten on the slab. Each asks for 1 unit/s2, down into the slab.
$costEmpty = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
Game.Scripting.Globals.Set( "joint.empty", "" );
var token = new GameObject( true, "joint_empty" );
var began = Time.NowDouble;
var watch = System.Diagnostics.Stopwatch.StartNew();
var open = false;
var ticks = 0;
var sum = 0.0;
var most = 0.0;
var c = System.Globalization.CultureInfo.InvariantCulture;
Action start = () => { if ( !token.IsValid() ) return; open = true; watch.Restart(); };
Action finish = () =>
{
	if ( !token.IsValid() || !open ) return;
	var ms = watch.Elapsed.TotalMilliseconds;
	open = false;
	if ( Time.NowDouble - began < 2 ) return;
	ticks++;
	sum += ms;
	most = Math.Max( most, ms );
	if ( ticks < 150 ) return;
	Game.Scripting.Globals.Set( "joint.empty", (sum / ticks).ToString( "0.000", c ) + ";" + most.ToString( "0.000", c ) );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -20000, start, "joint", "empty start" );
scene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 20000, finish, "joint", "empty finish" );
return Done();
'@

$costParts = @'
var all = scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) ).ToList();
var hull = all.First( x => x.Name == "jf_cost_hull" );
var on = all.First( x => x.Name == "jf_cost_on" ).GetComponent<CircuitConstant>();
for ( var i = int.Parse( "__FROM__" ); i < int.Parse( "__TO__" ); i++ )
{
	var at = new Vector3( 1500 - 228 + (i % 20) * 24, -1500 - 108 + (i / 20) * 24, 28 );
	var made = Part( "physics.vector_thruster", "jf_cost" + i, at, Vector3.Up, hull ) as CircuitVectorThruster;
	if ( made is null ) return Done();
	made.GameObject.Name = "jf_cost_thruster";
	made.Thrust = 1;
	Wire( on, "Out", made, "On" );
	var body = made.GameObject.GetComponent<Rigidbody>();
	if ( body.IsValid() ) body.MotionEnabled = true;
}
return Done();
'@

# Times each fixed tick from the first hook before it to the last hook after it: 150 ticks off, then 150 on.
$costTime = @'
var all = scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) ).ToList();
var hull = all.First( x => x.Name == "jf_cost_hull" );
var on = all.First( x => x.Name == "jf_cost_on" ).GetComponent<CircuitConstant>();
var thrusters = all.Where( x => x.Name == "jf_cost_thruster" ).Select( x => x.GetComponent<CircuitVectorThruster>() ).ToList();
var base_ = hull.GetComponent<Rigidbody>();
base_.Gravity = true;
base_.MotionEnabled = true;
Game.Scripting.Globals.Set( "joint.cost", "" );
var token = new GameObject( true, "joint_cost" );
var began = Time.NowDouble;
var watch = System.Diagnostics.Stopwatch.StartNew();
var stage = 0;
var open = false;
var ticks = 0;
var sum = 0.0;
var most = 0.0;
var results = new List<double>();
var c = System.Globalization.CultureInfo.InvariantCulture;
Action start = () =>
{
	if ( !token.IsValid() ) return;
	open = true;
	watch.Restart();
};
Action finish = () =>
{
	if ( !token.IsValid() || !open ) return;
	var ms = watch.Elapsed.TotalMilliseconds;
	open = false;
	if ( Time.NowDouble - began < 2 ) return;
	ticks++;
	sum += ms;
	most = Math.Max( most, ms );
	if ( ticks < 150 ) return;
	results.Add( ticks );
	results.Add( sum / ticks );
	results.Add( most );
	results.Add( thrusters.Count( x => x.Output( "Active" ).IsOn ) );
	if ( stage == 1 ) Game.Scripting.Globals.Set( "joint.costwhy", thrusters.Count( x => x.IsWired( "On" ) ) + " wired, " + thrusters.Count( x => x.Running() ) + " running, " + thrusters.Count( x => !x.LastForce.IsNearZeroLength ) + " with a force, hull free " + base_.MotionEnabled + ", constant " + on.Value );
	ticks = 0; sum = 0; most = 0;
	if ( stage == 0 )
	{
		stage = 1;
		on.Value = 1;
		on.RunEvaluate();
		began = Time.NowDouble;
		return;
	}
	results.Add( thrusters.Count );
	Game.Scripting.Globals.Set( "joint.cost", string.Join( ";", results.Select( x => x.ToString( "0.000", c ) ) ) );
	base_.MotionEnabled = false;
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -20000, start, "joint", "cost start" );
scene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 20000, finish, "joint", "cost finish" );
return Done();
'@

# Waits for a hook's result and gives its numbers.
function Read-Drive( [string] $Name, [double] $Seconds ) {
	$read = @{ got = '' }
	Wait-State -What "the $Name read" -Seconds $Seconds { $read.got = Invoke-Script $script:HostGame "return Game.Scripting.Globals.Get<string>( `"joint.$Name`", `"`" );"; $read.got }
	if ( $read.got -like 'UNMOUNTED*' ) { throw "the wheels did not mount: $($read.got)" }
	return @( $read.got -split ';' | ForEach-Object { [double]::Parse( $_, [Globalization.CultureInfo]::InvariantCulture ) } )
}

function Test-DriveWheels {
	$trials = @(
		@{ Mode = 'throttle'; Flip = 'false'; Case = 'wheel, Throttle 1, upright' }
		@{ Mode = 'reverse'; Flip = 'false'; Case = 'wheel, Reverse alone, upright' }
		@{ Mode = 'throttle'; Flip = 'true'; Case = 'wheel, Throttle 1, upside down' }
		@{ Mode = 'reverse'; Flip = 'true'; Case = 'wheel, Reverse alone, upside down' }
		@{ Mode = 'brake'; Flip = 'false'; Case = 'wheel, Brake' }
		@{ Mode = 'seat'; Flip = 'false'; Case = 'wheel, Seat Controller' }
	)
	foreach ( $trial in $trials ) {
		$case = $trial.Case
		try {
			Invoke-HostStage $wheelTrial.Replace( '__MODE__', $trial.Mode ).Replace( '__FLIP__', $trial.Flip ) | Out-Null
			$n = Read-Drive 'wheel' 25
			Say "FORCE | $case | moved x $($n[0]) y $($n[1]) in 2 s | speed then $($n[2]), 1.5 s later $($n[3]) | Speed $($n[4]) Rpm $($n[5]) | grounded $($n[6]) of 4 | turned $($n[7]) then $($n[8]) degrees | up $($n[9])"
			if ( $trial.Mode -eq 'reverse' ) {
				Judge $case "drives backwards (x $($n[0]), y $($n[1]))" ( $n[0] -lt -50 -and [math]::Abs( $n[1] ) -lt [math]::Abs( $n[0] ) / 2 )
			}
			else {
				Judge $case "drives forward (x $($n[0]), y $($n[1]))" ( $n[0] -gt 50 -and [math]::Abs( $n[1] ) -lt [math]::Abs( $n[0] ) / 2 )
			}
			if ( $trial.Mode -eq 'brake' ) {
				Judge $case "Brake 1 stops it over a full Throttle (speed $($n[2]) before, $($n[3]) after 1.5 s)" ( $n[2] -gt 50 -and $n[3] -lt 30 )
			}
			if ( $trial.Mode -eq 'seat' ) {
				# Left is positive yaw, so a right turn counts down.
				Judge $case "Turn right steers right ($($n[8]) degrees, negative is right)" ( $n[8] -lt -15 )
			}
		}
		catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
	}
}

function Test-DriveRam {
	# Start is the hydraulic's own 0 to 1 setting; lengths are in units, 10 to 110.
	$trials = @(
		@{ Case = 'hydraulic, default speed'; Speed = -1; Start = 0; Length = -1; On = 'true'; Reverse = 'false'; Goal = 110; Rest = 10 }
		@{ Case = 'hydraulic, speed 0'; Speed = 0; Start = 0; Length = -1; On = 'true'; Reverse = 'false'; Goal = 110; Rest = 10 }
		@{ Case = 'hydraulic, Reverse alone'; Speed = -1; Start = 0.5; Length = -1; On = 'false'; Reverse = 'true'; Goal = 10; Rest = 60 }
		@{ Case = 'hydraulic, Length 40 and Reverse'; Speed = -1; Start = 0.5; Length = 40; On = 'false'; Reverse = 'true'; Goal = 80; Rest = 40 }
	)
	foreach ( $trial in $trials ) {
		$case = $trial.Case
		try {
			Invoke-HostStage $driveRamTrial.Replace( '__SPEED__', "$($trial.Speed)" ).Replace( '__START__', "$($trial.Start)" ).Replace( '__LENGTH__', "$($trial.Length)" ).Replace( '__ON__', $trial.On ).Replace( '__REVERSE__', $trial.Reverse ).Replace( '__GOAL__', "$($trial.Goal)" ) | Out-Null
			$n = Read-Drive 'driveram' 25
			Say "FORCE | $case | Speed setting $($n[0]) | length $($n[1]) before, reached $($trial.Goal) after $($n[2]) s, $($n[3]) held, $($n[4]) let go | load rose $($n[5])"
			Judge $case "goes to $($trial.Goal) and back to $($trial.Rest) when let go (held $($n[3]), then $($n[4]))" ( [math]::Abs( $n[3] - $trial.Goal ) -le 1 -and [math]::Abs( $n[4] - $trial.Rest ) -le 1 )
			if ( $case -eq 'hydraulic, default speed' ) {
				Judge $case "a new part moves at 50 units/s: 100 units in about 2 s (setting $($n[0]), took $($n[2]) s)" ( $n[0] -eq 50 -and [math]::Abs( $n[2] - 2 ) -le 0.4 )
			}
			if ( $trial.Speed -eq 0 ) {
				Judge $case "speed 0 is at once (took $($n[2]) s)" ( $n[2] -ge 0 -and $n[2] -le 0.2 )
			}
		}
		catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
	}
}

function Test-DriveCost {
	$case = 'cost of 200 thrusters'
	try {
		# The same tick before any part is there: the editor, the map and Safeguard alone.
		Invoke-HostStage $costEmpty | Out-Null
		$empty = Read-Drive 'empty' 60
		Say "FORCE | $case | no parts at all | $($empty[0]) ms per tick, longest $($empty[1]) ms"
		Invoke-HostStage $costBase | Out-Null
		foreach ( $from in 0, 50, 100, 150 ) {
			Invoke-HostStage $costParts.Replace( '__FROM__', "$from" ).Replace( '__TO__', "$($from + 50)" ) | Out-Null
		}
		Invoke-HostStage $costTime | Out-Null
		# Ticks, average ms, longest ms and thrusters Active: off, then on; then how many there are.
		$n = Read-Drive 'cost' 90
		Say "FORCE | $case | off | $($n[1]) ms per tick, longest $($n[2]) ms, over $($n[0]) ticks, $($n[3]) Active"
		Say "FORCE | $case | on | $($n[5]) ms per tick, longest $($n[6]) ms, over $($n[4]) ticks, $($n[7]) Active of $($n[8])"
		$why = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.costwhy", "" );'
		Say "FORCE | $case | why | $why"
		Judge $case "all 200 thrusters are Active while on ($($n[7]))" ( $n[7] -eq 200 )
		Judge $case "a fixed tick was timed off and on with 200 thrusters ($($n[1]) and $($n[5]) ms)" ( $n[8] -eq 200 -and $n[0] -gt 0 -and $n[4] -gt 0 -and $n[1] -gt 0 -and $n[5] -gt 0 )
	}
	catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
}

# W, S, A, D, jump and duck from a real seated player: the input actions are held from a hook, as CircuitDroneRig does,
# and the Seat Controller reads them itself.
$seatKeys = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var deck = Box( "jk_deck", new Vector3( 150, 0, 10 ), new Vector3( 100, 100, 12 ), Color.White );
var chair = GameObject.Clone( "entities/sents/chairs/plastic-chair.prefab", new CloneConfig { Transform = new Transform( new Vector3( 150, 0, 16 ) ), StartEnabled = true } );
var seat = chair.IsValid() ? chair.Components.Get<BaseChair>( FindMode.EverythingInSelfAndDescendants ) : null;
if ( seat is null ) return "FAILED no chair";
chair.Name = "jk_chair";
Own( chair );
foreach ( var body in chair.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ) body.MotionEnabled = false;
var anchor = new GameObject( deck, false, "weld" ); anchor.Tags.Add( "constraint" );
var holder = new GameObject( chair, false, "weld" ); holder.Tags.Add( "constraint" );
var joint = holder.AddComponent<FixedJoint>();
joint.Attachment = Joint.AttachmentMode.Auto;
joint.Body = anchor;
anchor.Enabled = true; holder.Enabled = true;
var pod = Part( "input.pod", "jk_pod", new Vector3( 115, 0, 16 ), Vector3.Up, deck ) as CircuitPodController;
if ( pod is null ) return Done();
seat.Sit( player.Controller );
Game.Scripting.Globals.Set( "joint.keys", "" );
var keys = new[] { "Forward", "Backward", "Left", "Right", "Jump", "Duck" };
var steps = new[] { "", "Forward", "Backward", "Right", "Left", "Jump", "Duck", "" };
var read = new List<string>();
var token = new GameObject( true, "joint_keys" );
var began = Time.NowDouble;
var at = 0;
var c = System.Globalization.CultureInfo.InvariantCulture;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	foreach ( var key in keys ) Input.SetAction( key, key == steps[at] );
	if ( Time.NowDouble - began < 0.8 + at * 0.5 ) return;
	read.Add( pod.Output( "Drive" ).Number.ToString( "0", c ) + " " + pod.Output( "Turn" ).Number.ToString( "0", c ) + " " + pod.Output( "Climb" ).Number.ToString( "0", c ) + " " + (seat.IsOccupied ? "1" : "0") );
	at++;
	if ( at < steps.Length ) return;
	foreach ( var key in keys ) Input.SetAction( key, false );
	if ( seat.IsOccupied ) seat.Eject( player.Controller );
	Game.Scripting.Globals.Set( "joint.keys", string.Join( ";", read ) );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "keys" );
return Done();
'@

function Test-SeatKeys {
	Invoke-HostStage $seatKeys | Out-Null
	$read = @{ got = '' }
	Wait-State -What 'the seat keys read' -Seconds 25 { $read.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.keys", "" );'; $read.got }
	$rows = @( $read.got -split ';' )
	# Drive, Turn, Climb and whether still seated.
	$want = @( @( 'nothing held', '0 0 0 1' ), @( 'W', '1 0 0 1' ), @( 'S', '-1 0 0 1' ), @( 'D', '0 1 0 1' ), @( 'A', '0 -1 0 1' ), @( 'jump', '0 0 1 1' ), @( 'duck', '0 0 -1 1' ), @( 'released', '0 0 0 1' ) )
	for ( $i = 0; $i -lt $want.Count; $i++ ) {
		Judge "seat keys, $($want[$i][0])" "Drive Turn Climb seated: $($rows[$i]) (expected $($want[$i][1]))" ( $rows[$i] -eq $want[$i][1] )
	}
}

function Test-JointForcesDrive {
	try { Test-SeatKeys } catch { $script:Failed.Add( "seat keys: $_" ); Say "FAIL | seat keys | $_" }
	Test-DriveWheels
	Test-DriveRam
	Test-DriveCost
}
