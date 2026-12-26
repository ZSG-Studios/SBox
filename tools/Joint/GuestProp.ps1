# Covers: safeguard
# A prop the guest owns and simulates lies still for 10 s, then another prop of theirs is thrown into it on their own
# machine. The host records each step what it sees of the resting prop, so a skip for sleeping props that trusts the
# host's own body shows up: IsProxy true, Sleeping true and yet moving.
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
Make( "gp_rest", new Vector3( 500, 0, 20 ), Color.Red );
Make( "gp_knock", new Vector3( 500, -200, 20 ), Color.Blue );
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
Game.Scripting.Globals.Set( "gp.out", "" );
IDisposable hook = null;
hook = scene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 100, () =>
{
	if ( !token.IsValid() || !go.IsValid() ) { hook?.Dispose(); return; }
	var speed = body.Velocity.Length;
	moved = MathF.Max( moved, go.WorldPosition.Distance( start ) );
	var state = "proxy " + go.IsProxy + " sleeping " + body.Sleeping + " moving " + (speed > 1) + " ghost " + go.Tags.Has( "safeguard_ghost" );
	if ( state != last ) { said.Add( "step " + step + ": " + state + " velocity " + speed.ToString( "0", culture ) + " at " + go.WorldPosition.x.ToString( "0", culture ) + "," + go.WorldPosition.y.ToString( "0", culture ) + "," + go.WorldPosition.z.ToString( "0", culture ) ); last = state; }
	if ( ++step < 180 ) return;
	Game.Scripting.Globals.Set( "gp.out", moved.ToString( "0", culture ) + "|" + string.Join( " / ", said.Take( 40 ) ) );
	hook?.Dispose();
	token.Destroy();
}, "gp", "record" );
return "";
'@

$gpKnock = @'
var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "gp_knock" );
var at = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "gp_rest" ).WorldPosition;
go.GetComponent<Rigidbody>().Velocity = (at - go.WorldPosition).WithZ( 0 ).Normal * 500;
return $"{go.IsProxy}";
'@

function Test-JointGuestPropGuest {
	$case = "a guest's resting prop, knocked"
	try {
		Invoke-HostStage $gpBuild | Out-Null
		Start-Sleep -Seconds 10
		Invoke-Script $script:HostGame $gpRecord | Out-Null
		Start-Sleep -Milliseconds 500
		$proxy = Invoke-Script $script:GuestGame $gpKnock
		Say "NOTE | $case | the knocking prop is a proxy on the guest: $proxy"
		$got = ''
		for ( $i = 0; $i -lt 40 -and -not $got; $i++ ) { Start-Sleep -Milliseconds 500; $got = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get<string>( "gp.out", "" );' }
		$moved, $steps = "$got".Split( '|' )
		foreach ( $line in "$steps".Split( '/' ) ) { Say "NOTE | $case | $( $line.Trim() )" }
		Judge $case "the guest's knock moves the resting prop on the host (moved $moved)" ( [double] $moved -gt 5 -and "$proxy" -eq 'False' )
	}
	catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
	finally { Invoke-Script $script:HostGame 'foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && x.Name.StartsWith( "gp_" ) ).ToArray() ) old.DestroyImmediate(); return "";' | Out-Null }
}
