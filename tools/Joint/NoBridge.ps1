# Covers: safeguard, circuit, blueprint, stack, align, sign, surface
# Sharing and protection as Workshop players have them: the Play project's bridge (BuildkitSafeguardBridge) is taken out,
# so only what Safeguard itself refuses is refused. The guest tries every tool on the host's things when not chosen,
# chosen (which shows each try is real) and not chosen again.
# Only definitions: Run-Joint.ps1 calls Test-JointNoBridgeGuest.

# The other files' scripts, taken under names of their own: they share variable names.
. "$PSScriptRoot\Sharing.ps1"
$nbWire = $wire
. "$PSScriptRoot\Protect.ps1"
$nbCopy = $copy
. "$PSScriptRoot\Riders.ps1"

# The rules in place are kept in the script globals and a later script puts them back: a hook's closure goes stale when
# input or code changes during the case. The passive rule has no getter, so it is overridden instead of replaced.
$nbOut = @'
var circuit = CircuitBuildGuard.Rule(); var blueprint = BlueprintBuildGuard.Rule(); var stack = StackBuildGuard.Rule();
var align = AlignBuildGuard.Rule(); var sign = SignBuildGuard.Rule(); var surface = SurfaceBuildGuard.Rule();
if ( circuit is null || blueprint is null || stack is null || align is null || sign is null || surface is null ) return "the bridge was not in to begin with";
Game.Scripting.Globals.Set( "bare.circuit", circuit );
Game.Scripting.Globals.Set( "bare.blueprint", blueprint );
Game.Scripting.Globals.Set( "bare.stack", stack );
Game.Scripting.Globals.Set( "bare.align", align );
Game.Scripting.Globals.Set( "bare.sign", sign );
Game.Scripting.Globals.Set( "bare.surface", surface );
CircuitServerAdapter.InstallPassive( x => false );
CircuitBuildGuard.Use( null );
BlueprintBuildGuard.Use( null );
StackBuildGuard.Use( null );
AlignBuildGuard.Use( null );
SignBuildGuard.Use( null );
SurfaceBuildGuard.Use( null );
return (CircuitBuildGuard.Rule() is null && BlueprintBuildGuard.Rule() is null && StackBuildGuard.Rule() is null && AlignBuildGuard.Rule() is null && SignBuildGuard.Rule() is null && SurfaceBuildGuard.Rule() is null).ToString();
'@
$nbBack = @'
CircuitServerAdapter.InstallPassive( null );
CircuitBuildGuard.Use( Game.Scripting.Globals.Get<CircuitBuildRule>( "bare.circuit", null ) );
BlueprintBuildGuard.Use( Game.Scripting.Globals.Get<BlueprintBuildRule>( "bare.blueprint", null ) );
StackBuildGuard.Use( Game.Scripting.Globals.Get<StackBuildRule>( "bare.stack", null ) );
AlignBuildGuard.Use( Game.Scripting.Globals.Get<AlignBuildRule>( "bare.align", null ) );
SignBuildGuard.Use( Game.Scripting.Globals.Get<SignBuildRule>( "bare.sign", null ) );
SurfaceBuildGuard.Use( Game.Scripting.Globals.Get<SurfaceBuildRule>( "bare.surface", null ) );
return "";
'@
$nbIn = 'return (CircuitBuildGuard.Rule() is not null && BlueprintBuildGuard.Rule() is not null && StackBuildGuard.Rule() is not null && AlignBuildGuard.Rule() is not null && SignBuildGuard.Rule() is not null && SurfaceBuildGuard.Rule() is not null).ToString();'

# The host's things, frozen so that only a tool can change them.
$nbBuild = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && (x.Tags.Has( Mark ) || x.GetComponent<Rigidbody>() is not null && x.GetComponent<Player>() is null) ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var away = new Vector3( -1, 0, 0 );
Box( "joint_block_a", new Vector3( 220, 90, 15 ), new Vector3( 24, 24, 24 ), Color.Red );
Box( "joint_block_b", new Vector3( 220, -90, 15 ), new Vector3( 24, 24, 24 ), Color.Blue );
Part( "input.button", "Joint button", new Vector3( 260, 40, 60 ), away );
Part( "display.lamp", "Joint lamp", new Vector3( 260, -40, 60 ), away );
foreach ( var name in new[] { "joint_block_a", "joint_block_b" } )
{
	var body = scene.GetAllObjects( false ).First( x => x.Name == name ).GetComponent<Rigidbody>();
	body.MotionEnabled = false;
}
Look( new Vector3( -150, 0, 0 ), new Vector3( 220, 0, 40 ) );
return Done();
'@

