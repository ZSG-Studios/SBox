# Covers: circuit, safeguard
<#
.SYNOPSIS
What 200 parts welded on one loose slab cost a fixed tick, and whose time it is. Measured only, not judged against a limit.

.DESCRIPTION
Each build is made fresh in the same place: nothing, the slab alone, 200 plain Sandbox props (thruster model, box and
mass, no Circuit component), the same props with the no-collide filters our parts put between neighbours, and 200 new
thrusters. Each is timed asleep and awake; the thrusters also switched on, and with Safeguard's rules off.

A COST line splits the tick: "scripts" is from the start of the tick to the physics step (every component, ours and the
engine's), "physics" the engine's step, "after" the rest. "circuit" is Circuit's own meter inside "scripts". Lines are
the average of 150 ticks; the median says whether a few long ticks made it. Every timing is made twice, the second
round in reverse order, so that warming up can't be read as a difference.

Then our own code alone, by hand and with the thrusters off: ms for all 200, and Safeguard's step in ms a tick.

-Live leaves out what 6d647f8 does not have. Both forms use only what is in the version they name.
Results go to Exports/Joint/partcost.
#>

$partClear = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Name == "joint_partcost" ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
return Done();
'@

# The slab lies on the ground far from the player, so no build is judged for ghosting.
$partSlab = @'
var hull = Box( "pc_hull", new Vector3( 1500, -1500, 20 ), new Vector3( 500, 260, 16 ), Color.White );
hull.GetComponent<Rigidbody>().MassOverride = 2000;
var on = Part( "input.constant", "pc_on", new Vector3( 300, -300, 20 ), Vector3.Up ) as CircuitConstant;
if ( on is null ) return Done();
on.GameObject.Name = "pc_on";
on.Value = 0;
on.RunEvaluate();
return Done();
'@

$partThrusters = @'
var all = scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) ).ToList();
var hull = all.First( x => x.Name == "pc_hull" );
var on = all.First( x => x.Name == "pc_on" ).GetComponent<CircuitConstant>();
for ( var i = int.Parse( "__FROM__" ); i < int.Parse( "__TO__" ); i++ )
{
	var at = new Vector3( 1500 - 228 + (i % 20) * 24, -1500 - 108 + (i / 20) * 24, 28 );
	var made = Part( "physics.vector_thruster", "pc" + i, at, Vector3.Up, hull ) as CircuitVectorThruster;
	if ( made is null ) return Done();
	made.GameObject.Name = "pc_part";
	made.Thrust = 1;
	Wire( on, "Out", made, "On" );
	made.GameObject.GetComponent<Rigidbody>().MotionEnabled = true;
}
return Done();
'@

# Plain props in the thrusters' places. One thruster is made first and copied: its model, box, pose and mass.
$partProps = @'
var all = scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) ).ToList();
var hull = all.First( x => x.Name == "pc_hull" );
var first = new Vector3( 1500 - 228, -1500 - 108, 28 );
var like = Part( "physics.vector_thruster", "pc_like", first, Vector3.Up, hull );
if ( like is null ) return Done();
var model = like.GameObject.GetComponent<ModelRenderer>().Model;
var size = like.GameObject.GetComponent<BoxCollider>().Scale;
var centre = like.GameObject.GetComponent<BoxCollider>().Center;
var pose = like.GameObject.WorldTransform;
like.GameObject.DestroyImmediate();
for ( var i = int.Parse( "__FROM__" ); i < int.Parse( "__TO__" ); i++ )
{
	var go = new GameObject( false, "pc_part" );
	go.WorldTransform = pose.WithPosition( pose.Position + new Vector3( (i % 20) * 24, (i / 20) * 24, 0 ) );
	go.Tags.Add( "removable" );
	go.AddComponent<ModelRenderer>().Model = model;
	var box = go.AddComponent<BoxCollider>();
	box.Scale = size;
	box.Center = centre;
	var body = go.AddComponent<Rigidbody>();
	if ( __MASS__ > 0 ) body.MassOverride = __MASS__;
	var joint = go.AddComponent<FixedJoint>();
	joint.Attachment = Joint.AttachmentMode.LocalFrames;
	joint.LocalFrame1 = new Transform();
	joint.LocalFrame2 = Joint.GetBodyLocalFrame( hull, go.WorldTransform );
	joint.AngularFrequency = 0;
	joint.LinearFrequency = 0;
	joint.Body = hull;
	joint.EnableCollision = false;
	Own( go );
	go.Enabled = true;
}
return Done();
'@

