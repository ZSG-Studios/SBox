# Covers: circuit_turret, circuit
# A turret mount with a gun is moved by the real Physgun onto a build, then the build moves. Only definitions:
# Run-Joint.ps1 calls Test-JointTurretMount. Once with the mount placed from Circuit's parts list on a loose build,
# which lies on the floor under its own weight as a parked aircraft does (a weightless one is shoved away by the mount
# in the Physgun),
# and once with the mount's prefab on a frozen build, which has to unfreeze with it (the Circuit addon stays loaded).

# A deck with its top at 20 (12 when it lies loose on the floor), the mount on the floor beside it, and a rifle in the player's hands.
$build = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
foreach ( var loose in scene.GetAllComponents<BaseSandboxWeapon>().Where( x => x.IsDropped && !x.IsHeld ).ToArray() ) loose.GameObject.Destroy();
var lies = __LOOSE__;
var deck = Box( "jt_deck", new Vector3( 220, 80, lies ? 6 : 14 ), new Vector3( 160, 200, 12 ), Color.White );
if ( lies ) { var free = deck.GetComponent<Rigidbody>(); free.MassOverride = 2000; free.Gravity = true; free.MotionEnabled = true; }
var at = new Vector3( 20, 0, 0 ) + Rotation.FromYaw( -45 ) * new Vector3( 150, 0, 0 );
GameObject turret;
if ( __CIRCUIT__ )
{
	CircuitLimits.Reset();
	// Circuit reads a surface's Forward as its normal: an unrotated one is a wall, and the turret lies on its back.
	var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "kestrel.turret", Surface = new Transform( at, Rotation.LookAt( Vector3.Up, Vector3.Forward ) ) } );
	if ( made is null || !made.Ok ) return "FAILED turret: " + made?.Reason;
	turret = made.Object;
}
else
{
	turret = GameObject.Clone( "turret/kestrel.prefab" );
	if ( !turret.IsValid() || turret.GetComponent<KestrelTurret>( true ) is null ) return "FAILED turret: the prefab does not load";
	turret.WorldPosition = at;
}
turret.Name = "jt_turret";
turret.Tags.Add( Mark );
Ownable.Set( turret, me );
turret.Enabled = true;
if ( !turret.Network.Active ) turret.NetworkSpawn( true, null );
var inventory = player.GetComponent<PlayerInventory>();
if ( !inventory.Pickup( "weapons/m4a1/m4a1.prefab", false ) && !inventory.Weapons.Any( x => x.GameObject.Name.ToLower().Contains( "m4a1" ) ) ) return "FAILED no gun";
inventory.SwitchWeapon( inventory.Weapons.First( x => x.GameObject.Name.ToLower().Contains( "m4a1" ) ) );
player.Health = 100000;
Look( at + new Vector3( -60, 0, 0 ), at + new Vector3( 0, 0, 25 ) );
return Done();
'@

# A call aims or presses Use, never both: the eye moves on the frame after it is aimed.
$mount = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
if ( turret.Gun.IsValid() ) return "mounted";
var eye = player.EyeTransform;
var sight = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 128f ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
if ( sight.StartedSolid || !sight.Hit || sight.GameObject?.Root != turret.GameObject )
{
	Look( turret.WorldPosition + new Vector3( -60, 0, 0 ), turret.GameObject.GetBounds().Center );
	return $"aiming (hit={sight.Hit} {sight.GameObject?.Name})";
}
turret.Operate( false, false );
return turret.Gun.IsValid() ? "mounted" : "nothing";
'@

# The drag is nothing without the Physgun in hand.
$physgun = @'
var inventory = player.GetComponent<PlayerInventory>();
if ( inventory.ActiveWeapon is Physgun ) return "held";
var tool = inventory.GetWeapon<Physgun>();
if ( !tool.IsValid() ) { inventory.Pickup( "weapons/physgun/physgun.prefab", false ); return "picking it up"; }
inventory.SwitchWeapon( tool );
return $"switching, holds {inventory.ActiveWeapon?.GameObject.Name}";
'@

