<#
.SYNOPSIS
Records a Kestrel turret on every fixed tick in the cases the fixes are about.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box with the turret linked, stopped and saved. Each case starts Play,
places a turret, mounts and arms a gun on it and drives a hostile Combat NPC.

 post       an NPC walks across and behind a thin post: no snapping, no lost lock, no shot through the post
 cross      an NPC crosses close at 300 units/s, M4: lock kept and firing kept; how far the gun trails
 guided     RPG with guided rockets on, target 900 units away: rocket after rocket, lock held while each flies
 unguided   the same with guided rockets off
 empty      RPG mounted with 0 in the clip
 byhand     RPG mounted straight after firing it by hand

Every shot, and every change of the Ammo output and the Status text, is written down. Frames and results go to
Exports/Joint/turret-<Label>.
#>
param( [string] $Label = 'new', [string] $Cases = 'post,cross,guided,unguided,empty,byhand' )
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
. "$root\tools\Workshop\Pictures.ps1"
$script:PictureFolder = Join-Path $root "Exports\Joint\turret-$Label"
$script:Lines = [Collections.Generic.List[string]]::new()
function Say( [string] $Text ) { Write-Host $Text; $script:Lines.Add( $Text ) }

function Invoke-Game( [string] $Body ) {
	$code = [IO.File]::ReadAllText( "$root\tools\Workshop\common.cs" ) + "`n" + $Body
	$path = Join-Path ( [IO.Path]::GetTempPath() ) ( 'buildkit-joint-' + [guid]::NewGuid() + '.txt' )
	[IO.File]::WriteAllText( $path, $code, [Text.UTF8Encoding]::new( $false ) )
	try { $text = "$( ( Invoke-PictureScript 'game.cs' @{ CODE = $path } ).text )" }
	finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue }
	if ( $text -like 'FAILED*' ) { throw $text }
	return $text
}

# The turret goes down as a player places it, from Circuit's parts list; the player holds the gun.
$stage = @'
CircuitLimits.Reset();
Look( new Vector3( -90, 0, 0 ), new Vector3( 0, 0, 40 ) );
var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "kestrel.turret",
	Surface = new Transform( Vector3.Zero, Rotation.Identity ) } );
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
var inventory = player.GetComponent<PlayerInventory>();
if ( !inventory.Pickup( "weapons/__GUN__/__GUN__.prefab", false ) ) return "FAILED no gun";
inventory.SwitchWeapon( inventory.Weapons.First( x => x.GameObject.Name.ToLower().Contains( "__GUN__" ) ) );
player.Health = 100000;
return "ok";
'@

# Fires the held RPG once, unguided and away from the turret, as a player would.
$byHand = @'
var rpg = player.GetComponent<PlayerInventory>().Weapons.OfType<RpgWeapon>().First();
rpg.IsTrackedAim = false;
player.Controller.EyeAngles = new Angles( -30, 90, 0 );
var token = new GameObject( true, "joint_hand" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var down = Time.NowDouble - began > 0.3 && Time.NowDouble - began < 0.45;
	Input.SetAction( "attack1", down );
	if ( Game.ActiveScene.GetAllComponents<RpgProjectile>().Any() ) { Input.SetAction( "attack1", false ); token.Destroy(); }
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "hand" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "hand" );
return "ok";
'@

# Use mounts the held gun; Use again arms it. Both ask that the owner is looking at the turret.
$use = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
Look( new Vector3( -90, 0, 0 ), turret.GameObject.GetBounds().Center );
turret.Operate( false, false );
if ( turret.Gun.IsValid() ) return turret.Armed ? "armed" : "mounted";
var eye = player.EyeTransform;
var sight = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 128f ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
var held = player.GetComponent<PlayerInventory>().ActiveWeapon;
return $"nothing (health={turret.Health}, owner is caller={turret.GameObject.GetComponent<Ownable>()?.Owner == me}, active={turret.Active}, " +
	$"sight hit={sight.Hit} {sight.GameObject?.Name} root={sight.GameObject?.Root.Name} solid start={sight.StartedSolid}, eye {eye.Position} turret {turret.WorldPosition}, " +
	$"held={(held.IsValid() ? held.GameObject.Name : "nothing")}, parts=" + string.Join( ",", turret.GameObject.Children.Select( x => x.Name ) ) + ")";
