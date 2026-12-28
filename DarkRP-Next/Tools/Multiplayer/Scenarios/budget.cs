// Client: ask for a city budget change (sales tax and one funding or wage line), as the City page does.
var lines = new[] { new DarkRPNext.DrnCityBudgetLine( "@TARGET@", "@TARGET@", int.Parse( "@AMOUNT@" ) ) };
var send = typeof( GameManager ).GetMethod( "RequestCityBudgetChange", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public );
send.Invoke( null, new object[] { int.Parse( "@TAX@" ), lines, System.Guid.NewGuid() } );
await Task.Delay( 200 );
return "sent";
