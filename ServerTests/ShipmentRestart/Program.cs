using DarkRPNext;

// A store shipment waits across a server restart: it is read back, handed over once, pays once and leaves the file empty.
var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

var arrived = new List<Guid>();
DarkRPNext.Services.ShipmentArrived = ( id, _, _ ) => arrived.Add( id );
var door = new Vector3( 500, 0, 0 );
var shipment = Guid.NewGuid();
var courier = new Connection( 7 );

var before = new GameManager();
before.Start( "harbor" );
GameManager.Current = before;
Check( DarkRPNext.Services.PostShipment( shipment, "drn.food", "site-1", "Corner Store", door, "12 × water, 4 × bread" ), "posted" );
Check( !DarkRPNext.Services.PostShipment( shipment, "drn.food", "site-1", "Corner Store", door, "1 × water" ), "the same id is not posted twice" );
Check( before.Take( courier ), "a courier takes it, and the server stops before the hand-over" );

// A new server: only the data folder is left.
var after = new GameManager();
after.Start( "harbor" );
GameManager.Current = after;
Check( DarkRPNext.Services.PendingShipments( "drn.food" ) == 1, "still waiting after the restart" );
Check( after.HandOver( courier, door ) == DrnServiceRefusal.NoSuchJob && arrived.Count == 0, "the parcel held before the restart is gone" );
Check( after.Take( courier ), "it can be taken again" );
Check( after.HandOver( courier, door ) == DrnServiceRefusal.None, "handed over" );
Check( arrived.Count == 1 && arrived[0] == shipment, "the store's stock arrives once" );
Check( after.Credits.Count == 1 && after.Credits.Values.Single() > 0, "the courier is paid once" );
Check( after.HandOver( courier, door ) == DrnServiceRefusal.NoSuchJob && arrived.Count == 1 && after.Credits.Count == 1, "a second hand-over does nothing" );

var third = new GameManager();
third.Start( "harbor" );
GameManager.Current = third;
Check( DarkRPNext.Services.PendingShipments( "drn.food" ) == 0 && !third.Take( courier ), "delivered is saved: nothing comes back" );

Console.WriteLine( failures == 0 ? "ShipmentRestart passed" : $"ShipmentRestart: {failures} failed" );
return failures;
