# Covers: blueprint
<#
.SYNOPSIS
What changed in Blueprint's zone copy (62a5ae6 and 033b367): one zone, one copy of it while a build in it moves, one paste
with Paste frozen on and one with it off.

.DESCRIPTION
Only definitions: Run-Joint.ps1 calls Test-JointBlueprint, in its own Play session. One player, real tool and real input.
The zone has a wall and nothing else of it outside the box, a block high over the floor, a small aircraft carrying two
wired Circuit parts, a Sandbox light wired from one of them, a door with a keypad fitted, a block welded to the map, a
prop nobody owns, and a block out of reach. A button and a sign are moved after their first props
are gone, for the dead welds (audit findings 21 and 25). Save and load is not covered: it would replace the shared scene. Each paste is compared with the source by value: places, welds, wires.
One picture is taken, of the box, to look at.
#>
# Says how long the case that just ended took.
function Add-Time( [string] $Name ) {
	Say ( "TIME | {0} | {1:0.0} s" -f $Name, $script:Clock.Elapsed.TotalSeconds )
	$script:Clock.Restart()
}

$build = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
void Weld( GameObject first, GameObject second )
{
	var anchor = new GameObject( second, false, "weld" ); anchor.Tags.Add( "constraint" );
	var holder = new GameObject( first, false, "weld" ); holder.Tags.Add( "constraint" );
	var joint = holder.AddComponent<FixedJoint>(); joint.Body = anchor;
	anchor.Enabled = true; holder.Enabled = true;
}
Box( "jz_wall", new Vector3( 300, 330, 25 ), new Vector3( 24, 200, 24 ), Color.Red );
Box( "jz_float", new Vector3( 300, 120, 400 ), new Vector3( 32, 32, 32 ), Color.Blue );
Box( "jz_outside", new Vector3( 800, 0, 16 ), new Vector3( 32, 32, 32 ), Color.Yellow );
var hull = Box( "jz_hull", new Vector3( 320, -80, 32 ), new Vector3( 96, 48, 16 ), Color.White );
Weld( Box( "jz_wing_left", new Vector3( 320, -32, 32 ), new Vector3( 32, 48, 8 ), Color.Green ), hull );
Weld( Box( "jz_wing_right", new Vector3( 320, -128, 32 ), new Vector3( 32, 48, 8 ), Color.Green ), hull );
var lamp = Part( "display.lamp", "JZ lamp", new Vector3( 300, -80, 40 ), Vector3.Up, hull );
CircuitComponent button = Part( "input.button", "JZ button", new Vector3( 340, -80, 40 ), Vector3.Up, hull );
Wire( button, "Out", lamp, "On" );
var light = Box( "jz_light", new Vector3( 260, -200, 16 ), new Vector3( 24, 24, 24 ), Color.Orange );
PointLightEntity device = light.AddComponent<PointLightEntity>();
light.Network.Refresh();
// Wired as CircuitSandboxWire.Connect does it: a snippet may not pass its out argument.
if ( button is not null )
{
	var bridge = button.GameObject.AddComponent<CircuitWireBridge>();
	bridge.Bind( button, "Out", CircuitType.Bool );
	var first = new GameObject( button.GameObject.Root, false, "link" );
	var second = new GameObject( light, false, "link" );
	var near = first.AddComponent<ManualLink>();
	var far = second.AddComponent<ManualLink>();
	near.Body = second;
	far.Body = first;
	foreach ( var end in new[] { near, far } )
	{
		end.SignalSource = bridge;
		end.SignalOutputId = "Out";
		end.SignalTarget = device;
		end.SignalInputId = "TurnOn";
	}
	if ( bridge.Out.Connections is null ) bridge.Out.Connections = new List<SignalConnection>();
	bridge.Out.Connections.Add( new SignalConnection { Target = device, Input = "TurnOn" } );
	second.Enabled = true;
	first.Enabled = true;
	second.NetworkSpawn();
	first.NetworkSpawn();
	button.GameObject.Network.Refresh();
}
var post = Box( "jz_post", new Vector3( 280, -172, 16 ), new Vector3( 20, 20, 20 ), Color.Cyan );
Part( "input.button", "JZ spare", new Vector3( 280, -172, 26 ), Vector3.Up, post );
var rack = Box( "jz_rack", new Vector3( 300, 180, 60 ), new Vector3( 16, 16, 16 ), Color.Cyan );
var design = SignDesign.Default();
design.Lines[0].Text = "JZ";
var sign = SignServerHost.Spawn( me, design, new Transform( new Vector3( 291, 180, 60 ), Rotation.LookAt( new Vector3( -1, 0, 0 ) ) ), rack );
sign.Name = "jz_sign";
sign.Tags.Add( Mark );
Box( "jz_mast", new Vector3( 308, 160, 150 ), new Vector3( 10, 60, 60 ), Color.Cyan );
var pinned = Box( "jz_mapweld", new Vector3( 420, 120, 14 ), new Vector3( 28, 28, 28 ), Color.Black );
var ground = scene.Trace.Ray( new Vector3( 420, 120, -1 ), new Vector3( 420, 120, -500 ) ).IgnoreGameObjectHierarchy( pinned ).Run();
if ( ground.GameObject.IsValid() ) Weld( pinned, ground.GameObject ); else problems.Add( "no map floor to weld to" );
var stray = new GameObject( false, "jz_unowned" );
stray.WorldPosition = new Vector3( 250, 170, 16 );
stray.Tags.Add( Mark ); stray.Tags.Add( "removable" );
stray.AddComponent<Prop>().Model = Model.Load( "models/dev/box.vmdl" );
stray.AddComponent<Rigidbody>().MotionEnabled = false;
stray.NetworkSpawn( true, null );
Look( new Vector3( 0, 0, 0 ), new Vector3( 300, 0, 0 ) );
return Done();
'@