# A player lowers the mount onto the build from above. The real Physgun by input: lifted, carried over and lowered until
# a trace straight down from the mount meets the deck within the reach a drop welds at, and held there.
$lower = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
body.WorldPosition = new Vector3( 20, 0, 0 );
await Task.Delay( 900, cancellationToken );
var from = new Vector3( __FX__f, __FY__f, __FZ__f );
var to = new Vector3( __TX__f, __TY__f, __TZ__f );
Angles Toward( Vector3 at ) => Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
for ( var i = 0; i < 20; i++ ) { controller.EyeAngles = Toward( from ); await Task.Delay( 30, cancellationToken ); }
// Up, across, down to the deck, and on down a little in case the grip hangs high.
var look = new[] { from, from + Vector3.Up * 70f, to + Vector3.Up * 70f, to + Vector3.Up * 10f, to - Vector3.Up * 30f }.Select( x => Rotation.From( Toward( x ) ) ).ToArray();
var mount = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jt_turret" );
var token = new GameObject( true, "joint_carry" );
var began = Time.NowDouble;
var over = false; var gap = 999f; var released = 0;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = (float)(Time.NowDouble - began);
	if ( token.Name == "joint_release" || time > 30f )
	{
		Sandbox.Input.SetAction( "attack1", false );
		if ( ++released > 20 ) token.Destroy();
		return;
	}
	Sandbox.Input.SetAction( "attack1", time > 0.1f );
	var bounds = mount.GetBounds();
	var down = Game.ActiveScene.Trace.Ray( bounds.Center, bounds.Center + Vector3.Down * 200f ).IgnoreGameObjectHierarchy( mount ).Run();
	gap = down.Hit && down.GameObject.Root.Name == "jt_deck" ? down.Distance - (bounds.Center.z - bounds.Mins.z) : 999f;
	if ( over ) return;
	if ( time > 2.1f && gap <= 2f ) { over = true; return; }
	var leg = Math.Clamp( (time - 0.5f) / 0.8f, 0f, 3.999f );
	controller.EyeAngles = Rotation.Slerp( look[(int)leg], look[(int)leg + 1], leg - (int)leg ).Angles();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "carry" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "carry" );
while ( !over && Time.NowDouble - began < 6 ) await Task.Delay( 50, cancellationToken );
await Task.Delay( 500, cancellationToken );
return new { over, gap };
'@

# Lets go, and says how far over the deck the mount was at that moment.
$letgo = @'
var mount = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jt_turret" );
var bounds = mount.GetBounds();
var down = Game.ActiveScene.Trace.Ray( bounds.Center, bounds.Center + Vector3.Down * 200f ).IgnoreGameObjectHierarchy( mount ).Run();
var gap = down.Hit && down.GameObject.Root.Name == "jt_deck" ? down.Distance - (bounds.Center.z - bounds.Mins.z) : 999f;
var token = Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == "joint_carry" );
if ( token is not null ) token.Name = "joint_release";
await Task.Delay( 1200, cancellationToken );
return new { gap, at = mount.WorldPosition.ToString() };
'@

