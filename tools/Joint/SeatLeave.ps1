# Covers: safeguard
# The guest stands up from a seat of the host's craft at 100 and at 800 units a second, and from a parked chair next
# to a wall. Both machines record the first second: the player's velocity against the craft's, what ghosts or brakes,
# and where the player ends up. The yardstick for a moving craft is the released version run with this file
# (2026-12-26): craft not slowed, nobody thrown upward, left no further behind than there, no more health lost.
# Only definitions: Run-Joint.ps1 calls Test-JointSeatLeaveGuest.

# The guest is not moved for this: the host's game drags a player who is moved on their own machine back. The craft is
# built around where the guest stands, and a moving one is lifted with them already in the seat.
$slBuild = @'
var speed = __SPEED__f;
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && x.Name.StartsWith( "sl_" ) ).ToArray() ) old.DestroyImmediate();
var made = new List<GameObject>();
GameObject Make( string name, Vector3 at, Vector3 size, Color tint, bool frozen )
{
	var go = Box( name, at, size, tint );
	var body = go.GetComponent<Rigidbody>();
	body.MotionEnabled = false;
	body.Gravity = false;
	Own( go );
	if ( !go.Network.Active ) go.NetworkSpawn( true, null );
	made.Add( go );
	return go;
}
var parked = speed == 0;
var guest = Connection.All.First( x => !x.IsHost );
var feet = scene.GetAllComponents<Player>().First( x => x.Network.Owner == guest ).WorldPosition;
// The deck is a step behind them, clear of their body and of the floor.
var high = feet + new Vector3( -70, 0, 6 );
var deck = Make( "sl_deck", high, new Vector3( 96, 96, 8 ), Color.Gray, parked );
var wall = Make( "sl_wall", high + new Vector3( -44, 0, 44 ), new Vector3( 8, 96, 80 ), Color.Red, parked );
var chair = GameObject.Clone( "entities/sents/chairs/plastic-chair.prefab", new CloneConfig { Transform = new Transform( high + new Vector3( 0, 0, 5 ) ), StartEnabled = true } );
chair.Name = "sl_chair";
Own( chair );
foreach ( var body in chair.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ) { body.MassOverride = 10; body.Gravity = false; body.MotionEnabled = false; }
if ( !chair.Network.Active ) chair.NetworkSpawn( true, null );
// Heavy, 5000 each for the deck and the wall: a light craft is stopped and turned by the body of the player standing
// on it, which hides whether anything braked it. Players fly light craft too, so one case keeps the light one.
if ( !parked && !__LIGHT__ ) foreach ( var go in new[] { deck, wall } ) go.GetComponent<Rigidbody>().MassOverride = 5000;
if ( !parked ) { CircuitPhysics.Join( wall, deck, true ); CircuitPhysics.Join( chair, deck, true ); }
return Done();
'@

$slPress = @'
var chair = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "sl_chair" );
var me = Player.FindLocalPlayer();
var seat = chair.GetComponentInChildren<BaseChair>();
return "chair here, networked " + chair.Network.Active + ", " + me.WorldPosition.Distance( chair.WorldPosition ).ToString( "0" ) + " away, press " + seat.Press( new Component.IPressable.Event( me.Controller ) );
'@

$slEject = @'
var guest = Connection.All.First( x => !x.IsHost );
var who = Game.ActiveScene.GetAllComponents<Player>().First( x => x.Network.Owner == guest );
var seat = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "sl_chair" ).GetComponentInChildren<BaseChair>();
seat.Eject( who.Controller );
return "";
'@

$slSit = @'
var guest = Connection.All.First( x => !x.IsHost );
var who = Game.ActiveScene.GetAllComponents<Player>().First( x => x.Network.Owner == guest );
var seat = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "sl_chair" ).GetComponentInChildren<BaseChair>();
if ( !seat.IsValid() ) return "no seat";
seat.Sit( who.Controller );
return "";
'@

# A moving craft is loosed once they sit.
$slLoose = @'
foreach ( var go in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "sl_" ) ).ToArray() )
	foreach ( var body in go.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ) body.MotionEnabled = true;
return "";
'@