# A shipped door with Circuit's keypad fitted, inside the zone and next to the other things.
$door = @'
var model = Model.Load( "models/sbox/doors/door_b/door_b.vmdl" );
var size = model.Bounds.Size;
var door = Stand( "models/sbox/doors/door_b/door_b.vmdl", 450, -170, size.x > size.y ? 90f : 0f );
door.Name = "jz_door";
CircuitLimits.Reset();
var fit = CircuitDoorInstall.Hooks().Fit( new CircuitDoorRequest { Caller = me, Target = door, Hardware = "keypad", Label = "Joint door", District = 1 } );
if ( fit is null || !fit.Ok || !door.GetComponent<CircuitDoorDevice>().IsValid() ) return "FAILED keypad: " + fit?.Reason;
return Done();
'@

# The sign comes off its rack as the Physgun takes it, the button's post is deleted under it, and both are put
# where the Physgun would let them go.
$move = @'
var spare = scene.GetAllComponents<CircuitComponent>().First( x => x.WireLabel == "JZ spare" ).GameObject;
var sign = scene.GetAllObjects( false ).First( x => x.Name == "jz_sign" );
SignPartMount.Lift( sign );
scene.GetAllObjects( false ).First( x => x.Name == "jz_post" ).DestroyImmediate();
var left = spare.Components.GetAll<FixedJoint>( FindMode.EverythingInSelfAndDescendants ).ToList();
var note = left.Count + " joints, " + left.Count( x => x.Active && !x.Body.IsValid() ) + " enabled with no body";
CircuitPartMount.Lift( spare );
foreach ( var go in new[] { spare, sign } ) go.GetComponent<Rigidbody>().MotionEnabled = false;
spare.WorldPosition = new Vector3( 320, -96, 40 );
sign.WorldPosition = new Vector3( 301, 160, 150 );
return note;
'@
$drop = @'
var spare = scene.GetAllComponents<CircuitComponent>().First( x => x.WireLabel == "JZ spare" ).GameObject;
var sign = scene.GetAllObjects( false ).First( x => x.Name == "jz_sign" );
CircuitPartMount.Drop( spare, new CircuitPartLift(), me, x => true );
SignPartMount.Drop( sign, new SignPartLift(), me, x => true );
foreach ( var go in new[] { spare, sign } ) go.GetComponent<Rigidbody>().MotionEnabled = true;
scene.GetAllObjects( false ).First( x => x.Name == "jz_rack" ).DestroyImmediate();
return (CircuitPartMount.Mounted( spare )?.Body?.Name ?? "nothing") + "|" + (SignPartMount.Mounted( sign )?.Body?.Name ?? "nothing");
'@
# The mast goes from under the sign. What is on the sign is counted at once, before anything of ours can tidy it.
$fell = @'
var sign = scene.GetAllObjects( false ).First( x => x.Name == "jz_sign" );
var height = sign.WorldPosition.z;
scene.GetAllObjects( false ).First( x => x.Name == "jz_mast" ).DestroyImmediate();
var left = sign.Components.GetAll<FixedJoint>( FindMode.EverythingInSelfAndDescendants ).ToList();
return height + "|" + left.Count + " joints, " + left.Count( x => x.Active && !x.Body.IsValid() ) + " enabled with no body";
'@

