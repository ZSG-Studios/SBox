var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }

var near = new GameManager();
var code = near.Offer();
near.Confirm( code );
Check( near.Debits == 1 && near.Profile.Balance == 93 && near.Answers[^1] == (true, DrnStoreRefusal.None), "a buyer at the counter pays once and gets the item" );
near.Confirm( code );
Check( near.Debits == 1 && near.Answers[^1] == (false, DrnStoreRefusal.QuoteExpired), "a resent confirm debits nothing" );

var away = new GameManager();
code = away.Offer();
away.Pawn.X = 500;
away.Confirm( code );
Check( away.Debits == 0 && away.Profile.Balance == 100 && away.Profile.Inventory.Count == 0 && away.Answers[^1] == (false, DrnStoreRefusal.TooFar),
	"a buyer who walked away is refused TooFar and debited nothing" );

var full = new GameManager();
code = full.Offer();
full.Profile.Inventory["goods.bread"] = 10;
full.Confirm( code );
Check( full.Debits == 0 && full.Profile.Balance == 100 && !full.Profile.Inventory.ContainsKey( "goods.apple" ) && full.Answers[^1] == (false, DrnStoreRefusal.Capacity),
	"an inventory that filled up after the review is refused Capacity and debited nothing" );

Console.WriteLine( failures == 0 ? "StoreConfirm passed" : $"StoreConfirm: {failures} failed" );
return failures == 0 ? 0 : 1;
