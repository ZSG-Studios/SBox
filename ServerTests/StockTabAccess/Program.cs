var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }

var game = new GameManager();
Connection owner = new(), clerk = new();
Businesses.Allowed.Add( (owner, DrnBusinessPermission.Stock) );
Businesses.Allowed.Add( (owner, DrnBusinessPermission.Prices) );
Businesses.Allowed.Add( (clerk, DrnBusinessPermission.Sell) );

// Server: nobody here is on duty.
game.List( owner );
Check( game.Listed && game.Answer == DrnStoreRefusal.None, "server: the owner off duty reads the stock" );
game.Change( owner, "restock" );
Check( game.Changed && game.Answer == DrnStoreRefusal.None, "server: and restocks" );
game.Change( owner, "price" );
Check( game.Changed && game.Answer == DrnStoreRefusal.None, "server: and sets a price" );
game.List( clerk );
Check( !game.Listed && game.Answer == DrnStoreRefusal.NoPermission, "server: a clerk who only sells is refused the stock" );
game.Change( clerk, "restock" );
Check( !game.Changed && game.Answer == DrnStoreRefusal.NoPermission, "server: and cannot restock" );

// The editor stand-in answers the same way.
GameManager.DevBusinessState = (true, false, false, 25);
Check( game.Dev() == DrnStoreRefusal.None, "editor: the owner off duty reads the stock" );
GameManager.DevBusinessState = (false, true, true, 25);
Check( game.Dev() == DrnStoreRefusal.NoPermission, "editor: the test clerk, even on duty, is refused" );
GameManager.DevBusinessState = (false, false, false, 25);
Check( game.Dev() == DrnStoreRefusal.NoPermission, "editor: a stranger is refused" );

Console.WriteLine( failures == 0 ? "StockTabAccess passed" : $"StockTabAccess: {failures} failed" );
return failures == 0 ? 0 : 1;
