// Protection's guard calls on the server, by name: the guards live in the server script assembly, which a reload replaces.
// @A@ @B@ accounts, @P@ B's prop, @Q@ A's prop, @SHARE@ 'share' to make the keypad share first.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var scene = Game.ActiveScene;
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null );
Connection Who( string account ) => Connection.All.First( c => c.SteamId.Value.ToString() == account );
GameObject Find( string id ) => scene.GetAllObjects( true ).First( g => g.Id.ToString() == id );
var a = Who( "@A@" ); var b = Who( "@B@" ); var p = Find( "@P@" ); var q = Find( "@Q@" );
var door = scene.GetAllObjects( true ).SelectMany( g => g.Components.GetAll() ).First( c => c.GetType().Name == "DowntownDoor" ).GameObject;
var pawn = scene.GetAllComponents<Player>().First( x => x.Network.Owner == b );

object Fit( object value, System.Type type )
{
	if ( value is string s && type.IsEnum ) return System.Enum.Parse( type, s );
	if ( value == pawn ) return type == typeof( GameObject ) ? pawn.GameObject : type == typeof( Connection ) ? (object)b : pawn;
	if ( value is GameObject go && type == typeof( Component ) ) return go.Components.GetAll().First();
	return value;
}
// A method or a delegate member of that name, on a type (static) or an object.
object Call( object on, string name, params object[] args )
{
	var type = on as System.Type ?? on.GetType(); var self = on is System.Type ? null : on;
	var method = type.GetMethods( bf ).FirstOrDefault( m => m.Name == name && m.GetParameters().Length == args.Length );
	if ( method is not null ) return method.Invoke( self, method.GetParameters().Select( ( x, i ) => Fit( args[i], x.ParameterType ) ).ToArray() );
	var member = (type.GetProperty( name, bf )?.GetValue( self ) ?? type.GetField( name, bf )?.GetValue( self )) as System.Delegate;
	if ( member is null ) throw new System.Exception( $"no {type.Name}.{name}" );
	return member.DynamicInvoke( member.Method.GetParameters().Select( ( x, i ) => Fit( args[i], x.ParameterType ) ).ToArray() );
}
var lines = new List<string>();
void Note( string key, System.Func<object> value )
{
	try
	{
		var got = value();
		lines.Add( key + "=" + (got is System.Collections.IEnumerable list && got is not string ? string.Join( ",", list.Cast<object>() ) : got?.ToString() ?? "null") );
	}
	catch ( System.Exception e ) { lines.Add( key + "=ERR " + (e.InnerException ?? e).Message ); }
}
foreach ( var guard in new[] { "StackBuildGuard", "AlignBuildGuard", "BlueprintBuildGuard", "CircuitBuildGuard", "SignBuildGuard", "SurfaceBuildGuard" } )
{
	Note( guard + ".own", () => Call( Named( guard ), "Allows", b, p, false ) );
	Note( guard + ".other", () => Call( Named( guard ), "Allows", b, q, false ) );
	// A holds B's grant: the second player with permission.
	Note( guard + ".grant", () => Call( Named( guard ), "Allows", a, p, false ) );
}
Note( "stack.lost", () => Call( Named( "StackBuildGuard" ), "Lost" ) );
Note( "stack.rule", () => Call( Named( "StackBuildGuard" ), "Rule" ).GetType().Name );
var bridge = Named( "DrnSafeguardBridge" );
if ( "@SHARE@" == "share" ) Note( "share.made", () => Call( bridge, "Change", b, p, a, "keypad", true ) );
Note( "share.list", () => Call( bridge, "Shares", b, p ) );
var ledger = Named( "SafeguardHost" );
Note( "a.keypad", () => Call( Call( ledger, "For", scene ), "Can", a, p, "Keypad" ) );
Note( "a.axis", () => Call( Call( ledger, "For", scene ), "Can", a, p, "AxisLocks" ) );
object Door() { var state = Call( Named( "AccessDoorBridge" ), "State" ); return state.GetType().GetProperty( "Host", bf )?.GetValue( state ) ?? state.GetType().GetField( "Host", bf )?.GetValue( state ); }
Note( "door.host", () => Door().GetType().Name );
Note( "door.resolve", () => Call( Door(), "Resolve", door ) is null ? "null" : "set" );
Note( "door.locked", () => Call( Door(), "Locked", door.Root, false ) );
Note( "door.allowed", () => Call( Door(), "Allowed", door.Root, pawn, false ) );
// Which assembly answered: it changes when the server scripts are compiled again.
lines.Add( "assembly=" + Named( "StackBuildGuard" )?.Assembly.GetHashCode() );
return string.Join( "; ", lines );