'@

# What the case asks of the gun between mounting and arming.
$prepare = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
if ( turret.Gun is RpgWeapon rpg ) rpg.IsTrackedAim = __GUIDED__;
if ( __EMPTY__ ) turret.Gun.Clip1 = 0;
return $"clip {turret.Gun.Clip1}, reserve {turret.Gun.Ammo1}";
'@

$record = @'
var passed = new List<string>();
var failed = new List<string>();
var notes = new List<string>();
object Report() => new { passed, failed, notes };
void Check( bool ok, string what ) { (ok ? passed : failed).Add( what ); }
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public;
object Get( object from, string name ) => from.GetType().GetProperty( name, flags )?.GetValue( from )
	?? from.GetType().GetField( name, flags )?.GetValue( from );
void Put( object on, string name, float value )
{
	var property = on.GetType().GetProperty( name, flags );
	property?.SetValue( on, Convert.ChangeType( value, property.PropertyType ) );
}
var mode = "__CASE__";
var turret = Game.ActiveScene.GetAllComponents<Component>().FirstOrDefault( x => x.GetType().Name == "KestrelTurret" );
if ( turret is null ) { failed.Add( "no turret" ); return Report(); }
var gun = (Component)Get( turret, "Gun" );
if ( gun is null ) { failed.Add( "no gun on the turret" ); return Report(); }
var port = turret.GameObject.GetComponentsInChildren<Component>().FirstOrDefault( x => x.GetType().Name == "KestrelCircuit" );
string Wired()
{
	var value = port?.GetType().GetMethod( "Output", new[] { typeof( string ) } )?.Invoke( port, new object[] { "Ammo" } );
	return value is null ? "-" : Convert.ToString( Get( value, "Number" ), System.Globalization.CultureInfo.InvariantCulture );
}
var mount = turret.GameObject.Children.First( x => x.Name == "Yaw" ).Children.First( x => x.Name == "Cradle" ).Children.First( x => x.Name == "Mount" );

var npc = GameObject.GetPrefab( "entities/sents/npc/combat_npc.prefab" ).Clone();
npc.Name = "joint_target";
npc.Tags.Add( "workshop_picture" );
var centre = turret.WorldPosition;
var time = 0f;
// Two seconds standing, so the turret is locked before the target sets off.
Vector3 Place()
{
	var moving = MathF.Max( 0f, time - 2f );
	if ( mode == "post" ) return centre + new Vector3( 600, -300 + MathF.Min( moving * 100f, 600f ), 0 );
	if ( mode == "cross" )
	{
		var along = (moving * 300f) % 1280f;
		return centre + new Vector3( 320, along < 640f ? -320 + along : 960 - along, 0 );
	}
	return centre + Rotation.FromYaw( -60f + 12f * time ) * Vector3.Forward * 900f;
}
npc.WorldPosition = Place();
npc.NetworkSpawn();
var brain = npc.GetComponentsInChildren<Component>( true ).First( x => x.GetType().Name == "CombatNpc" );
GameObject post = null;
if ( mode == "post" )
{
	post = new GameObject( true, "joint_post" );
	post.Tags.Add( "workshop_picture" );
	post.WorldPosition = centre + new Vector3( 240, 0, 60 );
	post.AddComponent<BoxCollider>().Scale = new Vector3( 16, 16, 240 );
}

