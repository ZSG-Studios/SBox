# Covers: safeguard
<#
.SYNOPSIS
Proves Safeguard's "Build and wire" sharing with two players: the host owns a build, a local guest tries to move,
tool and wire it with their own tools and real input, before being chosen, while chosen, and after being removed.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. Hosts Play privately, joins one guest
window and judges every try on the host. Also: removal while the guest holds a block, sharing one build only,
Keypad sharing as before, and that a Secret Constant and a PIN never reach the guest.
Then it restarts Play twice: an unchosen guest stays refused, and the owner's remembered list keeps and forgets a
stand-in account. A chosen local guest cannot be remembered, since it has the owner's Steam account, so that one
case is listed as NOT TESTED.
Results go to Exports/Joint/sharing.
#>


# The host's build: two blocks, a spare to remove, a button and a lamp to wire, a keypad with a PIN, a secret Constant.
$build = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
Box( "joint_block_a", new Vector3( 220, 90, 15 ), new Vector3( 24, 24, 24 ), Color.Red );
Box( "joint_block_b", new Vector3( 220, -90, 15 ), new Vector3( 24, 24, 24 ), Color.Blue );
Box( "joint_spare", new Vector3( 220, 0, 15 ), new Vector3( 24, 24, 24 ), Color.Green );
var away = new Vector3( -1, 0, 0 );
Part( "input.button", "Joint button", new Vector3( 260, 40, 60 ), away );
Part( "display.lamp", "Joint lamp", new Vector3( 260, -40, 60 ), away );
var pad = Part( "input.keypad", "Joint keypad", new Vector3( 260, 150, 55 ), away ) as CircuitKeypad;
// A part spawned by hand raises no spawn event: without this Safeguard does not know whose it is.
if ( pad is not null ) SafeguardHost.For( scene ).TrackSpawn( pad.GameObject, Connection.Local );
var secret = Part( "input.constant", "Joint secret", new Vector3( 260, -150, 45 ), away ) as CircuitConstant;
// A PIN is only taken from someone within reach of the pad, and nothing says so when they are not.
if ( pad is not null ) Look( new Vector3( 180, 150, 0 ), pad.WorldPosition );
if ( pad is not null ) CircuitKeypadHost.Hooks().Submit( new CircuitKeypadRequest { Pad = pad, Caller = me, Action = CircuitKeypad.Configure, Entry = 14821 } );
if ( secret is not null ) { secret.Value = 73912; if ( !secret.MakeSecret() ) problems.Add( "the Constant did not turn secret" ); secret.RunEvaluate(); }
Look( new Vector3( -150, 0, 0 ), new Vector3( 220, 0, 40 ) );
return Done();
'@

$ask = @'
var guest = Connection.All.First( x => !x.IsHost );
var target = "__ON__".Length > 0 ? Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "__ON__" ).Id : Guid.Empty;
SafeguardMenu.Request( "__OP__", target, "__OP__" == "clear" ? Guid.Empty : guest.Id, "__KEY__", __VALUE__ );
return SafeguardMenu.State().Reply ?? "";
'@
# The host only takes a one-build share for what its owner is looking at.
$aim = @'
var target = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "__ON__" );
var player = Player.FindLocalPlayer();
player.Controller.EyeAngles = Rotation.LookAt( target.WorldPosition - player.EyeTransform.Position ).Angles();
return "";
'@
function Set-Sharing( [string] $Op, [string] $Key, [int] $Value, [string] $On = '' ) {
	if ( $On ) { Invoke-Script $script:HostGame $aim.Replace( '__ON__', $On ) | Out-Null }
	# The host takes a one-build share only once its owner's eyes are on the build: asked again until it does.
	$limit = [Diagnostics.Stopwatch]::StartNew()
	do { $reply = Invoke-Script $script:HostGame $ask.Replace( '__OP__', $Op ).Replace( '__KEY__', $Key ).Replace( '__VALUE__', "$Value" ).Replace( '__ON__', $On ) } while ( $reply -match 'result=(busy|missing)' -and $limit.Elapsed.TotalSeconds -lt 3 )
	if ( $reply -match 'result=(denied|busy|missing)' ) { throw "Safeguard refused $Op $Key $Value`: $reply" }
}

