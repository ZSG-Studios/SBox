<#
.SYNOPSIS
Records a Kestrel turret's aim on every fixed tick against a moving hostile NPC while it fires its rockets.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box with the turret linked, stopped and saved. A player mounts an
RPG on a turret and arms it, a Combat NPC circles it 900 units away, and once the turret has locked a thin block
breaks its sight for a few ticks. It fails on an aim step the target's own movement does not explain, on a lock lost
after the first one while rounds are left, and when fewer rockets leave than the gun held.
Frames and results go to Exports/Joint/turret-<Label>.
#>
param(
	[string] $Label = 'new',
	# How long the block stands in the way, in fixed ticks (50 a second).
	[int] $BreakTicks = 5
)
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

# The turret goes down as a player places it, from Circuit's parts list; the player holds an RPG and looks at it.
$stage = @'
CircuitLimits.Reset();
Look( new Vector3( -90, 0, 0 ), new Vector3( 0, 0, 40 ) );
var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "kestrel.turret",
	Surface = new Transform( Vector3.Zero, Rotation.Identity ) } );
if ( made is null || !made.Ok ) return "FAILED turret: " + made?.Reason;
var turret = made.Object;
turret.Tags.Add( Mark );
Ownable.Set( turret, me );
turret.Enabled = true;
if ( !turret.Network.Active ) turret.NetworkSpawn( true, null );
var inventory = player.GetComponent<PlayerInventory>();
if ( !inventory.Pickup( "weapons/rpg/rpg.prefab", false ) ) return "FAILED no RPG";
inventory.SwitchWeapon( inventory.Weapons.OfType<RpgWeapon>().First() );
player.Health = 100000;
return "ok";
'@

# Use mounts the held gun; Use again arms it. Both ask that the owner is looking at the turret.
$use = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
Look( new Vector3( -90, 0, 0 ), turret.GameObject.GetBounds().Center );
turret.Operate( false, false );
return turret.Gun.IsValid() ? (turret.Armed ? "armed" : "mounted") : "nothing";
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
Component Find( string type ) => Game.ActiveScene.GetAllComponents<Component>().FirstOrDefault( x => x.GetType().Name == type );
var turret = Find( "KestrelTurret" );
if ( turret is null ) { failed.Add( "no turret" ); return Report(); }
var gun = (Component)Get( turret, "Gun" );
if ( gun is null ) { failed.Add( "no gun on the turret" ); return Report(); }
var clip = Convert.ToSingle( Get( gun, "Clip1" ) );
var reserve = Convert.ToSingle( Get( gun, "Ammo1" ) );
var rounds = (int)(clip + reserve);
notes.Add( $"the RPG held {clip} in the clip and {reserve} in reserve" );

var npc = GameObject.GetPrefab( "entities/sents/npc/combat_npc.prefab" ).Clone();
npc.Name = "joint_target";
npc.Tags.Add( "workshop_picture" );
var centre = turret.WorldPosition;
var angle = -60f;
Vector3 Place() => centre + Rotation.FromYaw( angle ) * Vector3.Forward * 900f;
npc.WorldPosition = Place();
npc.NetworkSpawn();
var brain = npc.GetComponentsInChildren<Component>( true ).First( x => x.GetType().Name == "CombatNpc" );

