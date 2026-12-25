// The player takes the tool gun, picks the Colour tool and paints one object by name, as a left click on it would ask the host.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var me = Player.FindLocalPlayer(); var root = Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" );
if ( root is null ) return "no such object";
var inventory = me.GetComponent<PlayerInventory>(); inventory.SwitchWeapon( inventory.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 900 );
var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { "ColourTool" } ); await Task.Delay( 900 );
var tool = me.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == "ColourTool" );
if ( tool is null ) return "no colour tool";
var method = tool.GetType().GetMethod( "SetColour", bf );
method.Invoke( tool, new object[] { root, Color.@COLOUR@, System.Enum.Parse( method.GetParameters()[2].ParameterType, "Primary" ) } ); await Task.Delay( 1500 );
return "paint sent";