function Get-HostState {
	$text = Invoke-Script $script:HostGame @'
var all = Game.ActiveScene.GetAllObjects( false ).ToList();
var culture = System.Globalization.CultureInfo.InvariantCulture;
string At( string name ) { var go = all.FirstOrDefault( x => x.Name == name ); return go.IsValid() ? go.WorldPosition.x.ToString( "0.#", culture ) + " " + go.WorldPosition.y.ToString( "0.#", culture ) + " " + go.WorldPosition.z.ToString( "0.#", culture ) : "gone"; }
var lamp = Game.ActiveScene.GetAllComponents<CircuitComponent>().First( x => x.WireLabel == "Joint lamp" );
var pad = Game.ActiveScene.GetAllComponents<CircuitComponent>().First( x => x.WireLabel == "Joint keypad" );
return At( "joint_block_a" ) + "|" + At( "joint_block_b" ) + "|" + At( "joint_spare" ) + "|" + lamp.IsWired( "On" ) + "|" + pad.Output( "Grant" ).IsOn;
'@
	$part = $text.Split( '|' )
	return @{ A = $part[0]; B = $part[1]; Spare = $part[2]; Wired = $part[3] -eq 'True'; Grant = $part[4] -eq 'True' }
}
function Get-Moved( [string] $Before, [string] $After ) {
	if ( $After -eq 'gone' ) { return 9999 }
	$a = $Before.Split( ' ' ) | ForEach-Object { [double]::Parse( $_, [cultureinfo]::InvariantCulture ) }
	$b = $After.Split( ' ' ) | ForEach-Object { [double]::Parse( $_, [cultureinfo]::InvariantCulture ) }
	return [math]::Sqrt( [math]::Pow( $a[0] - $b[0], 2 ) + [math]::Pow( $a[1] - $b[1], 2 ) + [math]::Pow( $a[2] - $b[2], 2 ) )
}

# The guest's own hands. It stands before the build, takes a tool and, for __SECONDS__, holds or taps attack while
# turning __TURN__ degrees. Runs by itself, so the host can act in the middle of it.
$hands = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); __TAKE__ return \"\";" );
body.WorldPosition = new Vector3( 60, 0, 0 );
await Task.Delay( 700, cancellationToken );
var target = Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == "__TARGET__" );
if ( target is null ) return new { text = "no target" };
controller.EyeAngles = Rotation.LookAt( target.WorldPosition - Game.ActiveScene.Camera.WorldPosition ).Angles();
await Task.Delay( 300, cancellationToken );
controller.EyeAngles = Rotation.LookAt( target.WorldPosition - Game.ActiveScene.Camera.WorldPosition ).Angles();
await Task.Delay( 200, cancellationToken );
var token = new GameObject( true, "joint_hands" );
var began = Time.NowDouble;
var start = controller.EyeAngles;
var over = false;
Action step = () =>
{
	if ( over ) return;
	var time = Time.NowDouble - began;
	if ( !token.IsValid() || time > __SECONDS__ ) { over = true; Sandbox.Input.SetAction( "attack1", false ); if ( token.IsValid() ) token.Destroy(); return; }
	Sandbox.Input.SetAction( "attack1", true );
	controller.EyeAngles = new Angles( start.pitch, start.yaw + __TURN__ * (float)Math.Clamp( (time - 0.4) / 1.5, 0, 1 ), 0 );
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "hands" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "hands" );
return new { text = "ok" };
'@
function Start-Hands( [string] $Take, [string] $Target, [double] $Seconds, [int] $Turn ) {
	$said = ( Invoke-Code $script:GuestGame $hands @{ TAKE = $Take; TARGET = $Target; SECONDS = "$Seconds"; TURN = "$Turn" } ).text
	if ( $said -ne 'ok' ) { throw "The guest could not start: $said" }
}
$physgun = 'i.SwitchWeapon( i.GetWeapon<Physgun>() );'
$remover = 'i.SetToolMode( \"remover\" );'

