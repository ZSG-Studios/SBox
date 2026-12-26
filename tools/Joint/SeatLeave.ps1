# Covers: safeguard
# The guest stands up from a seat of the host's craft at 100 and at 800 units a second, and from a parked chair next
# to a wall. Both machines record the first second: the player's velocity against the craft's, what ghosts or brakes,
# and where the player ends up.
# Only definitions: Run-Joint.ps1 calls Test-JointSeatLeaveGuest.

$slBuild = @'
var speed = __SPEED__f;
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && x.Name.StartsWith( "sl_" ) ).ToArray() ) old.DestroyImmediate();
var made = new List<GameObject>();
GameObject Make( string name, Vector3 at, Vector3 size, Color tint, bool frozen )
{
	var go = Box( name, at, size, tint );
	var body = go.GetComponent<Rigidbody>();
	body.MotionEnabled = !frozen;
	body.Gravity = false;
	Own( go );
	if ( !go.Network.Active ) go.NetworkSpawn( true, null );
	made.Add( go );
	return go;
}
var parked = speed == 0;
var high = parked ? new Vector3( -400, 400, 8 ) : new Vector3( -1500, 600, 600 );
var deck = Make( "sl_deck", high, new Vector3( 220, 96, 8 ), Color.Gray, parked );
var wall = Make( "sl_wall", high + new Vector3( -60, 0, 44 ), new Vector3( 8, 96, 80 ), Color.Red, parked );
var chair = GameObject.Clone( "entities/sents/chairs/plastic-chair.prefab", new CloneConfig { Transform = new Transform( high + new Vector3( -20, 0, 6 ) ), StartEnabled = true } );
chair.Name = "sl_chair";
Own( chair );
foreach ( var body in chair.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ) { body.MassOverride = 10; body.Gravity = false; body.MotionEnabled = !parked; }
if ( !chair.Network.Active ) chair.NetworkSpawn( true, null );
if ( !parked ) { CircuitPhysics.Join( wall, deck, true ); CircuitPhysics.Join( chair, deck, true ); }
return Done();
'@

$slSit = @'
var chair = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "sl_chair" );
var me = Player.FindLocalPlayer();
me.WorldPosition = chair.WorldPosition + new Vector3( 20, 0, 2 );
var seat = chair.GetComponentInChildren<BaseChair>();
return seat.IsValid() && seat.Press( new Component.IPressable.Event( me.Controller ) ) ? "" : "could not sit";
'@

$slSeated = @'
var guest = Connection.All.First( x => !x.IsHost );
var who = Game.ActiveScene.GetAllComponents<Player>().First( x => x.Network.Owner == guest );
return who.IsSeated ? "yes" : "no";
'@

# Keeps the craft at its speed, until the watch ends or the craft is gone.
$slFly = @'
var scene = Game.ActiveScene;
var bodies = scene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "sl_" ) ).SelectMany( x => x.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ).ToArray();
foreach ( var body in bodies ) body.Velocity = new Vector3( __SPEED__f, 0, 0 );
return "";
'@

# Run on both machines before the guest leaves. A line every fifth step for the first second out of the seat.
$slRecord = @'
var scene = Game.ActiveScene;
var guest = Connection.All.First( x => !x.IsHost );
var who = scene.GetAllComponents<Player>().First( x => x.Network.Owner == guest );
var deck = scene.GetAllObjects( false ).First( x => x.Name == "sl_deck" );
var parts = scene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "sl_" ) ).ToArray();
var body = deck.GetComponent<Rigidbody>();
var culture = System.Globalization.CultureInfo.InvariantCulture;
var said = new List<string>();
var token = new GameObject( true, "sl_token" );
var step = 0;
var total = 0;
var ghosted = false;
var slowest = 100000f;
var off = 0f;
var fastest = 0f;
var from = Vector3.Zero;
Game.Scripting.Globals.Set( "sl.out", "" );
IDisposable hook = null;
hook = scene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 100, () =>
{
	if ( !token.IsValid() || !deck.IsValid() || !who.IsValid() ) { hook?.Dispose(); return; }
	if ( who.IsSeated && ++total < 500 ) { from = who.WorldPosition - deck.WorldPosition; return; }
	var mine = who.IsProxy ? who.Controller.Velocity : who.Controller.Body.Velocity;
	var craft = body.Velocity;
	foreach ( var part in parts ) if ( part.Tags.Has( "safeguard_ghost" ) ) ghosted = true;
	slowest = MathF.Min( slowest, craft.x );
	off = MathF.Max( off, (who.WorldPosition - deck.WorldPosition - from).WithZ( 0 ).Length );
	if ( step > 2 && step <= 25 ) fastest = MathF.Max( fastest, (mine - craft).WithZ( 0 ).Length );
	if ( step % 5 == 0 ) said.Add( "step " + step + " player " + mine.x.ToString( "0", culture ) + "," + mine.y.ToString( "0", culture ) + "," + mine.z.ToString( "0", culture ) + " craft " + craft.x.ToString( "0", culture ) + " at " + (who.WorldPosition.x - deck.WorldPosition.x).ToString( "0", culture ) + "," + (who.WorldPosition.z - deck.WorldPosition.z).ToString( "0", culture ) );
	if ( ++step <= 50 ) return;
	Game.Scripting.Globals.Set( "sl.out", (ghosted ? "1" : "0") + "|" + slowest.ToString( "0", culture ) + "|" + off.ToString( "0", culture ) + "|" + fastest.ToString( "0", culture ) + "|" + string.Join( " / ", said ) );
	hook?.Dispose();
	token.Destroy();
}, "sl", "record" );
return "";
'@

