# Covers: circuit, surface, safeguard
<#
.SYNOPSIS
Three short cases: the Circuit tab open while its player dies, the Surface notice after a paste that loses looks,
and a stranger trying to weld parts onto a protected build.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. The last case hosts privately and joins one
guest. Its second try is the pickup and drop the Physgun sends, raised on the host for the guest's own part.
Results and pictures go to Exports/Joint/extras.
#>
$clear = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
'@

# Two tinted boxes, both inside the player's limit while they are built.
$tinted = @'
SurfaceServerHost.Policy().Reset();
foreach ( var name in new[] { "js_a", "js_b" } )
{
	var go = Box( name, new Vector3( 220, name == "js_a" ? -40f : 40f, 20 ), new Vector3( 32, 32, 32 ), Color.White );
	var look = go.AddComponent<SurfaceState>();
	look.Look = "{\"all\":{\"tint\":\"1,0,0\"}}";
	look.Refresh();
}
Look( new Vector3( 0, 0, 0 ), new Vector3( 220, 0, 0 ) );
return Done();
'@

$paste = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
void Aim( Vector3 at ) => controller.EyeAngles = Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
async Task Tap( string action )
{
	var token = new GameObject( true, "joint_tap" );
	var began = Time.NowDouble;
	Action step = () =>
	{
		if ( !token.IsValid() ) return;
		var time = Time.NowDouble - began;
		Sandbox.Input.SetAction( action, time > 0.1 && time < 0.3 );
		if ( time > 0.5 ) token.Destroy();
	};
	Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "tap" );
	Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "tap" );
	await Task.Delay( 900, cancellationToken );
}
IEnumerable<Sandbox.UI.Panel> Under( Sandbox.UI.Panel from ) => from.Children.SelectMany( x => Under( x ).Prepend( x ) );
Game.Scripting.Run<string>( "Player.FindLocalPlayer().GetComponent<PlayerInventory>().SetToolMode( \"blueprint\" ); return \"\";" );
body.WorldPosition = new Vector3( 0, 0, 0 );
await Task.Delay( 900, cancellationToken );
Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); t.Clipboard.Clear(); t.AreaSelect = true; t.AreaSize = 256; t.PasteFrozen = true; t.PasteAtOriginal = false; return \"\";" );
for ( var i = 0; i < 20; i++ ) { Aim( new Vector3( 220, 0, 0 ) ); await Task.Delay( 30, cancellationToken ); }
await Tap( "attack2" );
await Task.Delay( 2500, cancellationToken );
var held = Game.Scripting.Run<string>( "var t = (BlueprintTool)Player.FindLocalPlayer().GetComponent<PlayerInventory>().GetWeapon<Toolgun>().GetCurrentMode(); return t.CopyCount.ToString();" );
body.WorldPosition = new Vector3( 0, 700, 0 );
await Task.Delay( 600, cancellationToken );
for ( var i = 0; i < 20; i++ ) { Aim( new Vector3( 220, 700, 0 ) ); await Task.Delay( 30, cancellationToken ); }
await Tap( "attack1" );
var read = new HashSet<string>();
for ( var i = 0; i < 40; i++ )
{
	await Task.Delay( 100, cancellationToken );
	foreach ( var panel in Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( x => x.GetPanel() ).Where( x => x is not null ) )
		foreach ( var label in Under( panel ).OfType<Sandbox.UI.Label>() ) if ( !string.IsNullOrEmpty( label.Text ) ) read.Add( label.Text );
}
return new { count = held, drawn = string.Join( " / ", read ) };
'@

# The owner's frozen plank, and the guest's own button standing beside it.
$plank = @'
var guest = Connection.All.First( x => !x.IsHost );
Box( "jx_plank", new Vector3( 220, 0, 14 ), new Vector3( 120, 120, 12 ), Color.White );
var own = Part( "input.button", "Guest button", new Vector3( 220, 220, 20 ), Vector3.Up );
if ( own is null ) return Done();
own.GameObject.Name = "jx_own";
Ownable.Set( own.GameObject, guest );
Look( new Vector3( 0, 0, 0 ), new Vector3( 220, 0, 20 ) );
return Done();
'@

$tries = @'
var guest = Connection.All.First( x => !x.IsHost );
var plank = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jx_plank" );
var own = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jx_own" );
CircuitLimits.Reset();
var made = CircuitHost.Hooks().Spawn( new CircuitSpawnRequest { Caller = guest, Entry = "input.button", WeldTo = plank,
	Surface = new Transform( new Vector3( 250, 30, 20 ), Rotation.LookAt( Vector3.Up, Vector3.Forward ) ) } );