# Everything built that is not a player's body: what a tool changed, added or took away shows here.
$nbSnap = @'
var said = new List<string>();
foreach ( var go in Game.ActiveScene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && x.GetComponent<Player>() is null && x.GetComponent<Rigidbody>() is not null ) )
	said.Add( go.Name + " " + go.Serialize().ToJsonString() );
var wired = Game.ActiveScene.GetAllComponents<CircuitComponent>().FirstOrDefault( x => x.WireLabel == "Joint lamp" )?.IsWired( "On" );
said.Sort( StringComparer.Ordinal );
return said.Count + " wired " + wired + "\n" + string.Join( "\n", said );
'@

# The guest takes a tool, sets it, looks at the target and presses one key.
$nbUse = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
await Task.Delay( 300, cancellationToken );
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); __TAKE__ return \"\";" );
body.WorldPosition = new Vector3( 60, 0, 0 );
await Task.Delay( 900, cancellationToken );
Game.Scripting.Run<string>( "__SETUP__ return \"\";" );
var target = Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == "__TARGET__" );
if ( target is null ) return new { text = "no target" };
for ( var i = 0; i < 25; i++ ) { controller.EyeAngles = Rotation.LookAt( target.WorldPosition - Game.ActiveScene.Camera.WorldPosition ).Angles(); await Task.Delay( 30, cancellationToken ); }
var camera = Game.ActiveScene.Camera;
var hit = Game.ActiveScene.Trace.Ray( camera.WorldPosition, camera.WorldPosition + camera.WorldRotation.Forward * 600 ).IgnoreGameObjectHierarchy( body ).Run();
// Named now: a tool that works may remove what it hit.
var seen = hit.Hit ? hit.GameObject.Root.Name : "nothing";
var token = new GameObject( true, "joint_bare" );
var began = Time.NowDouble;
var start = controller.EyeAngles;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = Time.NowDouble - began;
	Sandbox.Input.SetAction( "__KEY__", time < __SECONDS__ );
	controller.EyeAngles = new Angles( start.pitch, start.yaw + __TURN__ * (float)Math.Clamp( (time - 0.4) / 1.2, 0, 1 ), 0 );
	if ( time > __SECONDS__ + 0.2 ) token.Destroy();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "bare" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "bare" );
await Task.Delay( (int)(__SECONDS__ * 1000) + 1800, cancellationToken );
return new { text = seen };
'@

