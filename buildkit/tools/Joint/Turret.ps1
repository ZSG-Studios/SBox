# Covers: circuit_turret, circuit
# The turret cases 1.3.1 changed, on every fixed tick. Only definitions: Run-Joint.ps1 calls Test-JointTurret, and
# Test-JointTurretOld for the old turret code (the last rocket and mounting only).
#
#  track    a target stands, circles at 60 degrees a second behind a thick post and turns back: lag and jerk
#  tipped   a target lying on its side must still be locked, by the middle of its body
#  empty    RPG mounted with 0 in the clip: the last rocket, and the ones after it
#  byhand   RPG mounted right after firing it by hand, while that rocket is still in the air; the target stays as a
#           blast leaves it, and byhandupright is the same with the target stood up again
#
# The rocket cases print ammo, clip, rockets alive, target distance and why the gun is not firing at every change.

# Asks until the answer is the one wanted: a state, not a fixed wait.
function Wait-Turret( [string] $Body, [string] $Want, [string] $What ) {
	$seen = @{ got = '' }
	try { Wait-State -What $What { $seen.got = Invoke-HostStage $Body; $seen.got -match "^($Want)$" } }
	catch { throw "$What`: '$( $seen.got )'." }
	return $seen.got
}

# The turret goes down as a player places it, from Circuit's parts list; the player holds the gun.
$stage = @'
CircuitLimits.Reset();
Look( new Vector3( -90, 0, 0 ), new Vector3( 0, 0, 40 ) );
// Circuit reads a surface's Forward as its normal: an unrotated one is a wall, and the turret lies on its back.
var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "kestrel.turret",
	Surface = new Transform( Vector3.Zero, Rotation.LookAt( Vector3.Up, Vector3.Forward ) ) } );
if ( made is null || !made.Ok )
{
	// Why the part may be missing: Circuit's API or the turret's script-loaded piece is not there, before and after asking again.
	string Registered() => $"CircuitExtensions={Game.TypeLibrary.GetType( "CircuitExtensions" ) is not null}, bridge={Game.TypeLibrary.GetType( "KestrelCircuitInstallerBridge" ) is not null}, " +
		$"part={CircuitCatalog.Find( "kestrel.turret" ) is not null}, sign parts={CircuitCatalog.All().Count( x => x.Id.StartsWith( "sign." ) )}";
	var before = Registered();
	KestrelCircuitLoader.Load();
	// Whether the turret's own prefab loads in Play, and carries the turret.
	var file = GameObject.GetPrefab( "turret/kestrel.prefab" ) is not null;
	var copy = GameObject.Clone( "turret/kestrel.prefab" );
	var carries = copy.IsValid() && copy.GetComponent<KestrelTurret>( true ) is not null;
	if ( copy.IsValid() ) copy.Destroy();
	return "FAILED turret: " + made?.Reason + " | " + before + " | after Load: " + Registered() + $" | prefab file={file}, clone carries the turret={carries}";
}
var turret = made.Object;
turret.Tags.Add( Mark );
Ownable.Set( turret, me );
turret.Enabled = true;
if ( !turret.Network.Active ) turret.NetworkSpawn( true, null );
foreach ( var loose in scene.GetAllComponents<BaseSandboxWeapon>().Where( x => x.IsDropped && !x.IsHeld ).ToArray() ) loose.GameObject.Destroy();
var inventory = player.GetComponent<PlayerInventory>();
if ( !inventory.Weapons.Any( x => x.GameObject.Name.ToLower().Contains( "__GUN__" ) ) && !inventory.Pickup( "weapons/__GUN__/__GUN__.prefab", false ) ) return "FAILED no gun";
inventory.SwitchWeapon( inventory.Weapons.First( x => x.GameObject.Name.ToLower().Contains( "__GUN__" ) ) );
player.Health = 100000;
return "ok";
'@

