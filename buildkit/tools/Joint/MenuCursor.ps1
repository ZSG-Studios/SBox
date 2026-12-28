# Covers: safeguard
<#
.SYNOPSIS
With the context menu open, a guest's tool click acts on what is under the mouse, not on the screen centre, and
Safeguard allows or refuses it by that object.

.DESCRIPTION
Two boxes, the guest's and the host's, and the guest holds the Remover. The menu key is held and a left click made
as the tool's attack action with the cursor on one box and the screen centre on the other.
- Cursor on the host's box, centre on the guest's: nothing may be removed.
- Cursor on the guest's box, centre on the host's: the guest's box goes. This also shows the clicks arrive at all.
Both the cursor's and the eyes' rays are read on the guest before each click: a cursor the script could not put on
its box is reported as NOT TESTED, never as a result.
#>

$menuStage = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
player.WorldPosition = new Vector3( -150, 250, 0 );
var guest = Connection.All.First( x => !x.IsHost );
Box( "mc_theirs", new Vector3( 200, 0, 60 ), new Vector3( 32, 32, 32 ), Color.Red );
var own = Box( "mc_own", new Vector3( 200, 90, 60 ), new Vector3( 32, 32, 32 ), Color.Green );
Ownable.Set( own, guest );
SafeguardMenu.Request( "clear", Guid.Empty, Guid.Empty, "", 0 );
return Done();
'@

# On the guest. __CENTRE__ is what the eyes are on, __AT__ what the cursor goes to.
$menuClick = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"remover\" ); return \"\";" );
body.WorldPosition = new Vector3( 0, 0, 0 );
await Task.Delay( 900, cancellationToken );
GameObject Named( string name ) => Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == name );
var centre = Named( "__CENTRE__" ).GetBounds().Center;
var point = Named( "__AT__" ).GetBounds().Center;
for ( var i = 0; i < 20; i++ )
{
	controller.EyeAngles = Rotation.LookAt( centre - Game.ActiveScene.Camera.WorldPosition ).Angles();
	await Task.Delay( 30, cancellationToken );
}
var router = typeof( Sandbox.Input ).Assembly.GetType( "Sandbox.Engine.InputRouter" );
void Send( string method, params object[] values )
{
	var target = router.GetMethods( System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic )
		.First( x => x.Name == method && x.GetParameters().Length == values.Length );
	var types = target.GetParameters();
	target.Invoke( null, values.Select( ( x, i ) => types[i].ParameterType.IsEnum
		? Enum.Parse( types[i].ParameterType, (string)x ) : Convert.ChangeType( x, types[i].ParameterType ) ).ToArray() );
}
var token = new GameObject( true, "joint_menu" );
var clickUntil = 0.0;
var clicked = false;
Action hold = () =>
{
	if ( !token.IsValid() ) return;
	Sandbox.Input.SetAction( "inspectmenu", true );
	// The tool reads this action; a mouse event sent to the router did not reach it in the guest's window.
	if ( clicked ) Sandbox.Input.SetAction( "attack1", Time.NowDouble < clickUntil );
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, hold, "joint", "menu" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, hold, "joint", "menu" );
try
{
	var open = false;
	for ( var i = 0; i < 60 && !open; i++ )
	{
		await Task.Delay( 50, cancellationToken );
		open = Game.Scripting.Run<bool>( "return InspectCursor.IsOpen;" );
	}
	if ( !open ) return new { problem = "the context menu did not open", cursor = "", eyes = "" };
	var at = Game.ActiveScene.Camera.PointToScreenPixels( point );
	Send( "OnMousePositionChange", at.x, at.y, 1f, 1f );
	// Long enough for the guest to tell the host where the cursor is.
	await Task.Delay( 500, cancellationToken );
	string Under( string ray ) => Game.Scripting.Run<string>( "var t = Game.ActiveScene.Trace.Ray( " + ray + ", 4096 ).IgnoreGameObjectHierarchy( Player.FindLocalPlayer().GameObject ).WithoutTags( \"trigger\" ).Run(); return t.Hit ? t.GameObject.Root.Name : \"\";" );
	var cursor = Under( "InspectCursor.Ray" );
	var eyes = Under( "Player.FindLocalPlayer().EyeTransform.ForwardRay" );
	if ( cursor == "__AT__" && eyes == "__CENTRE__" )
	{
		clickUntil = Time.NowDouble + 0.15;
		clicked = true;
		await Task.Delay( 700, cancellationToken );
	}
	return new { problem = "", cursor, eyes };
}
finally { token.Destroy(); }
'@

# Clicks, after checking that each ray is where the case needs it.
function Invoke-MenuClick( [string] $Cursor, [string] $Centre ) {
	$seen = Invoke-Code $script:GuestGame $menuClick @{ AT = $Cursor; CENTRE = $Centre }
	if ( $seen.problem ) { throw "NOT TESTED: $( $seen.problem )" }
	if ( $seen.cursor -ne $Cursor -or $seen.eyes -ne $Centre ) { throw "NOT TESTED: the script could not steer the aim (cursor on '$( $seen.cursor )' not $Cursor, screen centre on '$( $seen.eyes )' not $Centre)" }
	Say "NOTE | Menu cursor | clicked with the cursor on $Cursor and the screen centre on $Centre"
}
function Get-MenuBoxes { Invoke-Script $script:HostGame 'return string.Join( ",", Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "mc_" ) ).Select( x => x.Name ).OrderBy( x => x ) );' }

function Test-JointMenuCursorGuest {
	$plain = Invoke-Script $script:HostGame 'var guest = Connection.All.First( x => !x.IsHost ); return (!Permissions.Has( guest, Permissions.Admin ) && !Ownable.OwnershipChecks).ToString();'
	if ( $plain -ne 'True' ) { throw 'The guest is an admin, or sandbox.ownership.checks is on. NOT PLAYED.' }
	Invoke-HostStage $menuStage | Out-Null
	Wait-State -What 'the guest has both boxes' { ( Invoke-Script $script:GuestGame 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Name.StartsWith( "mc_" ) ).ToString();' ) -eq '2' }

	Invoke-MenuClick 'mc_theirs' 'mc_own'
	# A refused removal is only seen by nothing happening.
	Start-Sleep -Seconds 1
	$left = Get-MenuBoxes
	Judge 'Menu cursor, on the stranger''s prop' "refused, and the guest's own prop in the screen centre is left alone (still there: $left)" ( $left -eq 'mc_own,mc_theirs' )
	if ( $left -ne 'mc_own,mc_theirs' ) { Invoke-HostStage $menuStage | Out-Null }

	Invoke-MenuClick 'mc_own' 'mc_theirs'
	try { Wait-State -What 'the guest''s box removed' -Seconds 5 { ( Get-MenuBoxes ) -eq 'mc_theirs' } } catch {}
	$left = Get-MenuBoxes
	Judge 'Menu cursor, on the own prop' "allowed with a stranger's prop in the screen centre (still there: $left)" ( $left -eq 'mc_theirs' )
}
