# Covers: circuit
<#
.SYNOPSIS
Measures what the Circuit Magnet and Force Beam do to real bodies, one prop and builds of ten.

.DESCRIPTION
Case functions for Run-Joint.ps1. Every value is printed as a FORCE line; a case is judged only where the code and the
force standard say what the number must be.

Magnet: a new magnet under a crane takes a load it has to lift, with Pull 2000 and Range 96. The gap is from the
magnet's own middle down to the top of the prop under it: 5 units is where it holds the nearest point. Cases are ten
welded props of 100 kg on one and on two magnets, under a frozen crane and under a loose 50 kg crane with no weight (it
moves only if something presses on it), one 200 unit prop whose middle is past the Range, one loose crate under two
magnets side by side on a loose 30 kg crane, and a welded column of crates with Multiple on.
Beam: Push 500, so the set number shows, along +x at props with no weight. One prop and ten, Force 1, 0, -1 and 5, and
the same with the beam mounted on a prop of the build it looks at.
Old parts (saved before the new rules), Reverse, Release, Throw, the Filter and a moving crane are not covered.
#>

$magnetTrial = @'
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
var light = "__LIGHT__" == "true";
var big = "__BIG__" == "true";
var magnets = __MAGNETS__;
var stacked = "__STACKED__" == "true";
var crane = Box( "jp_crane", new Vector3( 321, 1200, 600 ), new Vector3( 100, 40, 16 ), Color.White );
crane.GetComponent<Rigidbody>().MassOverride = __CRANE__;
var parts = new List<CircuitComponent>();
for ( var i = 0; i < magnets; i++ )
{
	var made = Part( "physics.magnet", "jp_magnet" + i, new Vector3( 300 + i * __SPACING__, 1200, 592 ), Vector3.Down, crane );
	var magnet = made as CircuitMagnet;
	if ( magnet is null ) return Done();
	magnet.Strength = 2000;
	magnet.Range = 96;
	magnet.Multiple = "__MULTIPLE__" == "true";
	parts.Add( made );
}
var face = parts[0].WorldPosition.z;
// The load starts with its top this far under the magnet.
var half = big ? 100f : stacked ? 20f : 8f;
var height = face - __DROP__ - half;
var load = new List<GameObject>();
var crate = new Vector3( 40, 40, half * 2 );
var hull = Box( "jp_load", new Vector3( 300, 1200, height ), big ? new Vector3( 200, 200, 200 ) : crate, Color.Green );
hull.GetComponent<Rigidbody>().MassOverride = 100;
load.Add( hull );
// A column hanging under the first, or two rows of five with the second prop under the second magnet.
for ( var i = 1; i < __COUNT__; i++ )
{
	var row = i % 2;
	var column = i / 2;
	var side = column % 2 == 1 ? (column + 1) / 2 : -column / 2;
	var at = stacked ? new Vector3( 300, 1200, height - i * half * 2 ) : new Vector3( 300 + row * 42, 1200 + side * 42, height );
	var more = Box( "jp_more" + i, at, crate, Color.Green );
	more.GetComponent<Rigidbody>().MassOverride = 100;
	Weld( more, stacked ? load[i - 1] : hull );
	load.Add( more );
}
var constant = Part( "input.constant", "jp_on", new Vector3( 300, -300, 20 ), Vector3.Up ) as CircuitConstant;
if ( constant is null ) return Done();
constant.Value = 1;
constant.RunEvaluate();
foreach ( var one in parts ) Wire( constant, "Out", one, "On" );
if ( problems.Count > 0 ) return Done();
foreach ( var go in load ) { var b = go.GetComponent<Rigidbody>(); b.Gravity = true; b.MotionEnabled = true; }
if ( light )
{
	foreach ( var go in parts.Select( x => x.GameObject ).Append( crane ) )
	{
		var b = go.GetComponent<Rigidbody>();
		if ( b.IsValid() ) { b.Gravity = false; b.MotionEnabled = true; }
	}
}
var lifted = hull.GetComponent<Rigidbody>();
var craneAt = crane.WorldPosition;
var first = parts[0] as CircuitMagnet;
Game.Scripting.Globals.Set( "joint.pull", "" );
var token = new GameObject( true, "joint_pull" );
var began = Time.NowDouble;
var least = 10000f;
var low = 10000f;
var high = -10000f;
var speed = 0f;
var spin = 0f;
var moved = 0f;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var t = Time.NowDouble - began;
	var gap = parts[0].WorldPosition.z - (hull.WorldPosition.z + half);
	least = MathF.Min( least, gap );
	moved = MathF.Max( moved, crane.WorldPosition.Distance( craneAt ) );
	if ( t > 3 )
	{
		low = MathF.Min( low, gap );
		high = MathF.Max( high, gap );
		speed = MathF.Max( speed, lifted.Velocity.Length );
		spin = MathF.Max( spin, lifted.AngularVelocity.Length );
	}
	if ( t < 5 ) return;
	var c = System.Globalization.CultureInfo.InvariantCulture;
	var count = first.Output( "Count" ).Number;
	Game.Scripting.Globals.Set( "joint.pull", low.ToString( "0.0", c ) + ";" + high.ToString( "0.0", c ) + ";" + least.ToString( "0.0", c ) + ";" + speed.ToString( "0.0", c ) + ";" + spin.ToString( "0.00", c ) + ";" + moved.ToString( "0.0", c ) + ";" + count.ToString( "0", c ) + ";" + hull.WorldRotation.Up.z.ToString( "0.00", c ) );
	foreach ( var go in load.Append( crane ) ) if ( go.IsValid() ) go.GetComponent<Rigidbody>().MotionEnabled = false;
	foreach ( var one in parts ) { var b = one.GameObject.GetComponent<Rigidbody>(); if ( b.IsValid() ) b.MotionEnabled = false; }
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "pull" );
return Done();
'@

