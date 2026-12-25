// The player takes the tool gun, picks the Remover and asks it to remove one object by name. Used on someone else's things.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var me = Player.FindLocalPlayer(); var root = Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" );
if ( root is null ) return "no such object";
var inventory = me.GetComponent<PlayerInventory>(); inventory.SwitchWeapon( inventory.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 900 );
var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { "RemoverTool" } ); await Task.Delay( 900 );
var tool = me.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == "RemoverTool" );
if ( tool is null ) return "no remover";
tool.GetType().GetMethod( "Remove", bf ).Invoke( tool, new object[] { root } ); await Task.Delay( 1500 );
return "remover sent";
