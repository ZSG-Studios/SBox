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
	Slab( "jf_more" + i, new Vector3( 300, (i % 2 == 1 ? 1 : -1) * (i + 1) / 2 * 40, 600 ), hull );
if ( __COUNT__ == 10 ) bodies[9].WorldPosition = new Vector3( 340, 0, 600 );
var part = Part( "__PART__", "jf_part", new Vector3( 300, 0, 608 ), Vector3.Up, hull );
if ( part is null ) return Done();
void Feed( string input, float value )
{
	var constant = Part( "input.constant", "jf_" + input, new Vector3( 300, -300 - 20 * bodies.Count, 20 ), Vector3.Up ) as CircuitConstant;
	if ( constant is null ) return;
	constant.Value = value;
	constant.RunEvaluate();
	Wire( constant, "Out", part, input );
}
__FEEDS__
if ( problems.Count > 0 ) return Done();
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
	if ( now - started < 0.15 ) return;
	if ( first < 0 ) { first = now; from = base_.Velocity; return; }
	if ( now - first < 0.4 ) return;
	var seconds = (float)(now - first);
	var push = (base_.Velocity - from) / seconds - scene.PhysicsWorld.Gravity;
	var mass = all.Sum( x => x.GetComponent<Rigidbody>().IsValid() ? x.GetComponent<Rigidbody>().Mass : 0f );
	var said = Vector3.Zero;
	var thruster = part as CircuitVectorThruster;
	if ( thruster is not null ) said = thruster.LastForce / mass;
	var ball = part as CircuitHoverball;
	if ( ball is not null ) said = ball.LastForce / mass;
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
function Measure-Force( [string] $Part, [int] $Count, [hashtable] $Feeds ) {
	$lines = @( foreach ( $name in $Feeds.Keys ) { "Feed( `"$name`", $($Feeds[$name])f );" } ) -join "`n"
	Invoke-HostStage $forceTrial.Replace( '__PART__', $Part ).Replace( '__COUNT__', "$Count" ).Replace( '__FEEDS__', $lines ) | Out-Null
	$read = @{ got = '' }
	Wait-State -What "the push of $Part on $Count" -Seconds 10 { $read.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.force", "" );'; $read.got }
	$text = $read.got
	$n = @( $text -split ';' | ForEach-Object { [double]::Parse( $_, [Globalization.CultureInfo]::InvariantCulture ) } )
	return [pscustomobject]@{ X = $n[0]; Y = $n[1]; Z = $n[2]; Said = $n[3]; Mass = $n[4]; Up = $n[5] }
}

function Test-JointForces {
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
			if ( [math]::Abs( $m.Said ) -gt 50 -or [math]::Abs( $m.Z ) -gt 50 ) {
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