$beamTrial = @'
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
var own = "__OWN__" == "true";
var stand = Box( "jp_stand", new Vector3( 300, 1800, 600 ), new Vector3( 24, 24, 24 ), Color.White );
stand.GetComponent<Rigidbody>().MassOverride = 100;
var bodies = new List<GameObject>();
var hull = Box( "jp_target", new Vector3( 500, 1800, 600 ), new Vector3( 40, 40, 40 ), Color.Green );
hull.GetComponent<Rigidbody>().MassOverride = 100;
bodies.Add( hull );
// Beside and above the first, so the beam touches only that one.
for ( var i = 1; i < __COUNT__; i++ )
{
	var column = i / 2;
	var side = column % 2 == 1 ? (column + 1) / 2 : -column / 2;
	var more = Box( "jp_more" + i, new Vector3( 500, 1800 + side * 44, 600 + (i % 2) * 44 ), new Vector3( 40, 40, 40 ), Color.Green );
	more.GetComponent<Rigidbody>().MassOverride = 100;
	Weld( more, hull );
	bodies.Add( more );
}
if ( own ) Weld( stand, hull );
var part = Part( "physics.forcer", "jp_beam", new Vector3( 312, 1800, 600 ), Vector3.Forward, stand );
var constant = Part( "input.constant", "jp_force", new Vector3( 300, -340, 20 ), Vector3.Up ) as CircuitConstant;
var beam = part as CircuitForcer;
if ( beam is null || constant is null ) return Done();
beam.Strength = 500;
beam.Length = 600;
constant.Value = float.Parse( "__FORCE__", System.Globalization.CultureInfo.InvariantCulture );
constant.RunEvaluate();
if ( "__OLD__" == "true" ) beam.NewPush = false;
Wire( constant, "Out", part, "Force" );
if ( problems.Count > 0 ) return Done();
if ( own ) bodies.Add( stand );
var moving = bodies.ToList();
if ( own ) moving.Add( part.GameObject );
foreach ( var go in moving ) { var b = go.GetComponent<Rigidbody>(); if ( b.IsValid() ) { b.Gravity = false; b.MotionEnabled = true; } }
Game.Scripting.Globals.Set( "joint.beam", "" );
var token = new GameObject( true, "joint_beam" );
var started = Time.NowDouble;
double first = -1;
var from = new List<Vector3>();
var aimed = false;
var hit = false;
// A case that must not push has nothing to wait for.
var idle = own || constant.Value == 0;
var ticks = 0;
var began = 0;
var pushed = 0;
var gaps = 0;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var now = Time.NowDouble;
	// What the beam gave on the tick before this one.
	var pushing = !beam.LastForce.IsNearZeroLength;
	ticks++;
	pushed = pushing ? pushed + 1 : 0;
	if ( pushing && began == 0 ) began = ticks;
	if ( first < 0 )
	{
		// The wires take some ticks to arrive: measure once it has pushed for five ticks on end. A case that must not
		// push, or a beam that never does, is measured by the clock.
		if ( idle ? now - started < 0.4 : pushed < 5 && now - started < 1.5 ) return;
		first = now;
		foreach ( var go in bodies ) from.Add( go.GetComponent<Rigidbody>().Velocity );
		var trace = CircuitPhysics.Beam( beam, beam.Reach );
		aimed = trace.Hit && trace.GameObject == hull;
		return;
	}
	hit = hit || beam.Output( "Hit" ).IsOn;
	if ( !idle && !pushing ) gaps++;
	if ( now - first < 0.4 ) return;
	var seconds = (float)(now - first);
	var least = 100000f;
	var most = -100000f;
	var off = 0f;
	var sum = 0f;
	for ( var i = 0; i < bodies.Count; i++ )
	{
		var push = (bodies[i].GetComponent<Rigidbody>().Velocity - from[i]) / seconds;
		least = MathF.Min( least, push.x );
		most = MathF.Max( most, push.x );
		off = MathF.Max( off, push.WithX( 0 ).Length );
		sum += push.x;
	}
	var said = beam.PushFrame * beam.PushNow;
	var c = System.Globalization.CultureInfo.InvariantCulture;
	Game.Scripting.Globals.Set( "joint.beam", least.ToString( "0", c ) + ";" + most.ToString( "0", c ) + ";" + off.ToString( "0", c ) + ";" + said.x.ToString( "0", c ) + ";" + (hit ? "1" : "0") + ";" + (aimed ? "1" : "0") + ";" + (sum / bodies.Count).ToString( "0", c ) + ";" + began + ";" + gaps );
	foreach ( var go in moving ) { var b = go.GetComponent<Rigidbody>(); if ( b.IsValid() ) b.MotionEnabled = false; }
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "beam" );
return Done();
'@