# The filters CircuitPartFollow.PassThrough makes, found the same way: each part one to every neighbour in reach.
$partFilters = @'
var parts = scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Name == "pc_part" ).ToList();
var bodies = new HashSet<Rigidbody>( parts.Select( x => x.GetComponent<Rigidbody>() ) );
foreach ( var part in parts )
{
	var mine = part.GetComponent<Rigidbody>();
	var done = new HashSet<Rigidbody>();
	var bounds = part.GetBounds();
	foreach ( var found in scene.FindInPhysics( new Sphere( bounds.Center, bounds.Size.Length * 0.5f + 3 ) ).ToList() )
	{
		var other = found.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors );
		if ( !other.IsValid() || other == mine || !bodies.Contains( other ) || !done.Add( other ) ) continue;
		var go = new GameObject( part, true, "part_nocollide" );
		go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		go.Tags.Add( "constraint" );
		go.AddComponent<PhysicsFilter>().Body = other.GameObject;
	}
}
return Done();
'@

# Frees or freezes the slab, switches the thrusters, sets Safeguard's rules.
$partSet = @'
var hull = scene.GetAllObjects( false ).FirstOrDefault( x => x.IsValid() && x.Name == "pc_hull" );
if ( hull.IsValid() )
{
	hull.GetComponent<Rigidbody>().Gravity = true;
	hull.GetComponent<Rigidbody>().MotionEnabled = true;
}
var on = scene.GetAllObjects( false ).FirstOrDefault( x => x.IsValid() && x.Name == "pc_on" );
if ( on.IsValid() )
{
	on.GetComponent<CircuitConstant>().Value = __ON__;
	on.GetComponent<CircuitConstant>().RunEvaluate();
}
var guard = SafeguardHost.For( scene );
if ( guard.IsValid() ) guard.Physics.Rules.Enabled = __GUARD__;
return Done();
'@

