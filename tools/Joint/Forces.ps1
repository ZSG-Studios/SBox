# Covers: circuit
<#
.SYNOPSIS
Measures what each force part does to a real body: direction and acceleration, on one prop and on a build of ten.

.DESCRIPTION
Case functions for Run-Joint.ps1. Every trial builds a fresh prop (or ten welded as the Weld tool does) high above the
ground, fits the part on top, wires constants into its inputs, lets everything go, and reads how the velocity changes.
The number reported is the push: that change per second with the scene's gravity taken out. It is compared with what
the part itself says it applies (LastForce over the mass of everything), so an arrow or a face that lies shows up.
Every value is printed as a FORCE line. A case is judged only where the standard says what the number must be.

Test-JointForces: the Vector Thruster and Hoverball, on one and on ten, with Power 1, 0, -1 and unwired and Reverse alone.
NOT PLAYED yet, until the shared force code is in: old against new behaviour, a paste of an old part, the other parts,
and a joined prop of another player.
Results go to Exports/Joint/forces.
#>

$forceTrial = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
void Weld( GameObject first, GameObject second )
{
	var anchor = new GameObject( second, false, "weld" ); anchor.Tags.Add( "constraint" );
	var holder = new GameObject( first, false, "weld" ); holder.Tags.Add( "constraint" );
	var joint = holder.AddComponent<FixedJoint>();
	joint.Attachment = Joint.AttachmentMode.Auto;
	joint.Body = anchor;
	joint.EnableCollision = false;
	joint.AngularFrequency = 0;
	joint.LinearFrequency = 0;
	anchor.Enabled = true; holder.Enabled = true;
}
var bodies = new List<GameObject>();
var chain = "__CHAIN__" == "true";
GameObject Slab( string name, Vector3 at, GameObject on )
{
	var go = Box( name, at, new Vector3( 40, 40, 16 ), Color.White );
	go.GetComponent<Rigidbody>().MassOverride = 50;
	if ( on is not null ) Weld( go, on );
	bodies.Add( go );
	return go;
}
var hull = Slab( "jf_hull", new Vector3( 300, 0, 600 ), null );
// Balanced round the middle, so a push at the hull does not turn the build.
for ( var i = 1; i < __COUNT__; i++ )
	Slab( "jf_more" + i, chain ? new Vector3( 300 + i * 40, 0, 600 ) : new Vector3( 300, (i % 2 == 1 ? 1 : -1) * (i + 1) / 2 * 40, 600 ), chain ? bodies[i - 1] : hull );
if ( __COUNT__ == 10 ) bodies[9].WorldPosition = new Vector3( 340, 0, 600 );
var part = Part( "__PART__", "jf_part", new Vector3( 300, 0, 608 ), Vector3.Up, hull );
if ( part is null ) return Done();
if ( "__OLD__" == "true" )
{
	// As a save from before the new rules has it: the switch off and the old defaults.
	var older = part as CircuitForcePart;
	older.NewPush = false;
	if ( part is CircuitVectorThruster thrust ) thrust.Thrust = 0;
	if ( part is CircuitHoverball floating ) floating.Strength = 5;
}
var fed = new List<GameObject>();
void Feed( string input, float value )
{
	var constant = Part( "input.constant", "jf_" + input, new Vector3( 300, -300 - 20 * bodies.Count, 20 ), Vector3.Up ) as CircuitConstant;
	if ( constant is null ) return;
	constant.Value = value;
	constant.RunEvaluate();
	Wire( constant, "Out", part, input );
	fed.Add( constant.GameObject );
}
foreach ( var feed in "__FEEDS__".Split( ';', StringSplitOptions.RemoveEmptyEntries ) )
{
	var pair = feed.Split( '=' );
	if ( pair.Length == 2 ) Feed( pair[0], float.Parse( pair[1], System.Globalization.CultureInfo.InvariantCulture ) );
}
if ( problems.Count > 0 ) return Done();
// In a chain the second prop stays the host's and the rest goes to the guest, whose part may not push it: the walk
// must stop there. The host may handle everything, so a part of the host's could not show it.
if ( chain )
{
	var guest = Connection.All.First( x => !x.IsHost );
	foreach ( var go in fed.Concat( bodies.Where( (x, i) => i != 1 ) ).Append( part.GameObject ) ) Ownable.Set( go, guest );
}
var all = scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && (x.Name.StartsWith( "jf_hull" ) || x.Name.StartsWith( "jf_more" ) || x == part.GameObject) ).ToArray();
foreach ( var go in all ) { var body = go.GetComponent<Rigidbody>(); if ( body.IsValid() ) { body.Gravity = true; body.MotionEnabled = true; } }
var base_ = hull.GetComponent<Rigidbody>();
Game.Scripting.Globals.Set( "joint.force", "" );
var token = new GameObject( true, "joint_force" );
var started = Time.NowDouble;
double first = -1;
var from = Vector3.Zero;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var now = Time.NowDouble;
	// The wires take a few ticks to arrive; measuring starts after them.
	if ( now - started < 0.4 ) return;
	if ( first < 0 ) { first = now; from = base_.Velocity; return; }
	if ( now - first < 0.4 ) return;
	var seconds = (float)(now - first);
	var push = (base_.Velocity - from) / seconds - scene.PhysicsWorld.Gravity;
	var mass = all.Sum( x => x.GetComponent<Rigidbody>().IsValid() ? x.GetComponent<Rigidbody>().Mass : 0f );
	// What the arrow and the face are drawn from, turned into the world.
	var forced = part as CircuitForcePart;
	var said = forced is null ? Vector3.Zero : forced.PushFrame * forced.PushNow;
	var up = base_.WorldRotation.Up.z;
	foreach ( var go in all ) go.GetComponent<Rigidbody>().MotionEnabled = false;
	var c = System.Globalization.CultureInfo.InvariantCulture;
	Game.Scripting.Globals.Set( "joint.force", push.x.ToString( "0", c ) + ";" + push.y.ToString( "0", c ) + ";" + push.z.ToString( "0", c ) + ";" + said.z.ToString( "0", c ) + ";" + mass.ToString( "0", c ) + ";" + up.ToString( "0.00", c ) );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "force" );
