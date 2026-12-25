// Opens the M menu on City's Map tab, as a player's clicks would. rp_dev_city does the same but only in the editor dev session.
var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
// A rejoin loads the game assembly again: take the one the scene is running.
var game = Game.ActiveScene.GetAllComponents<Player>().First().GetType().Assembly;
Type Named( string name ) => game.GetTypes().First( t => t.Name == name );
Named( "DrnCityPage" ).GetField( "pendingTab", flags ).SetValue( null, "map" );
var shown = (bool)Named( "DrnMenu" ).GetMethods( flags ).First( m => m.Name == "ShowPage" ).Invoke( null, new object[] { "city" } );
// The page takes the tab on its next tick, then asks the host for the places.
await Task.Delay( 4000 );
return shown ? "City map open" : "the menu could not open";
