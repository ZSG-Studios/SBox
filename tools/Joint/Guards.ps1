# Covers: safeguard
<#
.SYNOPSIS
Safeguard's motion guards with two players: they stop a stranger's flying and piled up props, and leave ordinary building alone.

.DESCRIPTION
Only defines Test-JointGuardsGuest, for the joint runner (joint-case-interface.md): it needs the host and a joined guest.
The rig and its helpers are those of Ghosting.ps1, which is read in here for its definitions.

Drop from 1500 units, beside a control Safeguard does not watch; throw and punt at the host; flick a joined pair, and one that
carries a hoverball. Then the limits: buttons on frozen props do not use them up, loose props do, and a pile of joined props is
over the player's and the server's. Then lag, with someone seated in the pile. Then sharing: what a stranger may not join, what a chosen
player may, and an owner who keeps the use of their build while it carries another player's part.
Limits are read from the running rules, not written here.
#>
. "$PSScriptRoot\Ghosting.ps1"

# As the stage places it, at rest.
$script:PuntBack = @'
var go = scene.GetAllObjects( false ).First( x => x.Name == "jd_punt" );
var body = go.GetComponent<Rigidbody>();
go.WorldPosition = new Vector3( -700 + 150 * MathF.Sin( MathF.PI / 3 ), -220 + 150 * MathF.Cos( MathF.PI / 3 ), 13.5f );
go.WorldRotation = Rotation.Identity;
body.Velocity = default;
body.AngularVelocity = default;
return Done();
'@