$ready = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().FirstOrDefault();
var held = player.GetComponent<PlayerInventory>().ActiveWeapon;
return turret.IsValid() && turret.Active && turret.Health > 0 && turret.WorldRotation.Up.z > 0.99f && held.IsValid() && held.GameObject.Name.ToLower().Contains( "__GUN__" )
	? "ready" : $"turret={turret.IsValid()}, health={(turret.IsValid() ? turret.Health : 0)}, up={(turret.IsValid() ? turret.WorldRotation.Up : Vector3.Zero)}, held={(held.IsValid() ? held.GameObject.Name : "nothing")}";
'@

# Fires the held RPG once, unguided and away from the turret, as a player would.
$byHand = @'
var rpg = player.GetComponent<PlayerInventory>().Weapons.OfType<RpgWeapon>().First();
rpg.IsTrackedAim = false;
// The case before may have left the launcher empty.
rpg.Clip1 = 1;
player.Controller.EyeAngles = new Angles( -30, 90, 0 );
var token = new GameObject( true, "joint_hand" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	// Held until a rocket leaves, as the launcher may still be coming up.
	var down = Time.NowDouble - began > 0.3 && Time.NowDouble - began < 6;
	Input.SetAction( "attack1", down );
	if ( Game.ActiveScene.GetAllComponents<RpgProjectile>().Any() || Time.NowDouble - began > 6 ) { Input.SetAction( "attack1", false ); token.Destroy(); }
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "hand" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "hand" );
return "ok";
'@
$quiet = 'return Game.ActiveScene.GetAllComponents<RpgProjectile>().Any() ? "flying" : "quiet";'
$flying = 'return Game.ActiveScene.GetAllComponents<RpgProjectile>().Any() ? "flying" : "no rocket";'

# Use mounts the held gun; Use again arms it. The player's eye moves only on the frame after it is aimed, so a call
# either aims or presses Use, never both.
$use = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
if ( turret.Armed ) return "armed";
var eye = player.EyeTransform;
var sight = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 128f ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
if ( sight.StartedSolid || !sight.Hit || sight.GameObject?.Root != turret.GameObject )
{
	Look( new Vector3( -90, 0, 0 ), turret.GameObject.GetBounds().Center );
	return $"aiming (hit={sight.Hit} {sight.GameObject?.Name}, solid start={sight.StartedSolid}, eye {eye.Position}, turret {turret.WorldPosition})";
}
turret.Operate( false, false );
if ( turret.Armed ) return "armed";
if ( turret.Gun.IsValid() ) return "mounted";
var held = player.GetComponent<PlayerInventory>().ActiveWeapon;
return $"nothing (health={turret.Health}, owner is caller={turret.GameObject.GetComponent<Ownable>()?.Owner == me}, active={turret.Active}, " +
	$"held={(held.IsValid() ? held.GameObject.Name : "nothing")}, parts=" + string.Join( ",", turret.GameObject.Children.Select( x => x.Name ) ) + ")";
'@

# What the case asks of the gun between mounting and arming.
$prepare = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
if ( turret.Gun is RpgWeapon rpg ) rpg.IsTrackedAim = true;
if ( __EMPTY__ ) turret.Gun.Clip1 = 0;
return $"clip {turret.Gun.Clip1}, reserve {turret.Gun.Ammo1}, rockets alive {Game.ActiveScene.GetAllComponents<RpgProjectile>().Count()}";
'@