function Read-Pull( [string] $Name ) {
	$read = @{ got = '' }
	Wait-State -What "the $Name read" -Seconds 20 { $read.got = Invoke-Script $script:HostGame "return Game.Scripting.Globals.Get<string>( `"joint.$Name`", `"`" );"; $read.got }
	return @( $read.got -split ';' | ForEach-Object { [double]::Parse( $_, [Globalization.CultureInfo]::InvariantCulture ) } )
}

function Test-MagnetPull {
	# Drop is how far under the faces the load's top starts, Slack how far from 5 the settled gap may be.
	$usual = @{ Count = 10; Magnets = 1; Light = $false; Big = $false; Stacked = $false; Multiple = $false; Crane = 50; Spacing = 42; Drop = 20; Slack = 3 }
	$trials = @(
		@{ Label = 'ten props, one magnet, frozen crane' }
		@{ Label = 'ten props, two magnets, frozen crane'; Magnets = 2 }
		@{ Label = 'ten props, one magnet, light crane'; Light = $true }
		@{ Label = 'ten props, two magnets, light crane'; Magnets = 2; Light = $true }
		@{ Label = 'big prop, one magnet'; Count = 1; Big = $true }
		@{ Label = 'one crate, two magnets side by side, light crane'; Count = 1; Magnets = 2; Light = $true; Crane = 30; Spacing = 16; Drop = 40; Slack = 2 }
		@{ Label = 'welded column of four, Multiple on'; Count = 4; Stacked = $true; Multiple = $true; Slack = 2 }
	)
	foreach ( $change in $trials ) {
		$trial = $usual.Clone()
		foreach ( $key in $change.Keys ) { $trial[$key] = $change[$key] }
		$case = "magnet, $($trial.Label)"
		try {
			$code = $magnetTrial
			foreach ( $key in 'Count', 'Magnets', 'Light', 'Big', 'Stacked', 'Multiple', 'Crane', 'Spacing', 'Drop' ) {
				$code = $code.Replace( "__$($key.ToUpperInvariant())__", "$($trial[$key])".ToLowerInvariant() )
			}
			Invoke-HostStage $code | Out-Null
			# Gap from 3 s to 5 s (least, most), least gap ever, most speed and spin then, crane travel, Count, upright.
			$n = Read-Pull 'pull'
			Say "FORCE | $case | gap $($n[0]) to $($n[1]) | least ever $($n[2]) | speed $($n[3]) u/s | spin $($n[4]) | crane moved $($n[5]) | count $($n[6]) | upright $($n[7])"
			Judge $case "it lifts the load and holds its nearest point 5 units off the face, within $($trial.Slack) (gap $($n[0]) to $($n[1]))" ( $n[0] -ge 5 - $trial.Slack -and $n[1] -le 5 + $trial.Slack )
			Judge $case "one joined load counts as one (count $($n[6]))" ( $n[6] -eq 1 )
			Judge $case "it does not shake: the speed settles (at most $($n[3]) u/s after 3 s)" ( $n[3] -le 5 )
			if ( $trial.Light ) { Judge $case "the loose crane stays put (moved $($n[5]) units)" ( $n[5] -le 3 ) }
		}
		catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
	}
}

