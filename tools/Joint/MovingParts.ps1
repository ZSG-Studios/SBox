# Covers: circuit, sign, safeguard, circuit_turret
<#
.SYNOPSIS
Parts on moving builds: one aircraft of 60 welded roots, used by every case, with Safeguard's rules on and off.

.DESCRIPTION
Case functions for Run-Joint.ps1, which opens the editor, joins the second player, and gives Judge and Wait-State.
Test-JointParts: a button brought onto the plane with the real Physgun; unfrozen and flown by its thrusters, without
and with a pilot; launched by hand; a forced lag spike in flight. Then, after R: sit, fly past 500 u/s, stop, stand up
and leave it hovering, once also touched by the Physgun just before take-off; a button, sign and turret frozen alone
(they come free) and the hull frozen (it stays); a Data Socket and Weld Latch on the map holding a catch; and Fading
Doors on the flying craft, free-standing and in pairs. Safeguard's rules are switched in the same session and put back
after. Every case prints every body: MotionEnabled, speed, offset from its place on the hull, and the
worst of both. Test-JointPartsGuest: the second player's part does not weld to the protected aircraft.
Not covered here: a chip, a press and the Wire panel in flight, the duplicator, Blueprint, a guest pilot's view.
Results go to Exports/Joint/parts.
#>
# A frozen aircraft: hull, two wings, a nose and a tail, a chair, four thrusters, a button, a Sign screen, eleven lamps
# and 36 ribs. With the button brought on later that is 60 welded roots. The nose outweighs the tail by what the lamps,
# chair and ribs add, so the whole balances where the thrusters push. The welds are the Weld tool's, rigid. A loose box
# beside it shows what Safeguard does to a prop.
$build = @'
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
Slab( "jm_s_nose", new Vector3( 120, 0, 14 ), new Vector3( 40, 80, 12 ), 24, hull );
for ( var i = 0; i < 18; i++ )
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
for ( var i = 0; i < 11; i++ )
	Put( "jm_p_lamp" + i, "display.lamp", new Vector3( 270, -70 + i * 14, 20 ), hull );
Put( "jm_p_button", "input.button", new Vector3( 161, -51, 20 ), hull );
// A real chair, welded down as a player would; it is part of the structure, not a Circuit part.
var seat = GameObject.Clone( "entities/sents/chairs/plastic-chair.prefab", new CloneConfig { Transform = new Transform( new Vector3( 245, 0, 20 ) ), StartEnabled = true } );
if ( !seat.IsValid() || !seat.Components.Get<BaseChair>( FindMode.EverythingInSelfAndDescendants ).IsValid() ) return "FAILED no chair";
seat.Name = "jm_s_seat";
Own( seat );
foreach ( var body in seat.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ) { body.MassOverride = 10; body.MotionEnabled = false; }
Weld( seat, hull );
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
foreach ( var go in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && (x.Name.StartsWith( "jx_" ) || x.Name == "jm_p_turret") ).ToArray() ) go.DestroyImmediate();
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
	body.Gravity = true;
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
// The hull is a stretched box, so its own transform would measure in stretched units.
Vector3 Seen( Vector3 at ) => new Transform( hull.WorldPosition, hull.WorldRotation ).PointToLocal( at );
var place = all.ToDictionary( x => x, x => Seen( x.WorldPosition ) );
var off = all.ToDictionary( x => x, x => 0f );
var apart = all.ToDictionary( x => x, x => 0f );
var stayed = all.ToDictionary( x => x, x => 0 );
var late = all.ToDictionary( x => x, x => 0 );
var ghost = all.ToDictionary( x => x, x => 0 );
var slow = all.ToDictionary( x => x, x => 0 );
var tag = SafeguardGhostSettings.Current().Ghost;
var peak = 0f;
Game.Scripting.Globals.Set( "joint.stop", "" );
var high = hull.WorldPosition.z;
var start = high;
var began = Time.NowDouble;
double freed = -1, together = -1;
// Physics ticks since the build came loose, and by which of them the last part had followed.
var since = -1;
var loose = 0;
Game.Scripting.Globals.Set( "joint.report", "" );
if ( __PILOT__ ) all.First( x => x.Name == "jm_s_seat" ).GetComponentInChildren<BaseChair>( true ).Sit( player.Controller );
if ( __FLY__ )
{
	foreach ( var go in all.Where( x => x == hull || x.Name.StartsWith( "jm_s_" ) ) ) go.GetComponent<Rigidbody>().MotionEnabled = true;
	// New thrusters: unwired they wait, a Multiplier starts them; face up they push down, so -1 lifts. Each
	// pushes the whole joined build, so the four share the gravity whatever it weighs.
	foreach ( var thruster in scene.GetAllComponents<CircuitVectorThruster>() )
	{
		thruster.Multiplier = -1;
		thruster.Thrust = scene.PhysicsWorld.Gravity.Length * 1.25f / 4;
	}
}
var token = new GameObject( true, "joint_record" );
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var now = Time.NowDouble;
	if ( freed < 0 && base_.MotionEnabled ) freed = now;
	if ( freed >= 0 && together < 0 && all.All( x => x.GetComponent<Rigidbody>().MotionEnabled ) ) together = now - freed;
	high = MathF.Max( high, hull.WorldPosition.z );
	peak = MathF.Max( peak, base_.Velocity.Length );
	// Half a second for the parts to come along, then everything counts.
	var counts = freed >= 0 && now - freed > 0.5;
	// Mounted parts come loose in turns, a round of CircuitPartTurns: none may stay frozen longer. Ticks, so that a
	// slow frame changes nothing.
	if ( freed >= 0 ) since++;
	foreach ( var go in all )
	{
		if ( since < 0 || go.GetComponent<Rigidbody>().MotionEnabled ) continue;
		loose = Math.Max( loose, since + 1 );
		if ( since > 10 ) late[go]++;
	}
	foreach ( var go in all )
	{
		var body = go.GetComponent<Rigidbody>();
		if ( go.Tags.Has( tag ) ) ghost[go]++;
		if ( !counts ) continue;
		off[go] = MathF.Max( off[go], Seen( go.WorldPosition ).Distance( place[go] ) );
		if ( !body.MotionEnabled ) stayed[go]++;
		apart[go] = MathF.Max( apart[go], (body.Velocity - base_.GetVelocityAtPoint( body.PhysicsBody.MassCenter )).Length );
		if ( base_.Velocity.Length > 200 && body.Velocity.Length < 0.95f * base_.GetVelocityAtPoint( body.PhysicsBody.MassCenter ).Length ) slow[go]++;
	}
	if ( now - began < __SECONDS__ && Game.Scripting.Globals.Get( "joint.stop", "" ) != "1" ) return;
	var rows = all.Select( x =>
	{
		var body = x.GetComponent<Rigidbody>();
		return $"{x.Name};{(body.MotionEnabled ? 1 : 0)};{body.Velocity.Length:0};{Seen( x.WorldPosition ).Distance( place[x] ):0.0};{off[x]:0.0};{apart[x]:0};{stayed[x]};{ghost[x]};{slow[x]};{late[x]}";
	} );
	Game.Scripting.Globals.Set( "joint.report", $"{together:0.00};{high - start:0};{hull.WorldRotation.Up.z:0.00};{peak:0};{loose}|" + string.Join( "|", rows ) );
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
var end = Rotation.From( Toward( new Vector3( 168, 26, __UP__ ) ) );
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
// The flick is what is compared: the landing and the tumble after it never go the same way twice.
if ( "__STOP__" == "1" )
{
	await Task.Delay( 500, cancellationToken );
	Game.Scripting.Run<string>( "Game.Scripting.Globals.Set( \"joint.stop\", \"1\" ); return \"\";" );
}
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