return Done();
'@

# One trial: returns the push along x, y and z, what the part says along z, the mass and how upright the build stayed.
function Measure-Force( [string] $Part, [int] $Count, [hashtable] $Feeds, [bool] $Old = $false, [bool] $Chain = $false ) {
	$lines = @( foreach ( $name in $Feeds.Keys ) { "$name=$($Feeds[$name])" } ) -join ';'
	Invoke-HostStage $forceTrial.Replace( '__PART__', $Part ).Replace( '__COUNT__', "$Count" ).Replace( '__FEEDS__', $lines ).Replace( '__OLD__', "$Old".ToLowerInvariant() ).Replace( '__CHAIN__', "$Chain".ToLowerInvariant() ) | Out-Null
	$read = @{ got = '' }
	Wait-State -What "the push of $Part on $Count" -Seconds 10 { $read.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.force", "" );'; $read.got }
	$text = $read.got
	$n = @( $text -split ';' | ForEach-Object { [double]::Parse( $_, [Globalization.CultureInfo]::InvariantCulture ) } )
	return [pscustomobject]@{ X = $n[0]; Y = $n[1]; Z = $n[2]; Said = $n[3]; Mass = $n[4]; Up = $n[5] }
}

# For the Servo (asked by its owner): a bare hinge made as Sandbox's Motor tool makes it, on a frozen base with a free
# 100 kg arm, axis upright so weight does not load it. The joint's Angle is read at a fixed interval.
$hingeTrial = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var frame = Box( "jf_base", new Vector3( 300, 600, 300 ), new Vector3( 24, 24, 24 ), Color.White );
var arm = Box( "jf_arm", new Vector3( 350, 600, 322 ), new Vector3( 100, 20, 10 ), Color.Green );
arm.GetComponent<Rigidbody>().MassOverride = 100;
var first = new GameObject( false, "motor_a" );
first.Parent = frame;
first.WorldPosition = new Vector3( 300, 600, 322 );
first.WorldRotation = Rotation.Identity;
first.Tags.Add( "constraint" );
var second = new GameObject( false, "motor_b" );
second.Parent = arm;
second.WorldTransform = first.WorldTransform;
second.Tags.Add( "constraint" );
var joint = first.AddComponent<HingeJoint>();
joint.Attachment = Joint.AttachmentMode.Auto;
joint.Body = second;
joint.EnableCollision = false;
second.Enabled = true;
first.Enabled = true;
arm.GetComponent<Rigidbody>().MotionEnabled = true;
Game.Scripting.Globals.Set( "joint.hinge", "" );
var token = new GameObject( true, "joint_hinge" );
var started = -1.0;
var next = 0.0;
var read = new List<string>();
var c = System.Globalization.CultureInfo.InvariantCulture;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var now = Time.NowDouble;
	if ( started < 0 )
	{
		started = now;
		joint.MaxTorque = __TORQUE__f;
		joint.Motor = "__MODE__" == "TargetVelocity" ? HingeJoint.MotorMode.TargetVelocity : HingeJoint.MotorMode.TargetAngle;
		joint.TargetVelocity = 90;
		joint.TargetAngle = 90;
	}
	if ( now - started < next ) return;
	read.Add( (now - started).ToString( "0.00", c ) + "s " + joint.Angle.ToString( "0", c ) );
	next += __EVERY__f;
	if ( next <= __SECONDS__f + 0.001 ) return;
	Game.Scripting.Globals.Set( "joint.hinge", string.Join( ", ", read ) );
	arm.GetComponent<Rigidbody>().MotionEnabled = false;
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "hinge" );
return Done();
'@