# The guest joins the button to the lamp: middle click opens the button, its Out card, the lamp, its On card.
$wire = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
var camera = Game.ActiveScene.Camera;
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"circuit_wire\" ); return \"\";" );
body.WorldPosition = new Vector3( 100, 0, 0 );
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
// The card of a port on the panel as drawn.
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
	for ( var i = 0; i < 30; i++ ) { Aim( part.GetBounds().Center ); await Task.Delay( 30, cancellationToken ); }
	if ( open ) await Press( "MouseMiddle" );
	await Task.Delay( 600, cancellationToken );
	for ( var i = 0; i < 10; i++ )
	{
		if ( Card( port ) is { } at ) Aim( at );
		await Task.Delay( 60, cancellationToken );
	}
	var seen = Card( port ) is not null;
	await Press( "MouseLeft" );
	await Task.Delay( 500, cancellationToken );
	return seen;
}
var first = await Click( "Joint button", "Out", true );
var second = await Click( "Joint lamp", "On", false );
return new { text = $"button card shown={first}, lamp card shown={second}" };
'@

# What the guest's machine holds about the two secrets: everything the two parts save or show.
$peek = @'
var found = new List<string>();
foreach ( var label in new[] { "Joint secret", "Joint keypad" } )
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
	foreach ( var secret in new[] { "73912", "4821" } )
		if ( text.Contains( secret ) ) found.Add( label + " holds " + secret );
}
return new { text = string.Join( "; ", found ) };
'@

# A shared keypad opens by its OK key alone, with no PIN typed. The host checks that the player's eyes are on that key.
$enter = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var pad = Game.Scripting.Run<GameObject>( "return Game.ActiveScene.GetAllComponents<CircuitKeypad>().First().GameObject;" );
body.WorldPosition = new Vector3( pad.WorldPosition.x - 50, pad.WorldPosition.y, 0 );
await Task.Delay( 400, cancellationToken );
for ( var i = 0; i < 10; i++ )
{
	var key = Game.Scripting.Run<Vector3>( "var p = Game.ActiveScene.GetAllComponents<CircuitKeypad>().First().GameObject; return CircuitKeypadLayout.Surface( p ).PointToWorld( CircuitKeypadLayout.Centre( 11, CircuitField.Uses( p, \"keypad\" ) ) );" );
	var eye = Game.Scripting.Run<Vector3>( "return Player.FindLocalPlayer().EyeTransform.Position;" );
	body.GetComponent<PlayerController>().EyeAngles = Rotation.LookAt( key - eye ).Angles();
	await Task.Delay( 60, cancellationToken );
}
var aimed = Game.Scripting.Run<string>( "var p = Game.ActiveScene.GetAllComponents<CircuitKeypad>().First(); var key = p.AimedKey( Player.FindLocalPlayer() ); return key.ToString();" );
// Pressed once the host is already watching: the grant lasts half a second.
async Task Press()
{
	await Task.Delay( 500 );
	Game.Scripting.Run<string>( "Game.ActiveScene.GetAllComponents<CircuitKeypad>().First().Submit( CircuitKeypad.Enter, 0 ); return \"\";" );
}
_ = Press();
return new { text = aimed == "11" ? "on OK" : "on key " + aimed };
'@