# Sit and go up, stop dead and hover, stand up. Thrust is worked out from what the craft weighs.
$drive = @'
var scene = Game.ActiveScene;
var player = Player.FindLocalPlayer();
var all = scene.GetAllObjects( false ).Where( x => x.Name.StartsWith( "jm_" ) && x.Root == x && x.Name != "jm_loose" ).ToList();
var hull = all.First( x => x.Name == "jm_hull" ).GetComponent<Rigidbody>();
var chair = all.First( x => x.Name == "jm_s_seat" ).GetComponentInChildren<BaseChair>( true );
var what = "__DO__";
if ( what == "stand" ) { chair.Eject( player.Controller ); return ""; }
if ( what == "go" ) chair.Sit( player.Controller );
if ( what == "stop" )
	foreach ( var go in all ) { var body = go.GetComponent<Rigidbody>(); body.Velocity = Vector3.Zero; body.AngularVelocity = Vector3.Zero; }
var lift = what == "stop" ? 1f : 1.25f;
foreach ( var thruster in scene.GetAllComponents<CircuitVectorThruster>() )
{
	thruster.Multiplier = -1;
	thruster.Thrust = scene.PhysicsWorld.Gravity.Length * lift / 4;
}
return "";
'@

# The seat flight, timed in physics ticks so that ours and the plain craft fly exactly as long: sit, full lift to
# 520 u/s, every body stopped, two seconds of hover lift, then the record ends. On the plain craft, which has no
# thrusters, this gives every body the same acceleration along the hull's up, and goes on doing so as thrusters would.
$seatFlight = @'
var scene = Game.ActiveScene;
var player = Player.FindLocalPlayer();
var all = scene.GetAllObjects( false ).Where( x => x.Name.StartsWith( "jm_" ) && x.Root == x && x.Name != "jm_loose" ).ToList();
var hull = all.First( x => x.Name == "jm_hull" ).GetComponent<Rigidbody>();
var thrusters = scene.GetAllComponents<CircuitVectorThruster>().ToArray();
var g = scene.PhysicsWorld.Gravity.Length;
var lift = 1.25f;
foreach ( var thruster in thrusters ) { thruster.Multiplier = -1; thruster.Thrust = g * lift / 4; }
all.First( x => x.Name == "jm_s_seat" ).GetComponentInChildren<BaseChair>( true ).Sit( player.Controller );
Game.Scripting.Globals.Set( "joint.flown", "" );
var ticks = 0;
var stopped = 0;
// What tells the two craft apart if they fly differently: what they weigh, the force on them and how long.
var mass = all.Sum( x => x.GetComponent<Rigidbody>().Mass );
var force = 0f;
var token = new GameObject( true, "jx_fly" );
IDisposable hook = null;
hook = scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 4, () =>
{
	// Gone with the next reset, or with the craft.
	if ( !token.IsValid() || !hull.IsValid() ) { hook?.Dispose(); return; }
	ticks++;
	// What the thrusters say they gave on the tick before.
	if ( ticks == 10 && thrusters.Length > 0 ) force = thrusters.Sum( x => x.LastForce.Length );
	if ( stopped == 0 && (hull.Velocity.Length > 520 || ticks >= 300) )
	{
		stopped = ticks;
		Game.Scripting.Globals.Set( "joint.top", $"upright {hull.GameObject.WorldRotation.Up.z:0.00}, speed {hull.Velocity.Length:0}, mass {mass:0}, thrust {force:0} ({force / mass:0} u/s2), full lift {ticks} ticks ({ticks * Time.Delta:0.00} s)" );
		foreach ( var go in all ) { var body = go.GetComponent<Rigidbody>(); body.Velocity = Vector3.Zero; body.AngularVelocity = Vector3.Zero; }
		lift = 1f;
		foreach ( var thruster in thrusters ) thruster.Thrust = g / 4;
	}
	if ( stopped > 0 && ticks == stopped + 100 )
	{
		Game.Scripting.Globals.Set( "joint.stop", "1" );
		Game.Scripting.Globals.Set( "joint.flown", "1" );
	}
	if ( thrusters.Length > 0 ) return;
	var up = hull.GameObject.WorldRotation.Up * g * lift;
	foreach ( var go in all )
	{
		var body = go.IsValid() ? go.GetComponent<Rigidbody>() : null;
		if ( body is null || !body.MotionEnabled ) continue;
		body.ApplyForce( up * body.Mass );
		if ( ticks == 10 ) force += up.Length * body.Mass;
	}
}, "joint", "fly" );
return "";
'@