var frames = new List<string> { "tick,pan,tilt,locked,target,rockets_alive,launched,firing,hidden,trail,ammo,ammo_wire,clip,reserve,status" };
var seen = new HashSet<Guid>();
var tick = 0; var lockedAt = -1; var launched = 0; var lastLaunch = -1;
var lost = 0; var lostRocket = 0; var jumps = 0; var worst = 0f;
var hidden = 0; var hiddenRun = 0; var longest = 0; var through = 0;
var tracked = 0; var firing = 0; var trailSum = 0f; var trailWorst = 0f;
var was = false; float pan = 0, tilt = 0; var said = ""; var fired = false;
var limit = mode == "cross" ? 2.5f : 1.25f;
void Step()
{
	tick++;
	time += Time.Delta;
	npc.WorldPosition = Place();
	Put( brain, "Health", 1000000f );
	var alive = Game.ActiveScene.GetAllComponents<Component>().Where( x => x.GetType().Name == "RpgProjectile" ).ToList();
	foreach ( var rocket in alive ) if ( seen.Add( rocket.Id ) )
	{
		// The one fired by hand is already flying when the recording starts.
		if ( tick == 1 ) continue;
		launched++;
		notes.Add( $"shot {launched} at {tick * Time.Delta:0.00} s" + (lastLaunch < 0 ? "" : $", {(tick - lastLaunch) * Time.Delta:0.00} s after the last")
			+ $"; Ammo {Get( turret, "Ammo" )}, wired Ammo {Wired()}, clip {Get( gun, "Clip1" )}, reserve {Get( gun, "Ammo1" )}, status \"{Get( turret, "Status" )}\"" );
		lastLaunch = tick;
	}
	var line = $"Ammo {Get( turret, "Ammo" )}, wired Ammo {Wired()}, status \"{Get( turret, "Status" )}\"";
	if ( line != said ) notes.Add( $"at {tick * Time.Delta:0.00} s: {line}" );
	said = line;
	var locked = (bool)Get( turret, "Tracking" );
	var shooting = (bool)Get( turret, "Firing" );
	fired |= shooting;
	var nowPan = Convert.ToSingle( Get( turret, "Pan" ) );
	var nowTilt = Convert.ToSingle( Get( turret, "Tilt" ) );
	var aim = (Vector3)Get( brain, "EyePosition" ) - Vector3.Up * 10f;
	var trace = Game.ActiveScene.Trace.Ray( mount.WorldPosition, aim ).WithoutTags( "projectile" )
		.IgnoreGameObjectHierarchy( turret.GameObject ).IgnoreGameObjectHierarchy( gun.GameObject ).Run();
	var covered = post.IsValid() && trace.Hit && trace.GameObject?.Root == post;
	if ( covered ) { hidden++; hiddenRun++; longest = Math.Max( longest, hiddenRun ); } else hiddenRun = 0;
	// Firing is a window of 0.12 s after a shot, so only a shot well inside the break went at the post.
	if ( hiddenRun > 7 && shooting ) through++;
	var muzzle = (Ray)Get( gun, "AimRay" );
	var trail = MathF.Acos( Math.Clamp( Vector3.Dot( muzzle.Forward, (aim - muzzle.Position).Normal ), -1f, 1f ) ) * 57.29578f;
	var turn = Math.Abs( MathF.IEEERemainder( nowPan - pan, 360f ) );
	var lift = Math.Abs( nowTilt - tilt );
	if ( lockedAt >= 0 && tick > lockedAt + 5 )
	{
		worst = Math.Max( worst, Math.Max( turn, lift ) );
		if ( turn > limit || lift > limit ) jumps++;
		if ( was && !locked )
		{
			lost++;
			if ( alive.Count > 0 ) lostRocket++;
		}
		if ( time > 2.3f )
		{
			tracked++;
			if ( shooting ) firing++;
			trailSum += trail;
			trailWorst = Math.Max( trailWorst, trail );
		}
	}
	if ( locked && lockedAt < 0 ) lockedAt = tick;
	was = locked; pan = nowPan; tilt = nowTilt;
	var target = Get( turret, "TargetEntity" ) as GameObject;
	frames.Add( FormattableString.Invariant( $"{tick},{nowPan:0.###},{nowTilt:0.###},{(locked ? 1 : 0)},{(target == npc ? 1 : 0)},{alive.Count},{launched},{(shooting ? 1 : 0)},{(covered ? 1 : 0)},{trail:0.###},{Get( turret, "Ammo" )},{Wired()},{Get( gun, "Clip1" )},{Get( gun, "Ammo1" )},\"{Get( turret, "Status" )}\"" ) );
}
var seconds = mode == "post" ? 9.0 : mode == "cross" ? 11.0 : 20.0;
using ( var hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 1000, Step, "joint", "turret" ) )
{
	var until = RealTime.Now + seconds * 2 + 10;
	while ( RealTime.Now < until && time < seconds ) await Task.Delay( 50, cancellationToken );
}
if ( post.IsValid() ) post.Destroy();
npc.Destroy();
System.IO.File.WriteAllLines( @"__OUT__/" + mode + ".csv", frames );
notes.Add( $"{tick} ticks; first lock at tick {lockedAt}; largest aim step after it {worst:0.##} degrees; {launched} rockets; lock lost {lost} times ({lostRocket} with a rocket in the air)" );
if ( tracked > 0 ) notes.Add( $"after the target set off: trails {trailSum / tracked:0.##} degrees on average, {trailWorst:0.##} at worst; firing {100 * firing / tracked}% of ticks" );
Check( lockedAt >= 0, "the turret locked on the target" );
Check( jumps == 0, $"the aim never jumped ({jumps} ticks over {limit} degrees)" );
Check( lost == 0, $"the lock was never lost (lost {lost} times, {lostRocket} with its own rocket in the air)" );
if ( mode == "post" )
{
	Check( hidden > 0 && longest <= 25, $"the post broke its sight for no more than half a second (longest {longest} ticks of {hidden})" );
	Check( fired, "the turret fired in the open" );
	Check( through == 0, $"it did not fire while the post was in the way ({through} ticks)" );
}
if ( mode == "cross" ) Check( tracked > 0 && firing >= tracked * 9 / 10, $"it kept firing while the target crossed ({(tracked > 0 ? 100 * firing / tracked : 0)}% of ticks)" );
if ( mode is "guided" or "unguided" or "empty" or "byhand" ) Check( launched >= 4, $"rocket after rocket left the launcher ({launched} in {seconds} s)" );
return Report();
'@