# The zone around y = __Y__, by value: each thing's place from the wall or the hull, the welds, the wires, what is frozen.
$values = @'
var y = __Y__f;
var members = new Dictionary<string, GameObject>();
foreach ( var key in new[] { "jz_wall", "jz_float", "jz_hull", "jz_wing_left", "jz_wing_right", "jz_mapweld", "jz_door", "jz_light", "jz_sign", "JZ lamp", "JZ button", "JZ spare" } )
{
	var go = key.StartsWith( "JZ" )
		? Game.ActiveScene.GetAllComponents<CircuitComponent>().Where( x => x.WireLabel == key && MathF.Abs( x.WorldPosition.y - y ) < 450 ).Select( x => x.GameObject ).LastOrDefault()
		: Game.ActiveScene.GetAllObjects( false ).LastOrDefault( x => (x.Name == key || x.Name.EndsWith( "] " + key )) && x.Root == x && MathF.Abs( x.WorldPosition.y - y ) < 450 );
	if ( go.IsValid() ) members[key] = go;
}
string Key( GameObject go ) => members.Where( m => go.IsValid() && m.Value == go.Root ).Select( m => m.Key ).FirstOrDefault() ?? "outside";
GameObject By( string key ) => members.GetValueOrDefault( key );
var places = new List<string>();
foreach ( var key in members.Keys )
{
	var go = members[key];
	var anchor = By( key.StartsWith( "JZ" ) || key.StartsWith( "jz_wing" ) || key == "jz_hull" ? "jz_hull" : "jz_wall" );
	if ( anchor.IsValid() ) places.Add( key + "=" + MathF.Round( go.WorldPosition.Distance( anchor.WorldPosition ) ) + "/" + MathF.Round( go.WorldPosition.z - anchor.WorldPosition.z ) );
}
var welds = new List<string>();
foreach ( var joint in Game.ActiveScene.GetAllComponents<FixedJoint>() )
{
	var pair = new[] { Key( joint.GameObject ), Key( joint.Body ) }.OrderBy( x => x ).ToArray();
	if ( pair.Any( x => x != "outside" ) ) welds.Add( pair[0] + "+" + pair[1] );
}
var wires = new List<string>();
foreach ( var key in members.Keys )
{
	var go = members[key];
	foreach ( var part in go.GetComponents<CircuitComponent>() )
		foreach ( var wire in part.Wires ) wires.Add( Key( wire.Source?.GameObject ) + "." + wire.Output + ">" + key + "." + wire.Input );
	foreach ( var bridge in go.GetComponents<CircuitWireBridge>() )
		foreach ( var row in bridge.Out.Connections ) wires.Add( key + "." + bridge.Port + ">" + Key( row.Target?.GameObject ) + "." + row.Input );
}
var frozen = members.Where( m => m.Value.GetComponent<Rigidbody>() is { MotionEnabled: false } ).Select( m => m.Key );
var locked = By( "jz_door" ) is { } found && found.GetComponent<CircuitDoorDevice>( true ).IsValid();
var wall = By( "jz_wall" );
var dead = members.Where( m => m.Value.Components.GetAll<Joint>( FindMode.EverythingInSelfAndDescendants ).Any( x => x.Active && !x.Body.IsValid() ) ).Select( m => m.Key ).ToList();
return string.Join( "|", string.Join( ",", members.Keys ), string.Join( ",", places.OrderBy( x => x ) ),
	string.Join( ",", welds.OrderBy( x => x ) ), string.Join( ",", wires.OrderBy( x => x ) ), string.Join( ",", frozen ),
	locked ? "locked" : "plain", wall.IsValid() ? MathF.Round( wall.WorldPosition.z ).ToString() : "", string.Join( ",", dead ) );