# Where the punt's crate is, what may move it and what this player's view hits.
$script:PuntSeen = @'
var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_punt" );
var body = go.GetComponent<Rigidbody>();
var me = Player.FindLocalPlayer();
var camera = Game.ActiveScene.Camera;
var hit = Game.ActiveScene.Trace.Ray( camera.WorldPosition, camera.WorldPosition + camera.WorldRotation.Forward * 600 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
return $"crate at {go.WorldPosition}, {go.WorldPosition.Distance( camera.WorldPosition ):0} from the eye, motion {body.MotionEnabled}, mass {body.Mass:0}, proxy {go.IsProxy}, tags {string.Join( " ", go.Tags.TryGetAll() )}; the view hits {(hit.Hit ? hit.GameObject.Root.Name : "nothing")} at {hit.Distance:0}; own health {me.Health:0}";
'@

# The guest's props, more than 250 units from what is not meant to meet them.
$script:GuardStage = @'
var tall = new Vector3( -700, 0, 1525 );
Put( "jd_drop", tall, crate, false, 100, Color.Magenta, guest );
var control = Put( "jd_control", tall.WithX( -300 ), crate, false, 100, Color.White );
control.GetComponent<Ownable>()?.Destroy();
if ( scene.Trace.Ray( Vector3.Up * 100, tall + Vector3.Up * 50 ).WithoutTags( Mark, "player" ).Run().Hit ) problems.Add( "no 1500 units of free air" );
Put( "jd_throw", Bear( 0, 60, 13.5f ), new Vector3( 26, 26, 26 ), true, 25, Color.Magenta, guest );
Put( "jd_punt", Bear( 60, 150, 13.5f ), new Vector3( 26, 26, 26 ), true, 25, Color.Magenta, guest );
// Taken by the small handle on top.
foreach ( var name in new[] { "jd_flick", "jd_hover" } )
{
	var degrees = name == "jd_flick" ? 100f : -100f;
	var low = Put( name, Bear( degrees, 250, 25.5f ), crate, true, 100, Color.Magenta, guest );
	CircuitPhysics.Join( Put( name + "_top", Bear( degrees, 250, 58.5f ), new Vector3( 16, 16, 16 ), true, 5, Color.Red, guest ), low, true );
	if ( name != "jd_hover" ) continue;
	var ball = GameObject.Clone( "entities/hoverball/hoverball.prefab", new CloneConfig { Transform = new Transform( Bear( degrees, 285, 25.5f ) ), StartEnabled = true } );
	if ( !ball.IsValid() ) { problems.Add( "no hoverball" ); continue; }
	ball.Name = "jd_hover_ball";
	Own( ball );
	Ownable.Set( ball, guest );
	CircuitPhysics.Join( ball, low, true );
	made.Add( ball );
}
return Finish( new[] { new Vector3( -700, 0, 0 ), new Vector3( -700, -220, 0 ), new Vector3( -300, 0, 0 ), new Vector3( 0, 0, 0 ) } );
'@

# Everything of before goes, except the rig. The guest's buttons sit loose on frozen props of their own; the crate is the newest.
$script:GuardButtons = @'
for ( var i = 0; i < 45; i++ )
{
	var at = new Vector3( 200 + i % 9 * 60, 300 + i / 9 * 60, 6 );
	var on = Put( "jd_base_" + i, at, new Vector3( 30, 30, 12 ), false, 0, Color.White, guest );
	var button = Part( "input.button", "jd_button_" + i, at.WithZ( 12 ), Vector3.Up, on );
	if ( button is null ) continue;
	var root = button.GameObject.Root;
	root.Name = "jd_button_" + i;
	Ownable.Set( root, guest );
	foreach ( var body in root.GetComponentsInChildren<Rigidbody>() ) body.MotionEnabled = true;
}
Put( "jd_crate", Bear( 60, 150, 13.5f ), new Vector3( 26, 26, 26 ), true, 25, Color.Magenta, guest );
return Finish();
'@
$script:GuardLoose = @'
for ( var i = 0; i < 45; i++ )
	Put( "jd_loose_" + i, new Vector3( 200 + i % 9 * 40, 300 + i / 9 * 40, 10.5f ), new Vector3( 20, 20, 20 ), true, 10, Color.Magenta, guest );
return Finish();
'@
# The guest's pile: 32 builds of ten, the first with a seat. The host's own craft with a seat stands by. The box round the
# guest is spawned last of all, behind everything else that has to be sent to them.
$script:GuardPile = @'
var deck = Put( "jd_craft", new Vector3( -100, 0, 8.5f ), new Vector3( 160, 160, 12 ), true, 200, Color.Blue, null, false );
CircuitPhysics.Join( Put( "jd_craft_wall", new Vector3( -100, 74, 40 ), new Vector3( 160, 10, 50 ), true, 50, Color.Blue, null, false ), deck, true );
Seat( "jd_craft_chair", new Vector3( -100, 0, 15 ), deck );
for ( var row = 0; row < 32; row++ )
{
	GameObject last = null;
	for ( var i = 0; i < 10; i++ )
	{
		var part = Put( $"jd_pile_{row}_{i}", new Vector3( 200 + i * 18, 300 + row * 24, 8.5f ), new Vector3( 16, 16, 16 ), true, 10, Color.Magenta, guest );
		if ( last is not null ) CircuitPhysics.Join( part, last, true );
		last = part;
	}
	if ( row == 0 ) Seat( "jd_pile_chair", new Vector3( 281, 260, 1 ), last, guest );
}
var late = Put( "jd_late", new Vector3( -700, 0, 35 ), new Vector3( 36, 36, 70 ), false, 0, Color.Yellow );
Finish();
Announce( late, me );
return Done();
'@
# Loose props of the guest; groups of the pile that are half frozen; the host's craft; the server's loose props; the limits.
$script:GuardCount = @'
bool Loose( GameObject x ) => x.GetComponentsInChildren<Rigidbody>().Any( b => b.MotionEnabled );
var all = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "jd_" ) && x.Name != "jd_control" ).ToList();
var pile = all.Where( x => x.Name.StartsWith( "jd_pile_" ) && x.Name != "jd_pile_chair" ).GroupBy( x => x.Name.Split( '_' )[2] ).ToList();
var half = pile.Count( x => x.Any( Loose ) && !x.All( Loose ) );
var mine = all.Count( x => x.GetComponent<Ownable>()?.Owner is { } who && !who.IsHost && Loose( x ) );
var total = Game.ActiveScene.GetAllComponents<SafeguardPropSafety>().Count( x => Loose( x.GameObject ) );
var craft = all.Where( x => x.Name.StartsWith( "jd_craft" ) ).All( Loose );
var buttons = all.Count( x => x.Name.StartsWith( "jd_button_" ) && Loose( x ) );
var rules = SafeguardHost.For( Game.ActiveScene ).Physics.Rules;
return $"{mine};{half};{(craft ? 1 : 0)};{total};{buttons};{rules.MaxUnfrozenPerPlayer};{rules.MaxUnfrozenTotal};{rules.MaxUnfrozenBodiesPerPlayer}";
'@
$script:GuardClear = 'foreach ( var go in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && x.Name.StartsWith( "jd_" ) ).ToArray() ) go.Destroy(); return "";'

# What the last seconds' notices say on that game.
$script:GuardNotices = @'
IEnumerable<Sandbox.UI.Panel> Under( Sandbox.UI.Panel from ) => from.Children.SelectMany( x => Under( x ).Prepend( x ) );
var said = Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( x => x.GetPanel() ).Where( x => x is not null )
	.SelectMany( x => Under( x ).OfType<Sandbox.UI.Label>() ).Select( x => x.Text ?? "" ).Where( x => x.Contains( "Safeguard" ) );
