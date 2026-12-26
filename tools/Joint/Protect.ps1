<#
.SYNOPSIS
Two more two-player cases against the real Safeguard: copying a protected build with Blueprint, and reading the
owner's Secret Constant.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. Hosts privately and joins one guest.
Blueprint: the guest, not chosen, copies by aiming, by area and through a part of their own wired to the owner's
lamp, and must get nothing of the owner's; chosen, the same copies take it, which shows the tries were real.
Secret: the owner's Secret Constant text feeds a Join text. The chosen guest wires the Constant, and then the Join text,
to a console screen with their own Wire tool and reads the Wire panel: refused, and the text appears nowhere on the
guest. The guest's other two tries (wiring into the Join text, unplugging it) are asked of the host, and
CircuitOwnerOnlyTests runs while the guest is here. The owner is the host: one guest is all this PC runs.
Results and pictures go to Exports/Joint/protect.
-Refusal gives text the guest must be told when the secret wire is refused.
#>
param( [string] $Refusal = 'A secret value goes through here. Only its owner can wire or change this.' )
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
var join = Part( "gate.string_concat", "Joint join", new Vector3( 260, -200, 60 ), away );
if ( secret is not null ) { secret.Message = "Q0420Q"; if ( !secret.MakeSecret() ) problems.Add( "the Constant did not turn secret" ); secret.RunEvaluate(); }
Wire( secret, "Text", join, "A" );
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
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
await Task.Delay( 500, cancellationToken );
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"circuit_wire\" ); return \"\";" );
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
var first = await Click( "__FROM__", "__PORT__", true );
var second = await Click( "Guest screen", "Text", false );
return new { text = string.Join( " / ", read ), cards = $"__FROM__ __PORT__ card shown={first}, screen Text card shown={second}" };
'@

$wired = 'return Game.ActiveScene.GetAllComponents<CircuitComponent>().First( x => x.WireLabel == "Guest screen" ).IsWired( "Text" ).ToString();'

# What the guest's machine holds in the two parts that could carry the number.
$peek = @'
var found = new List<string>();
foreach ( var label in new[] { "Joint secret", "Joint join", "Guest screen" } )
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
	if ( text.Contains( "Q0420Q" ) ) found.Add( label + " holds the text" );
}
return new { text = string.Join( "; ", found ) };
'@

# What only the host can be asked directly: the guest's other tries, and what the owner still reads.
$asks = @'
var guest = Connection.All.First( x => !x.IsHost );
CircuitComponent Named( string label ) => Game.ActiveScene.GetAllComponents<CircuitComponent>().First( x => x.WireLabel == label );
var into = CircuitWiring.Link( new CircuitLinkRequest { Caller = guest, Source = Named( "Guest button" ), Output = "Out", Target = Named( "Joint join" ), Input = "B", Group = 9400 } );
var cut = CircuitWiring.Unlink( guest, Named( "Joint join" ), "A" );
return (into.Ok ? "wired" : into.Reason) + "|" + (cut ?? "cut") + "|" + Named( "Joint join" ).IsWired( "A" ) + "|" + Named( "Joint join" ).Output( "Out" ).Text;
'@
$mine = 'joint_block_a', 'joint_block_b', 'Joint lamp', 'Joint secret', 'Joint join'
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
			foreach ( $from in @( @( 'Joint secret', 'Text', 'the secret Constant' ), @( 'Joint join', 'Out', 'the Join text it feeds' ) ) ) {
				$label, $port, $name = $from
				# Past the last refusal's notice.
				Start-Sleep -Seconds 8
				$seen = Invoke-Code $script:GuestGame $wire @{ FROM = $label; PORT = $port }
				Say "NOTE | Secret | $( $seen.cards )"
				Say "NOTE | Secret | drawn for the guest: $( $seen.text )"
				$script:HarnessEditorId = $script:GuestGame
				Save-Picture "secret-guest-$( $port.ToLower() )"
				$script:HarnessEditorId = $script:HostGame
				Judge 'Secret' "the guest reached $name's card and the screen's Text card" ( $seen.cards -notmatch 'False' )
				Judge 'Secret' "the wire from $name to the guest's screen was refused" ( ( Invoke-Script $script:HostGame $wired ) -eq 'False' )
				Judge 'Secret' "the text is not in anything drawn for the guest ($name)" ( "$( $seen.text )" -notmatch 'Q0420Q' )
				Judge 'Secret' "the guest is told: $Refusal ($name)" ( "$( $seen.text )".Contains( $Refusal ) )
			}
			$leak = ( Invoke-Code $script:GuestGame $peek ).text
			Judge 'Secret' "the text is not on the guest's machine $leak" ( -not $leak )
			$into, $cut, $still, $owner = ( Invoke-Script $script:HostGame $asks ).Split( '|' )
			Judge 'Secret' "wiring into the Join text is refused ($into)" ( $into -eq 'circuit.refuse.secret_owner' )
			Judge 'Secret' "unplugging the Constant's wire is refused ($cut)" ( $cut -eq 'circuit.refuse.not_yours' -and $still -eq 'True' )
			Judge 'Secret' 'the owner still reads the text on the Join text' ( $owner -eq 'Q0420Q' )
			$tests = Invoke-Script $script:HostGame 'return CircuitOwnerOnlyTests.Run();'
			Judge 'Secret' "CircuitOwnerOnlyTests with the guest here: $tests" ( $tests -match '^prop protection (on|off): $' )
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