'@

# Shared by the bodies below: the player, the tool, waiting for a state, one key press, and what is on the screen.
$common = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
async Task<bool> Until( Func<bool> done, double seconds )
{
	var end = Time.NowDouble + seconds;
	while ( !done() )
	{
		if ( Time.NowDouble > end ) return false;
		await Task.Delay( 50, cancellationToken );
	}
	return true;
}
async Task Aim( Vector3 at )
{
	for ( var i = 0; i < 8; i++ )
	{
		controller.EyeAngles = Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
		await Task.Delay( 30, cancellationToken );
	}
}
async Task Tap( string action )
{
	var token = new GameObject( true, "joint_tap" );
	var began = Time.NowDouble;
	Action step = () =>
	{
		if ( !token.IsValid() ) return;
		var time = Time.NowDouble - began;
		Sandbox.Input.SetAction( action, time > 0.05 && time < 0.2 );
		if ( time > 0.3 ) token.Destroy();
	};
	Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "tap" );
	Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "tap" );
	await Until( () => !token.IsValid(), 3 );
}
IEnumerable<Sandbox.UI.Panel> Under( Sandbox.UI.Panel from ) => from.Children.SelectMany( x => Under( x ).Prepend( x ) );
string Drawn() => string.Join( " / ", Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( x => x.GetPanel() ).Where( x => x is not null )
	.SelectMany( x => Under( x ) ).OfType<Sandbox.UI.Label>().Select( x => x.Text ).Where( x => !string.IsNullOrEmpty( x ) ).Distinct() );
GameObject[] Named( string name ) => Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name == name || x.Name.EndsWith( "] " + name ) ).ToArray();
async Task Ready( Vector3 stand )
{
	Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"blueprint\" ); return \"\";" );
	body.WorldPosition = stand;
	await Until( () => Game.Scripting.Run<string>( "return (Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>()?.GetCurrentMode() is BlueprintTool).ToString();" ) == "True", 5 );
}
string Tool( string body ) => Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); " + body );
'@

# The tool in area mode, aimed at the floor in the middle of the zone: the box is outlined.
$aim = @'
await Ready( new Vector3( 0, 0, 0 ) );
var was = Tool( "return t.AreaSelect + \"|\" + t.AreaSize + \"|\" + t.AreaConnected + \"|\" + t.PasteFrozen + \"|\" + t.PasteAtOriginal + \"|\" + t.KeepConstraints;" );
Tool( "t.Clipboard.Clear(); t.AreaSelect = true; t.AreaSize = 512; t.AreaConnected = true; return \"\";" );
await Aim( new Vector3( 300, 0, 0 ) );
return new { was };
'@

# The aircraft drifts upwards, and is copied once it has moved. Waits for the copy and the three notices.
$copy = @'
var names = new[] { "jz_hull", "jz_wing_left", "jz_wing_right" };
var bodies = names.SelectMany( x => Named( x ) ).Select( x => x.GetComponent<Rigidbody>() )
	.Concat( Game.Scripting.Run<List<Rigidbody>>( "return Game.ActiveScene.GetAllComponents<CircuitComponent>().Where( x => x.WireLabel.StartsWith( \"JZ\" ) == true ).Select( x => x.GameObject.GetComponent<Rigidbody>() ).ToList();" ) )
	.Where( x => x.IsValid() ).ToArray();
foreach ( var one in bodies ) { one.MotionEnabled = true; one.Gravity = false; one.Velocity = new Vector3( 0, 0, 40 ); }
var hull = Named( "jz_hull" ).First();
var start = hull.WorldPosition.z;
await Until( () => hull.WorldPosition.z > start + 8, 3 );
var moved = hull.WorldPosition.z - start;
await Tap( "attack2" );
await Until( () => Tool( "return t.CopyText ?? \"\";" ).Length > 0, 15 );
await Until( () => new[] { "jz_unowned", "jz_mapweld", "jz_door" }.All( Drawn().Contains ), 5 );
var held = Tool( "return t.CopyCount + \"|\" + (t.CopyText ?? \"\");" );
var split = held.IndexOf( '|' );
var text = held.Substring( split + 1 );
return new { count = int.Parse( held.Substring( 0, split ) ), moved, outside = text.Contains( "jz_outside" ), stray = text.Contains( "jz_unowned" ), drawn = Drawn() };
'@