# One timing. "awake" wakes every body before the clock starts, "asleep" puts them to sleep there.
$partTime = @'
Game.Scripting.Globals.Set( "joint.partcost", "" );
var bodies = scene.GetAllObjects( false ).Where( x => x.IsValid() && (x.Name == "pc_part" || x.Name == "pc_hull") ).Select( x => x.GetComponent<Rigidbody>() ).ToList();
var want = "__WANT__";
var token = new GameObject( true, "joint_partcost" );
var began = Time.NowDouble;
var clock = System.Diagnostics.Stopwatch.StartNew();
var c = System.Globalization.CultureInfo.InvariantCulture;
var totals = new List<double>();
var open = false;
var asleep = 0;
double scripts = 0, physics = 0, after = 0, meter = 0, atPhysics = 0, atAfter = 0;
long meterTicks = 0;
var hooks = new List<IDisposable>();
Action drop = () => { foreach ( var hook in hooks ) hook?.Dispose(); hooks.Clear(); };
Action start = () =>
{
	if ( !token.IsValid() ) { drop(); return; }
	if ( want != "" )
		foreach ( var body in bodies ) if ( body.IsValid() ) body.Sleeping = want == "asleep";
	asleep = bodies.Count( x => x.IsValid() && x.Sleeping );
	open = Time.NowDouble - began >= 1;
	if ( open && totals.Count == 0 ) { meter = CircuitTickMeter.State().TotalMs; meterTicks = CircuitTickMeter.State().Ticks; }
	atPhysics = 0;
	atAfter = 0;
	clock.Restart();
};
Action stepping = () => atPhysics = clock.Elapsed.TotalMilliseconds;
Action stepped = () => atAfter = clock.Elapsed.TotalMilliseconds;
Action finish = () =>
{
	if ( !token.IsValid() || !open ) return;
	var ms = clock.Elapsed.TotalMilliseconds;
	open = false;
	totals.Add( ms );
	scripts += atPhysics;
	physics += atAfter - atPhysics;
	after += ms - atAfter;
	if ( totals.Count < 150 ) return;
	var ran = Math.Max( 1, CircuitTickMeter.State().Ticks - meterTicks );
	var circuit = (CircuitTickMeter.State().TotalMs - meter) / ran;
	var sum = totals.Sum();
	totals.Sort();
	Game.Scripting.Globals.Set( "joint.partcost", (sum / 150).ToString( "0.000", c ) + " ms a tick (median " + totals[75].ToString( "0.000", c ) + ", longest " + totals[149].ToString( "0.000", c ) + ") = scripts " +
		(scripts / 150).ToString( "0.000", c ) + " + physics " + (physics / 150).ToString( "0.000", c ) + " + after " + (after / 150).ToString( "0.000", c ) + "; circuit " + circuit.ToString( "0.000", c ) + "; " +
		bodies.Count( x => x.IsValid() ) + " bodies, " + asleep + " asleep, " + bodies.Count( x => x.IsValid() && x.MotionEnabled ) + " free, " +
		bodies.Where( x => x.IsValid() ).Sum( x => x.GameObject.Children.Count( y => y.Name == "part_nocollide" ) ) + " filters, mass " + bodies.Where( x => x.IsValid() ).Sum( x => x.Mass ).ToString( "0", c ) );
	drop();
	token.Destroy();
};
hooks.Add( scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -20000, start, "joint", "part cost start" ) );
hooks.Add( scene.AddHook( GameObjectSystem.Stage.PhysicsStep, -20000, stepping, "joint", "part cost physics" ) );
hooks.Add( scene.AddHook( GameObjectSystem.Stage.PhysicsStep, 20000, stepped, "joint", "part cost stepped" ) );
hooks.Add( scene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 20000, finish, "joint", "part cost finish" ) );
return Done();
'@

# Our own code by hand, 50 times over the 200 thrusters, switched off so that nothing is pushed. ms for all 200 once.
$partAlone = @'
var parts = scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Name == "pc_part" ).Select( x => x.GetComponent<CircuitVectorThruster>() ).Where( x => x.IsValid() ).ToList();
if ( parts.Count == 0 ) return "FAILED no thrusters";
var c = System.Globalization.CultureInfo.InvariantCulture;
var said = parts.Count + " thrusters";
var kept = 0;
void Run( string name, int rounds, Action work )
{
	work();
	var clock = System.Diagnostics.Stopwatch.StartNew();
	for ( var i = 0; i < rounds; i++ ) work();
	said += ", " + name + " " + (clock.Elapsed.TotalMilliseconds / rounds).ToString( "0.000", c );
}
Run( "think", 50, () => { foreach ( var part in parts ) part.RunThink( 0.02f ); } );
Run( "of that: find the body", 50, () => { foreach ( var part in parts ) if ( CircuitPhysics.Body( part ).IsValid() ) kept++; } );
Run( "may it push", 50, () => { foreach ( var part in parts ) if ( CircuitMechanism.Allowed( part, CircuitPhysics.Body( part ).GameObject ) ) kept++; } );
Run( "its owner", 50, () => { foreach ( var part in parts ) if ( part.Owner is not null ) kept++; } );
Run( "is it on", 50, () => { foreach ( var part in parts ) if ( part.Running() ) kept++; } );
__NEW__
return said;
'@
$partAloneNew = @'
Run( "the build, as kept", 50, () => { foreach ( var part in parts ) kept += CircuitPhysics.Joined( part, CircuitPhysics.Body( part ) ).Members.Count; } );
Run( "one walk of the build (about 4 a second)", 20, () => { CircuitPhysics.Forget(); kept += CircuitPhysics.Joined( parts[0], CircuitPhysics.Body( parts[0] ) ).Members.Count; } );
Run( "the arrow", 50, () => { foreach ( var part in parts ) part.ShowPush( Vector3.Zero, Vector3.Down ); } );
Run( "one tick of the mounting round", 50, () => CircuitPartTurns.Shared().Step() );
'@

