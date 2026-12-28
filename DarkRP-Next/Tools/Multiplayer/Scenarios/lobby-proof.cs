// What this process shows the outside: its network role, whether it holds a Steam lobby, and for a dedicated server the
// flags of its Steam list entry. A dedicated server never makes a Steam lobby; it has a list entry instead.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var system = typeof( Networking ).GetProperty( "System", bf )?.GetValue( null ) ?? typeof( Networking ).GetField( "System", bf )?.GetValue( null );
if ( system is null ) return "NET none";
var lobby = system.GetType().GetFields( bf ).Concat( system.GetType().BaseType.GetFields( bf ) ).Select( f => f.GetValue( f.IsStatic ? null : system ) )
	.OfType<System.Collections.IEnumerable>().Where( l => l is not string ).SelectMany( l => l.Cast<object>() ).Count( s => s?.GetType().Name == "SteamLobbySocket" );
var line = $"NET host={Networking.IsHost} dedicated={Application.IsDedicatedServer} steamlobbies={lobby}";
if ( !Application.IsDedicatedServer ) return line;
var server = typeof( Networking ).Assembly.GetTypes().First( t => t.Name == "DedicatedServer" );
var data = (System.Collections.Generic.IReadOnlyDictionary<string, string>)server.GetProperty( "Data", bf ).GetValue( null );
var config = system.GetType().GetProperty( "Config", bf ).GetValue( system );
object Of( string name ) => config.GetType().GetProperty( name, bf )?.GetValue( config ) ?? config.GetType().GetField( name, bf )?.GetValue( config );
return line + $" password={server.GetField( "_passwordProtected", bf ).GetValue( null )} hidden={data.GetValueOrDefault( "hdn" )} privacy={Of( "Privacy" )}"
	+ $" hideaddress={typeof( Networking ).GetProperty( "HideAddress", bf ).GetValue( null )} name={server.GetField( "_name", bf ).GetValue( null )}";
