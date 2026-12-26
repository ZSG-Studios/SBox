<#
.SYNOPSIS
A turret mount with a gun is moved by the real Physgun onto a frozen and a loose build, then the build moves.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. Run once with the mount placed from
Circuit's parts list and once with the plain mount (its prefab, not a Circuit part; the Circuit addon stays loaded).
Results and pictures go to Exports/Joint/mount.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
. "$root\tools\Workshop\Pictures.ps1"
. "$PSScriptRoot\Guest.ps1"
. "$PSScriptRoot\Hands.ps1"
$script:PictureFolder = Join-Path $root 'Exports\Joint\mount'
$script:Lines = [Collections.Generic.List[string]]::new()
function Judge( [string] $Phase, [string] $What, [bool] $Ok ) {
	if ( $Ok ) { Say "PASS | $Phase | $What" } else { Say "FAIL | $Phase | $What"; $script:Failed.Add( "$Phase`: $What" ) }
}

# A deck with its top at 20, the mount on the floor beside it, and a rifle in the player's hands.
$build = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var deck = Box( "jt_deck", new Vector3( 220, 80, 14 ), new Vector3( 160, 200, 12 ), Color.White );
if ( __LOOSE__ ) { var free = deck.GetComponent<Rigidbody>(); free.Gravity = false; free.MotionEnabled = true; }
var at = new Vector3( 20, 0, 0 ) + Rotation.FromYaw( -45 ) * new Vector3( 150, 0, 0 );
GameObject turret;
if ( __CIRCUIT__ )
{
	CircuitLimits.Reset();
	var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "kestrel.turret", Surface = new Transform( at, Rotation.Identity ) } );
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

$mount = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
Look( turret.WorldPosition + new Vector3( -60, 0, 0 ), turret.GameObject.GetBounds().Center );
turret.Operate( false, false );
return turret.Gun.IsValid() ? "mounted" : "nothing";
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
return $"{local.x:0.0};{local.y:0.0};{local.z:0.0};{(joint?.Body is { } on ? on.Root.Name : "")};{(body is { MotionEnabled: true } ? 1 : 0)};{gun:0.0};{aim.x:0.0};{aim.y:0.0};{aim.z:0.0};{go.WorldRotation.Up.z:0.00}";
'@

# The deck is freed if it was frozen and flown for two seconds; the furthest the mount strays on it.
$move = @'
var scene = Game.ActiveScene;
var turret = scene.GetAllComponents<KestrelTurret>().First().GameObject;
var deck = scene.GetAllObjects( false ).First( x => x.Name == "jt_deck" );
var was = deck.WorldTransform.PointToLocal( turret.WorldPosition );
var start = deck.WorldPosition;
var free = deck.GetComponent<Rigidbody>();
free.Gravity = false;
free.MotionEnabled = true;
var token = new GameObject( true, "joint_fly" );
var began = Time.NowDouble;
var worst = 0f;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	if ( Time.NowDouble - began < 2 ) { free.Velocity = new Vector3( 40, 0, 80 ); free.AngularVelocity = new Vector3( 0, 0, 0.3f ); }
	else { free.Velocity = Vector3.Zero; free.AngularVelocity = Vector3.Zero; }
	worst = MathF.Max( worst, deck.WorldTransform.PointToLocal( turret.WorldPosition ).Distance( was ) );
	if ( Time.NowDouble - began < 2.5 ) return;
	Game.Scripting.Globals.Set<string>( "joint.mount", $"{worst:0.0};{deck.WorldPosition.Distance( start ):0}" );
	token.Destroy();
};
scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "mount" );
return "";
'@