var placed = made is { Ok: true } ? "placed" : made?.Reason;
// SafeguardGuard has no such method of its own, and the script engine refuses to call the interface's empty one on it.
var listeners = own.Components.GetAll<IPhysgunEvent>( FindMode.EnabledInSelfAndDescendants ).Where( x => x is not SafeguardGuard ).ToArray();
foreach ( var x in listeners ) x.OnPhysgunPickup();
own.WorldPosition = new Vector3( 190, -30, 20.5f );
foreach ( var x in listeners ) x.OnPhysgunDrop();
var mount = CircuitPartMount.Mounted( own );
return placed + "|" + (mount is null ? "" : mount.Body.Root.Name);
'@

$ask = 'SafeguardMenu.Request( "__OP__", Guid.Empty, __WHO__, "__KEY__", __VALUE__ ); return "";'
function Set-Chosen( [bool] $On ) {
	if ( $On ) { $body = $ask.Replace( '__OP__', 'trust' ).Replace( '__WHO__', 'Connection.All.First( x => !x.IsHost ).Id' ).Replace( '__KEY__', 'build' ).Replace( '__VALUE__', '1' ) }
	else { $body = $ask.Replace( '__OP__', 'clear' ).Replace( '__WHO__', 'Guid.Empty' ).Replace( '__KEY__', '' ).Replace( '__VALUE__', '0' ) }
	Invoke-Script $script:HostGame $body | Out-Null
}

function Test-JointExtras {
	try {
		Show-PictureMenu 'circuit'
		Invoke-HostStage 'player.OnDamage( new DamageInfo { Damage = 1000000, Attacker = player.GameObject } ); return "";' | Out-Null
		$health = 'var p = Player.FindLocalPlayer(); return p.IsValid() ? p.Health.ToString( "0" ) : "gone";'
		Wait-State -What 'the player dead' { ( Invoke-Script $script:HostGame $health ) -in 'gone', '0' }
		# The fault was an error every frame while dead: three seconds of it would be in the log.
		Start-Sleep -Seconds 3
		Judge 'Tab' 'the player died with the Circuit tab open; script errors are read from the log' $true
	}
	catch { $script:Failed.Add( "Tab: $_" ); Say "FAIL | Tab | $_" }
	finally { Hide-PictureMenu }
	try {
		Wait-State -What 'the player alive again' -Seconds 15 { ( Invoke-Script $script:HostGame 'var p = Player.FindLocalPlayer(); return (p.IsValid() && p.Health > 0).ToString();' ) -eq 'True' }
		Invoke-HostStage ( $clear + "`n" + $tinted ) | Out-Null
		Invoke-Script $script:HostGame 'SurfaceServerHost.Policy().MaxEditedPerPlayer = 2; return "";' | Out-Null
		$got = Invoke-Code $script:HostGame $paste
		Say "NOTE | Surface | $( $got.count ) copied; on screen: $( $got.drawn )"
		$limit = Invoke-Script $script:HostGame 'return SurfaceServerHost.Edited( Connection.Local ).ToString();'
		Judge 'Surface' "a paste over the look limit keeps the copies plain and says so once (props with a look: $limit)" (
			@( "$( $got.drawn )" -split ' / ' | Where-Object { $_ -match 'look|surface' -and $_ -match '\d' } ).Count -eq 1 )
	}
	catch { $script:Failed.Add( "Surface: $_" ); Say "FAIL | Surface | $_" }
	finally { Invoke-Script $script:HostGame 'SurfaceServerHost.Policy().Reset(); return "";' | Out-Null }
}
function Test-JointExtrasGuest {
	# The choice outlasts the case: it is taken back however the case ends, or a later one finds the guest chosen.
	try {
	foreach ( $chosen in $false, $true ) {
		Invoke-HostStage ( $clear + "`n" + $plank ) | Out-Null
		Set-Chosen $chosen
		# Safeguard marks new roots once a second: a try in the same breath finds nobody to ask.
		$tagged = 'False'
		for ( $i = 0; $i -lt 25 -and $tagged -ne 'True'; $i++ ) {
			Start-Sleep -Milliseconds 200
			$tagged = "$( Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name == "jx_plank" ).Select( p => p.Tags.Has( "safeguard_guard" ) && p.GetComponent<SafeguardGuard>( true ).IsValid() ).First().ToString();' )"
		}
		Say "NOTE | Weld, $( if ( $chosen ) { 'chosen' } else { 'not chosen' } ) | the plank carries Safeguard's protection tag and guard: $tagged"
		$placed, $on =( Invoke-Script $script:HostGame $tries ).Split( '|' )
		if ( $chosen ) { Judge 'Weld, chosen' "a chosen player can put a part on the build (placing: $placed; dropped part on: '$on')" ( $placed -eq 'placed' -and $on -eq 'jx_plank' ) }
		else { Judge 'Weld, not chosen' "a stranger cannot weld a part to the protected build (placing: $placed; dropped part on: '$on')" ( $placed -ne 'placed' -and $on -ne 'jx_plank' ) }
	}	}
	finally { Set-Chosen $false }
}
