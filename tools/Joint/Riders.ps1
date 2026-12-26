# Covers: safeguard
<#
.SYNOPSIS
Safeguard with two players: a loaded hoverball platform under a stranger, and sharing one build.

.DESCRIPTION
Only defines Test-JointRiders (the motion guards' own test, host alone) and Test-JointRidersGuest, for the joint runner.
The rig and its helpers are those of Ghosting.ps1, which is read in here for its definitions; that file also plays the
rides (a flying cabin, a platform let go before it rises, a tray on a moving deck, a flung plate). The host and the guest
share nothing with each other except where a case says so, and the rules are the defaults.

Hoverball: a stranger stands beside a heavy loose load on a new hoverball platform while Up is held.
Sharing one build: a share of the build with a Button opens nothing of the build with a Light, also once a Sandbox wire
joins the two.
#>
. "$PSScriptRoot\Ghosting.ps1"

$script:RiderAnchor = @'
Put( "jd_anchor", new Vector3( -700, 900, 6 ), new Vector3( 40, 40, 12 ), false, 0, Color.White );
return Finish();
'@

# A platform held by a new hoverball, with a load lying loose on it. All frozen until the case lets it go.
$script:RiderHover = @'
var at = new Vector3( -700, 0, 40 );
var plate = Put( "jd_hov", at, new Vector3( 240, 160, 12 ), false, 1000, Color.White );
Put( "jd_load", at + new Vector3( -40, 0, 31.5f ), new Vector3( 50, 50, 50 ), false, 400, Color.Orange );
var part = Part( "physics.hoverball", "jd_ball", at + new Vector3( 100, 60, 6 ), Vector3.Up, plate );
var on = Part( "input.constant", "jd_on", new Vector3( -700, -300, 20 ), Vector3.Up ) as CircuitConstant;
var up = Part( "input.constant", "jd_up", new Vector3( -700, -340, 20 ), Vector3.Up ) as CircuitConstant;
if ( part is null || on is null || up is null ) return Done();
var ball = part as CircuitHoverball;
ball.Strength = 10;
ball.Speed = 80;
on.Value = 1; on.RunEvaluate(); Wire( on, "Out", part, "On" );
up.Value = 0; up.RunEvaluate(); Wire( up, "Out", part, "Up" );
return Finish();
'@
$script:RiderHoverGo = @'
var ball = Game.ActiveScene.GetAllComponents<CircuitHoverball>().First( x => x.WireLabel == "jd_ball" );
var all = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && (x.Name == "jd_hov" || x.Name == "jd_load") ).ToList();
all.Add( ball.GameObject.Root );
foreach ( var go in all )
	foreach ( var body in go.GetComponentsInChildren<Rigidbody>() ) { body.Gravity = true; body.MotionEnabled = true; }
// A Hoverball lifts everything alike and keeps nothing level, in every version so far. The load and the guest stand off the
// plate's middle, so it would tip over. That is not what this case asks.
var plate = all.First( x => x.Name == "jd_hov" ).GetComponent<Rigidbody>();
var level = plate.Locking;
level.Pitch = true;
level.Roll = true;
plate.Locking = level;
return "";
'@
# Where the plate and its one hoverball are, to tell a sinking or tipping platform from one that lifts.
$script:RiderHoverSay = @'
var plate = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_hov" && x.Root == x );
var ball = Game.ActiveScene.GetAllComponents<CircuitHoverball>().First( x => x.WireLabel == "jd_ball" );
var c = System.Globalization.CultureInfo.InvariantCulture;
return "plate z " + plate.WorldPosition.z.ToString( "0.#", c ) + " up.z " + plate.WorldRotation.Up.z.ToString( "0.###", c ) + ", ball z " + ball.WorldPosition.z.ToString( "0.#", c ) + " says Z " + ball.Output( "Z" ).Number.ToString( "0.#", c );
'@
$script:RiderHoverUp = @'
var up = Game.ActiveScene.GetAllComponents<CircuitConstant>().First( x => x.WireLabel == "jd_up" );
up.Value = float.Parse( "__UP__", System.Globalization.CultureInfo.InvariantCulture );
up.RunEvaluate();
return "";
'@
$script:RiderHoverZ = 'return Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_hov" && x.Root == x ).WorldPosition.z.ToString( "0.#", System.Globalization.CultureInfo.InvariantCulture );'
$script:RiderHoverActive = 'return Game.ActiveScene.GetAllComponents<CircuitHoverball>().First( x => x.WireLabel == "jd_ball" ).Output( "Active" ).IsOn ? "yes" : "no";'