return new { text = string.Join( " / ", said.Distinct() ) };
'@
# Safeguard's own step, run once more at the start of 50 ticks, where it does the work the real one then finds done.
$script:GuardCost = @'
var token = new GameObject( true, "joint_cost" );
token.Tags.Add( "workshop_picture" );
var physics = SafeguardHost.For( Game.ActiveScene ).Physics;
double sum = 0, most = 0;
var ticks = 0;
Game.Scripting.Globals.Set( "joint.cost", "" );
// Taken away when done: one left behind throws on every tick once other code changes.
IDisposable hook = null;
hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -2000, () =>
{
	if ( !token.IsValid() ) return;
	var clock = DateTime.UtcNow;
	physics.FixedTick();
	var took = (DateTime.UtcNow - clock).TotalMilliseconds;
	sum += took;
	most = Math.Max( most, took );
	if ( ++ticks < 50 ) return;
	Game.Scripting.Globals.Set( "joint.cost", (sum / ticks).ToString( "0.000", System.Globalization.CultureInfo.InvariantCulture ) + ";" + most.ToString( "0.000", System.Globalization.CultureInfo.InvariantCulture ) );
	token.Destroy();
	hook?.Dispose();
}, "joint", "cost" );
return "";
'@
# Eight frames of a fifth of a second. The pile and the craft are nudged first: lag is blamed only on what is awake.
$script:GuardSpike = @'
Game.Scripting.Run<string>( "foreach ( var go in Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && (x.Name.StartsWith( \"jd_pile_\" ) || x.Name.StartsWith( \"jd_craft\" )) ).ToArray() ) foreach ( var body in go.GetComponentsInChildren<Rigidbody>() ) if ( body.MotionEnabled ) body.Velocity = new Vector3( 0, 0, 20 ); return \"\";" );
var frames = 0;
var token = new GameObject( true, "joint_spike" );
Action step = () =>
{
	if ( !token.IsValid() ) return;
	System.Threading.Thread.Sleep( 200 );
	if ( ++frames >= 8 ) token.Destroy();
};
using var hook = Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "spike" );
while ( token.IsValid() ) await Task.Delay( 100, cancellationToken );
return new { text = "done" };
'@

# The guest's block and the host's side by side, and the guest's small craft that carries a part of the host's.
$script:GuardShareStage = @'
var block = new Vector3( 30, 30, 30 );
Put( "jd_mine", new Vector3( -400, 60, 15 ), block, false, 25, Color.Yellow );
Put( "jd_theirs", new Vector3( -400, 20, 15 ), block, false, 25, Color.Magenta, guest );
var first = Put( "jd_own", new Vector3( -400, -60, 15 ), block, false, 25, Color.Magenta, guest );
CircuitPhysics.Join( Put( "jd_own_back", new Vector3( -369, -60, 15 ), block, false, 25, Color.Magenta, guest ), first, true );
// Welded on by the host as the Weld tool does it, with an owner on the weld: Safeguard asks who placed a joint.
var part = Put( "jd_part", new Vector3( -400, -91, 15 ), block, false, 25, Color.Yellow );
var between = new Vector3( -400, -75.5f, 15 );
var anchor = new GameObject( first, false, "weld" );
anchor.WorldPosition = between;
anchor.Tags.Add( "constraint" );
var weld = new GameObject( part, false, "weld" );
weld.WorldPosition = between;
weld.Tags.Add( "constraint" );
var joint = weld.AddComponent<FixedJoint>();
joint.Attachment = Joint.AttachmentMode.Auto;
joint.Body = anchor;
joint.AngularFrequency = 0;
joint.LinearFrequency = 0;
Ownable.Set( weld, me );
Ownable.Set( anchor, me );
anchor.Enabled = true;
weld.Enabled = true;
return Finish( new[] { new Vector3( -520, 0, 0 ) } );
'@
$script:GuardJoined = @'
bool Is( GameObject a, GameObject b ) => a.IsValid() && b.IsValid() && (a.Root.Name == "jd_mine" && b.Root.Name == "jd_theirs" || a.Root.Name == "jd_theirs" && b.Root.Name == "jd_mine");
return Game.ActiveScene.GetAllComponents<FixedJoint>().Any( x => Is( x.GameObject, x.Body ) ) ? "yes" : "no";
'@

