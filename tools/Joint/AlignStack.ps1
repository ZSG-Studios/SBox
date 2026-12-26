# Covers: align, stack
# Align on a welded Circuit button and against a player, and Stack with Weld from a loose and a frozen prop.
# Only definitions: Run-Joint.ps1 calls Test-JointAlignStack.

# A loose deck that does not fall, a button welded on it, and a wall standing beside the player.
$build = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var deck = Box( "ja_deck", new Vector3( 200, 0, 30 ), new Vector3( 80, 80, 8 ), Color.White );
var free = deck.GetComponent<Rigidbody>(); free.Gravity = false; free.MotionEnabled = true;
CircuitLimits.Reset();
var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "input.button", WeldTo = deck,
	Surface = new Transform( new Vector3( 180, 0, 34 ), Rotation.LookAt( Vector3.Up, Vector3.Forward ) ) } );
if ( made is null || !made.Ok ) return "FAILED button: " + made?.Reason;
made.Object.Name = "ja_button";
// Circuit hands a part over switched off and its tool spawns it: unspawned it has no body and no weld.
Own( made.Object );
made.Object.GetComponent<Rigidbody>().Gravity = false;
var wall = Box( "ja_wall", new Vector3( 0, 120, 40 ), new Vector3( 8, 60, 70 ), Color.Red );
player.WorldPosition = Vector3.Zero;
Look( new Vector3( 0, 0, 0 ), new Vector3( 200, 0, 30 ) );
return Done();
'@

# The button is moved 30 along the deck by Align. One action a call: a tick takes only so much.
$align = @'
var button = scene.GetAllObjects( false ).First( x => x.Name == "ja_button" );
var moved = AlignHost.Hooks().Act( me, new AlignActionRequest { Mode = AlignActionMode.Offset, Target = button, Constructs = new AlignConstructSet(),
	OffsetPosition = new Vector3( 30, 0, 0 ), Space = AlignSpace.World } );
Game.Scripting.Globals.Set<string>( "joint.marker", moved.UndoMarker.IsValid() ? moved.UndoMarker.Id.ToString() : "" );
return moved.Reason ?? "";
'@

# The wall is moved into the player.
$into = @'
var wall = scene.GetAllObjects( false ).First( x => x.Name == "ja_wall" );
var refused = AlignHost.Hooks().Act( me, new AlignActionRequest { Mode = AlignActionMode.Offset, Target = wall, Constructs = new AlignConstructSet(),
	OffsetPosition = player.WorldPosition.WithZ( wall.WorldPosition.z ) - wall.WorldPosition, Space = AlignSpace.World } );
return refused.Reason ?? "";
'@

# Button from the deck along x, the player's and the wall's distance from where they started, the button from the deck along y and z, and the deck's height.
$where = @'
var scene = Game.ActiveScene;
var deck = scene.GetAllObjects( false ).First( x => x.Name == "ja_deck" );
var button = scene.GetAllObjects( false ).First( x => x.Name == "ja_button" );
var wall = scene.GetAllObjects( false ).First( x => x.Name == "ja_wall" );
var player = Player.FindLocalPlayer();
var local = button.WorldPosition - deck.WorldPosition;
return $"{local.x:0.0};{deck.WorldPosition.x:0.0};{player.WorldPosition.WithZ( 0 ).Length:0.0};{wall.WorldPosition.y:0.0};{local.y:0.0};{local.z:0.0};{deck.WorldPosition.z:0.0}";
'@

$push = @'
var deck = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "ja_deck" );
deck.GetComponent<Rigidbody>().Velocity = new Vector3( 0, 0, __UP__ );
return "";
'@

$undo = @'
var id = Guid.Parse( Game.Scripting.Globals.Get<string>( "joint.marker", "" ) );
Game.ActiveScene.GetAllObjects( false ).First( x => x.Id == id ).GetComponent<AlignUndoMarker>().Restore();
return "";
'@

# Where the deck and the button are, some ticks after the move.
$pose = @'
var all = Game.ActiveScene.GetAllObjects( false ).ToList();
return $"{all.First( x => x.Name == "ja_deck" ).WorldPosition} and {all.First( x => x.Name == "ja_button" ).WorldPosition}";
'@