function Measure-Hinge( [string] $Mode, [double] $Torque, [double] $Seconds, [double] $Every ) {
	$n = [Globalization.CultureInfo]::InvariantCulture
	Invoke-HostStage $hingeTrial.Replace( '__MODE__', $Mode ).Replace( '__TORQUE__', $Torque.ToString( $n ) ).Replace( '__SECONDS__', $Seconds.ToString( $n ) ).Replace( '__EVERY__', $Every.ToString( $n ) ) | Out-Null
	$read = @{ got = '' }
	Wait-State -What "the hinge read ($Mode)" -Seconds ($Seconds + 8) { $read.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.hinge", "" );'; $read.got }
	return $read.got
}

function Test-JointHinge {
	Say "HINGE | TargetVelocity +90, torque 100000 | $( Measure-Hinge 'TargetVelocity' 100000 0.5 0.25 )"
	Say "HINGE | TargetAngle 90, torque 1 | $( Measure-Hinge 'TargetAngle' 1 2 0.1 )"
	Say "HINGE | TargetAngle 90, torque 200000 | $( Measure-Hinge 'TargetAngle' 200000 2 0.1 )"
	Say "HINGE | TargetVelocity +90 for 5 s | $( Measure-Hinge 'TargetVelocity' 100000 5 0.5 )"
}

# The Hoverball's two cases from its owner: 100 kg prop, Strength 10, Speed 100. Heights are the prop's, above H.
# The ball is on the underside: on top it would be caught between the prop and the block, which then presses the build down.
$hoverTrial = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var prop = Box( "jf_hover", new Vector3( 300, 900, 200 ), new Vector3( 60, 60, 16 ), Color.White );
prop.GetComponent<Rigidbody>().MassOverride = 100;
var part = Part( "physics.hoverball", "jf_ball", new Vector3( 300, 900, 192 ), Vector3.Down, prop );
var on = Part( "input.constant", "jf_on", new Vector3( 300, -300, 20 ), Vector3.Up ) as CircuitConstant;
var up = Part( "input.constant", "jf_up", new Vector3( 300, -340, 20 ), Vector3.Up ) as CircuitConstant;
if ( part is null || on is null || up is null ) return Done();
var ball = part as CircuitHoverball;
ball.Strength = 10;
ball.Speed = 100;
on.Value = 1; on.RunEvaluate(); Wire( on, "Out", part, "On" );
up.Value = 0; up.RunEvaluate(); Wire( up, "Out", part, "Up" );
if ( problems.Count > 0 ) return Done();
var body = prop.GetComponent<Rigidbody>();
foreach ( var go in new[] { prop, part.GameObject } ) { var b = go.GetComponent<Rigidbody>(); if ( b.IsValid() ) { b.Gravity = true; b.MotionEnabled = true; } }
var blocked = "__BLOCKED__" == "true";
GameObject block = null;
Game.Scripting.Globals.Set( "joint.hover", "" );
var token = new GameObject( true, "joint_hover" );
var began = Time.NowDouble;
var stage = 0;
var held = 0f;
var at = 0f;
var peak = -10000f;
var pressed = 0f;
var aims = 0f;
var after = -10000f;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var t = Time.NowDouble - began;
	var z = prop.WorldPosition.z;
	if ( stage > 0 ) peak = MathF.Max( peak, z - held );
	if ( stage == 3 ) after = MathF.Max( after, z - held );
	if ( stage == 0 && t > 1 )
	{
		held = z;
		if ( blocked ) block = Box( "jf_block", prop.WorldPosition + new Vector3( 0, 0, 30 ), new Vector3( 60, 60, 16 ), Color.Red );
		up.Value = 1; up.RunEvaluate(); stage = 1;
	}
	else if ( stage == 1 && t > 4 ) { at = z - held; up.Value = 0; up.RunEvaluate(); stage = 2; }
	else if ( stage == 2 && t > 6 )
	{
		pressed = z - held;
		aims = (float)ball.Target - held;
		if ( block.IsValid() ) block.Destroy();
		stage = 3;
	}
	else if ( stage == 3 && t > (blocked ? 9 : 7) )
	{
		var c = System.Globalization.CultureInfo.InvariantCulture;
		Game.Scripting.Globals.Set( "joint.hover", at.ToString( "0", c ) + ";" + peak.ToString( "0", c ) + ";" + (z - held).ToString( "0", c )
			+ ";" + pressed.ToString( "0.0", c ) + ";" + aims.ToString( "0.0", c ) + ";" + after.ToString( "0.0", c ) );
		foreach ( var go in new[] { prop, part.GameObject } ) { var b = go.GetComponent<Rigidbody>(); if ( b.IsValid() ) b.MotionEnabled = false; }
		token.Destroy();
	}
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "hover" );
return Done();
'@

