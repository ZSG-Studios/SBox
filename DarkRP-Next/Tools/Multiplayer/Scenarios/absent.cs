// Protection's absent-owner check: what the host answers about one object. @ID@ object, @A@ @B@ accounts.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var scene = Game.ActiveScene;
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( x => { try { return x.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null );
var go = scene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" );
if ( go is null ) return "no such object";
var a = Connection.All.FirstOrDefault( c => c.SteamId.Value.ToString() == "@A@" );
var b = Connection.All.FirstOrDefault( c => c.SteamId.Value.ToString() == "@B@" );
object Fit( object value, System.Type type ) => value is int n && type.IsEnum ? System.Enum.ToObject( type, n ) : value;
string Ask( System.Func<object> call )
{
	try { return call()?.ToString() ?? "null"; }
	catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
}
object Call( object on, string name, params object[] args )
{
	var type = on as System.Type ?? on.GetType();
	var method = type.GetMethods( bf ).First( m => m.Name == name && m.GetParameters().Length == args.Length );
	return method.Invoke( on is System.Type ? null : on, method.GetParameters().Select( ( x, i ) => Fit( args[i], x.ParameterType ) ).ToArray() );
}
object Ledger()
{
	for ( var t = Named( "BuildLedger" ); t is not null; t = t.BaseType )
		if ( t.GetProperty( "Current", bf | System.Reflection.BindingFlags.DeclaredOnly ) is { } current ) return current.GetValue( null );
	return null;
}
var owner = go.GetComponent<Ownable>()?.Owner;
var who = owner is null ? "none" : owner == Connection.Host ? "host" : owner == a ? "A" : owner == b ? "B" : "other";
var lines = $"owner={who} city={go.Tags.Has( "drn_city" )} hostHas={go.HasAccess( Connection.Host )}";
foreach ( var (name, c) in new[] { ("a", a), ("b", b) } )
{
	if ( c is null ) { lines += $" {name}=away"; continue; }
	lines += $" {name}Has={go.HasAccess( c )} {name}May={Ask( () => Call( Ledger(), "MayHandle", go, c ) )}"
		+ $" {name}Remove={Ask( () => Call( Named( "DrnPropGrants" ), "HasAccess", go, c, 32 ) )}"
		+ $" {name}Copy={Ask( () => Call( Named( "DrnPropGrants" ), "HasAccess", go, c, 64 ) )}"
		+ $" {name}Stack={Ask( () => Call( Named( "StackBuildGuard" ), "Allows", c, go, false ) )}"
		+ $" {name}Align={Ask( () => Call( Named( "AlignBuildGuard" ), "Allows", c, go, false ) )}";
}
return lines;