# Safeguard's step by hand, once a tick beside its own, for 100 ticks.
$partGuard = @'
Game.Scripting.Globals.Set( "joint.partguard", "" );
var physics = SafeguardHost.For( scene ).Physics;
var token = new GameObject( true, "joint_partcost" );
var c = System.Globalization.CultureInfo.InvariantCulture;
double sum = 0, most = 0;
var ticks = 0;
__NEWCOST__
IDisposable hook = null;
hook = scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -2000, () =>
{
	if ( !token.IsValid() ) { hook?.Dispose(); return; }
	__NEWON__
	var clock = System.Diagnostics.Stopwatch.StartNew();
	physics.FixedTick();
	var took = clock.Elapsed.TotalMilliseconds;
	__NEWOFF__
	sum += took;
	most = Math.Max( most, took );
	if ( ++ticks < 100 ) return;
	var said = (sum / 100).ToString( "0.000", c ) + " ms a tick, longest " + most.ToString( "0.000", c );
	__NEWSAY__
	Game.Scripting.Globals.Set( "joint.partguard", said );
	hook?.Dispose();
	token.Destroy();
}, "joint", "part cost guard" );
return Done();
'@

function Read-PartCost( [string] $Name, [double] $Seconds ) {
	$read = @{ got = '' }
	Wait-State -What "the $Name read" -Seconds $Seconds { $read.got = Invoke-Script $script:HostGame "return Game.Scripting.Globals.Get<string>( `"joint.$Name`", `"`" );"; $read.got }
	return $read.got
}
function Measure-PartCost( [string] $Case, [string] $Want, [string] $On = '0', [string] $Guard = 'true' ) {
	Invoke-HostStage $partSet.Replace( '__ON__', $On ).Replace( '__GUARD__', $Guard ) | Out-Null
	Start-Sleep -Seconds 1
	Invoke-HostStage $partTime.Replace( '__WANT__', $Want ) | Out-Null
	Say "COST | $Case | $( Read-PartCost 'partcost' 90 )"
}
# Makes one build and waits until Safeguard has taken it up and every part has had its turns.
function New-PartBuild( [string] $Kind, [string] $Mass ) {
	Invoke-HostStage $partClear | Out-Null
	if ( $Kind -eq 'empty' ) { return }
	Invoke-HostStage $partSlab | Out-Null
	if ( $Kind -ne 'slab' ) {
		foreach ( $from in 0, 50, 100, 150 ) {
			$range = @{ From = "$from"; To = "$( $from + 50 )" }
			if ( $Kind -eq 'thrusters' ) { Invoke-HostStage $partThrusters.Replace( '__FROM__', $range.From ).Replace( '__TO__', $range.To ) | Out-Null }
			else { Invoke-HostStage $partProps.Replace( '__FROM__', $range.From ).Replace( '__TO__', $range.To ).Replace( '__MASS__', $Mass ) | Out-Null }
		}
		Start-Sleep -Seconds 1
		if ( $Kind -eq 'filtered' ) { Invoke-HostStage $partFilters | Out-Null }
	}
	Invoke-HostStage $partSet.Replace( '__ON__', '0' ).Replace( '__GUARD__', 'true' ) | Out-Null
	Start-Sleep -Seconds 5
}