# One paste of what is held. Waits for every part of it, and returns how many objects arrived.
$paste = @'
await Ready( new Vector3( 0, __SIDE__, 0 ) );
Tool( "t.PasteFrozen = __FROZEN__; t.PasteAtOriginal = false; t.KeepConstraints = true; return \"\";" );
await Aim( new Vector3( 300, __SIDE__, 0 ) );
var before = Game.ActiveScene.GetAllObjects( false ).Select( x => x.Id ).ToHashSet();
int Arrived() => Game.Scripting.Run<List<GameObject>>( "return Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && (x.GetComponent<Prop>().IsValid() || x.GetComponent<CircuitComponent>().IsValid()) ).ToList();" ).Count( x => !before.Contains( x.Id ) );
await Tap( "attack1" );
await Until( () => Arrived() >= __COUNT__, 15 );
return new { count = Arrived() };
'@

# One Physgun reload on the pasted hull, then a push: the whole aircraft has to come free and move.
$reload = @'
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
var hull = Named( "jz_hull" ).First( x => x.WorldPosition.y > 500 );
body.WorldPosition = hull.WorldPosition.WithZ( 0 ) + new Vector3( -220, 0, 0 );
await Until( () => Game.ActiveScene.Camera.WorldPosition.Distance( body.WorldPosition ) < 100, 3 );
await Aim( hull.WorldPosition );
var near = Game.ActiveScene.GetAllObjects( false ).Select( x => x.GetComponent<Rigidbody>() ).Where( x => x.IsValid() && x.WorldPosition.Distance( hull.WorldPosition ) < 90 ).ToArray();
await Tap( "reload" );
await Until( () => near.All( x => x.MotionEnabled ), 3 );
var still = string.Join( ",", near.Where( x => !x.MotionEnabled ).Select( x => x.GameObject.Name ) );
var start = hull.WorldPosition;
foreach ( var one in near ) one.Gravity = false;
if ( hull.GetComponent<Rigidbody>() is { MotionEnabled: true } pushed ) pushed.Velocity = new Vector3( 0, 0, 300 );
await Until( () => hull.WorldPosition.Distance( start ) > 500, 5 );
return new { bodies = near.Length, still, moved = hull.WorldPosition.Distance( start ) };
'@