$slSeated = @'
var guest = Connection.All.First( x => !x.IsHost );
var who = Game.ActiveScene.GetAllComponents<Player>().First( x => x.Network.Owner == guest );
// Not IsSeated, which Sandbox keeps only on the player's own machine.
return who.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors ).IsValid() ? "yes" : "no";
'@

$slHealth = @'
var guest = Connection.All.First( x => !x.IsHost );
var who = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( x => x.Network.Owner == guest );
return who.IsValid() ? who.Health.ToString( "0", System.Globalization.CultureInfo.InvariantCulture ) : "no player";
'@

# Keeps the craft at its speed, until the watch ends or the craft is gone.
$slFly = @'
var scene = Game.ActiveScene;
var bodies = scene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "sl_" ) ).SelectMany( x => x.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ).ToArray();
foreach ( var body in bodies ) body.Velocity = new Vector3( __SPEED__f, 0, __UP__f );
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
var rise = 0f;
var from = Vector3.Zero;
Game.Scripting.Globals.Set( "sl.out", "" );
IDisposable hook = null;
hook = scene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 100, () =>
{
	if ( !token.IsValid() || !deck.IsValid() || !who.IsValid() ) { hook?.Dispose(); return; }
	if ( who.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors ).IsValid() && ++total < 500 ) { from = who.WorldPosition - deck.WorldPosition; return; }
	var mine = who.IsProxy ? who.Controller.Velocity : who.Controller.Body.Velocity;
	var craft = body.Velocity;
	foreach ( var part in parts ) if ( part.Tags.Has( "safeguard_ghost" ) ) ghosted = true;
	slowest = MathF.Min( slowest, craft.x );
	rise = MathF.Max( rise, mine.z );
	off = MathF.Max( off, (who.WorldPosition - deck.WorldPosition - from).WithZ( 0 ).Length );
	if ( step > 2 && step <= 25 ) fastest = MathF.Max( fastest, (mine - craft).WithZ( 0 ).Length );
	if ( step % 5 == 0 ) said.Add( "step " + step + " player " + mine.x.ToString( "0", culture ) + "," + mine.y.ToString( "0", culture ) + "," + mine.z.ToString( "0", culture ) + " craft " + craft.x.ToString( "0", culture ) + " at " + (who.WorldPosition.x - deck.WorldPosition.x).ToString( "0", culture ) + "," + (who.WorldPosition.z - deck.WorldPosition.z).ToString( "0", culture ) );
	if ( ++step <= 50 ) return;
	Game.Scripting.Globals.Set( "sl.out", (ghosted ? "1" : "0") + "|" + slowest.ToString( "0", culture ) + "|" + off.ToString( "0", culture ) + "|" + fastest.ToString( "0", culture ) + "|" + rise.ToString( "0", culture ) + "|" + string.Join( " / ", said ) );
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
		foreach ( $try in @( @{ Speed = 0 }, @{ Speed = 100 }, @{ Speed = 800 }, @{ Speed = 100; Light = $true } ) ) {
			$speed = $try.Speed
			$case = if ( $speed ) { "standing up at $speed" } else { 'standing up from a parked chair by a wall' }
			if ( $try.Light ) { $case += ' from a light craft' }
			# Whoever fell out of the last one has landed, or come back, by now.
			Start-Sleep -Seconds 5
			Invoke-HostStage $slBuild.Replace( '__SPEED__', "$speed" ).Replace( '__LIGHT__', $( if ( $try.Light ) { 'true' } else { 'false' } ) ) | Out-Null
			Start-Sleep -Seconds 3
			$sat = Invoke-Script $script:GuestGame $slPress
			$seated = ''
			for ( $i = 0; $i -lt 6 -and $seated -ne 'yes'; $i++ ) { Start-Sleep -Milliseconds 500; $seated = Invoke-Script $script:HostGame $slSeated }
			Judge $case "the guest's own press seats them in the host's chair ($sat)" ( $seated -eq 'yes' )
			if ( $seated -ne 'yes' ) {
				Say "NOTE | $case | seated by the host's call instead"
				$sat = Invoke-Script $script:HostGame $slSit
				for ( $i = 0; $i -lt 10 -and $seated -ne 'yes'; $i++ ) { Start-Sleep -Milliseconds 500; $seated = Invoke-Script $script:HostGame $slSeated }
			}
			$own = Invoke-Script $script:GuestGame 'return Player.FindLocalPlayer().IsSeated ? "yes" : "no";'
			if ( $seated -ne 'yes' -or $own -ne 'yes' ) { Judge $case "the guest sits ($sat; seated on the host: $seated, on their own machine: $own)" $false; continue }
			if ( $speed ) {
				Invoke-Script $script:HostGame $slLoose | Out-Null
				Invoke-Script $script:HostGame $slFly.Replace( '__SPEED__', '0' ).Replace( '__UP__', '300' ) | Out-Null
				Start-Sleep -Seconds 2
				Invoke-Script $script:HostGame $slFly.Replace( '__SPEED__', '0' ).Replace( '__UP__', '0' ) | Out-Null
				Start-Sleep -Seconds 1
			}
			foreach ( $on in $script:HostGame, $script:GuestGame ) { Invoke-Script $on $slRecord | Out-Null }
			if ( $speed ) { Invoke-Script $script:HostGame $slFly.Replace( '__SPEED__', "$speed" ).Replace( '__UP__', '0' ) | Out-Null; Start-Sleep -Milliseconds 800 }
			$health = Invoke-Script $script:HostGame $slHealth
			Invoke-Script $script:GuestGame $slLeave | Out-Null
			Start-Sleep -Milliseconds 400
			if ( ( Invoke-Script $script:HostGame $slSeated ) -eq 'yes' ) {
				Say "NOTE | $case | the guest's own asking did not get them out; put out by the host's call"
				Invoke-Script $script:HostGame $slEject | Out-Null
			}
			foreach ( $side in @( @{ On = $script:HostGame; Name = 'host' }, @{ On = $script:GuestGame; Name = 'guest' } ) ) {
				$got = ''
				for ( $i = 0; $i -lt 30 -and -not $got; $i++ ) { Start-Sleep -Milliseconds 500; $got = Invoke-Script $side.On 'return Game.Scripting.Globals.Get<string>( "sl.out", "" );' }
				if ( -not $got ) { Judge $case "$( $side.Name ) recorded" $false; continue }
				$ghost, $slowest, $off, $gap, $rise, $steps = "$got".Split( '|' )
				foreach ( $line in "$steps".Split( '/' ) ) { Say "NOTE | $case | $( $side.Name ) | $( $line.Trim() )" }
				Say "MEASURE | $case | $( $side.Name ): ghost $ghost, slowest craft $slowest, off $off, highest upward $rise, velocity gap $gap"
				if ( $speed ) {
					# The released version's furthest, and one physics step of the craft.
					$far = $( if ( $try.Light ) { 78 } elseif ( $speed -eq 800 ) { 797 } else { 79 } ) + $speed / 50
					Judge $case "$( $side.Name ): the craft is not slowed (slowest $slowest)" ( [double] $slowest -ge 0.9 * $speed - 1 )
					Judge $case "$( $side.Name ): the guest is not thrown upward ($rise)" ( [double] $rise -le 0 )
					Judge $case "$( $side.Name ): the guest is left no further behind than on the released version ($off of $far)" ( [double] $off -le $far )
				}
				else { Judge $case "$( $side.Name ): nothing ghosts or pushes (ghost $ghost, up $rise, gap $gap, off $off)" ( $ghost -eq '0' -and [double] $rise -le 0 -and [double] $gap -le 40 -and [double] $off -le 80 ) }
			}
			# Long enough for a fall after being thrown up to land.
			Start-Sleep -Seconds 4
			$after = Invoke-Script $script:HostGame $slHealth
			Say "MEASURE | $case | the guest's health: $health before, $after after"
			$most = if ( $speed ) { 10 } else { 0 }
			Judge $case "the guest loses no more than $most health ($health to $after)" ( $after -ne 'no player' -and [double] $health - [double] $after -le $most )
		}
	}
	catch { $script:Failed.Add( "standing up: $_" ); Say "FAIL | standing up | $_" }
	finally { Invoke-Script $script:HostGame 'foreach ( var old in Game.ActiveScene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && x.Name.StartsWith( "sl_" ) ).ToArray() ) old.DestroyImmediate(); return "";' | Out-Null }
}
