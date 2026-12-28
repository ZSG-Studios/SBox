// Protection's step 10: the addon's build guards, and its rule called directly, for one player. @ID@ object, @WHO@ account.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( x => { try { return x.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null );
var go = Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" );
var who = Connection.All.FirstOrDefault( c => c.SteamId.Value.ToString() == "@WHO@" );
if ( go is null || who is null ) return "no such object or player";
string Ask( System.Func<object> call )
{
	try { return call()?.ToString() ?? "null"; }
	catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
}
object Call( object on, string name, params object[] args )
{
	var type = on as System.Type ?? on.GetType(); var self = on is System.Type ? null : on;
	var method = type.GetMethods( bf ).FirstOrDefault( m => m.Name == name && m.GetParameters().Length == args.Length );
	if ( method is not null ) return method.Invoke( self, args );
	var member = (type.GetProperty( name, bf )?.GetValue( self ) ?? type.GetField( name, bf )?.GetValue( self )) as System.Delegate;
	if ( member is null ) throw new System.Exception( $"no {type.Name}.{name}" );
	return member.DynamicInvoke( args );
}
object Rule() => Call( Named( "StackBuildGuard" ), "Rule" );
return $"stack={Ask( () => Call( Named( "StackBuildGuard" ), "Allows", who, go, false ) )}"
	+ $" blueprint={Ask( () => Call( Named( "BlueprintBuildGuard" ), "Allows", who, go, false ) )}"
	+ $" wire={Ask( () => Call( Named( "CircuitBuildGuard" ), "Allows", who, go, false ) )}"
	+ $" ruleEdit={Ask( () => Call( Rule(), "Allows", who, go, false ) )}"
	+ $" ruleCopy={Ask( () => Call( Rule(), "Allows", who, go, true ) )}";