# The deck itself is moved by Align with the button on it. After the offset and the rise come the parts Align takes
# along, the joints the deck's body lists, the scene's welds to the deck, the button's listed joints, and where both are.
$carryPart = @'
var all = scene.GetAllObjects( false ).ToList();
var deck = all.First( x => x.Name == "ja_deck" );
var button = all.First( x => x.Name == "ja_button" );
var was = button.WorldPosition - deck.WorldPosition;
var from = deck.WorldPosition;
var riders = string.Join( ",", AlignMover.Riders( deck ).Select( x => x.Name ) );
var listed = string.Join( ",", deck.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ).SelectMany( x => x.Joints ).Select( x => $"{x.GameObject.Name}>{x.Body?.Name}" ) );
var other = string.Join( ",", button.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ).SelectMany( x => x.Joints ).Select( x => $"{x.GameObject.Name}>{x.Body?.Name}" ) );
var welded = string.Join( ",", scene.GetAllComponents<Joint>().Where( x => x.Body.IsValid() && x.Body.Root == deck ).Select( x => $"{x.GameObject.Name}>{x.Body.Name}" ) );
var moved = AlignHost.Hooks().Act( me, new AlignActionRequest { Mode = AlignActionMode.Offset, Target = deck, Constructs = new AlignConstructSet(),
	OffsetPosition = new Vector3( 0, 40, 20 ), Space = AlignSpace.World } );
var off = (button.WorldPosition - deck.WorldPosition).Distance( was );
var rose = deck.WorldPosition.z - from.z;
return $"{moved.Reason};{off:0.0};{rose:0.0};{riders};{listed};{welded};{other};{deck.WorldPosition} and {button.WorldPosition}";
'@

# A button on the deck with no weld of its own, then one made as Sandbox's Weld tool makes it: a networked weld
# object on each, the joint on the button's. (The tool's cleanup component is Sandbox's own and can't be named here.)
$loose = @'
var deck = scene.GetAllObjects( false ).First( x => x.Name == "ja_deck" );
CircuitLimits.Reset();
var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = me, Entry = "input.button", WeldTo = deck,
	Surface = new Transform( deck.WorldPosition + new Vector3( -20, 24, 4 ), Rotation.LookAt( Vector3.Up, Vector3.Forward ) ) } );
if ( made is null || !made.Ok ) return "FAILED button: " + made?.Reason;
made.Object.Name = "ja_held";
Own( made.Object );
made.Object.GetComponent<Rigidbody>().Gravity = false;
foreach ( var own in made.Object.Components.GetAll<Joint>( FindMode.EverythingInSelfAndDescendants ).ToList() ) own.Destroy();
return "";
'@

$toolWeld = @'
var deck = scene.GetAllObjects( false ).First( x => x.Name == "ja_deck" );
var button = scene.GetAllObjects( false ).First( x => x.Name == "ja_held" );
var near = new GameObject( button, true, "weld" ); near.Tags.Add( "constraint" ); near.Tags.Add( "ja_tool" );
var far = new GameObject( deck, true, "weld" ); far.Tags.Add( "constraint" );
var joint = near.AddComponent<FixedJoint>();
joint.Body = far;
far.NetworkSpawn();
near.NetworkSpawn();
var moved = AlignHost.Hooks().Act( me, new AlignActionRequest { Mode = AlignActionMode.Offset, Target = button, Constructs = new AlignConstructSet(),
	OffsetPosition = new Vector3( 0, 0, 6 ), Space = AlignSpace.World } );
return moved.Reason ?? "";
'@

# Whether the tool's weld is still there and still ends on the deck, and the welds on the button itself.
$toolState = @'
var all = scene.GetAllObjects( false ).ToList();
var button = all.First( x => x.Name == "ja_held" );
var joint = button.Children.Where( x => x.Tags.Has( "ja_tool" ) ).Select( x => x.GetComponent<FixedJoint>() ).FirstOrDefault( x => x.IsValid() );
var kept = joint.IsValid() && joint.Body.IsValid() && joint.Body.Parent.IsValid() && joint.Body.Parent.Name == "ja_deck";
return $"{kept};{button.Components.GetAll<FixedJoint>( FindMode.EverythingInSelf ).Count()}";
'@


