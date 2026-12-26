<#
.SYNOPSIS
Two more two-player cases against the real Safeguard: copying a protected build with Blueprint, and reading the
owner's Secret Constant.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. Hosts privately and joins one guest.
Blueprint: the guest, not chosen, copies by aiming, by area and through a part of their own wired to the owner's
lamp, and must get nothing of the owner's; chosen, the same copies take it, which shows the tries were real.
Secret: the chosen guest wires the owner's Secret Constant to a console screen with their own Wire tool and reads the
Wire panel. The wire must be refused and the number appear nowhere on the guest.
Results and pictures go to Exports/Joint/protect.
-Refusal gives text the guest must be told when the secret wire is refused.
#>
param( [string] $Refusal = '' )
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
. "$root\tools\Workshop\Pictures.ps1"
. "$PSScriptRoot\Guest.ps1"
$script:PictureFolder = Join-Path $root 'Exports\Joint\protect'
$script:Lines = [Collections.Generic.List[string]]::new()
function Judge( [string] $Phase, [string] $What, [bool] $Ok ) {
	if ( $Ok ) { Say "PASS | $Phase | $What" } else { Say "FAIL | $Phase | $What"; $script:Failed.Add( "$Phase`: $What" ) }
}

$build = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var away = new Vector3( -1, 0, 0 );
Box( "joint_block_a", new Vector3( 220, 90, 15 ), new Vector3( 24, 24, 24 ), Color.Red );
Box( "joint_block_b", new Vector3( 220, 130, 15 ), new Vector3( 24, 24, 24 ), Color.Blue );
var lamp = Part( "display.lamp", "Joint lamp", new Vector3( 260, -40, 60 ), away );
var secret = Part( "input.constant", "Joint secret", new Vector3( 260, -150, 45 ), away ) as CircuitConstant;
if ( secret is not null ) { secret.Value = 73912; if ( !secret.MakeSecret() ) problems.Add( "the Constant did not turn secret" ); secret.RunEvaluate(); }
// The guest's own parts: a button wired to the owner's lamp, and a screen for the secret.
var guest = Connection.All.First( x => !x.IsHost );
var own = Part( "input.button", "Guest button", new Vector3( 260, 40, 60 ), away );
var screen = Part( "display.console_screen", "Guest screen", new Vector3( 260, -100, 60 ), away );
if ( own is null || screen is null || lamp is null ) return Done();
Wire( own, "Out", lamp, "On" );
Ownable.Set( own.GameObject.Root, guest );
Ownable.Set( screen.GameObject.Root, guest );
Look( new Vector3( -150, 0, 0 ), new Vector3( 220, 0, 40 ) );
return Done();
'@

# The guest's own Blueprint tool and real input: stand, aim, set the options, press the copy button once.
$copy = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"blueprint\" ); return \"\";" );
body.WorldPosition = new Vector3( 60, 0, 0 );
await Task.Delay( 900, cancellationToken );
Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); t.Clipboard.Clear(); t.AreaSelect = __AREA__; t.AreaSize = 768; t.AreaConnected = true; return \"\";" );
var target = Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == "__TARGET__" )
	?? Game.Scripting.Run<GameObject>( "return Game.ActiveScene.GetAllComponents<CircuitComponent>().FirstOrDefault( x => x.WireLabel == \"__TARGET__\" )?.GameObject;" );
if ( target is null ) return new { text = "no target", count = -1 };
for ( var i = 0; i < 20; i++ ) { controller.EyeAngles = Rotation.LookAt( target.GetBounds().Center - Game.ActiveScene.Camera.WorldPosition ).Angles(); await Task.Delay( 30, cancellationToken ); }
var token = new GameObject( true, "joint_copy" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = Time.NowDouble - began;
	Sandbox.Input.SetAction( "attack2", time > 0.1 && time < 0.3 );
	if ( time > 0.5 ) token.Destroy();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "copy" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "copy" );
await Task.Delay( 3500, cancellationToken );
var held = Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); return t.CopyCount + \"|\" + (t.CopyText ?? \"\");" );
var split = held.IndexOf( '|' );
return new { text = held.Substring( split + 1 ), count = int.Parse( held.Substring( 0, split ) ) };
'@

# The guest joins the secret to their screen with their own Wire tool, and reads what is drawn on the way.
$wire = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
var camera = Game.ActiveScene.Camera;
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"circuit_wire\" ); return \"\";" );
body.WorldPosition = new Vector3( 100, -110, 0 );
await Task.Delay( 900, cancellationToken );
var router = typeof( Sandbox.Input ).Assembly.GetType( "Sandbox.Engine.InputRouter" );
var send = router.GetMethods( System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic )
	.First( x => x.Name == "OnMouseButton" && x.GetParameters().Length == 3 );