# The reference craft: ours with every Circuit part and the sign's screen taken off, so the same shapes, weights and
# welds as plain props.
$strip = @'
var mounted = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && (x.Name.StartsWith( "jm_p_" ) || x.Name == "jm_brought") ).ToList();
foreach ( var go in mounted )
	foreach ( var part in go.Components.GetAll<Component>( FindMode.EverythingInSelfAndDescendants ).Where( x => x is CircuitComponent || x is SignScreen ).ToArray() ) part.Destroy();
return "";
'@
$welds = 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Root == x && (x.Name.StartsWith( "jm_p_" ) || x.Name == "jm_brought") && x.GetComponent<Rigidbody>().Joints.Any() ).ToString();'

# Where the pilot stands, seen from the hull, and whether they stand on something.
$deck = @'
var player = Player.FindLocalPlayer();
var hull = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_hull" );
var at = new Transform( hull.WorldPosition, hull.WorldRotation ).PointToLocal( player.WorldPosition );
var on = player.Controller.GroundObject;
return $"{at.x:0};{at.y:0};{at.z:0};{(on.IsValid() ? on.Root.Name : "")}";
'@

# How the hull lies and moves, to tell when it turned over.
$lie = @'
var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_hull" );
var body = go.GetComponent<Rigidbody>();
return $"upright {go.WorldRotation.Up.z:0.00}, height {go.WorldPosition.z:0}, speed {body.Velocity.Length:0}, turning {body.AngularVelocity.Length:0.00}";
'@

# Frees the structure as R would the whole, and leaves it where it is; the parts follow by themselves.
$free = @'
foreach ( var go in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name == "jm_hull" || x.Name.StartsWith( "jm_s_" ) ) )
	go.GetComponent<Rigidbody>().MotionEnabled = true;
return "";
'@
$held = 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Name.StartsWith( "jm_" ) && x.Root == x && x.Name != "jm_loose" && !x.GetComponent<Rigidbody>().MotionEnabled ).ToString();'

# A turret welded on the deck, where the turret addon is there.
$turret = @'
CircuitLimits.Reset();
var hull = scene.GetAllObjects( false ).First( x => x.Name == "jm_hull" );
var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "kestrel.turret", WeldTo = hull,
	Surface = new Transform( new Vector3( 161, 45, 20 ), Rotation.LookAt( Vector3.Up, Vector3.Forward ) ) } );
if ( made is null || !made.Ok ) return "none: " + made?.Reason;
made.Object.Name = "jm_p_turret";
Own( made.Object );
return "ok";
'@

# Freezes the named roots and times how long until none of them is frozen.
$pin = @'
var pinned = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name is "jm_p_button" or "jm_p_sign" or "jm_p_turret" ).Select( x => x.GetComponent<Rigidbody>() ).ToList();
foreach ( var body in pinned ) body.MotionEnabled = false;
Game.Scripting.Globals.Set( "joint.pinned", "" );
var token = new GameObject( true, "joint_pin" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = Time.NowDouble - began;
	if ( time < 2 && !pinned.All( x => x.MotionEnabled ) ) return;
	Game.Scripting.Globals.Set( "joint.pinned", $"{pinned.Count};{pinned.Count( x => x.MotionEnabled )};{time:0.00}" );
	token.Destroy();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "pin" );
return "";
'@
$hullAt = 'var p = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_hull" ).WorldPosition; return $"{p.x:0.0};{p.y:0.0};{p.z:0.0}";'

