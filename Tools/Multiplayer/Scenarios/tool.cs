// The player takes the tool gun and asks for a tool by class name. Says which tool ends up in their hands.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var me = Player.FindLocalPlayer(); var inventory = me.GetComponent<PlayerInventory>();
inventory.SwitchWeapon( inventory.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 900 );
var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { "@TOOL@" } ); await Task.Delay( 1500 );
var active = me.GameObject.GetComponentsInChildren<Component>( false ).Where( c => c.Enabled && c.GetType().BaseType is { } b && b.Name.EndsWith( "ToolMode" ) ).Select( c => c.GetType().Name );
return "active: " + string.Join( ",", active );
