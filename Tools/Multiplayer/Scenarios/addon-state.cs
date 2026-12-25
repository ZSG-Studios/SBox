// Server: what the add-ons really left behind. @MODE@: aim | surface | sign | wire | lock | bounce | rule. @ID@, @ID2@ objects, @WHO@ an account,
// @TEXT@ the words of a sign or the name of a Safeguard rule. Reads only, except bounce, which makes one prop collide until it is frozen.
var mode = "@MODE@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var scene = Game.ActiveScene;
GameObject Find( string id ) => scene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == id );
object Read( object on, string name ) => on.GetType().GetProperty( name, bf )?.GetValue( on ) ?? on.GetType().GetField( name, bf )?.GetValue( on );
Component[] All( string type ) => scene.GetAllObjects( true ).SelectMany( g => g.GetComponents<Component>( true ) ).Where( c => c.GetType().Name == type ).ToArray();
if ( mode == "aim" )
{
	// The host's own trace for the tool in the player's hand, which is what it judges a click by.
	var player = scene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value.ToString() == "@WHO@" );
	var tool = player?.GameObject.GetComponentsInChildren<ToolMode>( true ).FirstOrDefault( t => t.Active );
	if ( tool is null ) return "ERR no tool in hand";
	var hit = tool.TraceSelect();
	return $"tool={tool.GetType().Name} hits={(hit.IsValid() ? hit.GameObject.Root.Id.ToString() : "nothing")}";
}
if ( mode == "surface" )
{
	var look = All( "SurfaceState" ).Where( c => c.GameObject.Root == Find( "@ID@" ) ).Select( c => (string)Read( c, "Look" ) ).FirstOrDefault();
	return string.IsNullOrEmpty( look ) ? "look=none" : "look=" + look;
}
if ( mode == "sign" )
	return "signs=" + All( "SignScreen" ).Count( c => ((string)Read( c, "Design" ))?.Contains( "@TEXT@" ) == true
		&& c.GetComponentInParent<Ownable>( true )?.Owner?.SteamId.Value.ToString() == "@WHO@" );
if ( mode == "wire" )
{
	var lamp = Find( "@ID2@" ); if ( lamp is null ) return "ERR no lamp";
	var wires = lamp.Components.GetAll<Component>( FindMode.EverythingInSelfAndDescendants ).Select( c => c.GetType().GetProperty( "Wires", bf )?.GetValue( c ) as System.Collections.IEnumerable )
		.Where( w => w is not null ).SelectMany( w => w.Cast<object>() ).ToArray();
	var good = wires.Count( w => (bool)Read( w, "IsLive" ) && (string)Read( w, "Input" ) == "On" && (string)Read( w, "Output" ) == "Out"
		&& (Read( w, "Source" ) as Component)?.GameObject.Root == Find( "@ID@" )?.Root );
	return $"wires={wires.Length} fromButton={good}";
}
if ( mode == "lock" )
{
	var door = Find( "@ID@" ); if ( door is null ) return "ERR no door";
	var part = door.Components.GetAll<Component>( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault( c => c.GetType().Name == "CircuitDoorDevice" );
	if ( part is null ) return "hardware=none";
	var api = part.GetType().Assembly.GetTypes().FirstOrDefault( t => t.Name == "CircuitDoorApi" ); if ( api is null ) return "ERR no door api";
	return $"hardware={Read( part, "Hardware" )} locked={api.GetMethods( bf ).First( m => m.Name == "Locked" && m.GetParameters().Length == 1 ).Invoke( null, new object[] { door } )}";
}
if ( mode == "rule" )
{
	var host = All( "SafeguardHost" ).FirstOrDefault(); if ( host is null ) return "ERR no Safeguard host";
	return "value=" + Read( Read( Read( host, "Physics" ), "Rules" ), "@TEXT@" );
}
if ( mode == "bounce" )
{
	var prop = Find( "@ID@" ); if ( prop is null ) return "ERR no prop";
	var bodies = prop.GetComponentsInChildren<Rigidbody>( true ).ToArray(); if ( bodies.Length == 0 ) return "ERR no body";
	foreach ( var body in bodies ) body.MotionEnabled = true;
	for ( var i = 0; i < 40; i++ )
	{
		foreach ( var body in bodies ) if ( body.IsValid() && body.MotionEnabled ) body.Velocity = Vector3.Up * (i % 2 == 0 ? 120 : -400);
		await Task.Delay( 150 );
		if ( !prop.IsValid() ) return "ERR the prop is gone";
		if ( !bodies.Any( b => b.MotionEnabled ) ) return $"frozen=True after={i}";
	}
	return "frozen=False";
}
return "ERR unknown mode";