# A Data Socket and a Weld Latch placed on the world, each with a loose 50-mass catch in reach.
$catch = @'
var away = new Vector3( -1, 0, 0 );
var socket = Part( "comms.socket", "jx_socket", new Vector3( 60, 560, 80 ), away );
var plug = Part( "comms.plug", "jx_plug", new Vector3( 50, 560, 80 ), away );
var latch = Part( "physics.latch", "jx_latch", new Vector3( 60, 660, 80 ), away );
var on = Part( "input.constant", "jx_on", new Vector3( 60, 720, 80 ), away ) as CircuitConstant;
if ( socket is null || plug is null || latch is null || on is null ) return Done();
socket.GameObject.Name = "jx_socket"; plug.GameObject.Name = "jx_plug"; latch.GameObject.Name = "jx_latch"; on.GameObject.Name = "jx_on";
var crate = Box( "jx_crate", new Vector3( 35, 660, 80 ), new Vector3( 16, 16, 16 ), Color.Red );
foreach ( var go in new[] { plug.GameObject, crate } ) { var body = go.GetComponent<Rigidbody>(); body.MassOverride = 50; body.MotionEnabled = true; }
Wire( on, "Out", latch, "On" );
on.Value = 1;
return Done();
'@
$caught = @'
var scene = Game.ActiveScene;
GameObject Named( string name ) => scene.GetAllObjects( false ).First( x => x.Name == name && x.Root == x );
var socket = Named( "jx_socket" );
var latch = Named( "jx_latch" );
var plugged = socket.GetComponent<CircuitDataSocket>().Plug.IsValid();
var joined = latch.GetComponent<CircuitWeldLatch>().Joined().IsValid();
var a = socket.WorldPosition;
var b = latch.WorldPosition;
return $"{(plugged ? 1 : 0)};{(joined ? 1 : 0)};{a.x:0.0};{a.y:0.0};{a.z:0.0};{b.x:0.0};{b.y:0.0};{b.z:0.0}";
'@

# Fading Doors: a panel welded to the craft, one free on the floor, and two welded only to each other there.
$doors = @'
void Weld( GameObject first, GameObject second ) { var joint = first.AddComponent<FixedJoint>(); joint.Body = second; }
var hull = scene.GetAllObjects( false ).First( x => x.Name == "jm_hull" );
CircuitComponent Door( string name, Vector3 at, GameObject on )
{
	var go = Box( name, at, new Vector3( 4, 40, 40 ), Color.Blue );
	var body = go.GetComponent<Rigidbody>();
	body.MassOverride = 5;
	body.MotionEnabled = true;
	if ( on is not null ) Weld( go, on );
	var door = go.AddComponent<CircuitFadingDoor>();
	door.CatalogId = "control.fading_door";
	return door;
}
var mounted = Door( "jx_door_craft", new Vector3( 300, 0, 42 ), hull );
var alone = Door( "jx_door_alone", new Vector3( 60, 560, 20 ), null );
var first = Door( "jx_door_a", new Vector3( 60, 640, 20 ), null );
var second = Door( "jx_door_b", new Vector3( 66, 640, 20 ), null );
Weld( second.GameObject, first.GameObject );
var i = 0;
foreach ( var door in new[] { mounted, alone, first, second } )
{
	var open = Part( "input.constant", "jx_open", new Vector3( 60, 760 + i++ * 30, 20 ), Vector3.Up ) as CircuitConstant;
	if ( open is null ) return Done();
	open.GameObject.Name = "jx_open";
	open.Value = 0;
	Wire( open, "Out", door, "Open" );
}
return Done();
'@

# Lets the craft coast, weightless and unpowered, so only the doors can change its speed; then opens every door and
# keeps the craft's level speed and how far the loose doors get. The speed is given over the first half second: a body
# just unfrozen drops one given in the same tick.
$through = @'
var scene = Game.ActiveScene;
var all = scene.GetAllObjects( false ).Where( x => x.Root == x && (x.Name.StartsWith( "jm_" ) && x.Name != "jm_loose" || x.Name == "jx_door_craft") ).ToList();
var hull = all.First( x => x.Name == "jm_hull" ).GetComponent<Rigidbody>();
foreach ( var go in all ) { var body = go.GetComponent<Rigidbody>(); body.Gravity = false; body.MotionEnabled = true; }
var loose = scene.GetAllObjects( false ).Where( x => x.Root == x && x.Name is "jx_door_alone" or "jx_door_a" or "jx_door_b" ).ToList();
var panel = scene.GetAllObjects( false ).First( x => x.Name == "jx_door_craft" );
var opens = scene.GetAllComponents<CircuitConstant>().Where( x => x.GameObject.Name == "jx_open" ).ToList();
var began = Time.NowDouble;
var was = loose.ToDictionary( x => x, x => x.WorldPosition );
var before = 0f;
var low = float.MaxValue;
var high = 0f;
var moved = 0f;
var opened = false;
var shown = 0;
Game.Scripting.Globals.Set( "joint.doors", "" );
var token = new GameObject( true, "joint_doors" );
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = Time.NowDouble - began;
	var speed = hull.Velocity.WithZ( 0 ).Length;
	if ( time < 0.5 ) { foreach ( var go in all ) go.GetComponent<Rigidbody>().Velocity = new Vector3( 300, 0, 0 ); return; }
	if ( time < 1 ) { before = speed; foreach ( var go in loose ) was[go] = go.WorldPosition; return; }
	if ( !opened ) { opened = true; foreach ( var open in opens ) open.Value = 1; }
	low = MathF.Min( low, speed );
	high = MathF.Max( high, speed );
	if ( panel.Tags.Has( "noclip" ) ) shown++;
	// A timed door is open for three seconds; the loose ones are read while they are.
	if ( time < 3.5 ) foreach ( var go in loose ) moved = MathF.Max( moved, go.WorldPosition.Distance( was[go] ) );
	if ( time < 5 ) return;
	Game.Scripting.Globals.Set( "joint.doors", $"{before:0};{low:0};{high:0};{moved:0.0};{shown};{(panel.Tags.Has( "noclip" ) ? 1 : 0)}" );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "doors" );