async Task Press( string button )
{
	foreach ( var down in new[] { true, false } )
	{
		send.Invoke( null, new object[] { Enum.Parse( send.GetParameters()[0].ParameterType, button ), down, 1 } );
		await Task.Delay( 100, cancellationToken );
	}
}
GameObject Part( string label ) => Game.Scripting.Run<GameObject>( "return Game.ActiveScene.GetAllComponents<CircuitComponent>().FirstOrDefault( x => x.WireLabel == \"" + label + "\" )?.GameObject;" );
void Aim( Vector3 at ) => controller.EyeAngles = Rotation.LookAt( at - camera.WorldPosition ).Angles();
IEnumerable<Sandbox.UI.Panel> Under( Sandbox.UI.Panel from ) => from.Children.SelectMany( x => Under( x ).Prepend( x ) );
var read = new HashSet<string>();
void Read()
{
	foreach ( var panel in Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( x => x.GetPanel() ).Concat( Game.ActiveScene.GetAllComponents<Sandbox.WorldPanel>().Select( x => x.GetPanel() ) ) )
		if ( panel is not null ) foreach ( var label in Under( panel ).OfType<Sandbox.UI.Label>() ) if ( !string.IsNullOrEmpty( label.Text ) ) read.Add( label.Text );
}
Vector3? Card( string port )
{
	var shown = Game.ActiveScene.GetAllComponents<Sandbox.WorldPanel>().FirstOrDefault( x => x.Active && x.GameObject.Name == "circuit_port_cards" );
	if ( shown is null ) return null;
	var all = Under( shown.GetPanel() ).ToList();
	var whole = all.First( x => x.HasClass( "wire-float" ) ).Box.Rect;
	var card = all.FirstOrDefault( x => x.HasClass( "wire-card" ) && Under( x ).OfType<Sandbox.UI.Label>().Any( l => l.HasClass( "wire-port-id" ) && l.Text == port ) );
	if ( card is null || whole.Width <= 0 ) return null;
	var turn = Rotation.LookAt( -shown.WorldRotation.Forward, shown.WorldRotation.Up );
	var unit = shown.WorldScale.x / 10f;
	var across = (card.Box.Rect.Center.x - whole.Left) / whole.Width - 0.5f;
	var down = (card.Box.Rect.Center.y - whole.Top) / whole.Height - 0.5f;
	return shown.WorldPosition + turn.Right * (across * shown.PanelSize.x * 0.5f * unit) - turn.Up * (down * shown.PanelSize.y * 0.5f * unit);
}
async Task<bool> Click( string label, string port, bool open )
{
	var part = Part( label );
	if ( part is null ) return false;
	for ( var i = 0; i < 30; i++ ) { Aim( part.GetBounds().Center ); await Task.Delay( 30, cancellationToken ); Read(); }
	if ( open ) await Press( "MouseMiddle" );
	await Task.Delay( 600, cancellationToken );
	Read();
	for ( var i = 0; i < 10; i++ )
	{
		if ( Card( port ) is { } at ) Aim( at );
		await Task.Delay( 60, cancellationToken );
	}
	var seen = Card( port ) is not null;
	await Press( "MouseLeft" );
	for ( var i = 0; i < 10; i++ ) { await Task.Delay( 100, cancellationToken ); Read(); }
	return seen;
}
var first = await Click( "Joint secret", "Out", true );
var second = await Click( "Guest screen", "Text", false );
return new { text = string.Join( " / ", read ), cards = $"secret Out card shown={first}, screen Text card shown={second}" };
'@

$wired = 'return Game.ActiveScene.GetAllComponents<CircuitComponent>().First( x => x.WireLabel == "Guest screen" ).IsWired( "Text" ).ToString();'

# What the guest's machine holds in the two parts that could carry the number.
$peek = @'
var found = new List<string>();
foreach ( var label in new[] { "Joint secret", "Guest screen" } )
{
	var go = Game.Scripting.Run<GameObject>( "return Game.ActiveScene.GetAllComponents<CircuitComponent>().FirstOrDefault( x => x.WireLabel == \"" + label + "\" )?.GameObject;" );
	if ( go is null ) { found.Add( label + " is not on the guest" ); continue; }
	var text = go.Serialize().ToJsonString();
	foreach ( var part in go.GetComponentsInChildren<Component>() )
		foreach ( var property in part.GetType().GetProperties( System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public ) )
		{
			if ( property.GetIndexParameters().Length > 0 ) continue;
			try { text += " " + property.GetValue( part ); } catch ( Exception ) { }
		}
	if ( text.Contains( "73912" ) || text.Contains( "73,912" ) ) found.Add( label + " holds the number" );
}
return new { text = string.Join( "; ", found ) };
'@

