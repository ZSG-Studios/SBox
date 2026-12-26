<#
.SYNOPSIS
The two turret checks that need a second player: what the guest sees while it turns, and how fast a player the
filter blocks is dropped.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box with the turret linked, stopped and saved. Hosts privately and
joins one guest. First an NPC circles an armed turret and the guest records the mount's turn on every frame. Then the
NPC goes, a Player Filter wired to the turret admits the guest until the turret locks on them, and blocks them.
Results go to Exports/Joint/turret-guest.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
. "$root\tools\Workshop\Pictures.ps1"
. "$PSScriptRoot\Guest.ps1"
$script:PictureFolder = Join-Path $root 'Exports\Joint\turret-guest'
$script:Lines = [Collections.Generic.List[string]]::new()
function Judge( [string] $What, [bool] $Ok ) {
	if ( $Ok ) { Say "PASS | $What" } else { Say "FAIL | $What"; $script:Failed.Add( $What ) }
}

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
if ( !inventory.Pickup( "weapons/m4a1/m4a1.prefab", false ) ) return "FAILED no gun";
inventory.SwitchWeapon( inventory.Weapons.First( x => x.GameObject.Name.ToLower().Contains( "m4a1" ) ) );
player.Health = 100000;
var guest = Connection.All.First( x => !x.IsHost );
var other = Player.FindForConnection( guest );
other.Health = 100000;
return "ok";
'@

$use = @'
var turret = Game.ActiveScene.GetAllComponents<KestrelTurret>().First();
Look( new Vector3( -90, 0, 0 ), turret.GameObject.GetBounds().Center );
turret.Operate( false, false );
return turret.Gun.IsValid() ? (turret.Armed ? "armed" : "mounted") : "nothing";
'@

# Where the guest stands, well clear of the NPC's circle, looking at the turret.
$stand = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
body.WorldPosition = new Vector3( __X__, __Y__, 0 );
await Task.Delay( 800, cancellationToken );
body.GetComponent<PlayerController>().EyeAngles = Rotation.LookAt( new Vector3( 0, 0, 50 ) - Game.ActiveScene.Camera.WorldPosition ).Angles();
return new { text = "ok" };
'@

# The NPC circles by itself until its token goes, so the guest can record meanwhile.
$circle = @'
var npc = GameObject.GetPrefab( "entities/sents/npc/combat_npc.prefab" ).Clone();
npc.Name = "joint_target";
npc.Tags.Add( "workshop_picture" );
var time = 0f;
Vector3 Place() => Rotation.FromYaw( -90f + 12f * time ) * Vector3.Forward * 900f;
npc.WorldPosition = Place();
npc.NetworkSpawn();
var brain = npc.GetComponentsInChildren<Component>( true ).First( x => x.GetType().Name == "CombatNpc" );
Action step = () =>
{
	if ( !npc.IsValid() ) return;
	time += Time.Delta;
	npc.WorldPosition = Place();
	brain.GetType().GetProperty( "Health" )?.SetValue( brain, Convert.ChangeType( 1000000f, brain.GetType().GetProperty( "Health" ).PropertyType ) );
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 900, step, "joint", "circle" );
return new { text = "ok" };
'@

$watch = @'
var turret = Game.ActiveScene.GetAllComponents<Component>().FirstOrDefault( x => x.GetType().Name == "KestrelTurret" );
var swivel = turret?.GameObject.Children.FirstOrDefault( x => x.Name == "Yaw" );
if ( swivel is null ) return new { frames = 0, worst = 0f, bad = 0, windows = 0, problem = "The guest has no turret." };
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
	var until = RealTime.Now + 6;
	while ( RealTime.Now < until ) await Task.Delay( 50, cancellationToken );
}
System.IO.File.WriteAllLines( @"__OUT__/guest-turn.csv", rows );
return new { frames = rows.Count - 1, worst, bad, windows, problem = "" };
'@