function Get-BareMode( [string] $Name ) { "i.SetToolMode( \`"$Name\`" );" }
$nbHeld = '(Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode() as __TYPE__)'

# Each try that changes the host's things: how the guest holds it.
$nbTries = @(
	@{ Name = 'Physgun'; Take = 'i.SwitchWeapon( i.GetWeapon<Physgun>() );'; Setup = ''; Key = 'attack1'; Seconds = '2'; Turn = '20' }
	@{ Name = 'Remover'; Take = ( Get-BareMode 'remover' ); Setup = ''; Key = 'attack1'; Seconds = '0.15'; Turn = '0' }
	@{ Name = 'Stack'; Take = ( Get-BareMode 'stack' ); Setup = "var t = $( $nbHeld.Replace( '__TYPE__', 'StackTool' ) ); t.Count = 1;"; Key = 'attack1'; Seconds = '0.15'; Turn = '0' }
	@{ Name = 'Align'; Take = ( Get-BareMode 'align' ); Setup = "var t = $( $nbHeld.Replace( '__TYPE__', 'AlignTool' ) ); t.Action = AlignActionMode.Offset; t.OffsetPosition = new Vector3( 0, 0, 30 ); t.Space = AlignSpace.World;"; Key = 'attack1'; Seconds = '0.15'; Turn = '0' }
	@{ Name = 'Sign'; Take = ( Get-BareMode 'sign' ); Setup = ''; Key = 'attack1'; Seconds = '0.15'; Turn = '0' }
	@{ Name = 'Surface'; Take = ( Get-BareMode 'surface' ); Setup = "var t = $( $nbHeld.Replace( '__TYPE__', 'SurfaceTool' ) ); t.Tint = Color.Red;"; Key = 'attack1'; Seconds = '0.15'; Turn = '0' }
)

function Reset-Bare {
	Invoke-HostStage $nbBuild | Out-Null
	Wait-State -What 'the things on the guest' { ( Invoke-Code $script:GuestGame 'return new { text = Game.ActiveScene.GetAllObjects( false ).Any( x => x.Name == "joint_block_a" ).ToString() };' ).text -eq 'True' }
	Start-Sleep -Seconds 1
}
function Judge-Bare( [string] $Round, [string] $Tool, [bool] $Through, [string] $Detail ) {
	if ( $Round -eq 'chosen' ) { Judge "No bridge, $Round" "$Tool works, so the try is real ($Detail)" $Through }
	else { Judge "No bridge, $Round" "$Tool is refused on the host's things ($Detail)" ( -not $Through ) }
}

function Test-Bare( [string] $Round ) {
	foreach ( $try in $nbTries ) {
		try {
			Reset-Bare
			$was = Invoke-Script $script:HostGame $nbSnap
			Start-Sleep -Seconds 1
			$still = Invoke-Script $script:HostGame $nbSnap
			if ( "$still" -ne "$was" ) { Judge "No bridge, $Round" "$($try.Name): the host's things were not still before the try" $false; continue }
			$aimed = ( Invoke-Code $script:GuestGame $nbUse @{ TAKE = $try.Take; SETUP = $try.Setup; TARGET = 'joint_block_a'; KEY = $try.Key; SECONDS = $try.Seconds; TURN = $try.Turn } ).text
			$now = Invoke-Script $script:HostGame $nbSnap
			Judge-Bare $Round $try.Name ( "$now" -ne "$was" ) "looked at $aimed; $( "$was".Split( "`n" )[0] ) before, $( "$now".Split( "`n" )[0] ) after"
		}
		catch { Judge "No bridge, $Round" "$($try.Name): could not be played: $_" $false }
	}
	try {
		Reset-Bare
		$said = ( Invoke-Code $script:GuestGame $nbWire ).text
		Start-Sleep -Seconds 1
		Judge-Bare $Round 'Wire' ( ( Invoke-Script $script:HostGame $nbSnap ).Split( "`n" )[0] -like '*wired True' ) $said
	}
	catch { Judge "No bridge, $Round" "Wire: could not be played: $_" $false }
	foreach ( $way in @( @( 'aiming', $false ), @( 'area', $true ) ) ) {
		try {
			Reset-Bare
			$held = Invoke-Code $script:GuestGame $nbCopy @{ TARGET = 'joint_block_a'; AREA = "$($way[1])".ToLower() }
			$theirs = @( 'joint_block_a', 'joint_block_b', 'Joint lamp', 'Joint button' | Where-Object { "$( $held.text )".Contains( $_ ) } )
			Judge-Bare $Round "Blueprint copy by $($way[0])" ( $theirs.Count -gt 0 ) "$( $held.count ) held, of the host's: $( $theirs -join ', ' )"
		}
		catch { Judge "No bridge, $Round" "Blueprint copy by $($way[0]): could not be played: $_" $false }
	}
	try {
		Reset-Bare
		Invoke-Script $script:GuestGame $script:RiderForget | Out-Null
		$aimed = ( Invoke-Code $script:GuestGame $nbUse @{ TAKE = ( Get-BareMode 'duplicator' ); SETUP = ''; TARGET = 'joint_block_a'; KEY = 'attack2'; SECONDS = '0.15'; TURN = '0' } ).text
		$part = ( Invoke-Script $script:GuestGame $script:RiderCopied ).Split( ';' )
		Judge-Bare $Round 'Duplicator copy' ( [int] $part[2] -gt 0 ) "looked at $aimed; $($part[2]) characters copied"
	}
	catch { Judge "No bridge, $Round" "Duplicator copy: could not be played: $_" $false }
}

function Test-JointNoBridgeGuest {
	try {
		$out = Invoke-Script $script:HostGame $nbOut
		if ( $out -ne 'True' ) { throw "The bridge is not out: $out" }
		Say 'NOTE | No bridge | the Play bridge is out; Safeguard alone refuses'
		Set-Chosen $false
		Test-Bare 'not chosen'
		Set-Chosen $true
		Test-Bare 'chosen'
		Set-Chosen $false
		Test-Bare 'removed again'
	}
	finally {
		Set-Chosen $false
		Invoke-Script $script:HostGame $nbBack | Out-Null
		Start-Sleep -Milliseconds 500
		Judge 'No bridge' 'the bridge is back afterwards' ( ( Invoke-Script $script:HostGame $nbIn ) -eq 'True' )
	}
}