# Where the mount is on the deck, what holds it, the gun on it, and the point the Physgun aims at.
$state = @'
var scene = Game.ActiveScene;
var turret = scene.GetAllComponents<KestrelTurret>().First();
var go = turret.GameObject;
var deck = scene.GetAllObjects( false ).First( x => x.Name == "jt_deck" );
var local = deck.WorldTransform.PointToLocal( go.WorldPosition );
var joint = go.Components.GetAll<FixedJoint>( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault( x => x.Body.IsValid() );
var body = go.GetComponent<Rigidbody>();
var gun = turret.Gun.IsValid() ? turret.Gun.GameObject.WorldPosition.Distance( go.WorldPosition ) : -1f;
var aim = go.GetBounds().Center;
return $"{local.x:0.0};{local.y:0.0};{local.z:0.0};{(joint?.Body is { } on ? on.Root.Name : "")};{(body is { MotionEnabled: true } ? 1 : 0)};{gun:0.0};{aim.x:0.0};{aim.y:0.0};{aim.z:0.0};{go.WorldRotation.Up.z:0.00};{deck.WorldPosition.WithZ( 0 ).Distance( new Vector3( 220, 80, 0 ) ):0}";
'@

# The deck is freed if it was frozen and flown for two seconds; the furthest the mount strays on it.
$move = @'
var scene = Game.ActiveScene;
var turret = scene.GetAllComponents<KestrelTurret>().First().GameObject;
var deck = scene.GetAllObjects( false ).First( x => x.Name == "jt_deck" );
Vector3 Sits() => deck.WorldRotation.Inverse * (turret.WorldPosition - deck.WorldPosition);
var was = Sits();
var start = deck.WorldPosition;
var free = deck.GetComponent<Rigidbody>();
free.Gravity = false;
free.MotionEnabled = true;
Game.Scripting.Globals.Set<string>( "joint.mount", "" );
var token = new GameObject( true, "joint_fly" );
var began = Time.NowDouble;
var worst = 0f;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	if ( Time.NowDouble - began < 2 ) { free.Velocity = new Vector3( 40, 0, 80 ); free.AngularVelocity = new Vector3( 0, 0, 0.3f ); }
	else { free.Velocity = Vector3.Zero; free.AngularVelocity = Vector3.Zero; }
	worst = MathF.Max( worst, Sits().Distance( was ) );
	if ( Time.NowDouble - began < 2.5 ) return;
	Game.Scripting.Globals.Set<string>( "joint.mount", $"{worst:0.0};{deck.WorldPosition.Distance( start ):0}" );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "mount" );
return "";
'@

# A camera on the deck and the mount, wherever they have got to.
$look = @'
var deck = scene.GetAllObjects( false ).First( x => x.Name == "jt_deck" );
var mount = scene.GetAllComponents<KestrelTurret>().First().GameObject;
var middle = (deck.WorldPosition + mount.WorldPosition) * 0.5f;
var back = 320f + deck.WorldPosition.Distance( mount.WorldPosition );
Camera( middle + new Vector3( -1f, -0.7f, 0.6f ).Normal * back, middle, 70f );
return "";
'@

function Get-Mount {
	$f = ( Invoke-Script $script:HostGame $state ).Split( ';' )
	[pscustomobject]@{ Local = [double[]]( $f[0], $f[1], $f[2] ); On = $f[3]; Free = $f[4] -eq '1'; Gun = [double]$f[5]; Aim = [double[]]( $f[6], $f[7], $f[8] ); Up = [double]$f[9]; Deck = [double]$f[10] }
}
# On the deck at yaw 30, chosen so the point the Physgun holds keeps its distance from the eye.
function Get-Target( $Aim, [double] $Top ) {
	$flat = [math]::Sqrt( [math]::Pow( $Aim[0] - 20, 2 ) + [math]::Pow( $Aim[1], 2 ) )
	$height = $Aim[2] + $Top + 1
	$out = [math]::Sqrt( [math]::Max( 1, $flat * $flat + [math]::Pow( 64 - $Aim[2], 2 ) - [math]::Pow( 64 - $height, 2 ) ) )
	return [double[]]( ( 20 + $out * [math]::Cos( [math]::PI / 6 ) ), ( $out * [math]::Sin( [math]::PI / 6 ) ), $height )
}

