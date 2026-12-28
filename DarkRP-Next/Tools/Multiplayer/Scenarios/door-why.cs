// Server: why the Door tool can or cannot fit a handle for player @WHO@ on door @ID@. Reads only, unless @FIT@ is 1: then it fits.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null );
var root = Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" ); if ( root is null ) return "ERR no door";
var who = Connection.All.FirstOrDefault( c => c.SteamId.Value.ToString() == "@WHO@" ); if ( who is null ) return "ERR no player";
var lines = new List<string>();
object Call( object on, System.Type type, string name, params object[] args )
{
	var m = type.GetMethods( bf ).FirstOrDefault( x => x.Name == name && x.GetParameters().Length >= args.Length ) ?? throw new Exception( "no method " + name );
	var all = m.GetParameters().Select( ( p, i ) => i < args.Length ? args[i] : p.DefaultValue ).ToArray();
	return m.Invoke( on, all );
}
void Note( string name, System.Func<object> read )
{
	try { lines.Add( name + "=" + (read() ?? "null") ); }
	catch ( System.Exception e ) { lines.Add( name + "=ERR " + (e.InnerException ?? e).Message ); }
}
var api = Named( "CircuitDoorApi" ); var mount = Named( "CircuitDoorMount" ); var hooksType = Named( "CircuitDoorInstall" );
if ( api is null || mount is null || hooksType is null ) return "ERR Circuit's door types are not here";
Note( "root.top", () => root.Root == root ); Note( "notsaved", () => root.Flags.Contains( GameObjectFlags.NotSaved ) );
Note( "validroot", () => Call( null, api, "ValidRoot", root ) );
Note( "supported", () => Call( null, api, "Supported", root ) );
Note( "caninstall", () => Call( null, api, "CanInstall", root ) );
Note( "install.allowed", () => Call( null, api, "Allowed", root, who, "install" ) );
Note( "open", () => Call( null, api, "Open", root ) ); Note( "locked", () => Call( null, api, "Locked", root ) );
Note( "model", () => Call( null, mount, "Available", "handle", 0 ) );
Note( "pose", () => ((Transform)Call( null, mount, "Pose", root, "handle" )).Scale );
Note( "fit.host", () => hooksType.GetProperty( "Host", bf ).GetValue( Call( null, hooksType, "Hooks" ) )?.GetType().Name );
Note( "tool", () => Player.FindForConnection( who )?.GameObject.GetComponentsInChildren<ToolMode>( true ).FirstOrDefault( t => t.Active )?.GetType().Name );
if ( "@FIT@" == "1" ) Note( "fit", () =>
{
	var type = Named( "CircuitDoorRequest" ); var request = System.Activator.CreateInstance( type );
	void Set( string name, object value ) => type.GetProperty( name ).SetValue( request, value );
	Set( "Target", root ); Set( "Caller", who ); Set( "Hardware", "handle" ); Set( "District", 0 ); Set( "UnlockSeconds", 5 ); Set( "Label", "" );
	var result = Call( Call( null, hooksType, "Hooks" ), hooksType, "Fit", request );
	return result is null ? "no answer" : $"ok={result.GetType().GetProperty( "Ok", bf )?.GetValue( result )} reason={result.GetType().GetProperty( "Reason", bf )?.GetValue( result )}";
} );
return string.Join( "; ", lines );
