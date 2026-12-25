// A takes the tool gun, gives one object a red Surface and places a Sign on top of it, each through the tool's own host request.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var me = Player.FindLocalPlayer(); var root = Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" );
if ( root is null ) return "no such object";
var inventory = me.GetComponent<PlayerInventory>(); inventory.SwitchWeapon( inventory.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 900 );
var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
async Task<Component> Pick( string name )
{
	gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { name } ); await Task.Delay( 1500 );
	return me.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == name );
}
var surface = await Pick( "SurfaceTool" );
if ( surface is null ) return "no surface tool";
var settings = surface.GetType().GetMethod( "Settings", bf ).Invoke( surface, null );
settings.GetType().GetProperty( "Tint" ).SetValue( settings, Color.Red );
var text = (string)settings.GetType().GetMethod( "Write" ).Invoke( settings, null );
surface.GetType().GetMethod( "Apply", bf ).Invoke( surface, new object[] { root, text, 0, "" } ); await Task.Delay( 2000 );
var sign = await Pick( "SignTool" );
if ( sign is null ) return "no sign tool";
var design = (string)sign.GetType().GetProperty( "Design", bf ).GetValue( sign );
var box = root.GetBounds(); var top = box.Center.WithZ( box.Maxs.z );
var place = sign.GetType().GetMethods( bf ).First( m => m.Name == "Place" && m.GetParameters().Length == 5 );
place.Invoke( sign, new object[] { root, top, Vector3.Up, me.Controller.EyeAngles.Forward, design } ); await Task.Delay( 2000 );
return "sent";