# A magnet from before the new rules: it aims the prop's origin at 5 units from itself and cancels no weight, so a
# thin 100-mass prop under a frozen crane sagged 8.5 under that point in 6d647f8. The force plan cancels gravity for
# old magnets as well, so it now rests at the point.
$oldMagnet = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var crane = Box( "jp_oldcrane", new Vector3( 300, 2400, 600 ), new Vector3( 24, 24, 24 ), Color.White );
var part = Part( "physics.magnet", "jp_oldmagnet", new Vector3( 300, 2400, 588 ), Vector3.Down, crane );
var constant = Part( "input.constant", "jp_oldon", new Vector3( 300, -380, 20 ), Vector3.Up ) as CircuitConstant;
var magnet = part as CircuitMagnet;
if ( magnet is null || constant is null ) return Done();
magnet.NewPush = false;
var load = Box( "jp_oldload", new Vector3( 300, 2400, part.WorldPosition.z - 30 ), new Vector3( 16, 16, 4 ), Color.Green );
load.GetComponent<Rigidbody>().MassOverride = 100;
constant.Value = 1;
constant.RunEvaluate();
Wire( constant, "Out", part, "On" );
if ( problems.Count > 0 ) return Done();
var body = load.GetComponent<Rigidbody>();
body.Gravity = true;
body.MotionEnabled = true;
Game.Scripting.Globals.Set( "joint.oldmagnet", "" );
var token = new GameObject( true, "joint_oldmagnet" );
var began = Time.NowDouble;
var c = System.Globalization.CultureInfo.InvariantCulture;
Action step = () =>
{
	if ( !token.IsValid() || Time.NowDouble - began < 3 ) return;
	var under = part.WorldPosition.z - load.WorldPosition.z;
	Game.Scripting.Globals.Set( "joint.oldmagnet", under.ToString( "0.0", c ) + ";" + body.Velocity.Length.ToString( "0", c ) );
	body.MotionEnabled = false;
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "oldmagnet" );
return Done();
'@