function Test-Hover {
	foreach ( $blocked in 'false', 'true' ) {
		Invoke-HostStage $hoverTrial.Replace( '__BLOCKED__', $blocked ) | Out-Null
		$read = @{ got = '' }
		Wait-State -What "the hoverball read" -Seconds 20 { $read.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.hover", "" );'; $read.got }
		$n = @( $read.got -split ';' | ForEach-Object { [double] $_ } )
		Say "FORCE | hoverball, Up 3 s, blocked $blocked | at release H+$($n[0]) | highest H+$($n[1]) | at the end H+$($n[2]) | before it is freed H+$($n[3]), holds H+$($n[4]), highest after H+$($n[5])"
		if ( $blocked -eq 'false' ) {
			Judge 'hoverball up and release' "about H+303 at release, never above H+310, H+300 after (release $($n[0]), highest $($n[1]), end $($n[2]))" ( [math]::Abs( $n[0] - 303 ) -le 15 -and $n[1] -le 310 -and [math]::Abs( $n[2] - 300 ) -le 2 )
		}
		else { Judge 'hoverball blocked then freed' "Up carries it the 14 units to the block, and freed it stays within 5 units of there (before H+$($n[3]), highest after H+$($n[5]), end H+$($n[2]))" ( [math]::Abs( $n[3] - 14 ) -le 3 -and $n[5] - $n[3] -le 5 -and [math]::Abs( $n[2] - $n[3] ) -le 5 ) }
	}
}

# Up against a block for two seconds. Once Up is let go the block comes 6 units down on the prop in a fifth of a second and
# stays there for two seconds, then it is gone. That is no load to learn: freed, the prop stays where it was pressed to.
$pressTrial = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var prop = Box( "jf_press", new Vector3( 300, 900, 200 ), new Vector3( 60, 60, 16 ), Color.White );
prop.GetComponent<Rigidbody>().MassOverride = 100;
var part = Part( "physics.hoverball", "jf_ball", new Vector3( 300, 900, 192 ), Vector3.Down, prop );
var on = Part( "input.constant", "jf_on", new Vector3( 300, -300, 20 ), Vector3.Up ) as CircuitConstant;
var up = Part( "input.constant", "jf_up", new Vector3( 300, -340, 20 ), Vector3.Up ) as CircuitConstant;
if ( part is null || on is null || up is null ) return Done();
var ball = part as CircuitHoverball;
ball.Strength = 10;
ball.Speed = 100;
on.Value = 1; on.RunEvaluate(); Wire( on, "Out", part, "On" );
up.Value = 0; up.RunEvaluate(); Wire( up, "Out", part, "Up" );
if ( problems.Count > 0 ) return Done();
foreach ( var go in new[] { prop, part.GameObject } ) { var b = go.GetComponent<Rigidbody>(); if ( b.IsValid() ) { b.Gravity = true; b.MotionEnabled = true; } }
Game.Scripting.Globals.Set( "joint.press", "" );
var token = new GameObject( true, "joint_press" );
GameObject block = null;
var above = Vector3.Zero;
var began = Time.NowDouble;
var stage = 0;
var held = 0f;
var at = 0f;
var pressed = 0f;
var after = -10000f;
var next = 0.0;
var trace = new List<string>();
var c = System.Globalization.CultureInfo.InvariantCulture;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var t = Time.NowDouble - began;
	var z = prop.WorldPosition.z;
	if ( stage == 0 && t > 1 )
	{
		held = z;
		above = prop.WorldPosition + new Vector3( 0, 0, 30 );
		block = Box( "jf_presser", above, new Vector3( 60, 60, 16 ), Color.Red );
		up.Value = 1; up.RunEvaluate(); stage = 1;
	}
	else if ( stage == 1 && t > 3 ) { at = z - held; up.Value = 0; up.RunEvaluate(); stage = 2; }
	else if ( stage == 2 && t > 5 )
	{
		pressed = z - held;
		block.Destroy();
		stage = 3;
	}
	if ( stage == 2 && block.IsValid() ) block.WorldPosition = above + Vector3.Down * 6f * (float)Math.Clamp( (t - 3) / 0.2, 0, 1 );
	if ( stage == 3 ) after = MathF.Max( after, z - held );
	// Every twentieth of a second round the release and round the moment it is freed.
	if ( (t > 2.8 && t < 3.7 || t > 4.8 && t < 6) && t >= next )
	{
		next = t + 0.045;
		trace.Add( t.ToString( "0.00", c ) + "s H+" + (z - held).ToString( "0.0", c ) + " holds H+" + (ball.Target - held).ToString( "0.0", c )
			+ " push " + (ball.LastForce.z / 100).ToString( "0", c ) );
	}
	if ( stage == 3 && t > 8 )
	{
		Game.Scripting.Globals.Set( "joint.press", at.ToString( "0.0", c ) + ";" + pressed.ToString( "0.0", c ) + ";" + after.ToString( "0.0", c )
			+ ";" + (z - held).ToString( "0.0", c ) + ";" + string.Join( ", ", trace ) );
		foreach ( var go in new[] { prop, part.GameObject } ) { var b = go.GetComponent<Rigidbody>(); if ( b.IsValid() ) b.MotionEnabled = false; }
		token.Destroy();
	}
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "press" );
return Done();
'@