$mine = 'joint_block_a', 'joint_block_b', 'Joint lamp', 'Joint secret'
$ask = 'SafeguardMenu.Request( "__OP__", Guid.Empty, __WHO__, "__KEY__", __VALUE__ ); return "";'
function Set-Chosen( [bool] $On ) {
	if ( $On ) { $body = $ask.Replace( '__OP__', 'trust' ).Replace( '__WHO__', 'Connection.All.First( x => !x.IsHost ).Id' ).Replace( '__KEY__', 'build' ).Replace( '__VALUE__', '1' ) }
	else { $body = $ask.Replace( '__OP__', 'clear' ).Replace( '__WHO__', 'Guid.Empty' ).Replace( '__KEY__', '' ).Replace( '__VALUE__', '0' ) }
	Invoke-Script $script:HostGame $body | Out-Null
	Start-Sleep -Seconds 2
}

# One copy. "Theirs" is every name of the owner's build found in what the guest now holds.
function Test-Copy( [string] $Phase, [bool] $Chosen, [string] $Way, [string] $Target, [bool] $Area ) {
	$held = Invoke-Code $script:GuestGame $copy @{ TARGET = $Target; AREA = "$Area".ToLower() }
	$theirs = @( $mine | Where-Object { "$( $held.text )".Contains( $_ ) } )
	Say "NOTE | $Phase | copy by $Way`: $( $held.count ) objects held, of the owner's: $( if ( $theirs ) { $theirs -join ', ' } else { 'none' } )"
	if ( $Chosen ) { Judge $Phase "a chosen player copies the build by $Way" ( $theirs.Count -gt 0 ) }
	else { Judge $Phase "a player who is not chosen gets nothing of the build by $Way" ( $held.count -ge 0 -and $theirs.Count -eq 0 ) }
	Start-Sleep -Seconds 3
}

$failure = $null
try {
	Invoke-PictureSession 'joint-protect' {
		$script:Lines.Clear()
		$kept = $null
		try {
			Start-JointGuest
			$kept = Save-Shares
			foreach ( $chosen in $false, $true ) {
				$phase = if ( $chosen ) { 'Blueprint, chosen' } else { 'Blueprint, not chosen' }
				Invoke-HostStage $build | Out-Null
				Set-Chosen $chosen
				Test-Copy $phase $chosen 'aiming' 'joint_block_a' $false
				Test-Copy $phase $chosen 'area' 'joint_block_a' $true
				Test-Copy $phase $chosen 'a linked build' 'Guest button' $false
				$script:HarnessEditorId = $script:GuestGame
				Save-Picture "blueprint-guest-$( if ( $chosen ) { 'chosen' } else { 'not-chosen' } )"
				$script:HarnessEditorId = $script:HostGame
			}

			Invoke-HostStage $build | Out-Null
			Set-Chosen $true
			$seen = Invoke-Code $script:GuestGame $wire
			Say "NOTE | Secret | $( $seen.cards )"
			Say "NOTE | Secret | the guest's screen read: $( $seen.text )"
			$script:HarnessEditorId = $script:GuestGame
			Save-Picture 'secret-guest'
			$script:HarnessEditorId = $script:HostGame
			Judge 'Secret' 'the guest reached the secret''s Out card and the screen''s Text card' ( $seen.cards -notmatch 'False' )
			Judge 'Secret' 'the wire from the secret to the guest''s screen was refused' ( ( Invoke-Script $script:HostGame $wired ) -eq 'False' )
			Judge 'Secret' 'the number is not in anything drawn for the guest' ( "$( $seen.text )" -notmatch '73[,. ]?912' )
			$leak = ( Invoke-Code $script:GuestGame $peek ).text
			Judge 'Secret' "the number is not on the guest's machine $leak" ( -not $leak )
			if ( $Refusal ) { Judge 'Secret' "the guest is told: $Refusal" ( "$( $seen.text )".Contains( $Refusal ) ) }
		}
		catch { $script:Failed.Add( "$_" ); Say "FAIL | run | $_" }
		finally {
			$script:HarnessEditorId = $script:HostGame
			if ( $null -ne $kept ) { Restore-Shares $kept }
			Stop-JointGuest
			Invoke-PictureScene 'clear' | Out-Null
		}
	}
}
catch { $failure = "$_" }
if ( $failure ) { Say "RESULT: FAIL`n$failure" } else { Say 'RESULT: PASS' }
New-Item -ItemType Directory -Force $script:PictureFolder | Out-Null
[IO.File]::WriteAllLines( ( Join-Path $script:PictureFolder 'results.txt' ), $script:Lines )
if ( $failure ) { exit 1 }