$record = @'
var passed = new List<string>();
var failed = new List<string>();
var notes = new List<string>();
object Report() => new { passed, failed, notes };
void Check( bool ok, string what ) { (ok ? passed : failed).Add( what ); }
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
object Get( object from, string name )
{
	for ( var type = from.GetType(); type is not null; type = type.BaseType )
	{
		var one = flags | System.Reflection.BindingFlags.DeclaredOnly;
		if ( type.GetProperty( name, one ) is { } property ) return property.GetValue( from );
		if ( type.GetField( name, one ) is { } field ) return field.GetValue( from );
	}
	return null;
}
object Call( object on, string name )
{
	for ( var type = on.GetType(); type is not null; type = type.BaseType )
		if ( type.GetMethod( name, flags | System.Reflection.BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null ) is { } method )
			return method.Invoke( on, null );
	return null;
}
void Put( object on, string name, float value )
{
	var property = on.GetType().GetProperty( name, flags );
	property?.SetValue( on, Convert.ChangeType( value, property.PropertyType ) );
}
var mode = "__CASE__";
var rockets = mode is "empty" or "byhand" or "byhandupright";
var turret = Game.ActiveScene.GetAllComponents<Component>().FirstOrDefault( x => x.GetType().Name == "KestrelTurret" );
if ( turret is null ) { failed.Add( "no turret" ); return Report(); }
var gun = (Component)Get( turret, "Gun" );
if ( gun is null ) { failed.Add( "no gun on the turret" ); return Report(); }
var mount = turret.GameObject.Children.First( x => x.Name == "Yaw" ).Children.First( x => x.Name == "Cradle" ).Children.First( x => x.Name == "Mount" );

var npc = GameObject.GetPrefab( "entities/sents/npc/combat_npc.prefab" ).Clone();
// On its side, its middle a little over the floor, the point the turret aims at first is empty air.
var lying = mode == "tipped";
var lift = lying ? Vector3.Up * 14f : Vector3.Zero;
npc.Name = "joint_target";
npc.Tags.Add( "workshop_picture" );
var centre = turret.WorldPosition;
var time = 0f;
Vector3 Place()
{
	// Two seconds standing so the turret is locked, then three seconds round and three back.
	if ( mode == "track" )
	{
		var moving = Math.Clamp( time - 2f, 0f, 6f );
		return centre + Rotation.FromYaw( -90f + 60f * (moving < 3f ? moving : 6f - moving) ) * Vector3.Forward * 500f;
	}
	// The lying target stays at one point: moved along, the scene pushes its body down into the floor.
	return centre + Rotation.FromYaw( -60f + 12f * (lying ? 0f : time) ) * Vector3.Forward * 900f;
}
npc.WorldPosition = Place();
npc.NetworkSpawn();
var brain = npc.GetComponentsInChildren<Component>( true ).First( x => x.GetType().Name == "CombatNpc" );
GameObject post = null;
if ( mode == "track" )
{
	post = new GameObject( true, "joint_post" );
	post.Tags.Add( "workshop_picture" );
	post.WorldPosition = centre + Vector3.Forward * 240f + Vector3.Up * 60f;
	post.AddComponent<BoxCollider>().Scale = new Vector3( 60, 60, 240 );
}

