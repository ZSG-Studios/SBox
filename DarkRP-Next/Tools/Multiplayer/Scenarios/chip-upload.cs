// Player A uploads a running chip with Circuit's own tool (client side): the tool gun, the Chip mode, then the same
// Part and Upload requests the editor's Upload button sends. The host runs the tool's whole path, so the chip lands in
// the build ledger like any placed by hand.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var me = Player.FindLocalPlayer();
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null );
try
{
	var inventory = me.GetComponent<PlayerInventory>();
	inventory.SwitchWeapon( inventory.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 900 );
	var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
	gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { "CircuitChipTool" } ); await Task.Delay( 900 );
	var tool = me.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == "CircuitChipTool" );
	if ( tool is null ) return "no chip tool";

	// Aim at the floor a little way ahead, where the tool can place.
	me.Controller.EyeAngles = new Angles( 45, me.Controller.EyeAngles.yaw, 0 ); await Task.Delay( 700 );
	var select = tool.GetType().GetMethod( "TraceSelect", bf ).Invoke( tool, null );
	var face = Named( "CircuitPlacement" ).GetMethods( bf ).First( m => m.Name == "Face" && m.GetParameters().Length == 2 );
	var point = face.Invoke( null, new object[] { select, me.EyeTransform.Rotation } );

	// Counts by itself five times a second.
	var bundle = System.Activator.CreateInstance( Named( "CircuitChipBundle" ), true );
	var source = bundle.GetType().GetProperty( "Source", bf );
	if ( source is not null ) source.SetValue( bundle, "@outputs Out\n@persist N\ninterval(200)\nN++\nOut = N\n" );
	else bundle.GetType().GetField( "Source", bf ).SetValue( bundle, "@outputs Out\n@persist N\ninterval(200)\nN++\nOut = N\n" );
	var packed = (string)bundle.GetType().GetMethod( "Pack", bf ).Invoke( bundle, null );

	tool.GetType().GetMethod( "Part", bf ).Invoke( tool, new object[] { 0, 1, packed } );
	tool.GetType().GetMethod( "Upload", bf ).Invoke( tool, new object[] { point, 0, 0, 0, "" } );
	await Task.Delay( 1500 );
	return "uploaded";
}
catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
