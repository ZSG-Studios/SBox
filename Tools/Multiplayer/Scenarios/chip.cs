// Circuit's chip on the server, by name (its types live in the server script assembly). @MODE@: place | read. @A@: account.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var scene = Game.ActiveScene;
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null );
object Get( object on, string name ) => on.GetType().GetProperty( name, bf )?.GetValue( on ) ?? on.GetType().GetField( name, bf )?.GetValue( on );
void Set( object on, string name, object value )
{
	var property = on.GetType().GetProperty( name, bf );
	if ( property is not null ) property.SetValue( on, value ); else on.GetType().GetField( name, bf ).SetValue( on, value );
}
object Call( object on, string name, params object[] args )
{
	var type = on as System.Type ?? on.GetType();
	var method = type.GetMethods( bf ).FirstOrDefault( m => m.Name == name && m.GetParameters().Length == args.Length );
	if ( method is not null ) return method.Invoke( on is System.Type ? null : on, args );
	return ((System.Delegate)Get( on, name )).DynamicInvoke( args );
}
Component Chip() => scene.GetAllObjects( true ).SelectMany( g => g.Components.GetAll() ).FirstOrDefault( c => c.GetType().Name == "CircuitChipComponent" );
try
{
	if ( "@MODE@" == "place" )
	{
		var player = Connection.All.First( c => c.SteamId.Value.ToString() == "@A@" );
		var pawn = scene.GetAllComponents<Player>().First( x => x.Network.Owner == player );
		var world = scene.GetAllObjects( true ).First( g => g.Name == "World Physics" );
		// Counts by itself five times a second.
		var source = "@outputs Out\n@persist N\ninterval(200)\nN++\nOut = N\n";
		var bundle = System.Activator.CreateInstance( Named( "CircuitChipBundle" ), true );
		Set( bundle, "Source", source );
		var request = System.Activator.CreateInstance( Named( "CircuitChipRequest" ), true );
		Set( request, "Caller", player );
		Set( request, "Bundle", Call( bundle, "Pack" ) );
		Set( request, "Surface", new Transform( pawn.WorldPosition + pawn.WorldRotation.Forward * 80 + Vector3.Up * 4 ) );
		Set( request, "WeldTo", world );
		var result = Call( Call( Named( "CircuitChipHost" ), "Hooks" ), "Upload", request );
		if ( !(bool)Get( result, "Ok" ) ) return "refused: " + Get( result, "Reason" );
		// The tool does these two after Upload.
		var made = (GameObject)Get( result, "Object" );
		Ownable.Set( made, player );
		made.NetworkSpawn( true, null );
		return "placed";
	}
	var chip = Chip();
	if ( chip is null ) return "no chip";
	var owner = chip.GameObject.GetComponent<Ownable>()?.Owner;
	var first = Get( Call( chip, "Output", "Out" ), "Number" );
	await Task.Delay( 3000 );
	var second = Get( Call( chip, "Output", "Out" ), "Number" );
	return $"chip=yes id={chip.GameObject.Id} owner={owner?.SteamId.Value.ToString() ?? "none"} running={Get( chip, "Running" )} error={Get( chip, "Error" )} out={first}->{second} changes={!Equals( first, second )}";
}
catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