# B with a Button and C with a Light, two separate builds of the host's, frozen.
$script:RiderShare = @'
var block = new Vector3( 30, 30, 30 );
Put( "jd_b", new Vector3( -700, 60, 15.5f ), block, false, 25, Color.Yellow ).AddComponent<ButtonEntity>();
Put( "jd_c", new Vector3( -700, -60, 15.5f ), block, false, 25, Color.Magenta ).AddComponent<PointLightEntity>();
return Finish( new[] { new Vector3( -850, 0, 0 ), new Vector3( -850, 150, 0 ) } );
'@
$script:RiderShareReset = @'
foreach ( var name in new[] { "jd_b", "jd_c" } )
{
	var go = Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == name && x.Root == x );
	if ( !go.IsValid() ) continue;
	foreach ( var body in go.GetComponentsInChildren<Rigidbody>() ) { body.Velocity = Vector3.Zero; body.AngularVelocity = Vector3.Zero; body.MotionEnabled = false; }
	go.WorldPosition = new Vector3( -700, name == "jd_b" ? 60 : -60, 15.5f );
	go.WorldRotation = Rotation.Identity;
}
return "";
'@
$script:RiderShareOne = @'
var guest = Connection.All.First( x => !x.IsHost );
var target = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_b" && x.Root == x );
var player = Player.FindLocalPlayer();
player.Controller.EyeAngles = Rotation.LookAt( target.WorldPosition - player.EyeTransform.Position ).Angles();
SafeguardMenu.Request( "prop", target.Id, guest.Id, "build", 1 );
return ( SafeguardMenu.State().Reply ?? "" ).Split( (char)10 ).FirstOrDefault( x => x.StartsWith( "result=" ) ) ?? "no answer";
'@
# A wire as Sandbox's Linker leaves it: a ManualLink on each build, naming nobody.
$script:RiderWire = @'
var b = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_b" && x.Root == x );
var c = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_c" && x.Root == x );
var first = new GameObject( b, false, "link" );
var second = new GameObject( c, false, "link" );
first.AddComponent<ManualLink>().Body = second;
second.AddComponent<ManualLink>().Body = first;
second.NetworkSpawn( true, null );
first.NetworkSpawn( true, null );
return "";
'@
$script:RiderWired = @'
var b = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_b" && x.Root == x );
var c = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_c" && x.Root == x );
return b.GetComponentsInChildren<ManualLink>().Any( x => x.Body.IsValid() && x.Body.Root == c ) ? "yes" : "no";
'@
$script:RiderMoves = @'
var go = Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == "__ON__" && x.Root == x );
return !go.IsValid() ? "gone" : go.GetComponent<Rigidbody>().MotionEnabled ? "yes" : "no";
'@
$script:RiderForget = @'
( Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() as DuplicatorTool )?.Load( null );
return "";
'@
$script:RiderDuplicator = 'return Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() is DuplicatorTool ? "yes" : "no";'
$script:RiderCopied = @'
var tool = Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() as DuplicatorTool;
var json = tool?.CopiedJson ?? "";
return (json.Contains( "ButtonEntity" ) ? "button;" : ";") + (json.Contains( "PointLightEntity" ) ? "light;" : ";") + json.Length.ToString();
'@