function Invoke-Zone( [string] $Body, [hashtable] $With = @{} ) { Invoke-Code $script:HostGame ( $common + "`n" + $Body ) $With }
function Read-Zone( [int] $Y ) {
	$parts = ( Invoke-Script $script:HostGame $values.Replace( '__Y__', "$Y" ) ).Split( '|' )
	$list = { param( $text ) @( "$text".Split( ',' ) | Where-Object { $_ } ) }
	return [pscustomobject]@{ Members = & $list $parts[0]; Places = & $list $parts[1]; Welds = & $list $parts[2]
		Wires = & $list $parts[3]; Frozen = & $list $parts[4]; Door = $parts[5]; Wall = $parts[6]; Dead = & $list $parts[7] }
}
# Both ways: what is missing from the paste and what it has that the source did not.
function Compare-Values( [string] $Phase, [string] $What, $Source, $Pasted ) {
	$differs = @( Compare-Object @( $Source ) @( $Pasted ) | ForEach-Object { "$( if ( $_.SideIndicator -eq '<=' ) { 'missing' } else { 'extra' } ) $( $_.InputObject )" } )
	Judge $Phase "$What as in the source ($( $differs -join ', ' ))" ( $differs.Count -eq 0 )
}
# Places are whole units, so a shape counts as kept within two of them.
function Compare-Places( [string] $Phase, $Source, $Pasted, [string] $Only = '.' ) {
	$found = @{}
	foreach ( $one in $Pasted ) { $name, $at = $one.Split( '=' ); $found[$name] = $at.Split( '/' ) }
	$off = @( foreach ( $one in $Source | Where-Object { $_ -match $Only } ) {
		$name, $at = $one.Split( '=' ); $was = $at.Split( '/' ); $now = $found[$name]
		if ( -not $now -or [math]::Abs( [double]$was[0] - [double]$now[0] ) -gt 2 -or [math]::Abs( [double]$was[1] - [double]$now[1] ) -gt 2 ) { "$name $at > $( $now -join '/' )" }
	} )
	Judge $Phase "places as in the source ($( $off -join ', ' ))" ( $off.Count -eq 0 )
}
function Test-Paste( [string] $Phase, [int] $Side, [bool] $Frozen, $Source, [int] $Count ) {
	$got = Invoke-Zone $paste @{ SIDE = "$Side"; FROZEN = "$Frozen".ToLower(); COUNT = "$Count" }
	$pasted = Read-Zone $Side
	Judge $Phase "$Count objects arrive ($( $got.count ))" ( $got.count -eq $Count )
	Compare-Values $Phase 'the things' $Source.Members $pasted.Members
	# The weld to the map is the one thing a paste must not have.
	Compare-Values $Phase 'welds' @( $Source.Welds | Where-Object { $_ -notmatch 'outside' } ) $pasted.Welds
	Compare-Values $Phase 'wires' $Source.Wires $pasted.Wires
	Judge $Phase "no joint without its other end is on ($( $pasted.Dead -join ', ' ))" ( $pasted.Dead.Count -eq 0 )
	Judge $Phase "the door arrives without the lock ($( $pasted.Door ))" ( $pasted.Door -eq 'plain' -and $pasted.Members -contains 'jz_door' )
	return $pasted
}
$aircraft = '^(JZ|jz_hull|jz_wing)'

# The tool as it was, the player back at the start, and nothing of the zone left for the next phase, pasted or not.
$tidy = @'
foreach ( var go in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Root == x && (x.Tags.Has( Mark ) || x.Name.Contains( "jz_" ) ||
	x.GetComponent<CircuitComponent>() is { } part && part.WireLabel is "JZ lamp" or "JZ button" or "JZ spare") ).ToArray() )
	if ( go.IsValid() ) go.Destroy();
var was = "__WAS__".Split( '|' );
player.GetComponent<PlayerInventory>().SetToolMode( "blueprint" );
if ( was.Length == 6 && HeldTool() is BlueprintTool t )
{
	t.Clipboard.Clear();
	t.AreaSelect = bool.Parse( was[0] ); t.AreaSize = float.Parse( was[1] ); t.AreaConnected = bool.Parse( was[2] );
	t.PasteFrozen = bool.Parse( was[3] ); t.PasteAtOriginal = bool.Parse( was[4] ); t.KeepConstraints = bool.Parse( was[5] );
}
Look( new Vector3( 0, 0, 0 ), new Vector3( 300, 0, 0 ) );
return Done();
'@