function Test-HoverPressed {
	Invoke-HostStage $pressTrial | Out-Null
	$read = @{ got = '' }
	Wait-State -What "the pressed hoverball read" -Seconds 20 { $read.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.press", "" );'; $read.got }
	$n = @( $read.got -split ';' )
	Say "FORCE | hoverball pressed down after Up | at release H+$($n[0]) | pressed to H+$($n[1]) | highest once freed H+$($n[2]) | at the end H+$($n[3])"
	Say "FORCE | hoverball pressed down after Up, Up let go at 3 s and freed at 5 s | $($n[4])"
	$was = [double] $n[0]; $low = [double] $n[1]; $top = [double] $n[2]; $end = [double] $n[3]
	Judge 'hoverball pressed down after Up' "the block pressed it down by 4 units or more (from H+$was to H+$low)" ( $was - $low -ge 4 )
	Judge 'hoverball pressed down after Up' "freed, it stays within 2 units of where it was pressed to (H+$low, highest H+$top, end H+$end)" ( $top - $low -le 2 -and [math]::Abs( $end - $low ) -le 2 )
}

# The older rule keeps what it did: out of the nose with the old default, and only the one prop by its own mass.
function Test-OldNew {
	$old = Measure-Force 'physics.vector_thruster' 1 @{ On = 1 } $true
	$new = Measure-Force 'physics.vector_thruster' 1 @{ On = 1 }
	Say "FORCE | thruster on top, old z $($old.Z), new z $($new.Z)"
	Judge 'old thruster' "pushes out of its nose with 1500 (z $($old.Z))" ( [math]::Abs( $old.Z - 1500 ) -le 150 )
	Judge 'new thruster' "pushes into the surface with 1500 (z $($new.Z))" ( [math]::Abs( $new.Z + 1500 ) -le 150 )
	$ten = Measure-Force 'physics.vector_thruster' 10 @{ On = 1 } $true
	Judge 'old thruster on ten' "one prop's push spread over ten (z $($ten.Z))" ( [math]::Abs( $ten.Z - 150 ) -le 50 )
}

function Test-JointForcesGuest {
	# Three in a row, the middle one the host's, the rest and the part the guest's, with Sandbox's prop protection on:
	# only the guest's first prop is pushed, so a third of the number moves all. With it off anyone may push anything.
	$had = Invoke-Script $script:HostGame 'return Ownable.OwnershipChecks.ToString();'
	try {
		Invoke-HarnessTool 'console_command' @{ command = 'sandbox.ownership.checks true' } | Out-Null
		Wait-State -What "Sandbox's prop protection on" -Seconds 10 { ( Invoke-Script $script:HostGame 'return Ownable.OwnershipChecks.ToString();' ) -eq 'True' }
		$m = Measure-Force 'physics.vector_thruster' 3 @{ On = 1 } $false $true
		Say "NOTE | stranger in the build | $( Invoke-Script $script:HostGame 'var guest = Connection.All.First( x => !x.IsHost ); var prop = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jf_more1" ); var part = Game.ActiveScene.GetAllComponents<CircuitComponent>().First( x => x.GameObject.Name == "jf_part" ); var owner = prop.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors ); return "guest admin " + Permissions.Has( guest, Permissions.Admin ) + ", checks " + Ownable.OwnershipChecks + ", part is " + (part.Owner == guest ? "the guests" : "not the guests") + ", middle prop " + (owner is null ? "has no owner" : owner.Owner == guest ? "is the guests" : "is someone else") + ", may touch " + CircuitPhysics.MayTouch( part, prop );' )"	}
	finally { Invoke-HarnessTool 'console_command' @{ command = "sandbox.ownership.checks $($had.ToLowerInvariant())" } | Out-Null }
	Say "FORCE | chain with a stranger's prop | push z $($m.Z) | part says $($m.Said) | mass $($m.Mass)"
	Judge 'stranger in the build' "neither the stranger's prop nor the one beyond is pushed (z $($m.Z), about -500)" ( [math]::Abs( $m.Z + 500 ) -le 75 )
}

