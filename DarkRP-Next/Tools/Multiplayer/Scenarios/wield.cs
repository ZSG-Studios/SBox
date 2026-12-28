// The local player takes out the tool gun (clients only).
var me = Player.FindLocalPlayer(); var inventory = me.GetComponent<PlayerInventory>();
var gun = inventory.Weapons.FirstOrDefault( w => w.GameObject.Name == "toolgun" );
if ( gun is null ) return "no tool gun";
inventory.SwitchWeapon( gun ); await Task.Delay( 900 );
return "tool gun out";