function Test-JointBlueprint {
	$was = ''
	try {
		$script:Clock = [Diagnostics.Stopwatch]::StartNew()
		Invoke-HostStage $build | Out-Null
		try { Invoke-HostStage $door | Out-Null } catch { $script:Failed.Add( "$_" ); Say "FAIL | Door | NOT TESTED, the keypad could not be fitted: $_" }
		Say "NOTE | Dead weld | the button's joints right after its post was deleted: $( Invoke-HostStage $move )"
		$on = ( Invoke-HostStage $drop ).Split( '|' )
		Judge 'Dead weld' "the moved button is welded to the aircraft ($( $on[0] )) and the sign to the mast ($( $on[1] ))" ( $on[0] -eq 'jz_hull' -and $on[1] -eq 'jz_mast' )
		$gone = ( Invoke-HostStage $fell ).Split( '|' )
		Say "NOTE | Dead weld | the sign's joints right after its mast was deleted: $( $gone[1] )"
		# A measured second: long enough for the sign to fall if nothing holds it.
		Start-Sleep -Seconds 1
		$now = [double]( Invoke-HostStage 'return scene.GetAllObjects( false ).First( x => x.Name == "jz_sign" ).WorldPosition.z.ToString();' )
		Judge 'Dead weld' "the sign stays where it was when its mast is deleted (from $( $gone[0] ) to $now)" ( [math]::Abs( [double]$gone[0] - $now ) -lt 3 )
		$source = Read-Zone 0
		Judge 'Dead weld' "no joint without its other end is on in the source ($( $source.Dead -join ', ' ))" ( $source.Dead.Count -eq 0 )
		Judge 'Build' "the source is as planned ($( $source.Members.Count ) things, $( $source.Wires.Count ) wires, door $( $source.Door ))" ( $source.Members.Count -eq 12 -and $source.Wires.Count -eq 2 -and $source.Door -eq 'locked' )
		Add-Time 'Build'
		$was = ( Invoke-Zone $aim ).was
		Save-Picture 'zone-box'
		Add-Time 'Box'
		$held = Invoke-Zone $copy
		Judge 'Copy' "the aircraft was moving ($( [math]::Round( $held.moved ) ) units) when it was copied" ( $held.moved -gt 8 )
		Judge 'Copy' "$( $source.Members.Count ) objects are held, centre in the box or not, high over the floor too ($( $held.count ))" ( $held.count -eq $source.Members.Count )
		Judge 'Copy' 'the block out of reach and the unowned prop are left' ( -not $held.outside -and -not $held.stray )
		$told = @( "$( $held.drawn )" -split ' / ' )
		foreach ( $name in 'jz_unowned', 'jz_mapweld', 'jz_door' ) {
			$lines = @( $told | Where-Object { $_ -match $name } )
			Judge 'Copy' "one notice names $name ($( $lines -join ' // ' ))" ( $lines.Count -eq 1 )
		}
		Add-Time 'Copy while moving'
		$frozen = Test-Paste 'Paste frozen' 900 $true $source $held.count
		Compare-Places 'Paste frozen' $source.Places $frozen.Places
		Judge 'Paste frozen' "it lands at the height it was copied at (wall $( $frozen.Wall ), built at $( $source.Wall ))" ( [math]::Abs( [double]$frozen.Wall - [double]$source.Wall ) -le 4 )
		Judge 'Paste frozen' "everything arrives frozen ($( $frozen.Frozen.Count ) of $( $frozen.Members.Count ))" ( $frozen.Frozen.Count -eq $frozen.Members.Count )
		Add-Time 'Paste frozen'
		$let = Invoke-Zone $reload
		Judge 'Unfreeze' "one Physgun reload leaves no part frozen, $( $let.bodies ) bodies (still: $( $let.still ))" ( $let.bodies -ge 6 -and -not $let.still )
		Judge 'Unfreeze' "the pasted aircraft travels 500 units, so nothing pins it ($( [math]::Round( $let.moved ) ))" ( $let.moved -ge 500 )
		Compare-Places 'Unfreeze' $source.Places ( Read-Zone 900 ).Places $aircraft
		Add-Time 'Unfreeze and move'
		$loose = Test-Paste 'Paste unfrozen' -900 $false $source $held.count
		Compare-Places 'Paste unfrozen' $source.Places $loose.Places $aircraft
		# -cmatch: without case 'JZ' also takes the zone's own jz_ things, which were copied frozen.
		$stuck = @( $loose.Frozen | Where-Object { $_ -cmatch $aircraft } )
		Judge 'Paste unfrozen' "no part of the aircraft is frozen ($( $stuck -join ', ' ))" ( $stuck.Count -eq 0 )
		# The rest comes as it was copied: what was frozen stays so, and nothing loose arrives frozen.
		Compare-Values 'Paste unfrozen' 'what stays frozen' @( $source.Frozen | Where-Object { $_ -cnotmatch $aircraft } ) @( $loose.Frozen | Where-Object { $_ -cnotmatch $aircraft } )
		Start-Sleep -Seconds 1
		Compare-Places 'Sign a second later' $loose.Places ( Read-Zone -900 ).Places '^jz_sign'
		Add-Time 'Paste unfrozen'
	}
	finally { Invoke-HostStage $tidy.Replace( '__WAS__', $was ) | Out-Null }
}