var frames = new List<string> { "tick,pan,tilt,locked,target,rockets_alive,launched,ammo,blocked,target_yaw" };
var seen = new HashSet<Guid>();
GameObject block = null;
var tick = 0; var lockedAt = -1; var launched = 0; var blockedAt = -1; var lastLaunch = -1;
var lost = 0; var lostBlock = 0; var lostRocket = 0; var jumps = 0; var worst = 0f;
var was = false; float pan = 0, tilt = 0;
void Step()
{
	tick++;
	angle += 12f * Time.Delta;
	npc.WorldPosition = Place();
	Put( brain, "Health", 1000000f );
	var alive = Game.ActiveScene.GetAllComponents<Component>().Where( x => x.GetType().Name == "RpgProjectile" ).ToList();
	foreach ( var rocket in alive ) if ( seen.Add( rocket.Id ) ) { launched++; lastLaunch = tick; }
	var locked = (bool)Get( turret, "Tracking" );
	var nowPan = Convert.ToSingle( Get( turret, "Pan" ) );
	var nowTilt = Convert.ToSingle( Get( turret, "Tilt" ) );
	// One brief break, one second after the first lock.
	if ( lockedAt >= 0 && blockedAt < 0 && tick >= lockedAt + 50 )
	{
		blockedAt = tick;
		block = new GameObject( true, "joint_block" );
		block.Tags.Add( "workshop_picture" );
		block.AddComponent<BoxCollider>().Scale = new Vector3( 24, 160, 200 );
	}
	var blocked = block.IsValid() && tick < blockedAt + __BREAK__;
	if ( blocked )
	{
		block.WorldPosition = centre + (npc.WorldPosition - centre) * 0.4f + Vector3.Up * 50;
		block.WorldRotation = Rotation.FromYaw( angle );
	}
	else if ( block.IsValid() ) block.Destroy();
	var turn = Math.Abs( MathF.IEEERemainder( nowPan - pan, 360f ) );
	var lift = Math.Abs( nowTilt - tilt );
	if ( lockedAt >= 0 && tick > lockedAt + 5 )
	{
		worst = Math.Max( worst, Math.Max( turn, lift ) );
		// The target moves 0.24 degrees a tick; three times that and half a degree of settling.
		if ( turn > 1.25f || lift > 1.25f ) jumps++;
		if ( was && !locked && launched < rounds )
		{
			lost++;
			if ( blockedAt >= 0 && tick <= blockedAt + __BREAK__ + 3 ) lostBlock++;
			else if ( alive.Count > 0 ) lostRocket++;
		}
	}
	if ( locked && lockedAt < 0 ) lockedAt = tick;
	was = locked; pan = nowPan; tilt = nowTilt;
	var target = Get( turret, "TargetEntity" ) as GameObject;
	frames.Add( FormattableString.Invariant( $"{tick},{nowPan:0.###},{nowTilt:0.###},{(locked ? 1 : 0)},{(target == npc ? 1 : 0)},{alive.Count},{launched},{Get( turret, "Ammo" )},{(blocked ? 1 : 0)},{angle:0.##}" ) );
}
using ( var hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 1000, Step, "joint", "turret" ) )
{
	var until = RealTime.Now + 40;
	// Three seconds after the last round leaves, the run is over.
	while ( RealTime.Now < until && !(launched >= rounds && tick > lastLaunch + 150) ) await Task.Delay( 50, cancellationToken );
}
var left = Convert.ToSingle( Get( turret, "Ammo" ) );
var status = Get( turret, "Status" );
if ( block.IsValid() ) block.Destroy();
npc.Destroy();
System.IO.File.WriteAllLines( @"__OUT__/aim.csv", frames );
notes.Add( $"{tick} ticks; first lock at tick {lockedAt}; largest aim step after it {worst:0.##} degrees; status at the end \"{status}\", {left} left in the clip" );
Check( lockedAt >= 0, "the turret locked on the moving target" );
Check( jumps == 0, $"the aim never jumped after the first lock ({jumps} ticks over 1.25 degrees)" );
Check( lost == 0, $"the lock was never lost with rounds left (lost {lost} times: {lostBlock} at the sight break, {lostRocket} with its own rocket in the air)" );
Check( launched == rounds, $"every round left the launcher ({launched} of {rounds})" );
return Report();
'@

$failure = $null
try {
	Invoke-PictureSession 'joint-turret' {
		$script:Lines.Clear()
		Step-Picture 'turret' {
			Invoke-Game $stage | Out-Null
			Start-Sleep -Seconds 2
			foreach ( $want in 'mounted', 'armed' ) {
				$got = Invoke-Game $use
				if ( $got -ne $want -and -not ( $want -eq 'mounted' -and $got -eq 'armed' ) ) { throw "After Use the turret was '$got', not '$want'." }
				Start-Sleep -Milliseconds 600
			}
			$path = Join-Path ( [IO.Path]::GetTempPath() ) ( 'buildkit-joint-' + [guid]::NewGuid() + '.txt' )
			[IO.File]::WriteAllText( $path, $record, [Text.UTF8Encoding]::new( $false ) )
			try { $report = Invoke-HarnessScript $path @{ BREAK = "$BreakTicks"; OUT = $script:PictureFolder.Replace( '\', '/' ) } }
			finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue }
			foreach ( $note in $report.notes ) { Say "NOTE | $note" }
			foreach ( $ok in $report.passed ) { Say "PASS | $ok" }
			foreach ( $wrong in $report.failed ) { Say "FAIL | $wrong"; $script:Failed.Add( $wrong ) }
		}
	}
}
catch { $failure = "$_" }
if ( $failure ) { Say "RESULT: FAIL`n$failure" } else { Say 'RESULT: PASS' }
[IO.File]::WriteAllLines( ( Join-Path $script:PictureFolder 'results.txt' ), $script:Lines )
if ( $failure ) { exit 1 }