function Test-PartCost( [switch] $Live ) {
	# A mounted part of ours weighs 1; on 6d647f8 it kept its own mass, as a plain prop does.
	$mass = if ( $Live ) { '0' } else { '1' }
	$kinds = @( 'empty', 'slab', 'props', 'filtered', 'thrusters' | Where-Object { -not ( $Live -and $_ -eq 'filtered' ) } )
	$names = @{ empty = 'nothing'; slab = 'the slab alone'; props = '200 plain props'; filtered = '200 plain props with our filters'; thrusters = '200 thrusters' }
	try {
		foreach ( $round in 1, 2 ) {
			$order = @( $kinds )
			if ( $round -eq 2 ) { [array]::Reverse( $order ) }
			foreach ( $kind in $order ) {
				$name = "round $round, $( $names[$kind] )"
				New-PartBuild $kind $mass
				if ( $kind -eq 'empty' ) { Measure-PartCost $name ''; continue }
				$timings = @( @{ Is = 'asleep'; Want = 'asleep' }, @{ Is = 'awake'; Want = 'awake' }, @{ Is = 'awake, Safeguard off'; Want = 'awake'; Guard = 'false' } )
				if ( $kind -eq 'thrusters' ) { $timings += @{ Is = 'awake and on'; Want = 'awake'; On = '1' }, @{ Is = 'left to itself, off'; Want = '' } }
				if ( $round -eq 2 ) { [array]::Reverse( $timings ) }
				foreach ( $one in $timings ) {
					Measure-PartCost "$name, $( $one.Is )" $one.Want $( if ( $one.On ) { $one.On } else { '0' } ) $( if ( $one.Guard ) { $one.Guard } else { 'true' } )
				}
				if ( $kind -ne 'thrusters' ) { continue }
				Invoke-HostStage $partSet.Replace( '__ON__', '0' ).Replace( '__GUARD__', 'true' ) | Out-Null
				Start-Sleep -Seconds 1
				if ( $Live ) { $alone = Invoke-HostStage $partAlone.Replace( '__NEW__', '' ) }
				else { $alone = Invoke-HostStage $partAlone.Replace( '__NEW__', $partAloneNew ) }
				Say "COST | round $round, our code alone, ms for all 200 | $alone"
				if ( $Live ) { Invoke-HostStage $partGuard.Replace( '__NEWCOST__', '' ).Replace( '__NEWON__', '' ).Replace( '__NEWOFF__', '' ).Replace( '__NEWSAY__', '' ) | Out-Null }
				else {
					Invoke-HostStage $partGuard.Replace( '__NEWCOST__', 'var cost = new SafeguardCost();' ).Replace( '__NEWON__', 'physics.Cost = cost;' ).Replace( '__NEWOFF__', 'physics.Cost = null;' ).Replace( '__NEWSAY__', 'foreach ( var part in cost.Parts ) said += ", " + part.Key + " " + (part.Value / 100).ToString( "0.000", c );' ) | Out-Null
				}
				Say "COST | round $round, Safeguard's step with 200 thrusters | $( Read-PartCost 'partguard' 30 )"
			}
		}
		Judge 'cost of 200 parts' 'every build was timed' $true
	}
	catch { $script:Failed.Add( "cost of 200 parts: $_" ); Say "FAIL | cost of 200 parts | $_" }
	finally {
		try { Invoke-HostStage $partSet.Replace( '__ON__', '0' ).Replace( '__GUARD__', 'true' ) | Out-Null } catch { Say "NOTE | cost of 200 parts | Safeguard's rules may still be off: $_" }
		Invoke-HostStage $partClear | Out-Null
	}
}

function Test-JointPartCost { Test-PartCost }
function Test-JointPartCostLive { Test-PartCost -Live }