# Why a click did nothing: what the guest holds and what its eye line meets.
$seeing = @'
var said = Game.Scripting.Run<string>( "var who = Player.FindLocalPlayer(); var w = who.GetComponent<PlayerInventory>()?.ActiveWeapon; var mode = (w as Toolgun)?.GetCurrentMode(); return (mode is RemoverTool ? \"Remover\" : w is Toolgun ? \"another tool\" : w is Physgun ? \"Physgun\" : \"no tool\");" );
var camera = Game.ActiveScene.Camera;
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var hit = Game.ActiveScene.Trace.Ray( camera.WorldPosition, camera.WorldPosition + camera.WorldRotation.Forward * 600 ).IgnoreGameObjectHierarchy( body ).Run();
return new { text = $"the guest holds the {said} and looks at {(hit.Hit ? hit.GameObject.Root.Name : "nothing")}" };
'@

# Move, tool and wire one block with the guest's hands; judged on the host.# $Others is what the spare block and the wire should do: a share of one build does not reach them, as neither is joined to it.
function Test-Hands( [string] $Phase, [bool] $Allowed, [string] $Block = 'joint_block_a', [bool] $Others = $Allowed ) {
	Invoke-HostStage $build | Out-Null
	if ( $script:Before ) { & $script:Before }
	Wait-State -What 'the build on the guest' { ( Invoke-Code $script:GuestGame 'return new { text = Game.ActiveScene.GetAllObjects( false ).Any( x => x.Name == "joint_block_a" ).ToString() };' ).text -eq 'True' }
	$key = if ( $Block -eq 'joint_block_a' ) { 'A' } else { 'B' }
	$was = Get-HostState
	Start-Hands $physgun $Block 2.5 20
	if ( $Allowed ) { try { Wait-State -What 'the block moved' -Seconds 4 { ( Get-Moved $was.$key ( Get-HostState ).$key ) -gt 20 } } catch {} } else { Start-Sleep -Seconds 3 }
	$moved = Get-Moved $was.$key ( Get-HostState ).$key
	Judge $Phase "the guest $(if ( $Allowed ) { 'moves' } else { 'cannot move' }) $Block with the Physgun (moved $( [int]$moved ) units)" ( ( $moved -gt 20 ) -eq $Allowed )
	# The guest's hand keeps holding attack and steering its eyes until the hold above is over.
	Wait-State -What 'the guest lets go' -Seconds 5 { ( Invoke-Code $script:GuestGame 'return new { text = Game.ActiveScene.GetAllObjects( false ).Any( x => x.Name == "joint_hands" ).ToString() };' ).text -eq 'False' }
	Start-Hands $remover 'joint_spare' 0.2 0
	if ( $Others ) { try { Wait-State -What 'the spare removed' -Seconds 3 { ( Get-HostState ).Spare -eq 'gone' } } catch {} } else { Start-Sleep -Milliseconds 1200 }
	$gone = ( Get-HostState ).Spare -eq 'gone'
	Judge $Phase "the guest $(if ( $Others ) { 'removes' } else { 'cannot remove' }) a block with the Remover" ( $gone -eq $Others )
	if ( $Others -and -not $gone ) {
		# The check above stays failed. This only tells a missed click from a refused one.
		Say "NOTE | $Phase | $( ( Invoke-Code $script:GuestGame $seeing ).text )"
		Start-Hands $remover 'joint_spare' 0.2 0
		Start-Sleep -Seconds 3
		Say "NOTE | $Phase | after a second click the block is $( if ( ( Get-HostState ).Spare -eq 'gone' ) { 'removed' } else { 'still there' } )"
	}
	$said = ( Invoke-Code $script:GuestGame $wire ).text
	Start-Sleep -Seconds 1
	Judge $Phase "the guest $(if ( $Others ) { 'wires' } else { 'cannot wire' }) the button to the lamp ($said)" ( ( Get-HostState ).Wired -eq $Others )
	$leak = ( Invoke-Code $script:GuestGame $peek ).text
	Judge $Phase "no Secret Constant or PIN on the guest $leak" ( -not $leak )
}
function Test-Keypad( [string] $Phase, [bool] $Allowed ) {
	$said = ( Invoke-Code $script:GuestGame $enter ).text
	# The grant lasts half a second.
	$grant = $false
	$limit = [Diagnostics.Stopwatch]::StartNew()
	while ( -not $grant -and $limit.Elapsed.TotalSeconds -lt 2.5 ) { $grant = ( Get-HostState ).Grant }
	Judge $Phase "the guest's OK press without a PIN $(if ( $Allowed ) { 'opens the keypad' } else { 'is refused' }) ($said)" ( $grant -eq $Allowed -and $said -eq 'on OK' )
}