# Finding 44's cases, from the Servo's owner. A Motor as Sandbox's tool makes it, Start Active off, linked to a new
# Servo with a constant on On; and a ram linked to a new Hydraulic Controller. Duplicator copies are not covered here.
$servoTrial = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var frame = Box( "jf_base", new Vector3( 300, -600, 300 ), new Vector3( 24, 24, 24 ), Color.White );
var arm = Box( "jf_arm", new Vector3( 350, -600, 322 ), new Vector3( 100, 20, 10 ), Color.Green );
arm.GetComponent<Rigidbody>().MassOverride = 100;
var first = new GameObject( false, "motor_a" );
first.Parent = frame;
first.WorldPosition = new Vector3( 300, -600, 322 );
first.WorldRotation = Rotation.Identity;
first.Tags.Add( "constraint" );
var second = new GameObject( false, "motor_b" );
second.Parent = arm;
second.WorldTransform = first.WorldTransform;
second.Tags.Add( "constraint" );
var joint = first.AddComponent<HingeJoint>();
joint.Attachment = Joint.AttachmentMode.Auto;
joint.Body = second;
joint.EnableCollision = false;
var motor = first.AddComponent<MotorEntity>();
motor.StartActive = "__ACTIVE__" == "true";
motor.Limited = false;
motor.Joint = joint;
Ownable.Set( first, me );
second.Enabled = true;
first.Enabled = true;
arm.GetComponent<Rigidbody>().MotionEnabled = true;
var part = Part( "physics.servo", "jf_servo", new Vector3( 300, -600, 312 ), Vector3.Up, frame );
var on = Part( "input.constant", "jf_on", new Vector3( 300, -300, 20 ), Vector3.Up ) as CircuitConstant;
var servo = part as CircuitServo;
if ( servo is null || on is null ) return Done();
if ( !servo.Targets.Contains( joint ) ) servo.Toggle( joint );
if ( !servo.Targets.Contains( joint ) ) return "REFUSED";
on.Value = 0; on.RunEvaluate(); Wire( on, "Out", part, "On" );
if ( problems.Count > 0 ) return Done();
var seated = "__SEATED__" == "true";
Game.Scripting.Globals.Set( "joint.servo", "" );
var token = new GameObject( true, "joint_servo" );
var began = Time.NowDouble;
var stage = 0;
var reached = -1.0;
var read = new List<string>();
var c = System.Globalization.CultureInfo.InvariantCulture;
string Now() => "count " + servo.Output( "Count" ).Number.ToString( "0", c ) + " angle " + joint.Angle.ToString( "0", c ) + " mode " + joint.Motor;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var t = Time.NowDouble - began;
	if ( seated ) motor.ForwardSignal( 0 );
	if ( stage == 0 && t > 0.5 ) { on.Value = 1; on.RunEvaluate(); stage = 1; }
	else if ( stage == 1 && reached < 0 && MathF.Abs( joint.Angle - 90 ) <= 1 ) reached = t - 0.5;
	if ( stage == 1 && t > 3.5 ) { read.Add( Now() ); read.Add( servo.Output( "Active" ).IsOn ? "1" : "0" ); read.Add( servo.Output( "Reached" ).IsOn ? "1" : "0" ); on.Value = 0; on.RunEvaluate(); stage = 2; }
	else if ( stage == 2 && t > 6 ) { read.Add( joint.Angle.ToString( "0", c ) ); motor.ForwardSignal( 1 ); stage = 3; }
	else if ( stage == 3 && t > 6.3 )
	{
		read.Add( Now() );
		Game.Scripting.Globals.Set( "joint.servo", reached.ToString( "0.00", c ) + ";" + string.Join( ";", read ) );
		arm.GetComponent<Rigidbody>().MotionEnabled = false;
		token.Destroy();
	}
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "servo" );
return Done();
'@