function Set-GuardTotal( [int] $To ) {
	Invoke-Script $script:HostGame "SafeguardHost.For( Game.ActiveScene ).Physics.Rules.MaxUnfrozenTotal = $To; return `"`";" | Out-Null
}
function Get-GuardCount {
	$n = @( ( Invoke-Script $script:HostGame $script:GuardCount ).Split( ';' ) | ForEach-Object { [int]$_ } )
	[pscustomobject]@{ Guest = $n[0]; Half = $n[1]; Craft = $n[2] -eq 1; Total = $n[3]; Buttons = $n[4]; PerPlayer = $n[5]; Most = $n[6]; Parts = $n[7] }
}
# The stage's head without the part that removes what is there.
function Add-GuardStage( [string] $Stage ) {
	Invoke-HostStage ( $script:GhostPut.Substring( $script:GhostPut.IndexOf( 'var guest' ) ) + "`n" + $Stage ) | Out-Null
}
function Clear-GuardProps {
	Start-GhostNothing
	Invoke-Script $script:HostGame $script:GuardClear | Out-Null
	Wait-State -What 'the old props are gone' -Seconds 10 { ( Invoke-Script $script:GuestGame 'return Game.ActiveScene.GetAllObjects( false ).Any( x => x.Name.StartsWith( "jd_" ) ) ? "no" : "yes";' ) -eq 'yes' }
}
function Start-GhostNothing { foreach ( $on in $script:HostGame, $script:GuestGame ) { Invoke-Rig $on 'expect' | Out-Null } }
function Wait-GuardNotice( [string] $Case, [string] $Why ) {
	$box = @{ text = '' }
	try { Wait-State -What 'the notice' -Seconds 4 { $box.text = "$( ( Invoke-Code $script:GuestGame $script:GuardNotices ).text )"; $box.text } } catch { }
	Judge $Case "the guest is told $Why ('$( $box.text )')" ( [bool]$box.text )
}
# After the hand: capped from the second tick on, and never stopped in the air.
function Test-Released( [string] $Case, [string[]] $Props, [double] $HandSpeed ) {
	Wait-State -What 'a quarter second after letting go' -Seconds 5 { ( Read-Rig $script:HostGame ).Props[$Props[0]].Free -ge 20 }
	$h = Read-Rig $script:HostGame
	$most = [int]( Invoke-Script $script:HostGame 'return SafeguardHost.For( Game.ActiveScene ).Physics.Rules.MaxThrowSpeed.ToString();' )
	if ( $HandSpeed ) {
		$fast = ( $Props | ForEach-Object { $h.Props[$_].HeldSpeed } | Measure-Object -Maximum ).Maximum
		Judge $Case "it is swung faster than $HandSpeed in the hand ($fast), so the try was real" ( $fast -ge $HandSpeed )
	}
	foreach ( $prop in $Props ) {
		$row = $h.Props[$prop]
		# One tick of gravity is 16 units a second.
		if ( $row.FreeSpeed -gt $most + 20 ) { Say "NOTE | $Case | $prop after letting go, on the host's game:$( Invoke-Rig $script:HostGame "after $prop" )" }
		Judge $Case "$prop is no faster than the limit after it ($( $row.FreeSpeed ) of $most)" ( $row.FreeSpeed -gt 0 -and $row.FreeSpeed -le $most + 20 )
		Judge $Case "$prop is not frozen in the air ($( $row.FreeFrozen ) ticks)" ( $row.FreeFrozen -eq 0 )
	}
}
# One click of the tool in the guest's hand on a prop.
function Invoke-GuardClick( [string] $Prop ) {
	Invoke-Rig $script:GuestGame "look $Prop" | Out-Null
	Wait-State -What "the guest looks at $Prop" -Seconds 5 { ( Read-Rig $script:GuestGame ).Aimed }
	Invoke-Rig $script:GuestGame 'press attack1 0.15' | Out-Null
	Wait-State -What 'the click is over' -Seconds 5 { ( Read-Rig $script:GuestGame ).Keys -eq 0 }
}
function Set-GuardTool( [string] $Tool ) {
	Invoke-Rig $script:GuestGame "tool $Tool" | Out-Null
	Wait-State -What "the guest has the $Tool tool" -Seconds 10 { ( Read-Rig $script:GuestGame ).Tool -eq $Tool }
}
function Invoke-GuardWeld {
	Set-GuardTool 'weld'
	Invoke-GuardClick 'jd_theirs'
	Invoke-GuardClick 'jd_mine'
}