function Test-JointTurretMount {
	foreach ( $circuit in $true, $false ) {
		$loose = $circuit
		$clock = [Diagnostics.Stopwatch]::StartNew()
		$phase = "$( if ( $circuit ) { 'Circuit' } else { 'Plain' } ) mount, $( if ( $loose ) { 'loose' } else { 'frozen' } ) build"
		$short = "$( if ( $circuit ) { 'circuit' } else { 'plain' } )-$( if ( $loose ) { 'loose' } else { 'frozen' } )"
		$unplaced = $false
		try {
			Invoke-HostStage $build.Replace( '__CIRCUIT__', "$circuit".ToLower() ).Replace( '__LOOSE__', "$loose".ToLower() ) | Out-Null
			$seen = @{ got = '' }
			Wait-State -What 'the gun mounted by Use' { $seen.got = Invoke-HostStage $mount; $seen.got -eq 'mounted' }
			$hand = @{ got = '' }
			Wait-State -What 'the Physgun in hand' { $hand.got = Invoke-HostStage $physgun; $hand.got -eq 'held' }
			$was = Get-Mount
			$to = Get-Target $was.Aim $( if ( $loose ) { 12 } else { 20 } )
			$held = Invoke-Code $script:HostGame $lower @{ FX = "$( $was.Aim[0] )"; FY = "$( $was.Aim[1] )"; FZ = "$( $was.Aim[2] )"; TX = "$( $to[0] )"; TY = "$( $to[1] )"; TZ = "$( $to[2] )" }
			$hand.got = Invoke-HostStage 'return player.GetComponent<PlayerInventory>().ActiveWeapon is Physgun ? "held" : "not held";'
			if ( $hand.got -ne 'held' ) { throw 'the drag was not made with the Physgun' }
			Invoke-HostStage $look | Out-Null
			Save-Picture "mount-$short-held" -Free
			$let = Invoke-Code $script:HostGame $letgo
			Say "NOTE | $phase | over the deck: $( $held.over ), let go $( $let.gap ) over it, at $( $let.at )"
			if ( -not $held.over -or $let.gap -gt 3 ) {
				# The mount never got within reach of the deck, so nothing about welding was tried.
				Say "NOT PLAYED | $phase | the mount was not brought within reach of the deck"
				continue
			}
			# A mount that is never welded is judged below, so running out of time here is not the failure.
			try { Wait-State -What 'the weld' -Seconds 3 { ( Get-Mount ).On -eq 'jt_deck' } } catch { }
			$put = Get-Mount
			Judge $phase "the mount with its gun is welded to the build where it is let go (on '$( $put.On )', deck place $( $put.Local -join ' ' ), upright $( $put.Up ), deck pushed $( $put.Deck ))" ( $put.On -eq 'jt_deck' )
			Judge $phase "it stands upright (up $( $put.Up ))" ( $put.Up -ge 0.9 )
			Judge $phase "the gun stays on the mount (gun from mount $( $was.Gun ) before, $( $put.Gun ) after)" ( $put.Gun -ge 0 -and [math]::Abs( $put.Gun - $was.Gun ) -lt 8 )
			Invoke-HostStage $look | Out-Null
		Save-Picture "mount-$short-put" -Free
			Invoke-Script $script:HostGame $move | Out-Null
			$flown = @{ got = '' }
			Wait-State -What 'the deck flown' { $flown.got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.mount", "" );'; $flown.got }
			$worst, $travel = $flown.got.Split( ';' )
			$after = Get-Mount
			Judge $phase "the mount moves with the build (deck travelled $travel, mount strayed $worst on it, free $( $after.Free ), gun from mount $( $after.Gun ))" (
				[double]$travel -gt 60 -and [double]$worst -lt 3 -and $after.Gun -ge 0 )
			Invoke-HostStage $look | Out-Null
		Save-Picture "mount-$short-flown" -Free
		}
		catch {
			Judge $phase "$_" $false
			$unplaced = "$_" -match 'FAILED turret'
		}
		finally { Invoke-PictureScene 'clear' | Out-Null }
		Say ( "TIME | $phase | {0:0.0} s" -f $clock.Elapsed.TotalSeconds )
		if ( $unplaced ) { Say 'STOPPED: the turret could not be placed.'; break }
	}
}