$ramTrial = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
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
ram.MinLength = 10; ram.MaxLength = 110; ram.Length = 0; ram.Animated = false;
ram.Joint = slider;
Ownable.Set( first, me );
second.Enabled = true;
first.Enabled = true;
load.GetComponent<Rigidbody>().MotionEnabled = true;
var part = Part( "physics.hydraulic", "jf_hydraulic", new Vector3( 312, -900, 300 ), Vector3.Forward, frame );
var on = Part( "input.constant", "jf_on", new Vector3( 300, -300, 20 ), Vector3.Up ) as CircuitConstant;
var control = part as CircuitHydraulicController;
if ( control is null || on is null ) return Done();
control.Speed = 50;
// It has taken the only ram of its build already, and Toggle would let it go again.
if ( !control.Linked.Contains( ram ) ) control.Toggle( ram );
if ( !control.Linked.Contains( ram ) ) return "REFUSED";
on.Value = 0; on.RunEvaluate(); Wire( on, "Out", part, "On" );
if ( problems.Count > 0 ) return Done();
Game.Scripting.Globals.Set( "joint.ram", "" );
var token = new GameObject( true, "joint_ram" );
var began = Time.NowDouble;
var stage = 0;
var there = -1.0;
var back = -1.0;
var c = System.Globalization.CultureInfo.InvariantCulture;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var t = Time.NowDouble - began;
	var length = control.Output( "Length" ).Number;
	if ( stage == 0 && t > 0.5 ) { on.Value = 1; on.RunEvaluate(); stage = 1; }
	else if ( stage == 1 && there < 0 && length >= 109.5 ) there = t - 0.5;
	if ( stage == 1 && t > 4 ) { on.Value = 0; on.RunEvaluate(); stage = 2; }
	else if ( stage == 2 && back < 0 && length <= 10.5 ) back = t - 4;
	if ( stage == 2 && t > 7.5 )
	{
		Game.Scripting.Globals.Set( "joint.ram", there.ToString( "0.00", c ) + ";" + back.ToString( "0.00", c ) );
		load.GetComponent<Rigidbody>().MotionEnabled = false;
		token.Destroy();
	}
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "ram" );
return Done();
'@

function Read-Joint( [string] $Name ) {
	$read = @{ got = '' }
	Wait-State -What "the $Name read" -Seconds 20 { $read.got = Invoke-Script $script:HostGame "return Game.Scripting.Globals.Get<string>( `"joint.$Name`", `"`" );"; $read.got }
	return $read.got
}

function Test-Servo {
	foreach ( $seated in 'false', 'true' ) {
		Invoke-HostStage $servoTrial.Replace( '__ACTIVE__', 'false' ).Replace( '__SEATED__', $seated ) | Out-Null
		# reached after; at 3.5 s on: state, Active, Reached; angle after off; state after the motor's own key.
		$n = @( (Read-Joint 'servo') -split ';' )
		Say "FORCE | servo, seated $seated | $($n -join ' | ')"
		Judge "servo, seated $seated" "count 1, at 90 degrees in 1 to 2.5 s, Active and Reached on, back to 0 (reached $($n[0]) s, $($n[1]), angle after off $($n[4]))" ( [double] $n[0] -ge 0.8 -and [double] $n[0] -le 2.5 -and $n[1] -like 'count 1 angle *' -and $n[2] -eq '1' -and $n[3] -eq '1' -and [math]::Abs( [double] $n[4] ) -le 2 )
		Judge "servo, seated $seated" "the motor's own key takes the hinge back ($($n[5]))" ( $n[5] -like 'count 0 *TargetVelocity' )
	}
	$refused = Invoke-Script $script:HostGame ( [IO.File]::ReadAllText( "$script:BuildkitRoot\tools\Workshop\common.cs" ) + "`n" + $servoTrial.Replace( '__ACTIVE__', 'true' ).Replace( '__SEATED__', 'false' ) )
	Judge 'servo, Start Active on' "the Servo does not take it ($refused)" ( $refused -eq 'REFUSED' )
	Invoke-HostStage $ramTrial | Out-Null
	$n = @( (Read-Joint 'ram') -split ';' )
	Say "FORCE | hydraulic | out in $($n[0]) s, back in $($n[1]) s"
	Judge 'hydraulic' "10 to 110 in about 2 s and back in about 2 s (out $($n[0]), back $($n[1]))" ( [math]::Abs( [double] $n[0] - 2 ) -le 0.3 -and [math]::Abs( [double] $n[1] - 2 ) -le 0.3 )
}

