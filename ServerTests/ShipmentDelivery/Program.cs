using DarkRPNext;

// U4-09: a store's wholesale stock is charged, travels as a shipment and is on the shelves only once a courier delivers it
// or the store's own staff collect it at the depot.
var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

var owner = new Connection( 1 );
var courier = new Connection( 2 );
var clerk = new Connection( 3 );
var manager = new GameManager();
manager.Businesses.Duty.Add( (2, "drn.courier") );
manager.Businesses.Duty.Add( (3, GameManager.Store) );
manager.Start( "harbor" );
var fee = DarkRPNext.Services.ShippingFee( 5 ) ?? 0;

// ---- delivered by the courier company
var funds = manager.Businesses.Funds;
Check( fee > 0 && manager.Restock( owner, 5 ) == DrnStoreRefusal.None, "restock accepted" );
Check( funds - manager.Businesses.Funds == 15 + fee, "the business pays wholesale plus the shipping fee" );
Check( manager.Units == 0 && manager.OnOrder == 5, "the units are on the way, not on the shelf" );
Check( manager.Take( clerk, GameManager.Depot ) == DrnServiceRefusal.NotOnDuty, "only a courier on duty takes it as a courier" );
Check( manager.Take( courier, GameManager.Door ) == DrnServiceRefusal.TooFar, "it is taken at the depot" );
Check( manager.Take( courier, GameManager.Depot ) == DrnServiceRefusal.None, "the courier takes it" );
Check( manager.HandOver( courier, GameManager.Door ) == DrnServiceRefusal.TooSoon, "no instant delivery" );
RealTime.NowDouble += 60;
Check( manager.HandOver( courier, GameManager.Depot ) == DrnServiceRefusal.TooFar && manager.Units == 0, "it is handed over at the store's door" );
Check( manager.HandOver( courier, GameManager.Door ) == DrnServiceRefusal.None, "delivered" );
Check( manager.Units == 5 && manager.OnOrder == 0, "the shelf has the units and nothing is on order" );
Check( manager.Businesses.Paid.Count == 1 && manager.Businesses.Paid.Values.Single() == fee, "the courier company is paid the fee once" );

// ---- collected at the depot by the store's staff
funds = manager.Businesses.Funds;
Check( manager.Restock( owner, 4 ) == DrnStoreRefusal.None && manager.Units == 5 && manager.OnOrder == 4, "a second order is on the way" );
Check( manager.Collect( courier, GameManager.Depot ) == DrnServiceRefusal.NoSuchJob, "someone else's staff cannot collect it" );
Check( manager.Collect( clerk, GameManager.Door ) == DrnServiceRefusal.TooFar, "it is collected at the depot" );
Check( manager.Collect( clerk, GameManager.Depot ) == DrnServiceRefusal.None, "the store's staff collect it" );
RealTime.NowDouble += 60;
Check( manager.HandOver( clerk, GameManager.Door ) == DrnServiceRefusal.None, "carried to the door" );
Check( manager.Units == 9 && manager.OnOrder == 0, "the shelf has the collected units" );
Check( manager.Businesses.Paid.Count == 1, "staff are not paid a courier fee" );
Check( manager.HandOver( clerk, GameManager.Door ) == DrnServiceRefusal.NoSuchJob && manager.Units == 9, "a second hand-over stocks nothing" );

// ---- the stock book keeps it
var book = new StoreStock( GameManager.Site );
Check( book.Load( out _ ) && book.Units( "drn.apple" ) == 9 && book.OnOrder( "drn.apple" ) == 0, "reloaded stock matches" );

// ---- a business that cannot pay orders nothing
manager.Businesses.Funds = 0;
Check( manager.Restock( owner, 5 ) == DrnStoreRefusal.BusinessFunds && manager.OnOrder == 0
	&& DarkRPNext.Services.PendingShipments( GameManager.Store ) == 0, "no money, no shipment" );

Console.WriteLine( failures == 0 ? "ShipmentDelivery passed" : $"ShipmentDelivery: {failures} failed" );
return failures;