# A filter wired to the turret, and the NPC gone.
$filtered = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.Name == "joint_target" ).ToArray() ) old.DestroyImmediate();
var turret = scene.GetAllComponents<KestrelTurret>().First();
var filter = Part( "gate.player_filter", "Joint filter", new Vector3( 40, 200, 40 ), new Vector3( -1, 0, 0 ) ) as CircuitPlayerFilterGate;
var aim = turret.GameObject.GetComponentInChildren<CircuitComponent>();
if ( filter is null || aim is null ) return "FAILED no filter or no Circuit part";
var guest = Connection.All.First( x => !x.IsHost );
filter.Players = "+" + guest.SteamId;
filter.Who = CircuitFilterRule.ListedPlayers;
filter.RunEvaluate();
Wire( filter, "Filter", aim, "Filter" );
return Done();
'@

$block = @'
var turret = Game.ActiveScene.GetAllComponents<Component>().First( x => x.GetType().Name == "KestrelTurret" );
bool Locked() => (bool)turret.GetType().GetProperty( "Tracking" ).GetValue( turret );
for ( var i = 0; i < 100 && !Locked(); i++ ) await Task.Delay( 50, cancellationToken );
if ( !Locked() ) return new { ticks = -1, problem = "The turret never locked on the guest." };
var ticks = 0; var dropped = -1;
Action step = () => { ticks++; if ( dropped < 0 && !Locked() ) dropped = ticks; };
using ( var hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 1000, step, "joint", "block" ) )
{
	Game.Scripting.Run<string>( "var f = Game.ActiveScene.GetAllComponents<CircuitPlayerFilterGate>().First(); f.Who = CircuitFilterRule.EveryoneExceptListed; f.RunEvaluate(); return \"\";" );
	var until = RealTime.Now + 3;
	while ( RealTime.Now < until && dropped < 0 ) await Task.Delay( 20, cancellationToken );
}
return new { ticks = dropped, problem = "" };
'@

$failure = $null
try {
	Invoke-PictureSession 'joint-turret-guest' {
		$script:Lines.Clear()
		try {
			Start-JointGuest
			Invoke-HostStage $stage | Out-Null
			Start-Sleep -Seconds 2
			foreach ( $want in 'mounted', 'armed' ) { Invoke-HostStage $use | Out-Null; Start-Sleep -Milliseconds 350 }
			Invoke-Code $script:GuestGame $stand @{ X = '-200'; Y = '150' } | Out-Null
			Invoke-Code $script:HostGame $circle | Out-Null
			Start-Sleep -Seconds 3
			$seen = Invoke-Code $script:GuestGame $watch @{ OUT = $script:PictureFolder.Replace( '\', '/' ) }
			if ( $seen.problem ) { throw $seen.problem }
			Say "NOTE | the guest saw $( $seen.frames ) frames; largest step in one frame $( $seen.worst ) degrees"
			Judge "the guest sees it turn steadily ($( $seen.bad ) of $( $seen.windows ) fifths of a second off the target's pace)" ( $seen.windows -gt 0 -and $seen.bad -eq 0 )
			Judge "the guest sees no snap (largest step $( $seen.worst ) degrees)" ( $seen.worst -le 1.5 )

			Invoke-HostStage $filtered | Out-Null
			Invoke-Code $script:GuestGame $stand @{ X = '600'; Y = '150' } | Out-Null
			$result = Invoke-Code $script:HostGame $block
			if ( $result.problem ) { throw $result.problem }
			Judge "a player the filter blocks is dropped at once ($( $result.ticks ) ticks)" ( $result.ticks -ge 0 -and $result.ticks -le 3 )
		}
		catch { $script:Failed.Add( "$_" ); Say "FAIL | run | $_" }
		finally {
			Stop-JointGuest
			Invoke-PictureScene 'clear' | Out-Null
		}
	}
}
catch { $failure = "$_" }
if ( $failure ) { Say "RESULT: FAIL`n$failure" } else { Say 'RESULT: PASS' }
New-Item -ItemType Directory -Force $script:PictureFolder | Out-Null
[IO.File]::WriteAllLines( ( Join-Path $script:PictureFolder 'results.txt' ), $script:Lines )
if ( $failure -match 'FAILED turret' ) { exit 3 }
if ( $failure ) { exit 1 }