$unplaced = $false
foreach ( $case in $Cases -split ',' ) {
	Say "== $case"
	$gun = if ( $case -eq 'post' -or $case -eq 'cross' ) { 'm4a1' } else { 'rpg' }
	$onMount = $prepare.Replace( '__GUIDED__', "$( $case -ne 'unguided' )".ToLower() ).Replace( '__EMPTY__', "$( $case -eq 'empty' )".ToLower() )
	try {
		Invoke-PictureSession "joint-turret-$case" {
			Step-Picture $case {
				Invoke-Game $stage.Replace( '__GUN__', $gun ) | Out-Null
				Start-Sleep -Seconds 2
				if ( $case -eq 'byhand' ) {
					Invoke-Game $byHand | Out-Null
					Start-Sleep -Milliseconds 700
				}
				foreach ( $want in 'mounted', 'armed' ) {
					$got = Invoke-Game $use
					if ( $got -ne $want -and -not ( $want -eq 'mounted' -and $got -eq 'armed' ) ) { throw "After Use the turret was '$got', not '$want'." }
					if ( $want -eq 'mounted' ) { Say "NOTE | $case | on mounting: $( Invoke-Game $onMount )" }
					Start-Sleep -Milliseconds 350
				}
				$path = Join-Path ( [IO.Path]::GetTempPath() ) ( 'buildkit-joint-' + [guid]::NewGuid() + '.txt' )
				[IO.File]::WriteAllText( $path, $record, [Text.UTF8Encoding]::new( $false ) )
				try { $report = Invoke-HarnessScript $path @{ CASE = $case; OUT = $script:PictureFolder.Replace( '\', '/' ) } }
				finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue }
				foreach ( $note in $report.notes ) { Say "NOTE | $case | $note" }
				foreach ( $ok in $report.passed ) { Say "PASS | $case | $ok" }
				foreach ( $wrong in $report.failed ) { Say "FAIL | $case | $wrong"; $script:Failed.Add( "$case`: $wrong" ) }
			}
		}
	}
	catch {
		Say "FAIL | $case | $_"
		if ( "$_" -match 'FAILED turret' ) { $unplaced = $true; Say 'STOPPED: the turret could not be placed, so no other case is tried.'; break }
	}
}
$bad = @( $script:Lines | Where-Object { $_ -like 'FAIL*' } ).Count
Say "RESULT: $( if ( $bad ) { "FAIL ($bad)" } else { 'PASS' } )"
New-Item -ItemType Directory -Force $script:PictureFolder | Out-Null
[IO.File]::WriteAllLines( ( Join-Path $script:PictureFolder 'results.txt' ), $script:Lines )
if ( $unplaced ) { exit 3 }
if ( $bad ) { exit 1 }