function Test-JointGuardsGuest {
	$whole = [Diagnostics.Stopwatch]::StartNew()
	$rigged = [Collections.ArrayList]::new()
	try {
		Start-GhostScene $script:GuardStage 'jd_' $rigged
		Set-GhostRoles 'guest'
		Say "TIME | Scene ready | $( [int]$whole.Elapsed.TotalSeconds ) s"

		# The guest unfreezes it high over the host by taking it, and lets go. The control is let go by the host's game.
		Invoke-GhostCase 'Drop from 1500' {
			Set-GhostVictim '-700 0 1'
			Start-GhostGrab 'jd_drop' '-700 -220 1' '-700 0 1500'
			Start-GhostAttack 'jd_drop', 'jd_control'
			Invoke-Script $script:HostGame 'Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_control" ).GetComponent<Rigidbody>().MotionEnabled = true; return "";' | Out-Null
			Stop-GhostGrab
			Wait-State -What 'both have fallen' -Seconds 15 { $r = ( Read-Rig $script:HostGame ).Props; $r['jd_drop'].Fell -gt 0 -and $r['jd_control'].Fell -gt 0 }
			Wait-State -What 'the crate reached the ground' -Seconds 5 { ( Invoke-Script $script:HostGame 'var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_drop" ); return go.WorldPosition.z < 110 && go.GetComponent<Rigidbody>().Velocity.Length < 5 ? "yes" : "no";' ) -eq 'yes' }
			$r = ( Read-Rig $script:HostGame ).Props
			$drop = $r['jd_drop']; $control = $r['jd_control']
			Judge 'Drop from 1500' "it falls as fast as a crate Safeguard does not watch ($( $drop.Fell ) s, control $( $control.Fell ) s)" ( [math]::Abs( $drop.Fell - $control.Fell ) -le 0.05 * $control.Fell )
			Judge 'Drop from 1500' "it is not frozen in the air ($( $drop.FreeFrozen ) ticks)" ( $drop.FreeFrozen -eq 0 )
			Test-Unharmed 'Drop from 1500' 'jd_drop'
			# It may be solid for a moment in the air between the hand and the host.
			Test-SolidAgain 'Drop from 1500' 'jd_drop' '-700 160' 4
		}
		Remove-GhostProps 'jd_drop', 'jd_control'

		Invoke-GhostCase 'Throw' {
			Set-GhostVictim '-700 0 1'
			Invoke-Rig $script:GuestGame 'place -700 -220 1;aim -700 0 50' | Out-Null
			Wait-Rig $script:GhostBy 'stands' { param( $r ) $r.OnGround }
			Start-GhostAttack 'jd_throw'
			Invoke-Rig $script:GuestGame 'carry jd_throw' | Out-Null
			# Up to where it is carried, clear of the ground, before it is thrown.
			Wait-State -What 'the guest carries it in front of them' -Seconds 10 {
				( Read-Rig $script:GuestGame ).Holds -eq 'jd_throw' -and
				( Invoke-Script $script:HostGame 'var at = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_throw" ).WorldPosition; return at.y > -200 && at.z > 40 ? "yes" : "no";' ) -eq 'yes'
			}
			Invoke-Rig $script:GuestGame 'throw' | Out-Null
			Test-Released 'Throw' 'jd_throw' 0
			Wait-State -What 'the throw is over' -Seconds 10 { ( Read-Rig $script:HostGame ).Props['jd_throw'].Moved -gt 150 }
			Judge 'Throw' "it is thrown hard ($( ( Read-Rig $script:HostGame ).Props['jd_throw'].Speed ) units a second)" ( ( Read-Rig $script:HostGame ).Props['jd_throw'].Speed -gt 250 )
			Test-Unharmed 'Throw' 'jd_throw'
			Test-SolidAgain 'Throw' 'jd_throw' '-860 0' 4
		}
		Remove-GhostProps 'jd_throw'

		# Pulled in with the right mouse button and shot at the host with the left one: Sandbox gives it 2000 units a second.
		Invoke-GhostCase 'Punt' {
			Set-GhostVictim '-700 0 1'
			# Earlier cases can knock the crate out of the pull's reach: it is put back where the stage built it.
			Invoke-HostStage $script:PuntBack | Out-Null
			Start-Sleep -Seconds 1
			Invoke-Rig $script:GuestGame 'place -700 -220 1;physgun;look jd_punt' | Out-Null
			Wait-Rig $script:GhostBy 'has the Physgun out' { param( $r ) $r.Physgun -and $r.OnGround -and $r.Aimed }
			# Short presses: one refused grip keeps Sandbox from choosing again until the button is up.
			for ( $try = 1; $try -le 8; $try++ ) {
				Invoke-Rig $script:GuestGame 'press attack2 0.3' | Out-Null
				Start-Sleep -Milliseconds 900
				if ( ( Read-Rig $script:GhostBy.On ).Holds -eq 'jd_punt' ) { break }
				if ( $try -lt 8 ) { continue }
				# What the pull had to work with, on each game.
				foreach ( $on in $script:HostGame, $script:GuestGame ) { Say "NOTE | Punt | $( Invoke-Script $on $script:PuntSeen )" }
				throw 'the guest never held the crate in 8 presses'
			}
			Say "NOTE | Punt | the guest holds the crate after $try presses"
			Invoke-Rig $script:GuestGame 'aim -700 0 50' | Out-Null
			Wait-State -What 'the crate hangs in front of the guest' -Seconds 5 {
				( Invoke-Script $script:HostGame 'var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jd_punt" ); return MathF.Abs( go.WorldPosition.x + 700 ) < 15 && go.GetComponent<Rigidbody>().Velocity.Length < 15 ? "yes" : "no";' ) -eq 'yes'
			}
			Start-GhostAttack 'jd_punt'
			Invoke-Rig $script:GuestGame 'press attack1 0.15' | Out-Null
			Wait-Rig $script:GhostBy 'shot it' { param( $r ) -not $r.Holds } 5
			Test-Released 'Punt' 'jd_punt' 0
			Test-Unharmed 'Punt' 'jd_punt'
			Test-SolidAgain 'Punt' 'jd_punt' '-860 0' 4
		}
		Remove-GhostProps 'jd_punt'

		# Swung away from everyone by the small handle and let go in the swing.
		foreach ( $flick in @( @{ Case = 'Flick a pair'; Name = 'jd_flick'; Side = 1 }, @{ Case = 'Flick with a hoverball'; Name = 'jd_hover'; Side = -1 } ) ) {
			Invoke-GhostCase $flick.Case {
				Invoke-Rig $script:HostGame 'place 0 0 1' | Out-Null
				$x = [math]::Round( -700 + $flick.Side * 246.2, 1 )
				Start-GhostGrab "$( $flick.Name )_top" '-700 -220 1' "$x -263.4 58"
				Invoke-Rig $script:GuestGame "sweep $x -263.4 130 0.4" | Out-Null
				Wait-GhostSweep
				$props = @( "$( $flick.Name )_top", $flick.Name )
				if ( $flick.Side -lt 0 ) { $props += 'jd_hover_ball' }
				Start-GhostAttack $props
				# From the side to behind the guest: 120 degrees.
				Invoke-Rig $script:GuestGame "flick $( -700 - $flick.Side * 85.5 ) -454.9 130 0.15" | Out-Null
				Wait-Rig $script:GhostBy 'let go' { param( $r ) -not $r.Holds } 5
				Test-Released $flick.Case $props 2500
			}
		}

		Invoke-GhostCase 'Buttons on frozen props' {
			Clear-GuardProps
			Add-GuardStage $script:GuardButtons
			Wait-State -What 'the guest has the crate' -Seconds 15 { ( Invoke-Script $script:GuestGame 'return Game.ActiveScene.GetAllObjects( false ).Any( x => x.Name == "jd_crate" && x.Tags.Has( "jd_crate" ) ) ? "yes" : "no";' ) -eq 'yes' }
			Start-GhostGrab 'jd_crate' '-700 -220 1' '-570.1 -145 13.5'
			Start-GhostAttack 'jd_crate'
			Invoke-Rig $script:GuestGame 'sweep -570 -145 60 0.5' | Out-Null
			Wait-GhostSweep
			Stop-GhostGrab
			# The limit is looked at every half second; this is five looks.
			Wait-State -What 'two and a half seconds after letting go' -Seconds 10 { ( Read-Rig $script:HostGame ).Props['jd_crate'].Free -ge 125 }
			$n = Get-GuardCount
			Say "NOTE | Buttons on frozen props | $( $n.Buttons ) of 45 buttons are loose themselves; the limit is $( $n.PerPlayer ). At or under it, the buttons were frozen with their props and never counted."
			$row = ( Read-Rig $script:HostGame ).Props['jd_crate']
			Judge 'Buttons on frozen props' "the crate stays loose ($( $row.FreeFrozen ) of $( $row.Free ) ticks frozen)" ( $row.FreeFrozen -eq 0 )
		}

		Invoke-GhostCase 'Limit for one player' {
			Clear-GuardProps
			Add-GuardStage $script:GuardLoose
			$n = Get-GuardCount
			$want = if ( $n.PerPlayer -gt 0 ) { [math]::Min( 45, $n.PerPlayer ) } else { 45 }
			try { Wait-State -What 'the limit acted' -Seconds 3 { ( Get-GuardCount ).Guest -le $want } } catch { }
			$n = Get-GuardCount
			Judge 'Limit for one player' "of 45 loose props $want stay loose ($( $n.Guest ))" ( $n.Guest -eq $want )
			Wait-GuardNotice 'Limit for one player' 'why'
		}

		Invoke-GhostCase 'Pile' {
			Clear-GuardProps
			Set-GhostRoles 'host'
			Set-GhostVictim '-700 0 1'
			Start-GhostAttack 'jd_late' 'expect'
			Add-GuardStage $script:GuardPile
			$box = @{}
			foreach ( $what in 'player', 'server' ) {
				# Two players cannot reach the server's own total, so it is put down to 100 for the second look.
				if ( $what -eq 'server' ) { $box.total = ( Get-GuardCount ).Most; Set-GuardTotal 100 }
				try {
					$clock = [Diagnostics.Stopwatch]::StartNew()
					$within = { $n = Get-GuardCount; if ( $what -eq 'player' ) { $n.Parts -le 0 -or $n.Guest -le $n.Parts } else { $n.Total -le $n.Most } }
					try { Wait-State -What 'the limit acted' -Seconds 5 $within } catch { }
					$took = $clock.Elapsed.TotalSeconds
					$n = Get-GuardCount
					$limit = if ( $what -eq 'player' ) { $n.Parts } else { $n.Most }
					$loose = if ( $what -eq 'player' ) { $n.Guest } else { $n.Total }
					Judge 'Pile' "321 joined parts come down to the limit for the $what ($loose of $limit loose, after $( [math]::Round( $took, 1 ) ) s)" ( $loose -le $limit -and $took -le 2 )
					Judge 'Pile' "limit for the $what`: no build of the pile is half frozen ($( $n.Half ))" ( $n.Half -eq 0 )
					Judge 'Pile' "limit for the $what`: the host's craft stays loose" $n.Craft
				}
				finally { if ( $what -eq 'server' ) { Set-GuardTotal $box.total } }
			}
			Wait-GuardNotice 'Pile' 'why'
			# Spawned behind the whole pile, round the guest.
			Wait-State -What 'the box is a ghost on the guest''s game' -Seconds 15 { $p = ( Read-Rig $script:GuestGame ).Props['jd_late']; $p -and $p.GhostAt -gt 0 }
			Test-GhostDelay 'Ghost behind a big paste' 'jd_late' -Spawned
			$r = Read-Rig $script:GuestGame
			Judge 'Ghost behind a big paste' "the guest is not moved (sideways $( $r.Side ), up $( $r.Up ) of 8 units)" ( $r.Side -le 8 -and $r.Up -le 8 )
		}

		Invoke-GhostCase 'Lag' {
			Remove-GhostProps 'jd_late'
			# The guest in a seat of the pile, the host in their craft.
			Invoke-Rig $script:HostGame 'place -100 -60 16' | Out-Null
			Invoke-Rig $script:GuestGame 'place 281 215 1' | Out-Null
			Wait-State -What 'the host is on the craft' -Seconds 10 { ( Read-Rig $script:HostGame ).Ground -eq 'jd_craft' }
			Invoke-Rig $script:HostGame 'sit jd_craft_chair' | Out-Null
			Invoke-Rig $script:GuestGame 'sit jd_pile_chair' | Out-Null
			foreach ( $on in $script:HostGame, $script:GuestGame ) { Wait-State -What 'both are seated' -Seconds 10 { ( Read-Rig $on ).Seated } }

			Invoke-Script $script:HostGame $script:GuardCost | Out-Null
			$box = @{}
			Wait-State -What 'Safeguard''s step measured' -Seconds 15 { $box.cost = Invoke-Script $script:HostGame 'return Game.Scripting.Globals.Get( "joint.cost", "" );'; $box.cost }
			$mean, $most = $box.cost.Split( ';' ) | ForEach-Object { ConvertTo-GhostNumber $_ }
			Judge 'Lag' "Safeguard's step with the whole pile takes $mean ms of 1 ms on average (longest $most)" ( $mean -le 1 )

			$before = Get-GuardCount
			$left = $before.Guest
			foreach ( $pass in 1, 2 ) {
				Invoke-Code $script:HostGame $script:GuardSpike | Out-Null
				$n = Get-GuardCount
				$left = $n.Guest
				Say "NOTE | Lag | after spike $pass the guest has $left loose props of $( $before.Guest )"
				Judge 'Lag' "spike $pass`: no build is half frozen ($( $n.Half ))" ( $n.Half -eq 0 )
				if ( $pass -eq 1 ) { Judge 'Lag' 'spike 1: the host''s craft with the host in it stays loose' $n.Craft }
				if ( $left -le $n.PerPlayer ) { break }
				# The lag guard acts at most every ten seconds.
				if ( $pass -eq 1 ) { Start-Sleep -Seconds 10 }
			}
			Judge 'Lag' "the pile is stopped by the second spike although a seat in it is taken ($left loose, $( $before.PerPlayer ) allowed)" ( $before.Guest -gt $before.PerPlayer -and $left -le $before.PerPlayer )
			Wait-GuardNotice 'Lag' 'why'
			Invoke-Rig $script:HostGame 'leave jd_craft_chair' | Out-Null
			Invoke-Rig $script:GuestGame 'leave jd_pile_chair' | Out-Null
			foreach ( $on in $script:HostGame, $script:GuestGame ) { Wait-State -What 'both stood up' -Seconds 10 { -not ( Read-Rig $on ).Seated } }
		}

		Invoke-GhostCase 'Sharing' {
			Clear-GuardProps
			Set-GhostRoles 'guest'
			Invoke-Rig $script:HostGame 'place 0 0 1' | Out-Null
			Add-GuardStage $script:GuardShareStage
			Wait-GhostScene 'jd_'
			Invoke-Rig $script:GuestGame 'place -520 0 1' | Out-Null

			Invoke-GuardWeld
			# A refused joint may exist for a moment before it is taken back.
			Start-Sleep -Milliseconds 500
			Judge 'Sharing' 'a stranger''s weld onto the host''s block does not hold' ( ( Invoke-Script $script:HostGame $script:GuardJoined ) -eq 'no' )

			Set-GhostShared $true
			Invoke-GuardWeld
			$joined = $true
			try { Wait-State -What 'joined' -Seconds 3 { ( Invoke-Script $script:HostGame $script:GuardJoined ) -eq 'yes' } } catch { $joined = $false }
			Judge 'Sharing' 'the same weld of a chosen player holds, so the try was real' $joined
			$clock = [Diagnostics.Stopwatch]::StartNew()

			# The guest's own craft, which carries a part of the host's.
			Start-GhostAttack 'jd_own', 'jd_own_back', 'jd_part', 'jd_mine'
			Invoke-Rig $script:GuestGame 'physgun;look jd_own' | Out-Null
			Wait-Rig $script:GhostBy 'has the Physgun out' { param( $r ) $r.Physgun -and $r.Aimed }
			Invoke-Rig $script:GuestGame 'press reload 0.15' | Out-Null
			$free = $true
			try { Wait-State -What 'all loose' -Seconds 3 { ( Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && (x.Name.StartsWith( "jd_own" ) || x.Name == "jd_part") ).All( x => x.GetComponent<Rigidbody>().MotionEnabled ) ? "yes" : "no";' ) -eq 'yes' } } catch { $free = $false }
			Judge 'Sharing' 'an owner unfreezes their whole build although it carries another player''s part' $free
			Invoke-Rig $script:GuestGame 'look jd_own;press attack1' | Out-Null
			$moved = $true
			try {
				Wait-Rig $script:GhostBy 'holds their own block' { param( $r ) $r.Holds -eq 'jd_own' } 4
				Invoke-Rig $script:GuestGame 'aim -400 -60 15;sweep -400 -60 80 0.5' | Out-Null
				Wait-State -What 'moved' -Seconds 4 { ( Read-Rig $script:HostGame ).Props['jd_own'].Moved -gt 20 }
			}
			catch { $moved = $false }
			Judge 'Sharing' "and moves it ($( ( Read-Rig $script:HostGame ).Props['jd_own'].Moved ) units)" $moved
			Invoke-Rig $script:GuestGame 'release attack1' | Out-Null
			Set-GuardTool 'remover'
			Invoke-GuardClick 'jd_part'
			$gone = $true
			try { Wait-State -What 'gone' -Seconds 3 { ( Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).Any( x => x.Name == "jd_part" ) ? "no" : "yes";' ) -eq 'yes' } } catch { $gone = $false }
			Judge 'Sharing' 'and removes the other player''s part from it' $gone

			Wait-State -What 'five seconds after the weld' -Seconds 10 { $clock.Elapsed.TotalSeconds -ge 5 }
			Judge 'Sharing' 'the chosen player''s weld is still there after five seconds' ( ( Invoke-Script $script:HostGame $script:GuardJoined ) -eq 'yes' )

			# No longer chosen: the weld left behind opens nothing.
			Set-GhostShared $false
			Start-GhostAttack 'jd_mine'
			Invoke-Rig $script:GuestGame 'physgun;look jd_mine' | Out-Null
			Wait-Rig $script:GhostBy 'has the Physgun out' { param( $r ) $r.Physgun -and $r.Aimed }
			Invoke-Rig $script:GuestGame 'press attack1 1.2;aim -400 60 15;sweep -400 60 90 0.8' | Out-Null
			Wait-Rig $script:GhostBy 'tried to lift the host''s block' { param( $r ) $r.Keys -eq 0 }
			$away = ( Read-Rig $script:HostGame ).Props['jd_mine'].Moved
			Judge 'Sharing' "a player who is no longer chosen cannot move the host's block through their weld on it ($away units)" ( $away -lt 5 )
		}
	}
	finally {
		Stop-GhostScene $rigged
		Say "TIME | Guards in all | $( [int]$whole.Elapsed.TotalSeconds ) s"
	}
}