function Test-OldPull {
	try {
		Invoke-HostStage $oldMagnet | Out-Null
		$n = Read-Pull 'oldmagnet'
		Say "FORCE | old magnet | the prop's origin rests $($n[0]) under the magnet, speed $($n[1])"
		Judge 'old magnet' "rests at its hold point 5 under it: the force plan cancels gravity for old magnets too, which removes 6d647f8's 8.5 sag ($($n[0]))" ( [math]::Abs( $n[0] - 5 ) -le 2 )
	}
	catch { $script:Failed.Add( "old magnet: $_" ); Say "FAIL | old magnet | $_" }
	# The old beam: Force is not clamped, and only the prop it hits is pushed, by that prop's mass.
	foreach ( $trial in @( @{ Count = 1; Force = 2; Want = 1000 }, @{ Count = 10; Force = 1; Want = 50 } ) ) {
		$case = "old beam, Force $($trial.Force), $($trial.Count) prop(s)"
		try {
			Invoke-HostStage $beamTrial.Replace( '__COUNT__', "$($trial.Count)" ).Replace( '__FORCE__', "$($trial.Force)" ).Replace( '__OWN__', 'false' ).Replace( '__OLD__', 'true' ) | Out-Null
			$n = Read-Pull 'beam'
			Say "FORCE | $case | push x $($n[0]) to $($n[1]) units/s2, mean $($n[6])"
			if ( $trial.Count -gt 1 ) { $n[0] = $n[6]; $n[1] = $n[6] }
			Judge $case "as in 6d647f8, about $($trial.Want) on each (x $($n[0]) to $($n[1]))" ( [math]::Abs( $n[0] - $trial.Want ) -le [math]::Max( 20, 0.1 * $trial.Want ) -and [math]::Abs( $n[1] - $trial.Want ) -le [math]::Max( 20, 0.1 * $trial.Want ) )
		}
		catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
	}
}

function Test-BeamPush {
	foreach ( $own in $false, $true ) {
		foreach ( $count in 1, 10 ) {
			foreach ( $force in 1, 0, -1, 5 ) {
				$case = "beam, Force $force, $count prop(s)$( if ( $own ) { ', its own build' } )"
				try {
					Invoke-HostStage $beamTrial.Replace( '__COUNT__', "$count" ).Replace( '__FORCE__', "$force" ).Replace( '__OWN__', "$own".ToLowerInvariant() ).Replace( '__OLD__', 'false' ) | Out-Null
					# Least and most push along x over the bodies, most push across, what the part says, Hit, aimed.
					$n = Read-Pull 'beam'
					Say "FORCE | $case | push x $($n[0]) to $($n[1]) units/s2 | across $($n[2]) | part says x $($n[3]) | hit $($n[4]) | looks at the first prop $($n[5]) | first push after $($n[7]) ticks | ticks without push while measuring $($n[8])"
					Judge $case 'the beam looks at the first prop' ( $n[5] -eq 1 )
					if ( $own ) {
						Judge $case "it never pushes its own build (x $($n[0]) to $($n[1]), says $($n[3]), hit $($n[4]))" ( [math]::Abs( $n[0] ) -le 20 -and [math]::Abs( $n[1] ) -le 20 -and $n[3] -eq 0 -and $n[4] -eq 0 )
						continue
					}
					# Push 500; Force is clamped to 1.
					$want = 500 * [math]::Max( -1, [math]::Min( 1, $force ) )
					$slack = if ( $want -eq 0 ) { 20 } else { 50 }
					Judge $case "every prop gets $want along the beam (x $($n[0]) to $($n[1]))" ( [math]::Abs( $n[0] - $want ) -le $slack -and [math]::Abs( $n[1] - $want ) -le $slack )
					Judge $case "the part shows the push it gives (says $($n[3]))" ( [math]::Abs( $n[3] - $want ) -le $slack )
				}
				catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
			}
		}
	}
}

function Test-JointForcesPull {
	Test-OldPull
	Test-MagnetPull
	Test-BeamPush
}