function Test-JointForces {
	foreach ( $part in 'Test-JointHinge', 'Test-Hover', 'Test-HoverPressed', 'Test-OldNew', 'Test-Servo' ) {
		try { & $part }
		catch { $script:Failed.Add( "forces: ${part}: $_" ); Say "FAIL | $part | $_" }
	}
	$trials = @(
		@{ Part = 'physics.vector_thruster'; Label = 'thruster, unwired'; Feeds = @{} }
		@{ Part = 'physics.vector_thruster'; Label = 'thruster, On 1'; Feeds = @{ On = 1 } }
		@{ Part = 'physics.vector_thruster'; Label = 'thruster, On 1 Power 0'; Feeds = @{ On = 1; Power = 0 } }
		@{ Part = 'physics.vector_thruster'; Label = 'thruster, On 1 Power -1'; Feeds = @{ On = 1; Power = -1 } }
		@{ Part = 'physics.vector_thruster'; Label = 'thruster, Reverse alone'; Feeds = @{ Reverse = 1 } }
		@{ Part = 'physics.hoverball'; Label = 'hoverball, unwired'; Feeds = @{} }
		@{ Part = 'physics.hoverball'; Label = 'hoverball, On 1'; Feeds = @{ On = 1 } }
		@{ Part = 'physics.hoverball'; Label = 'hoverball, On 1 ZVelocity 100'; Feeds = @{ On = 1; ZVelocity = 100 } }
	)
	foreach ( $trial in $trials ) {
		$got = @{}
		foreach ( $count in 1, 10 ) {
			$case = "$($trial.Label), on $count"
			try { $m = Measure-Force $trial.Part $count $trial.Feeds }
			catch { $script:Failed.Add( "forces: $case`: $_" ); Say "FAIL | $case | $_"; continue }
			$got[$count] = $m
			Say "FORCE | $case | push x $($m.X) y $($m.Y) z $($m.Z) units/s2 | part says z $($m.Said) | mass $($m.Mass) | upright $($m.Up)"
			# What the part shows must be what moves the build: the same way, and within a tenth.
			if ( $trial.Part -eq 'physics.vector_thruster' -and ([math]::Abs( $m.Said ) -gt 50 -or [math]::Abs( $m.Z ) -gt 50) ) {
				Judge $case "the part's own figure matches the motion (says $($m.Said), moved $($m.Z))" ( [math]::Sign( $m.Said ) -eq [math]::Sign( $m.Z ) -and [math]::Abs( $m.Said - $m.Z ) -le [math]::Max( 50, 0.1 * [math]::Abs( $m.Z ) ) )
			}
		}
		# A new part's number applies to everything joined: ten props get the same push as one.
		if ( $got[1] -and $got[10] -and $trial.Part -eq 'physics.vector_thruster' ) {
			Judge $trial.Label "ten joined props are pushed like one ($($got[1].Z) on one, $($got[10].Z) on ten)" ( [math]::Abs( $got[1].Z - $got[10].Z ) -le [math]::Max( 50, 0.1 * [math]::Abs( $got[1].Z ) ) )
		}
	}
	# A new thruster pushes into the surface it sits on: down here. Power -1 turns it round, and 0 is nothing.
	$one = Measure-Force 'physics.vector_thruster' 1 @{ On = 1 }
	Judge 'thruster direction' "on top of a prop, On pushes down into it (z $($one.Z))" ( $one.Z -lt -50 )
	$back = Measure-Force 'physics.vector_thruster' 1 @{ On = 1; Power = -1 }
	Judge 'thruster direction' "Power -1 pushes the other way (z $($back.Z))" ( $back.Z -gt 50 )
	$none = Measure-Force 'physics.vector_thruster' 1 @{ On = 1; Power = 0 }
	Judge 'thruster direction' "Power 0 pushes nothing (z $($none.Z))" ( [math]::Abs( $none.Z ) -le 50 )
}
