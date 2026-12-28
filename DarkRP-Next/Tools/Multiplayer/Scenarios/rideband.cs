// Client: which seat the driving HUD thinks the player is in ("none" when the driving panel is off).
var type = AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => a.GetType( "DarkRPNext.Client.DrnHudMount" ) ).First( t => t is not null );
var get = typeof( Scene ).GetMethods().First( m => m.Name == "GetSystem" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0 );
var hud = get.MakeGenericMethod( type ).Invoke( Game.ActiveScene, null );
var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
return type.GetProperty( "RideOccupied", flags ).GetValue( hud )?.ToString() ?? "none";