# Welded to a post, the deck is not moved.
$postPart = @'
var deck = scene.GetAllObjects( false ).First( x => x.Name == "ja_deck" );
var post = Box( "ja_post", new Vector3( 200, -200, 30 ), new Vector3( 12, 12, 60 ), Color.Blue );
var holder = new GameObject( deck, true, "weld" ); holder.Tags.Add( "constraint" );
holder.AddComponent<FixedJoint>().Body = post;
var held = AlignHost.Hooks().Act( me, new AlignActionRequest { Mode = AlignActionMode.Offset, Target = deck, Constructs = new AlignConstructSet(),
	OffsetPosition = new Vector3( 0, 40, 20 ), Space = AlignSpace.World } );
holder.Destroy();
return held.Reason ?? "";
'@

# Stack welds two copies, Freeze on, onto a loose and a frozen prop.
$stack = @'
foreach ( var loose in new[] { true, false } )
{
	var name = loose ? "ja_loose" : "ja_frozen";
	var at = new Vector3( 300, loose ? -200 : 200, 60 );
	var prop = Box( name, at, new Vector3( 24, 24, 24 ), Color.Green );
	var body = prop.GetComponent<Rigidbody>(); body.Gravity = false; body.MotionEnabled = loose;
	var request = new StackRequest { Count = 2, Freeze = true, Weld = StackWeld.Chain };
	var job = new StackJob( me, prop, request, StackServerHost.Placements( prop, request ), null );
	for ( var i = 0; i < 10 && !job.Done; i++ ) job.Step( 2 );
	foreach ( var copy in job.Copies() ) { copy.Tags.Add( Mark ); copy.Name = name + "_copy"; if ( loose ) copy.GetComponent<Rigidbody>().Gravity = false; }
}
return "";
'@

$carry = @'
Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "ja_loose" ).GetComponent<Rigidbody>().Velocity = new Vector3( 0, 0, 60 );
return "";
'@

# How many copies of each can move, and how high the lowest loose copy and its original are.
$stacked = @'
var all = Game.ActiveScene.GetAllObjects( false ).ToList();
var loose = all.Where( x => x.Name == "ja_loose_copy" ).ToList();
var frozen = all.Where( x => x.Name == "ja_frozen_copy" ).ToList();
var first = all.First( x => x.Name == "ja_loose" );
return $"{loose.Count( x => x.GetComponent<Rigidbody>().MotionEnabled )}/{loose.Count};{frozen.Count( x => !x.GetComponent<Rigidbody>().MotionEnabled )}/{frozen.Count};{first.WorldPosition.z:0.0};{(loose.Count > 0 ? loose.Min( x => x.WorldPosition.z ) : 0f):0.0}";
'@

function Read-AlignStack( [string] $Code ) { return ( Invoke-Script $script:HostGame $Code ).Split( ';' ) }

# How far the button is from its place on the deck in one reading against another, on the worst axis.
function Get-AlignStackOff( $Was, $Now ) {
	return @( 0, 4, 5 | ForEach-Object { [math]::Abs( [double]$Now[$_] - [double]$Was[$_] ) } | Measure-Object -Maximum ).Maximum
}