var frames = new List<string> { "tick,seconds,pan,tilt,locked,rockets_alive,firing,hidden,trail,clip,reserve,down" };
var seen = new HashSet<Guid>();
var tick = 0; var lockedAt = -1; var launched = 0;
var lost = 0; var lostRocket = 0; var hiddenRun = 0; var longest = 0; var through = 0;
var was = false; float pan = 0, tilt = 0, panStep = 0, tiltStep = 0, jerk = 0; var said = "";
var still = new List<float>(); var steady = new List<float>();
var tipped = false; var locks = 0;
var rocketsAt = new Dictionary<Guid, Vector3>();
var done = false;
// Why there is no lock: what the turret asks before it turns and locks, printed at every change. It repeats the
// turret's own tests from outside, and asks the turret itself where the engine lets a private method be called.
var saidWhy = ""; var whys = 0;
string Own( string name, object with )
{
	try
	{
		for ( var type = turret.GetType(); type is not null; type = type.BaseType )
			if ( type.GetMethod( name, flags | System.Reflection.BindingFlags.DeclaredOnly ) is { } method )
				return Convert.ToString( method.Invoke( turret, new[] { with } ) );
	}
	catch ( Exception e ) { return e.GetBaseException().Message; }
	return "n/a";
}
// Knocked down by the game: the body is a ragdoll, and moving the target's root is not what the game does then.
bool Down() => npc.GetComponentsInChildren<ModelPhysics>().Any( x => x.Active );
void Explain( Vector3 aim, Ray muzzle )
{
	var trace = Game.ActiveScene.Trace.Ray( mount.WorldPosition, aim ).WithoutTags( "projectile" ).IgnoreGameObjectHierarchy( turret.GameObject ).Run();
	var sight = !trace.Hit ? "hits nothing" : trace.GameObject?.Root == npc ? "hits the target" : $"hits {trace.GameObject?.Name} of {trace.GameObject?.Root.Name}";
	if ( trace.StartedSolid ) sight = "starts inside " + trace.GameObject?.Name + " of " + trace.GameObject?.Root.Name;
	var shape = gun.GameObject.GetComponent<ModelCollider>( true );
	var body = gun.GameObject.GetComponent<Rigidbody>( true );
	var toTarget = aim - mount.WorldPosition;
	var up = Vector3.Dot( toTarget.Normal, turret.GameObject.WorldRotation.Up );
	var along = Vector3.Dot( muzzle.Forward, mount.WorldRotation.Forward );
	var eligible = Own( "Eligible", npc );
	// The second point the turret tries, and what the look at it meets.
	var middle = npc.GetBounds().Center;
	var low = Game.ActiveScene.Trace.Ray( mount.WorldPosition, middle ).WithoutTags( "projectile" ).IgnoreGameObjectHierarchy( turret.GameObject ).Run();
	var meets = !low.Hit ? "hits nothing" : $"hits {low.GameObject?.Name} of {low.GameObject?.Root.Name}";
	var sighted = $"middle {middle} {meets}, down={Down()}, up {npc.WorldRotation.Up}";
	// No positions in the key, or a moving target uses up every line in the first half second.
	var key = $"{Get( turret, "Armed" )}|{sight}|{meets}|{Down()}|{(int)(time * 2f)}";
	if ( key == saidWhy || whys >= 40 ) return;
	saidWhy = key; whys++;
	notes.Add( $"{time:0.00} s target at {npc.WorldPosition}, enabled={npc.Enabled}, brain valid={brain.IsValid()}, colliders on={npc.GetComponentsInChildren<Collider>( true ).Count( x => x.Enabled && x.Active )}" );
	notes.Add( $"{time:0.00} s NO LOCK: status \"{Get( turret, "Status" )}\", armed={Get( turret, "Armed" )}, mode={Get( turret, "Mode" )}, wired command={Get( turret, "command" ) is not null}; " +
		$"the turret says eligible={eligible}, sighted={sighted}; sight line from the mount {sight}; target friendly={Get( brain, "Friendly" )}, health={Get( brain, "Health" )}, " +
		$"distance {toTarget.Length:0}, up {up:0.00} (allowed -0.55 to 0.93); gun collider on={shape?.Enabled}, body on={body?.Enabled}, moving={body?.MotionEnabled}; " +
		$"muzzle along the mount {along:0.000} (fires from 0.995): muzzle forward {muzzle.Forward}, mount forward {mount.WorldRotation.Forward}, gun forward {gun.GameObject.WorldRotation.Forward}, " +
		$"muzzle from mount {muzzle.Position - mount.WorldPosition}, gun from mount {gun.GameObject.WorldPosition - mount.WorldPosition}; turret {turret.GameObject.WorldPosition} facing {turret.GameObject.WorldRotation.Forward}" );
}
void Step()
{
	tick++;
	time += Time.Delta;
	Put( brain, "Health", 1000000f );
	var alive = Game.ActiveScene.GetAllComponents<Component>().Count( x => x.GetType().Name == "RpgProjectile" );
	var locked = (bool)Get( turret, "Tracking" );
	var shooting = (bool)Get( turret, "Firing" );
	var clip = Convert.ToInt32( Get( gun, "Clip1" ) );
	var reserve = Get( gun, "Ammo1" );
	var aim = (Vector3)Get( brain, "EyePosition" ) - Vector3.Up * 10f;
	var muzzle = (Ray)Get( gun, "AimRay" );
	var trail = MathF.Acos( Math.Clamp( Vector3.Dot( muzzle.Forward, (aim - muzzle.Position).Normal ), -1f, 1f ) ) * 57.29578f;
	var reloads = (bool)(Get( gun, "IsReloading" ) ?? false);
	if ( !locked ) Explain( aim, muzzle );
	if ( rockets )
	{
		var why = !locked ? "no lock" : reloads ? "reloading" : !(bool)(Call( gun, "CanPrimaryAttack" ) ?? false) ? $"the gun refuses (has ammo={Call( gun, "HasPrimaryAmmo" )})"
			: Vector3.Dot( muzzle.Forward, mount.WorldRotation.Forward ) < 0.995f ? "gun not along the mount" : "nothing refuses";
		var line = $"Ammo {Get( turret, "Ammo" )}, clip {clip}, reserve {reserve}, rocket alive={alive > 0}, not firing because: {why}, status \"{Get( turret, "Status" )}\"";
		foreach ( var rocket in Game.ActiveScene.GetAllComponents<Component>().Where( x => x.GetType().Name == "RpgProjectile" ) )
			if ( seen.Add( rocket.Id ) && tick > 1 ) { launched++; notes.Add( $"{time:0.00} s SHOT {launched}, target {mount.WorldPosition.Distance( aim ):0} away; {line}" ); }
		var flying = Game.ActiveScene.GetAllComponents<Component>().Where( x => x.GetType().Name == "RpgProjectile" ).ToDictionary( x => x.Id, x => x.WorldPosition );
		foreach ( var gone in rocketsAt.Where( x => !flying.ContainsKey( x.Key ) ) )
			notes.Add( $"{time:0.00} s a rocket ended at {gone.Value}, {gone.Value.Distance( aim ):0} from the target, {gone.Value.Distance( mount.WorldPosition ):0} from the mount" );
		rocketsAt = flying;
		if ( line != said ) notes.Add( $"{time:0.00} s target {mount.WorldPosition.Distance( aim ):0} away; {line}" );
		said = line;
		done = launched >= 2 && time > 3f;
	}
	var nowPan = Convert.ToSingle( Get( turret, "Pan" ) );
	var nowTilt = Convert.ToSingle( Get( turret, "Tilt" ) );
	var covered = false;
	if ( post.IsValid() )
	{
		var sight = Game.ActiveScene.Trace.Ray( mount.WorldPosition, aim ).WithoutTags( "projectile" )
			.IgnoreGameObjectHierarchy( turret.GameObject ).IgnoreGameObjectHierarchy( gun.GameObject ).Run();
		covered = sight.Hit && sight.GameObject?.Root == post;
		if ( covered ) { hiddenRun++; longest = Math.Max( longest, hiddenRun ); } else hiddenRun = 0;
		if ( hiddenRun > 7 && shooting ) through++;
	}
	var panNow = MathF.IEEERemainder( nowPan - pan, 360f );
	var tiltNow = nowTilt - tilt;
	// The change of the turning speed from one tick to the next, from the moment the turret starts to turn onto the target.
	// Not the instants the target itself starts, reverses or stops: it goes to or from 60 degrees a second in one tick,
	// so a mount that stays on it changes by 1.2 degrees in that tick, 2.4 at the reversal, over the 0.6 asked here.
	var steps = mode == "track" && (MathF.Abs( time - 2f ) < 0.07f || MathF.Abs( time - 5f ) < 0.07f || MathF.Abs( time - 8f ) < 0.07f);
	if ( tick > 2 && !steps && (lockedAt >= 0 || locked) ) jerk = MathF.Max( jerk, MathF.Max( MathF.Abs( panNow - panStep ), MathF.Abs( tiltNow - tiltStep ) ) );
	panStep = tick > 1 ? panNow : 0f; tiltStep = tick > 1 ? tiltNow : 0f;
	if ( lockedAt >= 0 && was && !locked )
	{
		lost++;
		if ( alive > 0 ) lostRocket++;
	}
	if ( mode == "track" && locked )
	{
		var moving = time - 2f;
		if ( time > 1.4f && moving < 0f ) still.Add( trail );
		// Past the start and the turn back, where any turret has to speed up.
		else if ( (moving > 0.6f && moving < 3f) || (moving > 3.6f && moving < 6f) ) steady.Add( trail );
	}
	if ( locked && lockedAt < 0 ) lockedAt = tick;
	was = locked; pan = nowPan; tilt = nowTilt;
	frames.Add( FormattableString.Invariant( $"{tick},{time:0.00},{nowPan:0.###},{nowTilt:0.###},{(locked ? 1 : 0)},{alive},{(shooting ? 1 : 0)},{(covered ? 1 : 0)},{trail:0.###},{clip},{reserve},{(Down() ? 1 : 0)}" ) );
	// The turret has already run this tick, with the target where it stood: it moves on for the next one.
	if ( !Down() ) npc.WorldPosition = Place() + lift;
	if ( lying )
	{
		npc.WorldRotation = Rotation.FromRoll( 90f );
		foreach ( var body in npc.GetComponentsInChildren<Rigidbody>() ) body.Velocity = Vector3.Zero;
		// The middle of its body, which the turret looks for, stays clear of the floor the turret stands on.
		// What its colliders take up, not the bounds of all it carries: those can lie far off in the air.
		var shapes = npc.GetComponentsInChildren<Collider>().Where( x => !x.IsTrigger ).Select( x => x.GetWorldBounds() ).ToArray();
		var middle = shapes.Aggregate( ( a, b ) => a.AddBBox( b ) ).Center;
		var under = centre.z + 16f - middle.z;
		if ( under > 0f ) npc.WorldPosition += Vector3.Up * under;
		if ( tick % 25 == 1 )
		{
			notes.Add( $"{time:0.00} s lying target: root {npc.WorldPosition}, middle {middle}, middle of all its bounds {npc.GetBounds().Center}" );
			if ( npc.GetBounds().Center.Distance( middle ) > 60f )
				foreach ( var far in npc.GetComponentsInChildren<Component>().Where( x => x is Component.IHasBounds ) )
					notes.Add( $"{time:0.00} s   bounds of {far.GetType().Name} on {far.GameObject.Name}, {far.WorldPosition.Distance( middle ):0} off, size {((Component.IHasBounds)far).LocalBounds.Size}" );
		}
	}
	// A blast can tip the target over, and its body then lies below the point aimed at: stand it up, and say so.
	if ( !tipped && npc.WorldRotation.Up.z < 0.99f ) { tipped = true; notes.Add( $"{time:0.00} s the target is tipped over, up {npc.WorldRotation.Up}" ); }
	// Turning the root of a knocked down target drags its ragdoll about, which the game never does.
	if ( !Down() && mode is "track" or "byhandupright" ) npc.WorldRotation = Rotation.Identity;
	if ( locked ) locks++;
}
var seconds = mode == "track" ? 8.0 : mode == "tipped" ? 6.0 : 20.0;
using ( var hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 1000, Step, "joint", "turret" ) )
{
	var until = RealTime.Now + seconds * 2 + 10;
	while ( RealTime.Now < until && time < seconds && !done ) await Task.Delay( 50, cancellationToken );
}
if ( post.IsValid() ) post.Destroy();
npc.Destroy();
System.IO.File.WriteAllLines( @"__OUT__/" + mode + ".csv", frames );
notes.Add( $"{tick} ticks; first lock at tick {lockedAt}; lock lost {lost} times ({lostRocket} with a rocket in the air); largest change of turning speed in one tick {jerk:0.##} degrees" );
Check( lockedAt >= 0, "the turret locked on the target" );
if ( mode == "tipped" ) Check( lockedAt >= 0 && lost == 0, $"and held the lying target ({locks} of {tick} ticks locked, lost {lost} times)" );
if ( mode == "track" )
{
	var rest = still.Count > 0 ? still.Average() : 0f;
	var mean = steady.Count > 0 ? steady.Average() - rest : 999f;
	var most = steady.Count > 0 ? steady.Max() - rest : 999f;
	Check( mean <= 1f && most <= 2f, $"no lag behind a target at 60 degrees a second (over its {rest:0.##} degrees standing still: {mean:0.##} on average, {most:0.##} at worst)" );
	Check( jerk <= 0.6f, $"the turning speed never jumps (largest change in one tick {jerk:0.##} degrees, leaving out where the target itself changes speed)" );
	Check( longest > 0 && longest <= 25 && lost == 0, $"the lock held behind the post ({longest} ticks covered, lost {lost} times)" );
	Check( through == 0, $"it did not fire while the post was in the way ({through} ticks)" );
}
if ( rockets )
{
	Check( launched >= 1, $"the last rocket left the launcher ({launched} shots)" );
	Check( launched >= 2, $"and another after it ({launched} shots)" );
	Check( lostRocket == 0, $"its own rocket never broke the lock ({lostRocket} times)" );
}
return Report();
'@

