// The player asks the stock context menu's host call @CALL@ for one object, as the menu would. Used on someone else's things.
var root = Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" );
if ( root is null ) return "no such object";
var manager = AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => a.GetType( "GameManager" ) ).First( t => t is not null );
var call = manager.GetMethod( "@CALL@", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public );
object[] args = "@CALL@" == "SetCollisions" ? new object[] { root, false, true } : new object[] { root };
call.Invoke( null, args );
await Task.Delay( 1500 );
return "@CALL@ sent";