# The guest's thruster, forcer, magnet, latch and socket, a prop of the host's welded to the guest's and one that
# nobody owns. With prop protection off, only build protection stands between them and the host's prop.
$forceStage = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var guest = Connection.All.First( x => !x.IsHost );
var ledger = SafeguardHost.For( scene );
GameObject Prop( string name, Vector3 at, Connection owner )
{
	var go = Box( name, at, new Vector3( 40, 40, 16 ), Color.White );
	if ( owner is null ) go.GetComponent<Ownable>().Destroy();
	else { Ownable.Set( go, owner ); ledger.TrackSpawn( go, owner ); }
	var body = go.GetComponent<Rigidbody>();
	body.Gravity = false;
	body.MotionEnabled = true;
	return go;
}
var mine = Prop( "sf_guest", new Vector3( 260, 0, 200 ), guest );
var theirs = Prop( "sf_host", new Vector3( 300, 0, 200 ), me );
Prop( "sf_loose", new Vector3( 260, 200, 200 ), null );
// The guest's own, joined to nothing: the welded one is in a build with the host's prop.
Prop( "sf_own", new Vector3( 260, 100, 200 ), guest );
var anchor = new GameObject( theirs, false, "weld" ); anchor.Tags.Add( "constraint" );
var holder = new GameObject( mine, false, "weld" ); holder.Tags.Add( "constraint" );
var joint = holder.AddComponent<FixedJoint>();
joint.Attachment = Sandbox.Joint.AttachmentMode.Auto;
joint.Body = anchor;
anchor.Enabled = true; holder.Enabled = true;
var kinds = new[] { "physics.vector_thruster", "physics.forcer", "physics.magnet", "physics.latch", "comms.socket" };
for ( var i = 0; i < kinds.Length; i++ )
{
	var part = Part( kinds[i], "sf_part" + i, new Vector3( 260, -200 - i * 30, 20 ), Vector3.Up );
	if ( part is null ) return Done();
	Ownable.Set( part.GameObject, guest );
}
var plug = Part( "comms.plug", "sf_plug", new Vector3( 340, -200, 20 ), Vector3.Up );
if ( plug is not null ) ledger.TrackSpawn( plug.GameObject, me );
return Done();
'@

# What each of the guest's parts may touch now, and whether the walk from the guest's prop takes in the host's.
$forceAsk = @'
var all = Game.ActiveScene.GetAllObjects( false ).ToList();
GameObject At( string name ) => all.First( x => x.Name == name );
var parts = Game.ActiveScene.GetAllComponents<CircuitComponent>().Where( x => x.WireLabel.StartsWith( "sf_part" ) ).OrderBy( x => x.WireLabel ).ToList();
var plug = Game.ActiveScene.GetAllComponents<CircuitComponent>().First( x => x.WireLabel == "sf_plug" );
var theirs = At( "sf_host" );
// A latch welds and a socket plugs in; the others push.
bool May( CircuitComponent x, GameObject target ) => x is CircuitWeldLatch ? CircuitPhysics.MayJoin( x, target ) :
	x is CircuitDataSocket ? CircuitPhysics.MayPlug( x, target ) : CircuitPhysics.MayTouch( x, target );
string Ask( GameObject target ) => string.Join( "", parts.Select( x => May( x, target ) ? "1" : "0" ) );
var socket = parts.First( x => x is CircuitDataSocket );
var walk = CircuitPhysics.Joined( parts.First( x => x is CircuitVectorThruster ), At( "sf_guest" ).GetComponent<Rigidbody>() );
var joined = walk.Members.Contains( theirs.GetComponent<Rigidbody>() ) ? "1" : "0";
var plugged = CircuitPhysics.MayPlug( socket, plug.GameObject ) ? "1" : "0";
return $"{Ask( theirs )};{Ask( At( "sf_loose" ) )};{Ask( At( "sf_own" ) )};{joined};{plugged};{Ask( At( "sf_guest" ) )}";
'@