function Invoke-TurretCases( [string[]] $Cases ) {
	foreach ( $case in $Cases ) {
		$clock = [Diagnostics.Stopwatch]::StartNew()
		$gun = if ( $case -in 'track', 'tipped' ) { 'm4a1' } else { 'rpg' }
		$unplaced = $false
		try {
			Wait-Turret $quiet 'quiet' 'a rocket from the case before is still flying' | Out-Null
			Invoke-HostStage $stage.Replace( '__GUN__', $gun ) | Out-Null
			Wait-Turret $ready.Replace( '__GUN__', $gun ) 'ready' 'the turret and the gun are not ready' | Out-Null
			if ( $case -like 'byhand*' ) {
				Invoke-HostStage $byHand | Out-Null
				Wait-Turret $flying 'flying' 'no rocket was fired by hand' | Out-Null
			}
			$got = Wait-Turret $use 'mounted|armed' 'Use has not mounted the gun'
			Say "NOTE | $case | on mounting: $( Invoke-HostStage $prepare.Replace( '__EMPTY__', "$( $case -eq 'empty' )".ToLower() ) )"
			if ( $got -ne 'armed' ) { Wait-Turret $use 'armed' 'Use has not armed the turret' | Out-Null }
			$path = Join-Path ( [IO.Path]::GetTempPath() ) ( 'buildkit-joint-' + [guid]::NewGuid() + '.txt' )
			[IO.File]::WriteAllText( $path, $record, [Text.UTF8Encoding]::new( $false ) )
			try { $report = Invoke-HarnessScript $path @{ CASE = $case; OUT = $script:PictureFolder.Replace( '\', '/' ) } }
			finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue }
			foreach ( $note in $report.notes ) { Say "NOTE | $case | $note" }
			foreach ( $ok in $report.passed ) { Judge $case $ok $true }
			foreach ( $wrong in $report.failed ) { Judge $case $wrong $false }
		}
		catch {
			Judge $case "$_" $false
			$unplaced = "$_" -match 'FAILED turret'
		}
		finally {
			Invoke-PictureScene 'clear' | Out-Null
			Invoke-HostStage 'foreach ( var loose in scene.GetAllComponents<BaseSandboxWeapon>().Where( x => x.IsDropped && !x.IsHeld ).ToArray() ) loose.GameObject.Destroy(); return "ok";' | Out-Null
		}
		Say ( "TIME | $case | {0:0.0} s" -f $clock.Elapsed.TotalSeconds )
		if ( $unplaced ) { Say 'STOPPED: the turret could not be placed, so no other turret case is tried.'; break }
	}
}

function Test-JointTurret { Invoke-TurretCases 'track', 'tipped', 'empty', 'byhand', 'byhandupright' }
function Test-JointTurretOld { Invoke-TurretCases 'empty', 'byhand' }
