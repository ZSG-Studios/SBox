// Server: register two armour items for this run, since none ships. Reflection, because the registry is server-only and
// the offline check compiles these steps against the client assembly. Used by 63-equipment.
System.Type Find( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => a.GetType( "DarkRPNext." + name ) ).FirstOrDefault( t => t is not null );

var registry = Find( "DrnItems" );
var definition = Find( "DrnItemDefinition" );
var actions = Find( "DrnItemActions" );
if ( registry is null || definition is null || actions is null ) return "no item registry";

string Register( string id, int points )
{
	var item = System.Activator.CreateInstance( definition );
	void Set( string name, object value ) => definition.GetProperty( name ).SetValue( item, value );
	Set( "Id", id );
	Set( "Category", "armor" );
	Set( "Slot", "armor" );
	Set( "ArmorPoints", points );
	Set( "Actions", System.Enum.Parse( actions, "Equip, Discard" ) );
	var args = new object[] { item, null, null };
	var ok = (bool)registry.GetMethod( "TryRegister" ).Invoke( null, args );
	// A kept server (-Reuse) has them already.
	return $"{id}={ok || ($"{args[2]}").EndsWith( "already registered." )}";
}

return Register( "test.vest", 50 ) + " " + Register( "test.plate", 80 );