return "";
'@
$extras = 'foreach ( var go in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && (x.Name.StartsWith( "jx_" ) || x.Name == "jm_p_turret") ).ToArray() ) go.Destroy(); return "";'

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
var mount = CircuitPartMount.Mounted( go );
var welded = mount is not null && mount.Body.Root == hull;
go.Destroy();
return welded ? "welded" : "refused";
'@

# Where the brought button, the hull and the player are, what the aim at the button hits, and the Physgun.
$where = @'
var scene = Game.ActiveScene;
var all = scene.GetAllObjects( false ).ToList();
var b = all.First( x => x.Name == "jm_brought" );
var h = all.First( x => x.Name == "jm_hull" );
var p = Player.FindLocalPlayer();
var cam = scene.Camera.WorldPosition;
var hit = scene.Trace.Ray( cam, cam + (b.WorldPosition - cam) * 1.2f ).IgnoreGameObjectHierarchy( p.GameObject ).Run();
var aimed = hit.GameObject is null ? "-" : hit.GameObject.Name;
var parent = p.GameObject.Parent is null ? "-" : p.GameObject.Parent.Name;
var mounted = CircuitPartMount.Mounted( b ) is null ? "no" : "yes";
var free = b.GetComponent<Rigidbody>().MotionEnabled;
var hullFree = h.GetComponent<Rigidbody>().MotionEnabled;
var guns = string.Join( ",", scene.GetAllComponents<Physgun>().Select( g => $"{g.Active}/{g._state.Active}" ) );
return $"brought {b.WorldPosition} free {free} mounted {mounted} | hull {h.WorldPosition} {h.WorldRotation.Angles()} free {hullFree} | player {p.WorldPosition} cam {cam} parent {parent} | aim hits {aimed} | physgun active/grab {guns}";
'@
# A print for reading a failure; it judges nothing and never stops a case.
function Say-Where( [string] $When ) {
	try { Say "DIAG | $When | $( Invoke-Game $where )" }
	catch { Say "DIAG | $When | $_" }
}

# A big aircraft in place of the other: a base with 200 parts welded to it, four of them thrusters that push once it
# is loose. Parts and base are Circuit's and the Weld tool's as above.
$big = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var plate = Box( "jb_base", new Vector3( 260, 0, 14 ), new Vector3( 320, 320, 12 ), Color.White );
plate.GetComponent<Rigidbody>().MassOverride = 400;
for ( var i = 0; i < 196; i++ )
{
	var lamp = Part( "display.lamp", "jb_p_lamp" + i, new Vector3( 130 + i % 14 * 20, -130 + i / 14 * 20, 20 ), Vector3.Up, plate );
	if ( lamp is null ) return Done();
	lamp.GameObject.Name = "jb_p_lamp" + i;
}
for ( var i = 0; i < 4; i++ )
{
	var part = Part( "physics.vector_thruster", "jb_p_thruster" + i, new Vector3( i < 2 ? 112 : 408, i % 2 == 0 ? 148 : -148, 20 ), Vector3.Up, plate );
	if ( part is null ) return Done();
	part.GameObject.Name = "jb_p_thruster" + i;
	var thruster = (CircuitVectorThruster)part;
	thruster.Multiplier = -1;
	thruster.Thrust = scene.PhysicsWorld.Gravity.Length * 1.25f / 4;
}
Look( new Vector3( 20, 0, 0 ), new Vector3( 200, 0, 20 ) );
return Done();
'@

# Watches it from before the reload until three seconds after the base comes loose.
$watch = @'
var scene = Game.ActiveScene;
var all = scene.GetAllObjects( false ).Where( x => x.Name.StartsWith( "jb_" ) && x.Root == x ).ToList();
var plate = all.First( x => x.Name == "jb_base" );
var base_ = plate.GetComponent<Rigidbody>();
var tag = SafeguardGhostSettings.Current().Ghost;
var start = plate.WorldPosition.z;
var high = start;
var frozen = new HashSet<GameObject>();
var slow = new HashSet<GameObject>();
var ghosts = new HashSet<GameObject>();
var peak = 0f;
var began = Time.NowDouble;
double freed = -1;
Game.Scripting.Globals.Set( "joint.big", "" );
var token = new GameObject( true, "joint_record" );
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var now = Time.NowDouble;
	if ( freed < 0 && base_.MotionEnabled ) freed = now;
	high = MathF.Max( high, plate.WorldPosition.z );
	peak = MathF.Max( peak, base_.Velocity.Length );
	if ( freed >= 0 && now - freed > 0.5 )
		foreach ( var go in all )
		{
			var body = go.GetComponent<Rigidbody>();
			if ( !body.MotionEnabled ) frozen.Add( go );
			if ( go.Tags.Has( tag ) ) ghosts.Add( go );
			if ( base_.Velocity.Length > 200 && body.Velocity.Length < 0.95f * base_.GetVelocityAtPoint( body.PhysicsBody.MassCenter ).Length ) slow.Add( go );
		}
	if ( (freed < 0 || now - freed < 3) && now - began < 25 ) return;
	Game.Scripting.Globals.Set( "joint.big", $"{all.Count};{(freed < 0 ? 0 : 1)};{frozen.Count};{slow.Count};{ghosts.Count};{high - start:0};{peak:0}" );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "big" );
