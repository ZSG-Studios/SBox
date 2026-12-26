# Covers: safeguard
# A prop the guest owns and simulates lies still for 10 s, then another prop of theirs is thrown into it on their own
# machine. The host records each step what it sees of the resting prop. Knocked straight at the standing host it must be
# a ghost before it reaches them, without pushing or hurting them; knocked past them it must stay solid.
# Only definitions: Run-Joint.ps1 calls Test-JointGuestPropGuest.

$gpBuild = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && x.Name.StartsWith( "gp_" ) ).ToArray() ) old.DestroyImmediate();
var guest = Connection.All.First( x => !x.IsHost );
void Make( string name, Vector3 at, Color tint )
{
	var go = Box( name, at, new Vector3( 32, 32, 32 ), tint );
	go.GetComponent<Rigidbody>().MotionEnabled = true;
	Ownable.Set( go, guest );
	if ( !go.Network.Active ) go.NetworkSpawn( true, null );
	go.Network.AssignOwnership( guest );
}
Make( "gp_rest", new Vector3( 250, 0, 20 ), Color.Red );
Make( "gp_knock", __KNOCKER__, Color.Blue );
player.WorldPosition = Vector3.Zero;
return Done();
'@

# Records 180 fixed steps of the resting prop as the host sees it; a line each time something changes.
$gpRecord = @'
var scene = Game.ActiveScene;
var go = scene.GetAllObjects( false ).First( x => x.Name == "gp_rest" );
var body = go.GetComponent<Rigidbody>();
var culture = System.Globalization.CultureInfo.InvariantCulture;
var said = new List<string>();
var token = new GameObject( true, "gp_token" );
var step = 0;
var last = "";
var start = go.WorldPosition;
var moved = 0f;
var who = Player.FindLocalPlayer();
var stood = who.WorldPosition;
var health = who.Health;
var pushed = 0f;
int began = -1, ghosted = -1, touched = -1;
Game.Scripting.Globals.Set( "gp.out", "" );
IDisposable hook = null;
hook = scene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 100, () =>
{
	if ( !token.IsValid() || !go.IsValid() ) { hook?.Dispose(); return; }
	var speed = body.Velocity.Length;
	moved = MathF.Max( moved, go.WorldPosition.Distance( start ) );
	pushed = MathF.Max( pushed, who.WorldPosition.Distance( stood ) );
	if ( began < 0 && speed > 1 ) began = step;
	if ( ghosted < 0 && go.Tags.Has( "safeguard_ghost" ) ) ghosted = step;
	// Half the box and the player's radius apart, with a little to spare.
	if ( touched < 0 && (go.WorldPosition - who.WorldPosition).WithZ( 0 ).Length < 40 ) touched = step;
	var state = "proxy " + go.IsProxy + " sleeping " + body.Sleeping + " moving " + (speed > 1) + " ghost " + go.Tags.Has( "safeguard_ghost" );
	if ( state != last ) { said.Add( "step " + step + ": " + state + " velocity " + speed.ToString( "0", culture ) + " at " + go.WorldPosition.x.ToString( "0", culture ) + "," + go.WorldPosition.y.ToString( "0", culture ) + "," + go.WorldPosition.z.ToString( "0", culture ) ); last = state; }
	if ( ++step < 180 ) return;
	Game.Scripting.Globals.Set( "gp.out", moved.ToString( "0", culture ) + "|" + began + "|" + ghosted + "|" + touched + "|" + pushed.ToString( "0", culture ) + "|" + (health - who.Health).ToString( "0", culture ) + "|" + string.Join( " / ", said.Take( 40 ) ) );
	hook?.Dispose();
	token.Destroy();
}, "gp", "record" );
return "";
'@

$gpKnock = @'
var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "gp_knock" );
var at = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "gp_rest" ).WorldPosition;
go.GetComponent<Rigidbody>().Velocity = (at - go.WorldPosition).WithZ( 0 ).Normal * __SPEED__;
return $"{go.IsProxy}";
'@

function Invoke-GuestKnock( [string] $case, [string] $knocker, [int] $speed ) {
	Invoke-HostStage $gpBuild.Replace( '__KNOCKER__', $knocker ) | Out-Null
	Start-Sleep -Seconds 10
	Invoke-Script $script:HostGame $gpRecord | Out-Null
	Start-Sleep -Milliseconds 500
	$proxy = Invoke-Script $script:GuestGame $gpKnock.Replace( '__SPEED__', "$speed" )
	$got = ''
	for ( $i = 0; $i -lt 40 -and -not $got; $i++ ) { Start-Sleep -Milliseconds 500; $got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "gp.out", "" );' }
	$moved, $began, $ghosted, $touched, $pushed, $lost, $steps = "$got".Split( '|' )
	foreach ( $line in "$steps".Split( '/' ) ) { Say "NOTE | $case | $( $line.Trim() )" }
	Say "NOTE | $case | moved $moved, started at step $began, ghost at step $ghosted, at the host at step $touched, host pushed $pushed, health lost $lost"
	Judge $case "the guest's own knock moves the resting prop on the host (moved $moved)" ( [double] $moved -gt 50 -and "$proxy" -eq 'False' )
	[pscustomobject]@{ Began = [int] $began; Ghosted = [int] $ghosted; Touched = [int] $touched; Pushed = [double] $pushed; Lost = [double] $lost }
}

function Test-JointGuestPropGuest {
	$case = "a guest's resting prop, knocked at the host"
	try {
		$got = Invoke-GuestKnock $case 'new Vector3( 330, 0, 20 )' 1800
		Judge $case "it reaches the host (step $($got.Touched))" ( $got.Touched -ge 0 )
		Judge $case "it is a ghost before it reaches them ($( $got.Ghosted - $got.Began ) steps after it starts to move)" ( $got.Ghosted -ge 0 -and ( $got.Touched -lt 0 -or $got.Ghosted -le $got.Touched ) )
		Judge $case "the host is not pushed and loses no health (pushed $($got.Pushed), lost $($got.Lost))" ( $got.Pushed -lt 2 -and $got.Lost -eq 0 )
		$case = "a guest's resting prop, knocked past the host"
		$got = Invoke-GuestKnock $case 'new Vector3( 250, -80, 20 )' 900
		Judge $case "it stays solid (ghost at step $($got.Ghosted), at the host at step $($got.Touched))" ( $got.Ghosted -lt 0 -and $got.Touched -lt 0 )
	}
	catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
	finally { Invoke-Script $script:HostGame 'foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && x.Name.StartsWith( "gp_" ) ).ToArray() ) old.DestroyImmediate(); return "";' | Out-Null }
}