# Keys let go and both players back on the ground, also after a case that failed.
function Invoke-RiderCase( [string] $Case, [scriptblock] $Body ) {
	try { Invoke-GhostCase $Case $Body }
	finally {
		try {
			Invoke-Rig $script:HostGame 'release reload;place 0 0 1' | Out-Null
			Invoke-Rig $script:GuestGame 'release reload;place 0 -60 1' | Out-Null
		}
		catch { Judge $Case "the players are put back: $_" $false }
	}
}
function Set-RiderStage( [string] $Stage ) {
	foreach ( $on in $script:HostGame, $script:GuestGame ) { Invoke-Rig $on 'expect' | Out-Null }
	Invoke-HostStage ( $script:GhostPut + "`n" + $Stage ) | Out-Null
	Wait-GhostScene 'jd_'
}
# Never a ghost and never passable, on both games.
function Test-RiderSolid( [string] $Case, [string[]] $Props ) {
	foreach ( $game in 'host', 'guest' ) {
		$r = Read-Rig $( if ( $game -eq 'host' ) { $script:HostGame } else { $script:GuestGame } )
		foreach ( $prop in $Props ) {
			$row = $r.Props[$prop]
			Judge $Case "$prop stays solid on the $game's game ($( Format-Ghost $row ))" ( $row.Ticks -ge 25 -and $row.Ghost -eq 0 -and $row.Passable -eq 0 )
		}
	}
}