function Get-Mount {
	$f = ( Invoke-Script $script:HostGame $state ).Split( ';' )
	[pscustomobject]@{ Local = [double[]]( $f[0], $f[1], $f[2] ); On = $f[3]; Free = $f[4] -eq '1'; Gun = [double]$f[5]; Aim = [double[]]( $f[6], $f[7], $f[8] ); Up = [double]$f[9] }
}
# On the deck at yaw 30, chosen so the point the Physgun holds keeps its distance from the eye.
function Get-Target( $Aim ) {
	$flat = [math]::Sqrt( [math]::Pow( $Aim[0] - 20, 2 ) + [math]::Pow( $Aim[1], 2 ) )
	$height = $Aim[2] + 21
	$out = [math]::Sqrt( [math]::Max( 1, $flat * $flat + [math]::Pow( 64 - $Aim[2], 2 ) - [math]::Pow( 64 - $height, 2 ) ) )
	return [double[]]( ( 20 + $out * [math]::Cos( [math]::PI / 6 ) ), ( $out * [math]::Sin( [math]::PI / 6 ) ), $height )
}

$failure = $null
try {
	Invoke-PictureSession 'joint-mount' {
		$script:Lines.Clear()
		$script:HostGame = $script:HarnessEditorId
		try {
			foreach ( $circuit in $true, $false ) {
				foreach ( $loose in $false, $true ) {
					$phase = "$( if ( $circuit ) { 'Circuit' } else { 'Plain' } ) mount, $( if ( $loose ) { 'loose' } else { 'frozen' } ) build"
					$short = "$( if ( $circuit ) { 'circuit' } else { 'plain' } )-$( if ( $loose ) { 'loose' } else { 'frozen' } )"
					try {
						Invoke-HostStage $build.Replace( '__CIRCUIT__', "$circuit".ToLower() ).Replace( '__LOOSE__', "$loose".ToLower() ) | Out-Null
						Start-Sleep -Seconds 3
						$got = Invoke-HostStage $mount
						if ( $got -ne 'mounted' ) { throw "the gun was not mounted ($got)" }
						Start-Sleep -Seconds 1
						$was = Get-Mount
						Use-Hands 'drag' $was.Aim ( Get-Target $was.Aim )
						Start-Sleep -Seconds 1
						$put = Get-Mount
						Judge $phase "the mount with its gun is welded to the build where it is let go (on '$( $put.On )', deck place $( $put.Local -join ' ' ), upright $( $put.Up ))" ( $put.On -eq 'jt_deck' )
						Judge $phase "the gun stays on the mount (gun from mount $( $was.Gun ) before, $( $put.Gun ) after)" ( $put.Gun -ge 0 -and [math]::Abs( $put.Gun - $was.Gun ) -lt 8 )
						Save-Picture "mount-$short-put"
						Invoke-Script $script:HostGame $move | Out-Null
						Start-Sleep -Seconds 4
						$worst, $travel = ( Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "joint.mount", "999;0" );' ).Split( ';' )
						$after = Get-Mount
						Judge $phase "the mount moves with the build (deck travelled $travel, mount strayed $worst on it, free $( $after.Free ), gun from mount $( $after.Gun ))" (
							[double]$travel -gt 60 -and [double]$worst -lt 3 -and $after.Gun -ge 0 )
						Save-Picture "mount-$short-flown"
					}
					catch {
						$script:Failed.Add( "$phase`: $_" ); Say "FAIL | $phase | $_"
						if ( "$_" -match 'FAILED turret' ) { throw "STOPPED: the turret could not be placed: $_" }
					}
				}
			}
		}
		catch { $script:Failed.Add( "$_" ); Say "FAIL | run | $_" }
		finally { Invoke-PictureScene 'clear' | Out-Null }
	}
}
catch { $failure = "$_" }
if ( $failure ) { Say "RESULT: FAIL`n$failure" } else { Say 'RESULT: PASS' }
New-Item -ItemType Directory -Force $script:PictureFolder | Out-Null
[IO.File]::WriteAllLines( ( Join-Path $script:PictureFolder 'results.txt' ), $script:Lines )
if ( $failure ) { exit 1 }