return "";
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
# With $Compare, how far, how fast and how long each body lagged is kept and judged against the plain craft instead
# of against a number; $Reference is that plain craft, which is only measured.
function Read-Record( [string] $Case, [double] $Off = 3, [switch] $Solid, [double] $Peak = 0, [switch] $Compare, [switch] $Reference ) {
	$box = @{}
	Wait-State -What 'the report' -Seconds 30 { $box.report = Invoke-Game 'return Game.Scripting.Globals.Get( "joint.report", "" );'; $box.report }
	$report = $box.report
	$head, $rows = $report.Split( '|' )
	$together, $climbed, $upright, $fastest, $loose = $head.Split( ';' )
	Say "NOTE | $Case | all free after $together s (the last part $loose ticks behind), hull climbed $climbed, upright $upright, fastest $fastest u/s"
	Say "BODY | $Case | name | MotionEnabled | speed | offset | worst offset | worst speed apart from the hull | ticks frozen | ticks ghost | ticks 5% slow"
	$frozen = @(); $drifted = @(); $alone = @(); $ghosts = @(); $slow = @()
	$seen = @{ Fastest = [double]$fastest; Bodies = @{} }
	$script:Seen[$Case] = $seen
	foreach ( $row in $rows ) {
		$name, $free, $speed, $offset, $worst, $apart, $ticks, $ghost, $behind, $late = $row.Split( ';' )
		Say "BODY | $Case | $name | $free | $speed | $offset | $worst | $apart | $ticks | $ghost | $behind"
		$seen.Bodies[$name] = @{ Worst = [double]$worst; Apart = [double]$apart; Behind = [int]$behind }
		if ( [int]$ghost -gt 0 ) { $ghosts += $name }
		if ( [int]$behind -gt 0 ) { $slow += $name }
		if ( $free -ne '1' -or [int]$late -gt 0 ) { $frozen += $name }
		if ( [double]$worst -gt $Off ) { $drifted += $name }
		if ( [double]$apart -gt 40 ) { $alone += $name }
	}
	Judge $Case "all $( $rows.Count ) bodies are there" ( $rows.Count -eq 60 )
	if ( $Reference ) { return [double]$climbed }
	Judge $Case "no part is still frozen more than 10 ticks after the build came loose ($( $frozen -join ', ' ))" ( $frozen.Count -eq 0 -and [double]$together -ge 0 )
	if ( -not $Compare ) {
		Judge $Case "none is slowed alone ($( $alone -join ', ' ))" ( $alone.Count -eq 0 )
		Judge $Case "none drifts more than $Off from its place ($( $drifted -join ', ' ))" ( $drifted.Count -eq 0 )
	}
	if ( $Solid ) {
		Judge $Case "no root is ever a ghost ($( $ghosts -join ', ' ))" ( $ghosts.Count -eq 0 )
		if ( -not $Compare ) { Judge $Case "no root is more than 5% slower than the rest ($( $slow -join ', ' ))" ( $slow.Count -eq 0 ) }
	}
	if ( $Peak ) { Judge $Case "it passes $Peak u/s (fastest $fastest)" ( [double]$fastest -gt $Peak ) }
	return [double]$climbed
}
$script:Seen = @{}
$script:Stood = @{}
function Invoke-Launch( [string] $Case, [switch] $Plain ) {
	Reset-Build
	Start-Record $false $false 14 | Out-Null
	Use-Hands 'reload' @( 168, 26, 20 )
	Invoke-Code $script:HostGame $throw @{ UP = '110'; STOP = '1' } | Out-Null
	$climbed = Read-Record $Case -Compare -Reference:$Plain
	Judge $Case "it left its place (climbed $climbed)" ( $climbed -gt 10 )
}
# Compared while somebody sits: once the pilot is off, the thrusters stay on and the craft goes where it goes.
function Invoke-Sit( [string] $Case, [bool] $Touched, [switch] $Plain ) {
	Reset-Build
	Start-Record $false $false 60 | Out-Null
	Use-Hands 'reload' @( 168, 26, 20 )
	# The waits are what is measured: the unfrozen limit is checked every half second.
	Start-Sleep -Seconds 5
	if ( $Touched ) { Invoke-Code $script:HostGame $throw @{ UP = '20'; STOP = '0' } | Out-Null; Start-Sleep -Milliseconds 800 }
	Say "DIAG | $Case | before the seat: $( Invoke-Game $lie )"
	Invoke-Game $seatFlight | Out-Null
	Wait-State -What 'the flight' -Seconds 20 { ( Invoke-Game 'return Game.Scripting.Globals.Get( "joint.flown", "" );' ) -eq '1' }
	$top = Invoke-Game 'return Game.Scripting.Globals.Get( "joint.top", "" );'
	Say "DIAG | $Case | at the top: $top"
	Say "DIAG | $Case | before standing up: $( Invoke-Game $lie )"
	Read-Record $Case -Solid -Peak 500 -Compare -Reference:$Plain | Out-Null
	Invoke-Game $drive @{ DO = 'stand' } | Out-Null
	Start-Sleep -Seconds 1
	Say "DIAG | $Case | a second after: $( Invoke-Game $lie )"
	Start-Sleep -Seconds 4
	$x, $y, $z, $on = ( Invoke-Game $deck ).Split( ';' )
	$deck_ = $on -like 'jm_*' -and [math]::Abs( [double]$x ) -lt 110 -and [math]::Abs( [double]$y ) -lt 170 -and [double]$z -gt 0
	$script:Stood[$Case] = @{ Deck = $deck_; Text = "$x $y $z from the hull, on '$on'" }
	Say "NOTE | $Case | the pilot ends $( $script:Stood[$Case].Text )"
}
# A part may not bend, lag or drift more than the plain prop in its place. The margins are for two runs never being
# alike: a fifth and 1 unit of place, a fifth and 40 u/s of speed apart, 2 ticks.
function Compare-Craft( [string] $Case ) {
	$ours = $script:Seen[$Case]
	$plain = $script:Seen["$Case, plain props"]
	if ( -not $ours -or -not $plain ) { Judge $Case 'it is compared with the plain craft' $false; return }
	Judge $Case "both were moved as hard (fastest $( $ours.Fastest ), plain $( $plain.Fastest ) u/s)" ( [math]::Abs( $ours.Fastest - $plain.Fastest ) -le 0.15 * $plain.Fastest )
	$drifted = @(); $alone = @(); $behind = @()
	foreach ( $name in $ours.Bodies.Keys | Sort-Object ) {
		$a = $ours.Bodies[$name]; $b = $plain.Bodies[$name]
		Say "COMPARE | $Case | $name | worst offset $( $a.Worst ) / $( $b.Worst ) | speed apart $( $a.Apart ) / $( $b.Apart ) | ticks slow $( $a.Behind ) / $( $b.Behind )"
		if ( $a.Worst -gt 1.2 * $b.Worst + 1 ) { $drifted += $name }
		if ( $a.Apart -gt 1.2 * $b.Apart + 40 ) { $alone += $name }
		if ( $a.Behind -gt $b.Behind + 2 ) { $behind += $name }
	}
	Judge $Case "none drifts further from its place than on the plain craft ($( $drifted -join ', ' ))" ( $drifted.Count -eq 0 )
	Judge $Case "none is slowed more than on the plain craft ($( $alone -join ', ' ))" ( $alone.Count -eq 0 )
	Judge $Case "none runs behind longer than on the plain craft ($( $behind -join ', ' ))" ( $behind.Count -eq 0 )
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
			Say-Where 'before the drag'
			try { Use-Hands 'drag' @( 117, -169, 2 ) @( 215, -30, 22 ) }
			finally { Say-Where 'after the drag' }
			Wait-State -What 'the brought button welded' -Seconds 5 { $box.on = Invoke-Game 'var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_brought" ); var mount = CircuitPartMount.Mounted( go ); return mount is null ? "" : mount.Body.Root.Name;'; $box.on }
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
					$climbed = Read-Record $case -Solid
					if ( $on -and -not $pilot ) { Say-Where 'after the first flight' }
					Judge $case "it flies (climbed $climbed)" ( $climbed -gt 100 )
				}
			}

			Invoke-Timed "Launch by hand, $state" { Invoke-Launch "Launch by hand, $state" }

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

		Invoke-Game $rules @{ PROTECT = 'true'; GUARD = 'true' } | Out-Null
		foreach ( $touched in $false, $true ) {
			$case = "Sit, fly, stop, stand$( if ( $touched ) { ', touched before take-off' } )"
			Invoke-Timed $case { Invoke-Sit $case $touched }
		}

		Invoke-Timed 'Never the brake' {
			Reset-Build
			Invoke-Game $free | Out-Null
			Wait-State -What 'every part free' { ( Invoke-Game $held ) -eq '0' }
			$got = Invoke-HostStage $turret
			if ( $got -ne 'ok' ) { Say "NOTE | Never the brake | no turret, so it is not covered ($got)" }
			Invoke-Game $pin | Out-Null
			Wait-State -What 'the pinned parts read' -Seconds 5 { $box.pinned = Invoke-Game 'return Game.Scripting.Globals.Get( "joint.pinned", "" );'; $box.pinned }
			$count, $loosed, $after = $box.pinned.Split( ';' )
			Judge 'Never the brake' "$loosed of $count parts frozen alone are loose again after $after s" ( $loosed -eq $count -and [double]$after -lt 0.5 )
			$from = [double[]]( Invoke-Game $hullAt ).Split( ';' )
			Invoke-Game $drive @{ DO = 'go' } | Out-Null
			Start-Sleep -Seconds 2
			$to = [double[]]( Invoke-Game $hullAt ).Split( ';' )
			$travel = [math]::Sqrt( [math]::Pow( $to[0] - $from[0], 2 ) + [math]::Pow( $to[1] - $from[1], 2 ) + [math]::Pow( $to[2] - $from[2], 2 ) )
			Judge 'Never the brake' "the craft then takes off ($( '{0:0}' -f $travel ) units)" ( $travel -gt 100 )
			Invoke-Game $drive @{ DO = 'stand' } | Out-Null
			Invoke-Game $extras | Out-Null
		}
		Invoke-Timed 'Frozen hull' {
			Reset-Build
			Invoke-Game $free | Out-Null
			Wait-State -What 'every part free' { ( Invoke-Game $held ) -eq '0' }
			Invoke-Game 'Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jm_hull" ).GetComponent<Rigidbody>().MotionEnabled = false; return "";' | Out-Null
			$from = Invoke-Game $hullAt
			Invoke-Game $drive @{ DO = 'go' } | Out-Null
			Start-Sleep -Seconds 2
			$to = Invoke-Game $hullAt
			Judge 'Frozen hull' "frozen by its hull the craft stays put ($from then $to)" ( $from -eq $to )
			Invoke-Game $drive @{ DO = 'stand' } | Out-Null
		}

		Invoke-Timed 'Caught on the map' {
			Reset-Build
			Invoke-HostStage $catch | Out-Null
			Wait-State -What 'the socket and the latch holding' -Seconds 5 { $box.first = Invoke-Game $caught; $box.first -like '1;1;*' }
			Start-Sleep -Seconds 5
			$a = $box.first.Split( ';' )
			$b = ( Invoke-Game $caught ).Split( ';' )
			foreach ( $held_ in @( @( 'Data Socket', 0, 2 ), @( 'Weld Latch', 1, 5 ) ) ) {
				$name, $flag, $i = $held_
				$far = [math]::Sqrt( [math]::Pow( $b[$i] - $a[$i], 2 ) + [math]::Pow( $b[$i + 1] - $a[$i + 1], 2 ) + [math]::Pow( $b[$i + 2] - $a[$i + 2], 2 ) )
				Judge 'Caught on the map' "the $name still holds and moved $( '{0:0.0}' -f $far ) units" ( $b[$flag] -eq '1' -and $far -lt 1 )
			}
			Invoke-Game $extras | Out-Null
		}

		Invoke-Timed 'Fading Door' {
			Reset-Build
			Invoke-HostStage $doors | Out-Null
			Invoke-Game $through | Out-Null
			# A coasting craft that never got moving would pass the 5% on nothing, so its speed is judged too.
			Wait-State -What 'the doors read' -Seconds 30 { $box.doors = Invoke-Game 'return Game.Scripting.Globals.Get( "joint.doors", "" );'; $box.doors }
			$before, $low, $high, $moved, $shown, $still = $box.doors.Split( ';' )
			Judge 'Fading Door' "the flying craft's door opened and closed (open for $shown ticks, still open $still)" ( [int]$shown -gt 100 -and $still -eq '0' )
			Judge 'Fading Door' "the craft coasts ($before u/s before the doors open)" ( [double]$before -gt 200 )
			Judge 'Fading Door' "the craft's speed changes by under 5% ($before u/s, then $low to $high)" ( [double]$low -gt 0.95 * [double]$before -and [double]$high -lt 1.05 * [double]$before )
			Judge 'Fading Door' "the free panel and the pair move under 2 units while open ($moved)" ( [double]$moved -lt 2 )
			Invoke-Game $extras | Out-Null
		}

		# The same craft as plain props, flown and flicked the same way, and ours judged against it. It takes the
		# parts off, so nothing that needs them comes after.
		Invoke-Timed 'Plain craft' {
			Reset-Build
			Invoke-Game $strip | Out-Null
			Start-Sleep -Milliseconds 500
			$welded = Invoke-Game $welds
			Judge 'Plain craft' "its 18 mounted props keep their welds ($welded)" ( $welded -eq '18' )
			foreach ( $on in $true, $false ) {
				$state = if ( $on ) { 'rules on' } else { 'rules off' }
				$flag = "$on".ToLower()
				Invoke-Game $rules @{ PROTECT = $flag; GUARD = $flag } | Out-Null
				Invoke-Launch "Launch by hand, $state, plain props" -Plain
				Compare-Craft "Launch by hand, $state"
			}
			Invoke-Game $rules @{ PROTECT = 'true'; GUARD = 'true' } | Out-Null
			foreach ( $touched in $false, $true ) {
				$case = "Sit, fly, stop, stand$( if ( $touched ) { ', touched before take-off' } )"
				Invoke-Sit "$case, plain props" $touched -Plain
				Compare-Craft $case
				$ours = $script:Stood[$case]
				$plain = $script:Stood["$case, plain props"]
				Judge $case "the pilot fares no worse than on the plain craft (ours $( $ours.Text ); plain $( $plain.Text ))" ( $ours -and $plain -and ( $ours.Deck -or -not $plain.Deck ) )
			}
		}

		# Last: it takes the other aircraft away.
		Invoke-Timed '200 parts by reload' {
			Invoke-HostStage $big | Out-Null
			Invoke-Game $rules @{ PROTECT = 'true'; GUARD = 'true' } | Out-Null
			Wait-State -What 'a weld on every part' { ( Invoke-Game 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Name.StartsWith( "jb_p_" ) && CircuitPartMount.Mounted( x ) is not null ).ToString();' ) -eq '200' }
			Invoke-Game $watch | Out-Null
			Use-Hands 'reload' @( 112, 6, 20 )
			Wait-State -What 'the big aircraft read' -Seconds 30 { $box.big = Invoke-Game 'return Game.Scripting.Globals.Get( "joint.big", "" );'; $box.big }
			$count, $loosed, $frozen, $slow, $ghost, $climbed, $fastest = $box.big.Split( ';' )
			Say "NOTE | 200 parts by reload | $count roots, loose $loosed, refrozen $frozen, slow $slow, ghost $ghost, climbed $climbed, fastest $fastest u/s"
			Judge '200 parts by reload' "the base and its 200 welded parts are there ($count)" ( $count -eq '201' )
			Judge '200 parts by reload' 'the Physgun reload unfreezes it' ( $loosed -eq '1' )
			Judge '200 parts by reload' "nothing stays frozen or freezes again ($frozen)" ( $loosed -eq '1' -and $frozen -eq '0' )
			Judge '200 parts by reload' "nothing is slowed or a ghost ($slow slow, $ghost ghost)" ( $slow -eq '0' -and $ghost -eq '0' )
			Judge '200 parts by reload' "it flies (climbed $climbed)" ( [double]$climbed -gt 100 )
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