$slLeave = @'
var chair = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "sl_chair" );
chair.GetComponentInChildren<BaseChair>().AskToLeave( Player.FindLocalPlayer().Controller );
return "";
'@

function Test-JointSeatLeaveGuest {
	try {
		foreach ( $speed in 0, 100, 800 ) {
			$case = if ( $speed ) { "standing up at $speed" } else { 'standing up from a parked chair by a wall' }
			Invoke-HostStage $slBuild.Replace( '__SPEED__', "$speed" ) | Out-Null
			Start-Sleep -Seconds 3
			$sat = Invoke-Script $script:GuestGame $slSit
			Start-Sleep -Seconds 2
			if ( "$sat" -or ( Invoke-Script $script:HostGame $slSeated ) -ne 'yes' ) { Judge $case "the guest sits ($sat)" $false; continue }
			foreach ( $on in $script:HostGame, $script:GuestGame ) { Invoke-Script $on $slRecord | Out-Null }
			if ( $speed ) { Invoke-Script $script:HostGame $slFly.Replace( '__SPEED__', "$speed" ) | Out-Null; Start-Sleep -Milliseconds 800 }
			Invoke-Script $script:GuestGame $slLeave | Out-Null
			foreach ( $side in @( @{ On = $script:HostGame; Name = 'host' }, @{ On = $script:GuestGame; Name = 'guest' } ) ) {
				$got = ''
				for ( $i = 0; $i -lt 30 -and -not $got; $i++ ) { Start-Sleep -Milliseconds 500; $got = Invoke-Script $side.On 'return Game.Scripting.Globals.Get<string>( "sl.out", "" );' }
				if ( -not $got ) { Judge $case "$( $side.Name ) recorded" $false; continue }
				$ghost, $slowest, $off, $gap, $steps = "$got".Split( '|' )
				foreach ( $line in "$steps".Split( '/' ) ) { Say "NOTE | $case | $( $side.Name ) | $( $line.Trim() )" }
				Say "NOTE | $case | $( $side.Name ): ghost $ghost, slowest craft $slowest, moved off the seat's place $off, velocity gap $gap"
				if ( $side.Name -eq 'host' ) {
					Judge $case "nothing ghosts" ( $ghost -eq '0' )
					Judge $case "the craft is not braked (slowest $slowest)" ( [double] $slowest -ge 0.9 * $speed - 1 )
				}
				elseif ( $speed ) {
					Judge $case "the guest keeps the craft's speed (gap $gap)" ( [double] $gap -le 0.25 * $speed )
					Judge $case "the guest stays with the seat's place (off $off)" ( [double] $off -le 120 )
				}
				else { Judge $case "nothing pushes the guest (gap $gap, off $off)" ( [double] $gap -le 40 -and [double] $off -le 80 ) }
			}
		}
	}
	catch { $script:Failed.Add( "standing up: $_" ); Say "FAIL | standing up | $_" }
	finally { Invoke-Script $script:HostGame 'foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && x.Name.StartsWith( "sl_" ) ).ToArray() ) old.DestroyImmediate(); return "";' | Out-Null }
}