function Test-Forces {
	Invoke-HostStage $forceStage | Out-Null
	Set-Sharing 'clear' '' 0
	Start-Sleep -Seconds 1
	foreach ( $step in @( @( 'not shared', $false ), @( 'shared', $true ), @( 'taken back', $false ) ) ) {
		$name, $allowed = $step
		if ( $name -eq 'shared' ) { Set-Sharing 'trust' 'build' 1 }
		if ( $name -eq 'taken back' ) { Set-Sharing 'clear' '' 0 }
		# Half a second is how long an answer may be kept.
		Start-Sleep -Milliseconds 800
		$theirs, $loose, $mine, $joined, $plugged, $welded = ( Invoke-Script $script:HostGame $forceAsk ).Split( ';' )
		$want = if ( $allowed ) { '11111' } else { '00000' }
		$verb = if ( $allowed ) { 'work on' } else { 'leave alone' }
		Judge "force parts, $name" "the guest's thruster, forcer, magnet, latch and socket $verb the host's prop ($theirs)" ( $theirs -eq $want )
		Judge "force parts, $name" "the walk from the guest's prop $(if ( $allowed ) { 'takes in' } else { 'stops at' }) the host's ($joined)" ( $joined -eq $want.Substring( 0, 1 ) )
		Judge "force parts, $name" "the socket $(if ( $allowed ) { 'may take' } else { 'may not take' }) the host's plug ($plugged)" ( $plugged -eq $want.Substring( 0, 1 ) )
		Judge "force parts, $name" "they touch an unowned prop and the guest's own ($loose, $mine)" ( $loose -eq '11111' -and $mine -eq '11111' )
		# A latch may not add to a build holding a prop not shared with its owner, as their Tool Gun may not. Pushing is theirs.
		$want = if ( $allowed ) { '11111' } else { '11101' }
		Judge "force parts, $name" "on the guest's prop welded to the host's, the latch $(if ( $allowed ) { 'may weld too' } else { 'alone may not' }) ($welded)" ( $welded -eq $want )
	}
}