function Test-JointAlignStack {
	$part = 'Align on a welded part'
	try {
		Invoke-HostStage $build | Out-Null
		Wait-State -What 'the player standing still' { [double]( Read-AlignStack $where )[2] -lt 1 }
		$made = Read-AlignStack $where
		$reasons = @( "$( Invoke-HostStage $align )" )
		Start-Sleep -Milliseconds 300
		$reasons += "$( Invoke-HostStage $into )"
		Judge $part "the button is moved (refused '$( $reasons[0] )')" ( $reasons[0] -eq '' )
		Start-Sleep -Seconds 1
		$held = Read-AlignStack $where
		Judge $part "the weld holds its new place (from the deck $( $held[0] ), moved from -20 to 10)" ( [math]::Abs( [double]$held[0] - 10 ) -lt 3 )
		Judge 'Align into a player' "the wall is refused (reason '$( $reasons[1] )')" ( $reasons[1] -eq 'align.refuse.player_in_way' )
		Judge 'Align into a player' "neither is moved (player $( $held[2] ), wall at y $( $held[3] ))" ( [double]$held[2] -lt 2 -and [math]::Abs( [double]$held[3] - 120 ) -lt 1 )
		Invoke-Script $script:HostGame $push.Replace( '__UP__', '60' ) | Out-Null
		Start-Sleep -Seconds 1
		$flown = Read-AlignStack $where
		$rose = [double]$flown[6] - [double]$held[6]
		$off = Get-AlignStackOff $held $flown
		Judge $part "the button flies with the deck (rose $rose, off its place by $off on the worst axis)" ( $rose -gt 20 -and $off -lt 3 )
		Invoke-Script $script:HostGame $push.Replace( '__UP__', '0' ) | Out-Null
		Invoke-Script $script:HostGame $undo | Out-Null
		Start-Sleep -Seconds 1
		$back = Read-AlignStack $where
		$off = Get-AlignStackOff $made $back
		Judge $part "undo puts it back and the weld holds (from the deck $( $back[0] ), off by $off on the worst axis)" ( $off -lt 3 )
		Save-Picture 'align-part'
	}
	catch { Judge $part "$_" $false }

	$whole = 'Align a prop with a part on it'
	try {
		$before = Read-AlignStack $where
		$got = ( Invoke-HostStage $carryPart ).Split( ';' )
		Say "NOTE | $whole | Riders gave [$( $got[3] )], the deck lists [$( $got[4] )], the button lists [$( $got[6] )], welds to the deck in the scene [$( $got[5] )]"
		Say "NOTE | $whole | deck and button straight after the move: $( $got[7] )"
		Start-Sleep -Milliseconds 300
		$refusal = "$( Invoke-HostStage $postPart )"
		Judge $whole "the prop is moved (refused '$( $got[0] )', rose $( $got[2] ))" ( $got[0] -eq '' -and [double]$got[2] -gt 15 )
		Judge $whole "the button comes along (off its place by $( $got[1] ))" ( [double]$got[1] -lt 1 )
		Judge $whole "welded to a post it is refused (reason '$refusal')" ( $refusal -eq 'align.refuse.joined' )
		Start-Sleep -Seconds 1
		Say "NOTE | $whole | deck and button a second later: $( Invoke-HostStage $pose )"
		$after = Read-AlignStack $where
		$off = Get-AlignStackOff $before $after
		Judge $whole "the button is still in its place a second later (off by $off on the worst axis)" ( $off -lt 3 )
		Save-Picture 'align-prop'
	}
	catch { Judge $whole "$_" $false }

	$tool = 'Align a part held by the Weld tool'
	try {
		Invoke-HostStage $loose | Out-Null
		Start-Sleep -Milliseconds 500
		$reason = "$( Invoke-HostStage $toolWeld )"
		Start-Sleep -Seconds 1
		$kept = "$( Invoke-HostStage $toolState )".Split( ';' )
		Say "NOTE | $tool | Align said '$reason'"
		Judge $tool "the player's weld is still there, on the deck ($( $kept[0] ))" ( $kept[0] -eq 'True' )
		Judge $tool "Align made no weld of its own ($( $kept[1] ) on the part)" ( $kept[1] -eq '0' )
	}
	catch { Judge $tool "$_" $false }

	$case = 'Stack with Weld'
	try {
		Invoke-HostStage $stack | Out-Null
		$start = Read-AlignStack $stacked
		Invoke-Script $script:HostGame $carry | Out-Null
		Start-Sleep -Seconds 1
		$now = Read-AlignStack $stacked
		Judge $case "copies of the loose prop are loose ($( $now[0] ))" ( $now[0] -eq '2/2' )
		Judge $case "copies of the frozen prop stay frozen ($( $now[1] ))" ( $now[1] -eq '2/2' )
		$rose = [double]$now[2] - [double]$start[2]
		$followed = [double]$now[3] - [double]$start[3]
		Judge $case "the loose prop is not pinned and its copies go with it (rose $rose, copies $followed)" ( $rose -gt 20 -and [math]::Abs( $rose - $followed ) -lt 5 )
		Save-Picture 'stack-weld'
	}
	catch { Judge $case "$_" $false }
}
