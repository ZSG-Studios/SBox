# Covers: circuit, sign, safeguard
<#
.SYNOPSIS
Parts on moving builds: one aircraft of 60 welded roots, used by every case, with Safeguard's rules on and off.

.DESCRIPTION
Case functions for Run-Joint.ps1, which opens the editor, joins the second player, and gives Judge and Wait-State.
Test-JointParts: a button brought onto the plane with the real Physgun; unfrozen and flown by its thrusters, without
and with a pilot; a button and a sign frozen alone in flight; launched by hand; a forced lag spike in flight. Safeguard's rules are switched in the same session
and put back after. Every case prints every body: MotionEnabled, speed, offset from its place on the hull, and the
worst of both. Test-JointPartsGuest: the second player's part does not weld to the protected aircraft.
Not covered here: a chip, a press and the Wire panel in flight, the duplicator, Blueprint.
Results go to Exports/Joint/parts.
#>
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

# A hand throw, which Hands.ps1 has no mode for: take the point, flick it up to another and let go.
$throw = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
body.WorldPosition = new Vector3( 20, 0, 0 );
await Task.Delay( 300, cancellationToken );
Angles Toward( Vector3 at ) => Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
for ( var i = 0; i < 10; i++ ) { controller.EyeAngles = Toward( new Vector3( 168, 26, 20 ) ); await Task.Delay( 30, cancellationToken ); }
var start = Rotation.From( Toward( new Vector3( 168, 26, 20 ) ) );
var end = Rotation.From( Toward( new Vector3( 168, 26, 110 ) ) );
var token = new GameObject( true, "joint_hands" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = (float)(Time.NowDouble - began);
	Sandbox.Input.SetAction( "attack1", time > 0.1f && time < 0.8f );
	controller.EyeAngles = Rotation.Slerp( start, end, Math.Clamp( (time - 0.6f) / 0.2f, 0f, 1f ) ).Angles();
	if ( time > 1f ) token.Destroy();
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

$height = 'return Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_hull" ).WorldPosition.z.ToString( "0" );'
$pin = 'foreach ( var go in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name is "jm_p_button" or "jm_p_sign" ) ) go.GetComponent<Rigidbody>().MotionEnabled = false; return "";'
$pinned = 'return Game.ActiveScene.GetAllObjects( false ).Count( x => (x.Name is "jm_p_button" or "jm_p_sign") && !x.GetComponent<Rigidbody>().MotionEnabled ).ToString();'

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

function Invoke-Game( [string] $Code, [hashtable] $With = @{} ) {
	foreach ( $key in $With.Keys ) { $Code = $Code.Replace( "__${key}__", "$( $With[$key] )" ) }
	return Invoke-Script $script:HostGame $Code
}
# Back to where every case starts.
function Reset-Build { Invoke-Game $reset | Out-Null }
function Start-Record( [bool] $Fly, [bool] $Pilot, [double] $Seconds ) {
	return Invoke-Game $record @{ FLY = "$Fly".ToLower(); PILOT = "$Pilot".ToLower(); SECONDS = "$Seconds" }
}
# Prints every body and judges them together. $Off is how far a part may be from its place.
function Read-Record( [string] $Case, [double] $Off = 3 ) {
	$box = @{}
	Wait-State -What 'the report' -Seconds 30 { $box.report = Invoke-Game 'return Game.Scripting.Globals.Get( "joint.report", "" );'; $box.report }
	$report = $box.report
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
function Invoke-Timed( [string] $Name, [scriptblock] $Steps ) {
	$clock = [Diagnostics.Stopwatch]::StartNew()
	try { & $Steps }
	catch { $script:Failed.Add( "$Name`: $_" ); Say "FAIL | $Name | $_" }
	Say "TIME | $Name | $( '{0:0.0}' -f $clock.Elapsed.TotalSeconds ) s"
}
# Builds the aircraft and returns how Safeguard's rules were, after turning them on.
function Build-Aircraft {
	Invoke-HostStage $build | Out-Null
	$was = Invoke-Game $rules @{ PROTECT = 'true'; GUARD = 'true' }
	Wait-State -What 'a weld on every part' { ( Invoke-Game 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Name.StartsWith( "jm_p_" ) && (CircuitPartMount.Mounted( x ) ?? SignPartMount.Mounted( x )) is not null ).ToString();' ) -eq '17' }
	return $was
}
function Restore-Rules( [string] $Was ) {
	if ( -not $Was ) { return }
	$protect, $guard = $Was.Split( ';' )
	try { Invoke-Game $rules @{ PROTECT = $protect.ToLower(); GUARD = $guard.ToLower() } | Out-Null }
	catch { $script:Failed.Add( "Putting back Safeguard's rules: $_" ) }
}

# The runner removes the tagged objects next, so nobody may still sit on one and nothing may still be watching them.
$leave = @'
var player = Player.FindLocalPlayer();
foreach ( var chair in Game.ActiveScene.GetAllComponents<BaseChair>().ToArray() )
	if ( chair.IsOccupied && player.GameObject.Parent.IsValid() && chair.GameObject.Root == player.GameObject.Root ) chair.Eject( player.Controller );
foreach ( var token in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name == "joint_record" ).ToArray() ) token.Destroy();
player.WorldPosition = new Vector3( 20, 0, 0 );
return "";
'@

function Test-JointParts {
	$box = @{}
	try {
		Invoke-Timed 'Build' { $box.was = Build-Aircraft }

		Invoke-Timed 'Physgun onto it' {
			# The target is as far from the eye as the button is, which is how the Physgun carries it.
			Use-Hands 'drag' @( 117, -169, 2 ) @( 215, -30, 22 )
			Wait-State -What 'the brought button welded' -Seconds 5 { $box.on = Invoke-Game 'var on = CircuitPartMount.Mounted( Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_brought" ) )?.Body; return on.IsValid() ? on.Root.Name : "";'; $box.on }
			Judge 'Physgun onto it' "the button brought from the floor is welded to the plane (on '$( $box.on )')" ( $box.on -like 'jm_*' )
		}
		Invoke-Timed 'Keep' {
			$count = Invoke-Game $keep
			Judge 'Keep' "60 welded roots ($count)" ( $count -eq '60' )
		}

		foreach ( $on in $true, $false ) {
			$state = if ( $on ) { 'rules on' } else { 'rules off' }
			$flag = "$on".ToLower()
			Invoke-Game $rules @{ PROTECT = $flag; GUARD = $flag } | Out-Null

			foreach ( $pilot in $false, $true ) {
				$case = "Flight$( if ( $pilot ) { ' with pilot' } ), $state"
				Invoke-Timed $case {
					Reset-Build
					Start-Record $true $pilot 2 | Out-Null
					$climbed = Read-Record $case
					Judge $case "it flies (climbed $climbed)" ( $climbed -gt 100 )
				}
			}

			# A part frozen alone in flight, as a right click does, must come free: it is never the brake.
			Invoke-Timed "Frozen in flight, $state" {
				Reset-Build
				$start = [double]( Start-Record $true $false 3 )
				Wait-State -What 'take off' { [double]( Invoke-Game $height ) -gt $start + 30 }
				Invoke-Game $pin | Out-Null
				$box.free = $false
				try { Wait-State -What 'the button and the sign free again' -Seconds 2 { ( Invoke-Game $pinned ) -eq '0' }; $box.free = $true }
				catch { Say "NOTE | Frozen in flight, $state | $_" }
				Judge "Frozen in flight, $state" 'a button and a sign frozen in flight come free by themselves' $box.free
				Wait-State -What 'the report' -Seconds 30 { Invoke-Game 'return Game.Scripting.Globals.Get( "joint.report", "" );' }
				$rows = ( Invoke-Game 'return Game.Scripting.Globals.Get( "joint.report", "" );' ).Split( '|' )
				foreach ( $row in $rows | Where-Object { $_ -match '^jm_p_(button|sign);' } ) {
					$name, $free, $speed, $offset, $rest = $row.Split( ';' )
					Say "BODY | Frozen in flight, $state | $name | $free | $speed | $offset"
					Judge "Frozen in flight, $state" "$name ends in its place (off $offset)" ( $free -eq '1' -and [double]$offset -lt 3 )
				}
			}

			Invoke-Timed "Launch by hand, $state" {
				Reset-Build
				Start-Record $false $false 14 | Out-Null
				Use-Hands 'reload' @( 168, 26, 20 )
				Invoke-Code $script:HostGame $throw | Out-Null
				$climbed = Read-Record "Launch by hand, $state" 6
				Judge "Launch by hand, $state" "it left its place (climbed $climbed)" ( $climbed -gt 10 )
			}

			Invoke-Timed "Lag spike, $state" {
				Reset-Build
				$start = [double]( Start-Record $true $false 4.5 )
				Wait-State -What 'take off' { [double]( Invoke-Game $height ) -gt $start + 30 }
				Invoke-Code $script:HostGame $spike | Out-Null
				Read-Record "Lag spike, $state" | Out-Null
				$loose = Invoke-Game 'var b = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_loose" ).GetComponent<Rigidbody>(); return $"{(b.MotionEnabled ? 1 : 0)};{b.Velocity.Length:0}";'
				Say "NOTE | Lag spike, $state | the loose box afterwards (MotionEnabled;speed): $loose"
				Judge "Lag spike, $state" "the loose box is $( if ( $on ) { 'frozen, which shows the spike was seen' } else { 'left alone' } )" ( $loose.StartsWith( '0' ) -eq $on )
			}
		}
	}
	finally {
		try { Invoke-Game $leave | Out-Null } catch { $script:Failed.Add( "Leaving the aircraft: $_" ) }
		Restore-Rules $box.was
	}
}

# The runner puts the host's remembered players back after this.
function Test-JointPartsGuest {
	$box = @{}
	try {
		Invoke-Timed 'Stranger' {
			$box.was = Build-Aircraft
			Invoke-Game 'SafeguardMenu.Request( "clear", Guid.Empty, Guid.Empty, "", 0 ); return "";' | Out-Null
			$got = Invoke-HostStage $stranger
			Judge 'Stranger, rules on' "a stranger's part does not weld to the protected build ($got)" ( $got -eq 'refused' )
			Invoke-Game $rules @{ PROTECT = 'false'; GUARD = 'false' } | Out-Null
			$got = Invoke-HostStage $stranger
			Judge 'Stranger, rules off' "without protection the same drop welds, so the try was real ($got)" ( $got -eq 'welded' )
		}
	}
	finally { Restore-Rules $box.was }
}
