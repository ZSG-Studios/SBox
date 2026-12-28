var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }
bool Use( Component.IPressable thing, Player by ) => thing.Press( new( by.Controller ) );

// The counter: Use opens that store, and a buyer standing there pays once.
var counter = new GameManager();
var site = counter.Store.Site.SiteKey;
counter.Store.Shelves[0].GameObject.X = 600;
Check( Use( new CounterUse { Site = site }, counter.Pawn ) && GameManager.Opened[^1] == site, "using the counter opens its store" );
counter.Buy( site );
Check( counter.Debits == 1 && counter.Profile.Balance == 93 && counter.Answers[^1] == (true, DrnStoreRefusal.None), "bought at the counter, charged once" );

// A shelf: Use opens the same store, and the buyer may buy beside the shelf, far from the counter.
var shelf = new GameManager();
site = shelf.Store.Site.SiteKey;
shelf.Store.Shelves[0].GameObject.X = 600;
shelf.Pawn.X = 600;
Check( Use( new ShelfUse { Site = site }, shelf.Pawn ) && GameManager.Opened[^1] == site, "using a shelf opens its store" );
shelf.Buy( site );
Check( shelf.Debits == 1 && shelf.Profile.Inventory["goods.apple"] == 1, "bought at the shelf, away from the counter" );
shelf.Pawn.X = 300;
shelf.Buy( site );
Check( shelf.Debits == 1 && shelf.Refused == DrnStoreRefusal.TooFar, "beside neither counter nor shelf, nothing is sold" );
var other = new GameManager();
Check( !Use( new ShelfUse { Site = site }, new Player() ) && !Use( new CounterUse { Site = site, Found = null }, other.Pawn ), "another player's Use, or a shelf without a store, asks nothing" );

// A trade with staff: an on-duty seller offers, the buyer beside them accepts where they stand.
var trade = new GameManager();
site = trade.Store.Site.SiteKey;
trade.Store.Site.Mode = DrnStoreMode.Staffed;
trade.Store.Shelves.Clear();
StoreBusinessStaff.Current = new StoreBusinessStaff { Seller = trade.Staff };
trade.StaffPawn.X = 200;
trade.Pawn.X = 300;
trade.Buy( site );
Check( trade.Debits == 0 && trade.Refused == DrnStoreRefusal.TooFar, "without an offer the buyer is too far from the counter" );
trade.Offer( "Buyer" );
Check( trade.OpenedFor.SequenceEqual( new[] { (trade.Buyer.Id, site) } ) && trade.Told.Contains( "offeredToYou" ), "the offer opens the store screen for the buyer" );
trade.Buy( site );
Check( trade.Debits == 1 && trade.Profile.Balance == 93 && trade.SoldBy == 9, "accepting the trade charges once, sold by that staff member" );
trade.Buy( site );
Check( trade.Debits == 1, "one offer sells one unit" );
StoreBusinessStaff.Current = new StoreBusinessStaff { Seller = trade.Buyer };
var openedBefore = trade.OpenedFor.Count;
trade.Offer( "Buyer" );
Check( trade.OpenedFor.Count == openedBefore, "someone who may not sell can offer nothing" );

Console.WriteLine( failures == 0 ? "StoreThreeWays passed" : $"StoreThreeWays: {failures} failed" );
return failures == 0 ? 0 : 1;
