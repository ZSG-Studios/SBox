// Client side: seconds from "connected" until the loading screen is gone, the player is there, and each HUD value is
// shown. Samples ten times a second. Returns when everything is there (not before 5 s after the player can move), 60 s
// after the player can move at the latest, or after @SECONDS@ s. A dropped connection starts the count again.
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
// The game's types are looked up by name, newest assembly first: this script is compiled before the client has loaded
// the server's game code, so a type written here would be the wrong copy.
var known = new Dictionary<string, Type>();
Type Named( string name )
{
	if ( known.TryGetValue( name, out var cached ) ) return cached;
	// The game that runs first: an older or a foreign copy (Sandbox's own) can be loaded later and has no player of ours.
	System.Reflection.Assembly running = null; try { running = TypeLibrary.GetType( "Player" )?.TargetType.Assembly; } catch { }
	foreach ( var assembly in new[] { running }.Where( a => a is not null ).Concat( AppDomain.CurrentDomain.GetAssemblies().Reverse() ) )
	{
		Type[] types;
		try { types = assembly.GetTypes(); }
		catch ( System.Reflection.ReflectionTypeLoadException e ) { types = e.Types.Where( t => t is not null ).ToArray(); }
		catch { continue; }
		var found = types.FirstOrDefault( t => t.Name == name );
		if ( found is not null ) return known[name] = found;
	}
	return null;
}
object Read( object on, string name )
{
	var type = on as Type ?? on.GetType();
	var self = on is Type ? null : on;
	return type.GetProperty( name, flags ) is { } p ? p.GetValue( self ) : type.GetField( name, flags )?.GetValue( self );
}
bool Try( Func<bool> test ) { try { return test(); } catch { return false; } }
// A page part is a panel itself; the HUD is a component that owns its panel.
bool Panel( string name ) => Game.ActiveScene.GetAllComponents<PanelComponent>().Any( c => c.GetType().Name == name && c.Panel is { IsVisible: true } ) || Game.ActiveScene.GetAllComponents<ScreenPanel>()
	.Select( s => s.GetPanel() ).Where( r => r is not null )
	.SelectMany( r => r.Descendants ).Any( p => p.GetType().Name == name && p.IsVisible );
