# Covers: circuit_turret
# What a second player sees while the turret turns. Only definitions: Run-Joint.ps1 calls Test-JointTurretGuest with
# its guest joined. An NPC circles an armed turret and the guest records the mount's turn on every frame.

$stage = @'
CircuitLimits.Reset();
Look( new Vector3( -90, 0, 0 ), new Vector3( 0, 0, 40 ) );
// Circuit reads a surface's Forward as its normal: an unrotated one is a wall, and the turret lies on its back.
var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "kestrel.turret",
	Surface = new Transform( Vector3.Zero, Rotation.LookAt( Vector3.Up, Vector3.Forward ) ) } );
if ( made is null || !made.Ok ) return "FAILED turret: " + made?.Reason;
var turret = made.Object;
turret.Tags.Add( Mark );
Ownable.Set( turret, me );
turret.Enabled = true;
if ( !turret.Network.Active ) turret.NetworkSpawn( true, null );
var inventory = player.GetComponent<PlayerInventory>();
if ( !inventory.Weapons.Any( x => x.GameObject.Name.ToLower().Contains( "m4a1" ) ) && !inventory.Pickup( "weapons/m4a1/m4a1.prefab", false ) ) return "FAILED no gun";
inventory.SwitchWeapon( inventory.Weapons.First( x => x.GameObject.Name.ToLower().Contains( "m4a1" ) ) );
player.Health = 100000;
return "ok";
'@
# A call aims or presses Use, never both: the eye moves on the frame after it is aimed.
$use = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
if ( turret.Armed ) return "armed";
var eye = player.EyeTransform;
var sight = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 128f ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
if ( sight.StartedSolid || !sight.Hit || sight.GameObject?.Root != turret.GameObject )
{
	Look( new Vector3( -90, 0, 0 ), turret.GameObject.GetBounds().Center );
	var names = sight.Hit ? sight.GameObject?.Root.Name + " at " + sight.Distance : "nothing";
	return "aiming: eye " + eye.Position + ", turret " + turret.GameObject.WorldPosition + ", sees " + names + (sight.StartedSolid ? " from inside something" : "");
}
turret.Operate( false, false );
if ( turret.Armed ) return "armed";
var held = player.GetComponent<PlayerInventory>().ActiveWeapon;
return ( turret.Gun.IsValid() ? "mounted" : "nothing mounted" ) + ", holding " + ( held.IsValid() ? held.GameObject.Name : "nothing" ) + ", status " + turret.Status + ", health " + turret.Health;
'@
# The NPC circles by itself until it is cleared, so the guest can record meanwhile.
$circle = @'
var npc = GameObject.GetPrefab( "entities/sents/npc/combat_npc.prefab" ).Clone();
npc.Name = "joint_target";
npc.Tags.Add( "workshop_picture" );
var time = 0f;
Vector3 Place() => Rotation.FromYaw( -90f + 12f * time ) * Vector3.Forward * 900f;
npc.WorldPosition = Place();
npc.NetworkSpawn();
var brain = npc.GetComponentsInChildren<Component>( true ).First( x => x.GetType().Name == "CombatNpc" );
// The host's own turn, to tell a stall in the guest's view from the turret stopping.
var rows = new List<string> { "seconds,pan,locked,sight" };
Action step = () =>
{
	if ( !npc.IsValid() ) return;
	var turret = Game.ActiveScene.GetAllComponents<Component>().FirstOrDefault( x => x.GetType().Name == "KestrelTurret" );
	if ( turret is not null && rows.Count <= 600 )
	{
		var mount = turret.GameObject.Children.First( x => x.Name == "Yaw" ).Children.First( x => x.Name == "Cradle" ).Children.First( x => x.Name == "Mount" );
		var gun = turret.GetType().GetProperty( "Gun" ).GetValue( turret ) as Component;
		var aim = (Vector3)brain.GetType().GetProperty( "EyePosition" ).GetValue( brain ) - Vector3.Up * 10f;
		var ray = Game.ActiveScene.Trace.Ray( mount.WorldPosition, aim ).WithoutTags( "projectile" ).IgnoreGameObjectHierarchy( turret.GameObject );
		if ( gun is not null ) ray = ray.IgnoreGameObjectHierarchy( gun.GameObject );
		var hit = ray.Run();
		var sight = !hit.Hit ? "nothing" : hit.GameObject?.Root == npc ? "target" : hit.GameObject?.Root.Name;
		rows.Add( FormattableString.Invariant( $"{time:0.00},{(float)turret.GetType().GetProperty( "Pan" ).GetValue( turret ):0.###},{((bool)turret.GetType().GetProperty( "Tracking" ).GetValue( turret ) ? 1 : 0)},{sight}" ) );
		if ( rows.Count % 25 == 0 ) System.IO.File.WriteAllLines( @"__OUT__/host-turn.csv", rows );
	}
	time += Time.Delta;
	npc.WorldPosition = Place();
	brain.GetType().GetProperty( "Health" )?.SetValue( brain, Convert.ChangeType( 1000000f, brain.GetType().GetProperty( "Health" ).PropertyType ) );
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 900, step, "joint", "circle" );
return new { text = "ok" };
'@
$watch = @'
Component Find() => Game.ActiveScene.GetAllComponents<Component>().FirstOrDefault( x => x.GetType().Name == "KestrelTurret" );
bool Locked() => Find() is { } found && (bool)found.GetType().GetProperty( "Tracking" ).GetValue( found );
for ( var i = 0; i < 100 && !Locked(); i++ ) await Task.Delay( 50, cancellationToken );
var swivel = Find()?.GameObject.Children.FirstOrDefault( x => x.Name == "Yaw" );
if ( swivel is null || !Locked() ) return new { frames = 0, worst = 0f, bad = 0, windows = 0, problem = "The guest has no turret locked on the target." };
// The first turn onto the target is the host test's business.
await Task.Delay( 700, cancellationToken );
var rows = new List<string> { "seconds,yaw,step" };
var was = swivel.LocalRotation.Yaw(); var time = 0f; var worst = 0f; var windows = 0; var bad = 0; var span = 0f; var turned = 0f;
Action step = () =>
{
	var now = swivel.LocalRotation.Yaw();
	var delta = Math.Abs( MathF.IEEERemainder( now - was, 360f ) );
	was = now; time += Time.Delta; span += Time.Delta; turned += delta;
	worst = Math.Max( worst, delta );
	rows.Add( FormattableString.Invariant( $"{time:0.###},{now:0.###},{delta:0.###}" ) );
	if ( span < 0.2f ) return;
	// The target turns 12 degrees a second.
	windows++;
	var rate = turned / span;
	if ( rate < 6f || rate > 18f ) bad++;
	span = 0f; turned = 0f;
};
using ( var hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.FinishUpdate, 1000, step, "joint", "watch" ) )
{
	var until = RealTime.Now + 3;
	while ( RealTime.Now < until ) await Task.Delay( 50, cancellationToken );
}
System.IO.File.WriteAllLines( @"__OUT__/guest-turn.csv", rows );
return new { frames = rows.Count - 1, worst, bad, windows, problem = "" };
'@
function Test-JointTurretGuest {
	$clock = [Diagnostics.Stopwatch]::StartNew()
	# An earlier case leaves the guest standing on the origin, where the turret goes: Use would hit the guest.
	Invoke-Script $script:GuestGame 'Player.FindLocalPlayer().WorldPosition = new Vector3( -300, 400, 0 ); return "";' | Out-Null
	Wait-State -What 'the guest out of the way, as the host sees it' { ( Invoke-Script $script:HostGame 'var me = Player.FindLocalPlayer(); return Game.ActiveScene.GetAllComponents<Player>().Where( x => x != me ).All( x => x.WorldPosition.WithZ( 0 ).Length > 300f ).ToString();' ) -eq 'True' }
	Invoke-HostStage $stage | Out-Null
	$seenUse = @{ got = '' }
	try { Wait-State -What 'the turret armed by Use' { $seenUse.got = Invoke-HostStage $use; $seenUse.got -eq 'armed' } }
	catch { throw "$( $_.Exception.Message ); the last try: $( $seenUse.got )" }
	Invoke-Code $script:HostGame $circle @{ OUT = $script:PictureFolder.Replace( '\', '/' ) } | Out-Null
	$seen = Invoke-Code $script:GuestGame $watch @{ OUT = $script:PictureFolder.Replace( '\', '/' ) }
	if ( $seen.problem ) { throw $seen.problem }
	Say "NOTE | guest | $( $seen.frames ) frames; largest step in one frame $( $seen.worst ) degrees"
	Judge 'guest' "the guest sees it turn steadily ($( $seen.bad ) of $( $seen.windows ) fifths of a second off the target's pace)" ( $seen.windows -gt 0 -and $seen.bad -eq 0 )
	Judge 'guest' "the guest sees no snap (largest step $( $seen.worst ) degrees)" ( $seen.worst -le 1.5 )
	Say ( "TIME | guest | {0:0.0} s" -f $clock.Elapsed.TotalSeconds )
}