# The old rules press as hard as a Hoverball saved before the new ones may.
$script:RiderHoverRules = @'
var ball = Game.ActiveScene.GetAllComponents<CircuitHoverball>().First( x => x.WireLabel == "jd_ball" );
ball.NewPush = __NEW__;
return ball.NewPush == __NEW__ ? "" : "the rules did not change";
'@
# Sandbox's own hoverball on the plate itself, ours off: raised as its own Up raises it, at 80 units a second.
$script:RiderStock = @'
var plate = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_hov" && x.Root == x );
var on = Game.ActiveScene.GetAllComponents<CircuitConstant>().First( x => x.WireLabel == "jd_on" );
on.Value = 0; on.RunEvaluate();
var body = plate.GetComponent<Rigidbody>();
var stock = plate.AddComponent<HoverballEntity>();
var ticks = 0;
var from = 0f;
Game.Scripting.Globals.Set( "joint.stock", "" );
IDisposable hook = null;
hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -2000, () =>
{
	if ( !stock.IsValid() || !plate.IsValid() ) { hook?.Dispose(); return; }
	ticks++;
	if ( ticks == 25 ) from = plate.WorldPosition.z;
	if ( ticks > 25 && ticks <= 190 ) stock.UpSignal( 0.8f );
	if ( ticks < 190 ) return;
	Game.Scripting.Globals.Set( "joint.stock", (plate.WorldPosition.z - from).ToString( "0.#", System.Globalization.CultureInfo.InvariantCulture ) );
	stock.Destroy();
	body.Gravity = true;
	body.Velocity = Vector3.Zero;
	on.Value = 1; on.RunEvaluate();
	hook?.Dispose();
}, "joint", "stock hoverball" );
return "";
'@
# A seat welded on beside the guest's place, once everything judged is over.
$script:RiderSeat = @'
var plate = scene.GetAllObjects( false ).First( x => x.Name == "jd_hov" && x.Root == x );
Seat( "jd_ride_chair", plate.WorldPosition + new Vector3( 60, -50, 6.5f ), plate );
return Finish();
'@
function Show-RiderStock( [string] $Case, [string] $Who ) {
	Invoke-Script $script:HostGame $script:RiderStock | Out-Null
	$box = @{}
	Wait-State -What 'Sandbox''s own hoverball has climbed' -Seconds 15 { $box.rise = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get( "joint.stock", "" );'; $box.rise }
	Say "NOTE | $Case | Sandbox's own hoverball, raised at 80 with $Who`: $( $box.rise ) units in 3.3 s"
	Start-Sleep -Seconds 1
}
function Set-RiderRules( [string] $New ) {
	$said = Invoke-Script $script:HostGame $script:RiderHoverRules.Replace( '__NEW__', $New )
	if ( $said ) { throw $said }
}
function Get-RiderHeight { [double]::Parse( ( Invoke-Script $script:HostGame $script:RiderHoverZ ), [cultureinfo]::InvariantCulture ) }
# How far the same platform climbs in three seconds of Up, told and not judged.
function Show-RiderClimb( [string] $Case, [string] $Who ) {
	$from = Get-RiderHeight
	$clock = [Diagnostics.Stopwatch]::StartNew()
	Invoke-Script $script:HostGame $script:RiderHoverUp.Replace( '__UP__', '1' ) | Out-Null
	Start-Sleep -Seconds 3
	$to = Get-RiderHeight
	$took = $clock.Elapsed.TotalSeconds
	Invoke-Script $script:HostGame $script:RiderHoverUp.Replace( '__UP__', '0' ) | Out-Null
	Say "NOTE | $Case | climb at Speed 80 with $Who`: $( [math]::Round( $to - $from, 1 ) ) units in $( [math]::Round( $took, 1 ) ) s"
	Start-Sleep -Seconds 1
}

function Test-RiderHover {
	Invoke-RiderCase 'Passenger on a loaded hoverball platform' {
		$case = 'Passenger on a loaded hoverball platform'
		Set-RiderStage $script:RiderHover
		Invoke-Rig $script:GuestGame 'place -640 0 47' | Out-Null
		Wait-State -What 'the guest is on the platform' { ( Read-Rig $script:GuestGame ).Ground -eq 'jd_hov' }
		Start-GhostAttack 'jd_hov', 'jd_load'
		Invoke-Script $script:HostGame $script:RiderHoverGo | Out-Null
		Say "NOTE | $case | known gap, not judged: a Hoverball does not keep an uneven build level, so the plate is kept from tipping here"
		Wait-State -What 'it holds for a second and a half' { ( Read-Rig $script:HostGame ).Props['jd_hov'].Ticks -ge 75 }
		Say "NOTE | $case | held, before Up: $( Invoke-Script $script:HostGame $script:RiderHoverSay )"
		Invoke-Script $script:HostGame $script:RiderHoverUp.Replace( '__UP__', '1' ) | Out-Null
		Start-Sleep -Seconds 3
		$active = Invoke-Script $script:HostGame $script:RiderHoverActive
		Say "NOTE | $case | after 3 s of Up: $( Invoke-Script $script:HostGame $script:RiderHoverSay )"
		Invoke-Script $script:HostGame $script:RiderHoverUp.Replace( '__UP__', '0' ) | Out-Null
		Start-Sleep -Seconds 1
		$h = ( Read-Rig $script:HostGame ).Props['jd_hov']
		$r = Read-Rig $script:GuestGame
		Judge $case "the hoverball was on and lifted with Up held (active $active, platform moved $( $h.Moved ), guest rose $( $r.Up ))" ( $active -eq 'yes' -and $r.Up -ge 20 )
		Judge $case "the passenger is still on it (on '$( $r.Ground )')" ( $r.Ground -eq 'jd_hov' )
		Test-RiderSolid $case 'jd_hov', 'jd_load'
		# What holds a climb back: the load, anybody aboard, or a guest aboard.
		try {
			Show-RiderClimb $case 'the guest and the load'
			Set-RiderRules 'false'
			try { Show-RiderClimb $case 'the guest and the load, by the old rules' } finally { Set-RiderRules 'true' }
			Say "NOTE | $case | the guest is on '$( ( Read-Rig $script:GuestGame ).Ground )'"
			Show-RiderStock $case 'the guest and the load'
			Invoke-Rig $script:GuestGame 'place -300 -60 1' | Out-Null
			Wait-Placed
			Show-RiderClimb $case 'only the load'
			Show-RiderStock $case 'only the load'
			Invoke-Rig $script:HostGame "place -640 0 $( ( ( Get-RiderHeight ) + 7 ).ToString( '0.#', [cultureinfo]::InvariantCulture ) )" | Out-Null
			Wait-State -What 'the host is on the platform' { ( Read-Rig $script:HostGame ).Ground -eq 'jd_hov' }
			Show-RiderClimb $case 'the host and the load'
			# What players are told to do about it: the guest sits.
			Invoke-Rig $script:HostGame 'place 0 0 1' | Out-Null
			Wait-Placed
			Invoke-HostStage ( $script:GhostPut.Substring( $script:GhostPut.IndexOf( 'var guest' ) ) + "`n" + $script:RiderSeat ) | Out-Null
			Invoke-Rig $script:GuestGame "place -640 10 $( ( ( Get-RiderHeight ) + 7 ).ToString( '0.#', [cultureinfo]::InvariantCulture ) )" | Out-Null
			Wait-Placed
			Wait-State -What 'the guest is on the platform again' { ( Read-Rig $script:GuestGame ).Ground -eq 'jd_hov' }
			Invoke-Rig $script:GuestGame 'sit jd_ride_chair' | Out-Null
			Wait-State -What 'the guest sits' { ( Read-Rig $script:GuestGame ).Seated }
			try {
				Show-RiderClimb $case 'the guest in a seat and the load'
				Say "NOTE | $case | the guest is still seated: $( ( Read-Rig $script:GuestGame ).Seated )"
			}
			finally {
				Invoke-Rig $script:GuestGame 'leave jd_ride_chair' | Out-Null
				Wait-State -What 'the guest is up' { -not ( Read-Rig $script:GuestGame ).Seated }
			}
		}
		catch { Say "NOTE | $case | the climbs could not be compared: $_" }
	}
}

# --- Sharing one build ---

function Reset-RiderShare {
	foreach ( $on in $script:HostGame, $script:GuestGame ) { Invoke-Rig $on 'stop;release attack1;release attack2;release reload' | Out-Null }
	Invoke-Script $script:HostGame $script:RiderShareReset | Out-Null
	Start-Sleep -Milliseconds 300
}
# The guest tries to lift a block with the Physgun. Returns how far the host saw it move.
function Get-GuestGrab( [string] $Name, [int] $Y ) {
	Reset-RiderShare
	Invoke-Rig $script:GuestGame "place -850 0 1;physgun;aim -700 $Y 15" | Out-Null
	Wait-State -What "the guest aims at $Name" { $r = Read-Rig $script:GuestGame; $r.Physgun -and $r.Aimed -and $r.OnGround }
	Start-GhostAttack 'jd_b', 'jd_c'
	Invoke-Rig $script:GuestGame 'press attack1' | Out-Null
	Start-Sleep -Milliseconds 500
	Invoke-Rig $script:GuestGame "sweep -700 $Y 80 0.8" | Out-Null
	Start-Sleep -Milliseconds 1300
	$moved = ( Read-Rig $script:HostGame ).Props[$Name].Moved
	Invoke-Rig $script:GuestGame 'release attack1' | Out-Null
	Start-Sleep -Milliseconds 300
	return $moved
}
function Get-HostGrab( [string] $Name, [int] $Y ) {
	Reset-RiderShare
	Set-GhostRoles 'host'
	Start-GhostAttack 'jd_b', 'jd_c'
	Start-GhostGrab $Name '-850 150 1' "-700 $Y 15"
	Invoke-Rig $script:HostGame "sweep -700 $Y 80 0.8" | Out-Null
	Wait-GhostSweep
	Start-Sleep -Milliseconds 300
	$moved = ( Read-Rig $script:HostGame ).Props[$Name].Moved
	Stop-GhostGrab
	return $moved
}
# The guest presses R on a frozen block. Returns whether that block of the second name moves afterwards.
function Get-GuestUnfreeze( [string] $Aim, [int] $Y, [string] $Watch ) {
	Reset-RiderShare
	Invoke-Rig $script:GuestGame "place -850 0 1;physgun;look $Aim" | Out-Null
	Wait-State -What "the guest aims at $Aim" { $r = Read-Rig $script:GuestGame; $r.Physgun -and $r.Aimed }
	Invoke-Rig $script:GuestGame 'press reload 0.15' | Out-Null
	Start-Sleep -Seconds 1
	return Invoke-Script $script:HostGame $script:RiderMoves.Replace( '__ON__', $Watch )
}
function Invoke-GuestTool( [string] $Tool, [string] $Prop, [string] $Key ) {
	Reset-RiderShare
	Invoke-Rig $script:GuestGame "place -850 0 1;tool $Tool" | Out-Null
	if ( $Tool -eq 'remover' ) { Wait-State -What 'the guest has the Remover' { ( Read-Rig $script:GuestGame ).Tool -eq 'remover' } }
	else {
		Wait-State -What 'the guest has the Duplicator' { ( Invoke-Script $script:GuestGame $script:RiderDuplicator ) -eq 'yes' }
		Invoke-Script $script:GuestGame $script:RiderForget | Out-Null
	}
	Invoke-Rig $script:GuestGame "look $Prop" | Out-Null
	Wait-State -What "the guest looks at $Prop" { ( Read-Rig $script:GuestGame ).Aimed }
	Start-Sleep -Milliseconds 700
	Invoke-Rig $script:GuestGame "press $Key 0.15" | Out-Null
	Start-Sleep -Seconds 2
}
function Get-GuestCopy( [string] $Prop ) {
	Invoke-GuestTool 'duplicator' $Prop 'attack2'
	$part = ( Invoke-Script $script:GuestGame $script:RiderCopied ).Split( ';' )
	[pscustomobject]@{ Button = $part[0] -eq 'button'; Light = $part[1] -eq 'light'; Length = [int] $part[2] }
}
# One try by itself, so that one that cannot be steered does not stop the others.
function Test-RiderTry( [string] $Case, [string] $What, [scriptblock] $Try ) {
	try { $got = & $Try; Judge $Case "$What ($( $got.Text ))" $got.Ok }
	catch { Judge $Case "$What`: could not be played: $_" $false }
}

function Test-RiderSharing {
	Invoke-RiderCase 'Sharing one build' {
		$case = 'Sharing one build'
		Set-RiderStage $script:RiderShare
		Set-GhostShared $false
		Invoke-Rig $script:HostGame 'place -580 60 1' | Out-Null
		Start-Sleep -Milliseconds 500
		$clock = [Diagnostics.Stopwatch]::StartNew()
		do { $reply = Invoke-Script $script:HostGame $script:RiderShareOne; if ( $reply -eq 'result=ok' ) { break }; Start-Sleep -Milliseconds 300 } while ( $clock.Elapsed.TotalSeconds -lt 5 )
		if ( $reply -ne 'result=ok' ) { throw "Safeguard refused to share B: $reply" }
		Judge $case 'sharing B shares not all of the host''s builds' ( ( Invoke-Script $script:HostGame $script:GhostShared ) -eq 'no' )

		Test-RiderTry $case 'before any wire the guest grabs B' { $m = Get-GuestGrab 'jd_b' 60; @{ Text = "moved $m"; Ok = $m -gt 20 } }
		Test-RiderTry $case 'before any wire the guest cannot grab C' { $m = Get-GuestGrab 'jd_c' -60; @{ Text = "moved $m"; Ok = $m -lt 5 } }
		Test-RiderTry $case 'before any wire the guest copies B, so the copy try is real' {
			$got = Get-GuestCopy 'jd_b'; @{ Text = "button $( $got.Button ), light $( $got.Light ), $( $got.Length ) characters"; Ok = $got.Button -and -not $got.Light }
		}

		Reset-RiderShare
		Say "NOT PLAYED | $case | wiring B to C with the Linker's own input; the link is made on the host as SafeguardProtectionTests makes it"
		Invoke-Script $script:HostGame $script:RiderWire | Out-Null
		Wait-State -What 'the link is there' { ( Invoke-Script $script:HostGame $script:RiderWired ) -eq 'yes' }
		Judge $case 'a wire joins B and C' $true
		Start-Sleep -Seconds 2

		Test-RiderTry $case 'wired, the guest still cannot grab C' { $m = Get-GuestGrab 'jd_c' -60; @{ Text = "moved $m"; Ok = $m -lt 5 } }
		Test-RiderTry $case 'wired, R on C does not unfreeze it' { $s = Get-GuestUnfreeze 'jd_c' -60 'jd_c'; @{ Text = "C moves: $s"; Ok = $s -eq 'no' } }
		Test-RiderTry $case 'wired, R on B does not unfreeze C' { $s = Get-GuestUnfreeze 'jd_b' 60 'jd_c'; @{ Text = "C moves: $s"; Ok = $s -eq 'no' } }
		Test-RiderTry $case 'wired, the guest cannot remove C' {
			Invoke-GuestTool 'remover' 'jd_c' 'attack1'
			$s = Invoke-Script $script:HostGame $script:RiderMoves.Replace( '__ON__', 'jd_c' )
			@{ Text = "C: $( if ( $s -eq 'gone' ) { 'gone' } else { 'there' } )"; Ok = $s -ne 'gone' }
		}
		Test-RiderTry $case 'wired, the guest cannot copy C' {
			$got = Get-GuestCopy 'jd_c'; @{ Text = "light $( $got.Light ), $( $got.Length ) characters"; Ok = -not $got.Light }
		}
		Test-RiderTry $case 'wired, a copy of B does not bring C' {
			$got = Get-GuestCopy 'jd_b'; @{ Text = "button $( $got.Button ), light $( $got.Light )"; Ok = $got.Button -and -not $got.Light }
		}
		Test-RiderTry $case 'wired, the guest still grabs B' { $m = Get-GuestGrab 'jd_b' 60; @{ Text = "moved $m"; Ok = $m -gt 20 } }
		Test-RiderTry $case 'the host grabs B' { $m = Get-HostGrab 'jd_b' 60; @{ Text = "moved $m"; Ok = $m -gt 20 } }
		Test-RiderTry $case 'the host grabs C' { $m = Get-HostGrab 'jd_c' -60; @{ Text = "moved $m"; Ok = $m -gt 20 } }
		# Last, as it takes B away: the Remover's click was a real one.
		Test-RiderTry $case 'the guest removes B, so the Remover try is real' {
			Invoke-GuestTool 'remover' 'jd_b' 'attack1'
			$s = Invoke-Script $script:HostGame $script:RiderMoves.Replace( '__ON__', 'jd_b' )
			@{ Text = "B: $( if ( $s -eq 'gone' ) { 'gone' } else { 'there' } )"; Ok = $s -eq 'gone' }
		}
		Set-GhostShared $false
	}
}

function Test-JointRiders {
	try {
		$said = Invoke-Script $script:HostGame 'return SafeguardMotionTests.Run();'
		Say "NOTE | Motion guards | SafeguardMotionTests.Run(): '$said'"
		Judge 'Motion guards' 'SafeguardMotionTests passes' ( $said -eq '' )
	}
	catch { $script:Failed.Add( "Motion guards: $_" ); Say "FAIL | Motion guards | $_" }
}

function Test-JointRidersGuest {
	$whole = [Diagnostics.Stopwatch]::StartNew()
	$rigged = [Collections.ArrayList]::new()
	try {
		Start-GhostScene $script:RiderAnchor 'jd_' $rigged
		Say "TIME | Scene ready | $( [int]$whole.Elapsed.TotalSeconds ) s"
		foreach ( $case in 'Test-RiderHover', 'Test-RiderSharing' ) {
			try { & $case }
			catch { $script:Failed.Add( "$case`: $_" ); Say "FAIL | $case | $_" }
		}
	}
	finally {
		Stop-GhostScene $rigged
		Say "TIME | Riders in all | $( [int]$whole.Elapsed.TotalSeconds ) s"
	}
}