(object Cash, object Bank) Money()
{
	var wallet = Read( Read( Named( "GameManager" ), "LocalHudEconomy" ), "Item1" );
	var snapshot = Named( "DrnMoneySnapshot" ).GetMethod( "Read", flags ).Invoke( null, new[] { wallet } );
	var hud = Read( snapshot, "Hud" );
	return (Read( hud, "Item1" ), Read( hud, "Item2" ));
}
var values = new[] { "health", "cash", "bank", "job", "wage", "needs", "hotbar", "party" };
var names = new[] { "loading", "arrival", "spawned" }.Concat( values ).Concat( values.Select( v => v + "Data" ) ).ToArray();
var expected = "@PARTY@" == "1" ? names.Length : names.Length - 2;   // no party, no party card
var connectedAt = "never";
var at = new Dictionary<string, double>();
var clock = System.Diagnostics.Stopwatch.StartNew();
var load = "@MODE@" == "load"; var startScene = Game.ActiveScene; var changed = !load;   // load: nothing counts until the scene changes
double looked = 0, last = 0, gap = 0;   // the longest time between two loop turns: a stalled client frame
double bare = 0, turned = 0; var loaded = false;   // the city on screen with no loading screen and no player yet
double connected = -1, moving = -1; var late = false; var first = true;
while ( clock.Elapsed.TotalSeconds < int.Parse( "@SECONDS@" ) )
{
	var now = clock.Elapsed.TotalSeconds; if ( connected >= 0 ) gap = Math.Max( gap, now - last ); last = now;
	var cover = Try( () => LoadingScreen.IsVisible || Game.ActiveScene.GetAllObjects( true ).Any( g => g.Name == "DarkRP Next arrival" ) );
	loaded |= cover;
	if ( loaded && moving < 0 && !cover && Try( () => !Game.IsOnMenu && Named( "Player" ) is { } type && !((type.GetMethods( flags ).First( m => m.Name == "FindLocalPlayer" && m.GetParameters().Length == 0 ).Invoke( null, null ) as Component)?.IsValid() ?? false) ) ) bare += now - turned;
	turned = now;
	if ( moving < 0 && now - looked > 1 ) { known.Clear(); looked = now; }
	var online = Try( () => Networking.IsActive && !Networking.IsConnecting && !Game.IsOnMenu );
	if ( !online ) { connected = -1; moving = -1; at.Clear(); }
	else
	{
		if ( connected < 0 ) { connected = now; late = first && !load; connectedAt = DateTime.Now.ToString( "HH:mm:ss.f" ); }
		var engine = Try( () => LoadingScreen.IsVisible );
		var arrival = Try( () => Game.ActiveScene.GetAllObjects( true ).Any( g => g.Name == "DarkRP Next arrival" ) );
		var covered = engine || arrival;
		// Restored in place after 10 s: the values are then read as they are.
		if ( !changed ) changed = covered || Game.ActiveScene != startScene || now > 10;
		if ( !changed ) { await Task.Delay( 100 ); continue; }
		Component pawn = null;
		var spawned = Try( () => (pawn = Named( "Player" ).GetMethods( flags ).First( m => m.Name == "FindLocalPlayer" && m.GetParameters().Length == 0 )
			.Invoke( null, null ) as Component).IsValid() && pawn.Active );
		var hud = !covered && spawned && Try( () => Panel( "DrnPlayerHud" ) );
		// Known to this client, whether or not the arrival screen still hides it. Counted from the player on.
		var data = new Dictionary<string, bool>
		{
			["health"] = spawned && Try( () => Convert.ToDouble( Read( pawn, "Health" ) ) > 0 ),
			["cash"] = spawned && Try( () => Money().Cash is not null ),
			["bank"] = spawned && Try( () => Money().Bank is not null ),
			["job"] = spawned && Try( () => !string.IsNullOrWhiteSpace( Read( Named( "GameManager" ), "LocalJobTitle" ) as string ) ),
			["wage"] = spawned && Try( () => (bool)Named( "GameManager" ).GetMethod( "TryGetPayClock", flags ).Invoke( null, new object[2] ) ),
			["needs"] = spawned && Try( () => (bool)Read( Named( "DrnSurvival" ), "Available" ) ),
			["hotbar"] = spawned && Try( () => (bool)Read( Named( "DrnLoadout" ), "Ready" ) ),
			["party"] = spawned && Try( () => ((System.Collections.IEnumerable)Read( Read( Named( "GameManager" ), "LocalParty" ), "Members" )).Cast<object>().Any() ),
		};
		var state = new Dictionary<string, bool> { ["loading"] = !engine, ["arrival"] = spawned && !covered, ["spawned"] = spawned };
		foreach ( var (name, there) in data ) { state[name] = hud && there; state[name + "Data"] = there; }
		state["hotbar"] = state["hotbar"] && Try( () => Panel( "DrnWeaponBar" ) );
		state["party"] = state["party"] && Try( () => Panel( "DrnPartyCard" ) );
		// A screen that comes back before the player can see the city has not gone yet.
		if ( moving < 0 && covered ) at.Remove( "arrival" );
		if ( moving < 0 && engine ) at.Remove( "loading" );
		foreach ( var name in names ) if ( state[name] && !at.ContainsKey( name ) ) at[name] = now - connected;
		if ( moving < 0 && !covered && spawned ) moving = now;
		if ( moving >= 0 && (at.Count >= expected && now - moving >= 5 || now - moving >= 60) ) break;
	}
	first = false;
	await Task.Delay( 100 );
}
if ( connected < 0 ) return "JOIN never connected";
var invariant = System.Globalization.CultureInfo.InvariantCulture;
return "JOIN " + (late ? "late=1 " : "late=0 ") + string.Join( " ", names.Select( n => n + "=" + (at.TryGetValue( n, out var t ) ? t.ToString( "0.00", invariant ) : "never") ) ) + " bare=" + bare.ToString( "0.00", invariant ) + " gap=" + gap.ToString( "0.00", invariant ) + " connectedAt=" + connectedAt;