function Restart-Session {
	Stop-JointGuest
	Invoke-HarnessTool 'play_stop' | Out-Null
	Start-Sleep -Seconds 3
	Invoke-HarnessTool 'play_start' | Out-Null
	Wait-HarnessPlay
	Invoke-PictureScript 'view.cs' @{ COMMAND = 'force' } | Out-Null
	Invoke-PictureScene 'quiet' | Out-Null
	Start-JointGuest
	# Past the moment the owner's machine offers its remembered players to the host.
	Start-Sleep -Seconds 5
}
function Get-Remembered { return Invoke-Script $script:HostGame 'return string.Join( "|", SafeguardRemember.List().Keys );' }
$standIn = '76561190000000001'
$page = @'
var menu = Game.ActiveScene.Children.FirstOrDefault( x => x.Name == "workshop_menu" )?.GetComponent<ScreenPanel>().GetPanel();
return new { text = menu is not null && menu.Descendants.OfType<Sandbox.UI.Label>().Any( x => x.Text == "Stand-in" ) ? "listed" : "not listed" };
'@
function Test-Restarts {
	Say "NOT TESTED | a chosen player is still shared after a restart, without a click | the local guest has the owner's Steam account, which Safeguard never remembers"
	Invoke-Script $script:HostGame "SafeguardRemember.Add( `"$standIn`", `"Stand-in`" ); return `"`";" | Out-Null
	Restart-Session
	Judge 'after a restart' "the owner's machine still remembers the stand-in account" ( ( Get-Remembered ) -match $standIn )
	Show-PictureMenu 'safeguard'
	Start-Sleep -Seconds 2
	Judge 'after a restart' 'the page lists the remembered player who is not here' ( ( Invoke-Code $script:HostGame $page ).text -eq 'listed' )
	Hide-PictureMenu
	$script:Before = $null
	Test-Hands 'not chosen, after a restart' $false
	Invoke-Script $script:HostGame "SafeguardMenu.Request( `"drop`", Guid.Empty, Guid.Empty, `"$standIn`", 0 ); return `"`";" | Out-Null
	Start-Sleep -Seconds 1
	Restart-Session
	Judge 'revoked, after another restart' 'the stand-in account is gone' ( -not ( ( Get-Remembered ) -match $standIn ) )
	Test-Hands 'revoked, after another restart' $false
}
function Test-JointSharingGuest {
	$plain = Invoke-Script $script:HostGame 'var guest = Connection.All.First( x => !x.IsHost ); return (!Permissions.Has( guest, Permissions.Admin ) && !Ownable.OwnershipChecks).ToString();'
			if ( $plain -ne 'True' ) { throw 'The guest is an admin, or sandbox.ownership.checks is on: sharing would not be what refuses. NOT PLAYED.' }
			$script:Before = $null
			# Nothing an earlier phase chose may carry into 'not chosen'.
			Invoke-HostStage $build | Out-Null
			Set-Sharing 'clear' '' 0

			Test-Hands 'not chosen' $false
			Test-Keypad 'not chosen' $false

				$script:Before = { Set-Sharing 'trust' 'build' 1 }
				Test-Hands 'chosen' $true
				Test-Keypad 'chosen for building, not for the keypad' $false

				# Removed while the guest holds a block: it must stop following at once.
				$script:Before = $null
				Invoke-HostStage $build | Out-Null
				Set-Sharing 'trust' 'build' 1
				Start-Sleep -Seconds 1
				$start = (Get-HostState).A
				Start-Hands $physgun 'joint_block_a' 6 60
				Start-Sleep -Milliseconds 1200
				Set-Sharing 'trust' 'build' 0
				$held = ( Get-HostState ).A
				Start-Sleep -Seconds 5
				Judge 'removed mid-grab' 'the guest was holding the block and moving it when removed' ( ( Get-Moved $start $held ) -gt 5 )
				$drift = Get-Moved $held ( Get-HostState ).A
				Judge 'removed mid-grab' "the held block stopped following (moved $( [int]$drift ) units after removal)" ( $drift -lt 5 )

				$script:Before = { Set-Sharing 'clear' '' 0 }
				Test-Hands 'removed' $false

				$script:Before = { Set-Sharing 'clear' '' 0; Set-Sharing 'prop' 'build' 1 'joint_block_a' }
				Test-Hands 'one build shared: that build' $true 'joint_block_a' $false
				Invoke-HostStage $build | Out-Null
				Set-Sharing 'clear' '' 0
				Set-Sharing 'prop' 'build' 1 'joint_block_a'
				$was = Get-HostState
				Start-Hands $physgun 'joint_block_b' 2.5 20
				Start-Sleep -Seconds 4
				$moved = Get-Moved $was.B ( Get-HostState ).B
				Judge 'one build shared: another build' "the guest cannot move it (moved $( [int]$moved ) units)" ( $moved -lt 5 )

				$script:Before = $null
				Invoke-HostStage $build | Out-Null
				Set-Sharing 'clear' '' 0
				Set-Sharing 'trust' 'keypad' 1
				Start-Sleep -Seconds 2
				Test-Keypad 'keypad shared' $true
				Set-Sharing 'trust' 'keypad' 0
				Start-Sleep -Seconds 3
				Test-Keypad 'keypad share removed' $false
				Set-Sharing 'clear' '' 0

				Test-Forces

			if ( $script:Restarts ) { Test-Restarts } else { Say 'NOT TESTED | sharing after a restart | runs only with -Restarts' }
}
