// Room rentals. Every check states what should happen; all failures are listed before the suite fails.
using System.Text.Json;
using DarkRPNext;

const long Owner = 1, Tenant = 2, Friend = 3, Other = 4, Stranger = 5;
const long Hour = 3600, Day = 24 * Hour;
var count = 0;
var failures = new List<string>();
void Check( bool pass, string label ) { count++; if ( !pass ) failures.Add( label ); }

// ---- rooms and offers
var w = new World();
var t = w.T;
Check( t.CreateRoom( Tenant, "hall", "Attic", new[] { "d1" }, out _ ) == DrnTenancyResult.NotAllowed, "only the owner makes rooms" );
Check( t.CreateRoom( Owner, "hall", "  ", new[] { "d1" }, out _ ) == DrnTenancyResult.Invalid
	&& t.CreateRoom( Owner, "hall", new string( 'x', 33 ), new[] { "d1" }, out _ ) == DrnTenancyResult.Invalid
	&& t.CreateRoom( Owner, "hall", "A\n", null, out _ ) == DrnTenancyResult.Invalid
	&& t.CreateRoom( Owner, "hall", "Attic", new[] { "elsewhere" }, out _ ) == DrnTenancyResult.Invalid, "a room needs a name and doors of the building" );
Check( t.CreateRoom( Owner, "hall", "Attic", new[] { "d1", "d1" }, out var room ) == DrnTenancyResult.Ok && t.Room( room ).Doors.Count == 1, "room made" );
Check( t.CreateRoom( Owner, "hall", "Loft", new[] { "d1" }, out _ ) == DrnTenancyResult.DoorTaken, "one room per door" );
Check( t.Offer( Stranger, room, Tenant, 100, Hour ) == DrnTenancyResult.NotAllowed, "only the owner offers" );
Check( t.Offer( Owner, room, Owner, 100, Hour ) == DrnTenancyResult.Invalid && t.Offer( Owner, room, Tenant, -1, Hour ) == DrnTenancyResult.Invalid
	&& t.Offer( Owner, room, Tenant, DrnTenancy.MaxRent + 1, Hour ) == DrnTenancyResult.Invalid
	&& t.Offer( Owner, room, Tenant, 100, DrnTenancy.MinInterval - 1 ) == DrnTenancyResult.Invalid
	&& t.Offer( Owner, room, Tenant, 100, DrnTenancy.MaxInterval + 1 ) == DrnTenancyResult.Invalid, "offer bounds" );
Check( t.Offer( Owner, room, Tenant, 100, Hour ) == DrnTenancyResult.Ok && w.Money( Tenant ) == 1000, "an offer charges nothing" );

// ---- accept
Check( t.Accept( Other, room, 100, Hour, 0 ) == DrnTenancyResult.NotFound, "only the invited player accepts" );
Check( t.Accept( Tenant, room, 99, Hour, 0 ) == DrnTenancyResult.NotFound && t.Accept( Tenant, room, 100, Day, 0 ) == DrnTenancyResult.NotFound, "only the terms offered" );
w.Down = true;
Check( t.Accept( Tenant, room, 100, Hour, 0 ) == DrnTenancyResult.Unavailable && t.LeaseOf( room ) is null, "bank down: no lease" );
w.Down = false;
w.Set( Tenant, 50 );
Check( t.Accept( Tenant, room, 100, Hour, 0 ) == DrnTenancyResult.CannotPay && t.LeaseOf( room ) is null && w.Money( Tenant ) == 50, "too poor: no lease, no charge" );
w.Set( Tenant, 1000 );
Check( t.Accept( Tenant, room, 100, Hour, 0 ) == DrnTenancyResult.Ok && w.Money( Tenant ) == 900 && w.Money( Owner ) == 1100
	&& t.LeaseOf( room ).PaidUntil == Hour && t.State.Offers.Count == 0, "accepted: first period paid to the owner" );
Check( t.Accept( Tenant, room, 100, Hour, 1 ) == DrnTenancyResult.NotFound && w.Money( Tenant ) == 900, "accepted once" );
Check( t.Offer( Owner, room, Other, 1, Hour ) == DrnTenancyResult.Occupied && t.DeleteRoom( Owner, room ) == DrnTenancyResult.Occupied
	&& t.HasTenants( "hall" ), "a rented room cannot be offered or deleted" );

// ---- charging
Check( t.Tick( Hour - 1 ).Count == 0 && w.Money( Tenant ) == 900, "nothing before the paid time ends" );
var events = t.Tick( Hour );
Check( events.Single() == new DrnTenancy.Event( "paid", room, Tenant, 100 ) && w.Money( Tenant ) == 800 && t.LeaseOf( room ).PaidUntil == 2 * Hour, "charged when due" );
Check( t.Tick( Hour ).Count == 0 && w.Money( Tenant ) == 800, "not charged twice for one period" );

// A restart between the bank paying and the state being saved.
var saved = w.Save();
t.Tick( 2 * Hour );
w.Load( saved ); t = w.T;
t.Tick( 2 * Hour );
Check( w.Money( Tenant ) == 700 && t.LeaseOf( room ).PaidUntil == 3 * Hour, "restart between pay and save: charged once" );

// ---- downtime
events = t.Tick( 100 * Hour );
Check( events.Count == 1 && w.Money( Tenant ) == 600 && t.LeaseOf( room ).PaidUntil == 101 * Hour, "server down for days: one charge, then a full period" );
Check( t.Tick( 100 * Hour ).Count == 0, "no catch-up on the next call" );

// ---- overdue, grace, eviction (one tick may count the whole grace time here; the step limit has its own checks)
t.GraceSeconds = Day; t.MaxGraceStep = Day;
t.Grant( Tenant, room, Friend, DrnRoomRight.Open );
w.Set( Tenant, 0 );
var due = 101 * Hour;
Check( t.Tick( due ).Single().Kind == "overdue" && t.LeaseOf( room ).OverdueSince == due && t.LeaseOf( room ).OverdueSeconds == 0 && t.Rights( Tenant, room ) == DrnRoomRight.All, "unpaid: overdue, still the tenant's" );
Check( t.Tick( due + Day - 1 ).Count == 0 && t.LeaseOf( room ) is not null, "kept through the grace time" );
saved = w.Save(); w.Load( saved ); t = w.T; t.GraceSeconds = Day; t.MaxGraceStep = Day;
Check( t.LeaseOf( room ) is { OverdueSince: var since, OverdueSeconds: Day - 1, LastTried: var tried } && since == due && tried == due + Day - 1, "overdue and the grace used survive a restart" );
w.Set( Tenant, 100 );
Check( t.Tick( due + Day - 1 ).Single().Kind == "paid" && t.LeaseOf( room ) is { OverdueSince: 0, OverdueSeconds: 0, LastTried: 0 }, "paying in the grace time clears it" );
w.Set( Tenant, 0 );
due = t.LeaseOf( room ).PaidUntil;
t.Tick( due );
events = t.Tick( due + Day );
Check( events.Single().Kind == "evicted" && t.LeaseOf( room ) is null && t.Rights( Tenant, room ) == DrnRoomRight.None
	&& t.Rights( Friend, room ) == DrnRoomRight.None && t.Rights( Owner, room ) == DrnRoomRight.All, "evicted after the grace time, guests too" );

// ---- the grace time counts only what was observed
(w, t, room) = World.Rented();
t.GraceSeconds = Hour;
w.Set( Tenant, 0 );
t.Tick( Hour );
var clock = Hour;
for ( var i = 0; i < 5; i++ ) Check( t.Tick( clock += 600 ).Count == 0, "kept while the observed grace runs" );
Check( t.Tick( clock + 599 ).Count == 0 && t.Tick( clock + 600 ).Single().Kind == "evicted", "repeated ticks add up to the grace time exactly" );

// ---- a bank that cannot answer
(w, t, room) = World.Rented();
w.Down = true;
Check( t.Tick( Hour ).Count == 0 && t.LeaseOf( room ).OverdueSince == 0 && t.Tick( Hour + 30 * Day ).Count == 0 && t.LeaseOf( room ) is not null, "bank down: nobody is overdue or evicted" );
(w, t, room) = World.Rented();
w.Set( Tenant, 0 );
t.Tick( Hour );
t.Tick( Hour + 600 );
w.Down = true;
for ( clock = Hour + 1200; clock <= Hour + 2 * Day; clock += 600 ) t.Tick( clock );
Check( t.LeaseOf( room ).OverdueSeconds == 600, "bank down while overdue: nothing counts" );
w.Down = false;
Check( t.Tick( clock ).Count == 0 && t.LeaseOf( room ).OverdueSeconds <= 1200, "bank back after days: still in the grace time" );

// ---- a server that was down
(w, t, room) = World.Rented();
w.Set( Tenant, 0 );
t.Tick( Hour );
saved = w.Save(); w.Load( saved ); t = w.T;
Check( t.Tick( Hour + 7 * Day ).Count == 0 && t.LeaseOf( room ) is not null, "server down for a week while overdue: not evicted on the first tick" );
Check( t.LeaseOf( room ).OverdueSeconds <= t.MaxGraceStep, "and the outage counts for at most one step" );

// ---- the building changes hands
(w, t, room) = World.Rented();
w.Owners["hall"] = -1;
Check( t.Tick( Hour ).Count == 0 && t.LeaseOf( room ) is not null && w.Money( Tenant ) == 900, "owner unknown: nothing dropped or charged" );
w.Owners["hall"] = Other;
Check( t.Tick( 10 ).Single().Kind == "ended" && t.State.Rooms.Count == 0 && w.Money( Tenant ) == 900, "a new owner: the old rooms and leases end, nothing charged" );

// ---- the first charge when the server stops before saving
(w, t, room) = World.Offered();
saved = w.Save();
t.Accept( Tenant, room, 100, Hour, 0 );
w.Load( saved ); t = w.T;
Check( t.Accept( Tenant, room, 100, Hour, 5 ) == DrnTenancyResult.Ok && w.Money( Tenant ) == 900, "accept again after a lost save: charged once" );
(w, t, room) = World.Offered();
saved = w.Save();
t.Accept( Tenant, room, 100, Hour, 0 );
w.Load( saved ); t = w.T;
t.CreateRoom( Owner, "hall", "Loft", new[] { "d2" }, out var loft );
t.Accept( Tenant, room, 100, Hour, 5 );
Check( w.Money( Tenant ) == 900, "lost save, another room made, accept again: charged once" );
(w, t, room) = World.Offered();
t.CreateRoom( Owner, "hall", "Loft", new[] { "d2" }, out loft );
t.Offer( Owner, loft, Other, 100, Hour );
saved = w.Save();
t.Accept( Tenant, room, 100, Hour, 0 );
w.Load( saved ); t = w.T;
t.Accept( Other, loft, 100, Hour, 5 );
Check( t.LeaseOf( loft ) is not null && w.Money( Other ) == 900, "lost save, then another tenant: they pay their own rent" );

// ---- free rooms
(w, t, room) = World.Offered( rent: 0 );
w.Down = true;
Check( t.Accept( Tenant, room, 0, Hour, 0 ) == DrnTenancyResult.Ok && t.Tick( Hour ).Count == 0 && t.LeaseOf( room ).PaidUntil == 2 * Hour, "a free room never asks the bank" );

// ---- leaving and notice
(w, t, room) = World.Rented();
Check( t.EndLease( Stranger, room, 10 ) == DrnTenancyResult.NotAllowed, "a stranger cannot end a lease" );
Check( t.EndLease( Tenant, room, 10 ) == DrnTenancyResult.Ok && t.LeaseOf( room ) is null && w.Money( Tenant ) == 900, "the tenant leaves at once, no refund" );
(w, t, room) = World.Rented();
Check( t.EndLease( Owner, room, 10 ) == DrnTenancyResult.Ok && t.LeaseOf( room ) is { Ending: true } && t.Rights( Tenant, room ) == DrnRoomRight.All, "owner notice: kept until the paid time ends" );
saved = w.Save(); w.Load( saved ); t = w.T;
Check( t.Tick( Hour - 1 ).Count == 0 && t.Tick( Hour ).Single().Kind == "ended" && w.Money( Tenant ) == 900 && t.LeaseOf( room ) is null, "notice survives a restart and is not charged again" );
(w, t, room) = World.Rented();
Check( t.EndLease( Owner, room, Hour ) == DrnTenancyResult.Ok && t.LeaseOf( room ) is null, "notice on an unpaid lease ends it now" );
(w, t, room) = World.Rented();
w.Owners["hall"] = 0;
Check( t.Tick( Hour ).Single().Kind == "ended" && w.Money( Tenant ) == 900, "no owner any more: ended, not charged" );
(w, t, room) = World.Rented();
t.Grant( Tenant, room, Friend, DrnRoomRight.Open );
t.DropBuilding( "hall" );
Check( t.State.Rooms.Count == 0 && t.State.Leases.Count == 0 && t.State.Guests.Count == 0 && t.State.Offers.Count == 0, "a released building keeps nothing" );

// ---- guest rights
(w, t, room) = World.Rented();
Check( t.Rights( Owner, room ) == DrnRoomRight.None && t.Rights( 0, room ) == DrnRoomRight.None, "the owner does not walk into a rented room" );
Check( t.Grant( Owner, room, Friend, DrnRoomRight.Open ) == DrnTenancyResult.NotAllowed && t.Grant( Friend, room, Other, DrnRoomRight.Open ) == DrnTenancyResult.NotAllowed, "only someone who may invite grants" );
Check( t.Grant( Tenant, room, Friend, DrnRoomRight.Open | DrnRoomRight.Invite ) == DrnTenancyResult.Ok && t.Rights( Friend, room ) == (DrnRoomRight.Open | DrnRoomRight.Invite), "tenant grants" );
Check( t.Grant( Friend, room, Other, DrnRoomRight.Lock ) == DrnTenancyResult.NotAllowed && t.Grant( Friend, room, Other, (DrnRoomRight)8 ) == DrnTenancyResult.NotAllowed, "nobody gives more than they hold" );
Check( t.Grant( Friend, room, Tenant, DrnRoomRight.Open ) == DrnTenancyResult.NotAllowed && t.Grant( Friend, room, Friend, DrnRoomRight.None ) == DrnTenancyResult.NotAllowed, "the holder cannot be changed, nor yourself" );
t.Grant( Tenant, room, Other, DrnRoomRight.All );
Check( t.Grant( Friend, room, Other, DrnRoomRight.None ) == DrnTenancyResult.NotAllowed && t.Rights( Other, room ) == DrnRoomRight.All, "a guest cannot remove a stronger guest" );
Check( t.Grant( Tenant, room, Other, DrnRoomRight.None ) == DrnTenancyResult.Ok && t.Rights( Other, room ) == DrnRoomRight.None, "the holder removes a guest" );
for ( long i = 100; t.State.Guests.Count < DrnTenancy.MaxGuests; i++ ) t.Grant( Tenant, room, i, DrnRoomRight.Open );
Check( t.Grant( Tenant, room, 999, DrnRoomRight.Open ) == DrnTenancyResult.Invalid && t.Grant( Tenant, room, Friend, DrnRoomRight.Open ) == DrnTenancyResult.Ok, "guest cap; an existing guest can still be changed" );

// ---- rent limits: at most 100,000 a day, whatever the period
(w, t, room) = World.Offered();
Check( t.Offer( Owner, room, Tenant, 4167, Hour ) == DrnTenancyResult.Invalid && t.Offer( Owner, room, Tenant, 4166, Hour ) == DrnTenancyResult.Ok
	&& t.Offer( Owner, room, Tenant, 100, Hour - 1 ) == DrnTenancyResult.Invalid, "daily rent cap and shortest period" );

// ---- notice while overdue
(w, t, room) = World.Rented();
t.GraceSeconds = 1200;
w.Set( Tenant, 0 );
t.Tick( Hour );
w.Set( Tenant, 1000 );
Check( t.EndLease( Owner, room, Hour + 10 ) == DrnTenancyResult.Ok && t.LeaseOf( room ) is { Ending: true }, "notice does not cut the grace time short" );
Check( t.Tick( Hour + 600 ).Count == 0 && w.Money( Tenant ) == 1000, "nothing more is charged after notice" );
Check( t.Tick( Hour + 1200 ).Single().Kind == "evicted" && w.Money( Tenant ) == 1000, "out when the grace time is used up" );

// ---- grace used up is won back only by paying on time
(w, t, room) = World.Rented();
t.GraceSeconds = 3000;
w.Set( Tenant, 0 );
t.Tick( Hour ); t.Tick( Hour + 600 );
w.Set( Tenant, 1000 );
Check( t.Tick( Hour + 700 ).Single().Kind == "paid" && t.LeaseOf( room ) is { OverdueSince: 0, OverdueSeconds: 600 }, "paying late keeps the grace already used" );
var nextDue = t.LeaseOf( room ).PaidUntil;
Check( t.Tick( nextDue ).Single().Kind == "paid" && t.LeaseOf( room ).OverdueSeconds == 0, "paying on time wins it back" );
(w, t, room) = World.Rented();
t.GraceSeconds = 1800;
w.Set( Tenant, 0 );
t.Tick( Hour ); t.Tick( Hour + 600 ); t.Tick( Hour + 1200 );
w.Set( Tenant, 1000 );
t.Tick( Hour + 1800 );
Check( t.LeaseOf( room ) is { OverdueSeconds: 1200 }, "a late payer keeps at least one step of grace" );

// ---- a removed guest takes the guests they added with them
(w, t, room) = World.Rented();
t.Grant( Tenant, room, Friend, DrnRoomRight.Open | DrnRoomRight.Invite );
t.Grant( Friend, room, Other, DrnRoomRight.Open );
t.Grant( Tenant, room, Stranger, DrnRoomRight.Open );
saved = w.Save(); w.Load( saved ); t = w.T;
Check( t.Grant( Tenant, room, Friend, DrnRoomRight.None ) == DrnTenancyResult.Ok && t.Rights( Friend, room ) == DrnRoomRight.None
	&& t.Rights( Other, room ) == DrnRoomRight.None && t.Rights( Stranger, room ) == DrnRoomRight.Open, "removed with their own guests, others stay, after a restart too" );

// ---- a sold building's rooms are gone at once
(w, t, room) = World.Rented();
w.Owners["hall"] = Other;
Check( t.Room( room ) is null && t.RoomOfDoor( "d1" ) is null && t.Rights( Tenant, room ) == DrnRoomRight.None, "gone before the next tick" );

// ---- the way in, the doors on the way, and a first payment that is not saved yet
(w, t, room) = World.Rented();
Check( t.LetTo( Tenant, "hall" ) && !t.LetTo( 3, "hall" ), "a tenant, and no stranger, passes the doors that are in no room" );
t.Grant( Tenant, room, 3, DrnRoomRight.Open );
Check( t.LetTo( 3, "hall" ), "so does the tenant's guest" );
t.EndLease( Tenant, room, 10 );
Check( !t.LetTo( Tenant, "hall" ) && !t.LetTo( 3, "hall" ), "and neither after the lease" );

w = new World(); t = w.T; t.EntranceOf = _ => "d1";
Check( t.CreateRoom( 1, "hall", "Front", new[] { "d1" }, out _ ) == DrnTenancyResult.Invalid, "no room takes the entrance" );
Check( t.CreateRoom( 1, "hall", "Back", new[] { "d2" }, out _ ) == DrnTenancyResult.Ok, "another door can be a room" );

(w, t, room) = World.Offered();
t.Persist = () => false;
Check( t.Accept( 2, room, 100, Hour, 0 ) == DrnTenancyResult.Unavailable && w.Money( 2 ) == 1000, "nothing is charged when the acceptance cannot be saved" );

(w, t, room) = World.Offered();
string onDisk = null;
t.Persist = () => { onDisk = w.Save(); return true; };
Check( t.Accept( 2, room, 100, Hour, 0 ) == DrnTenancyResult.Ok && w.Money( 2 ) == 900, "rented" );
w.Load( onDisk ); t = w.T; // the save after the charge failed: the file still holds the accepted offer
Check( t.Offer( 1, room, 3, 500, Hour ) == DrnTenancyResult.Occupied, "the owner cannot replace an accepted offer" );
Check( t.DeleteRoom( 1, room ) == DrnTenancyResult.Occupied && t.HasTenants( "hall" ), "or delete the room, or release the building" );
t.Tick( 5 );
Check( t.LeaseOf( room )?.TenantId == 2 && w.Money( 2 ) == 900 && w.Money( 1 ) == 1100, "the paid lease comes back, charged once" );

(w, t, room) = World.Offered();
w.Down = true;
Check( t.Accept( 2, room, 100, Hour, 0 ) == DrnTenancyResult.Unavailable && t.LeaseOf( room ) is null, "no answer from the bank" );
w.Down = false; w.Set( 2, 0 ); t.Tick( 5 );
Check( t.LeaseOf( room ) is null && t.Offer( 1, room, 3, 500, Hour ) == DrnTenancyResult.Ok, "refused later: the offer is the owner's again" );

(w, t, room) = World.Offered();
w.Set( 2, 0 );
var saves = 0;
t.Persist = () => ++saves == 1;
Check( t.Accept( 2, room, 100, Hour, 0 ) == DrnTenancyResult.Unavailable && t.HasTenants( "hall" ), "a refusal that cannot be saved is not reported as final" );

// ---- the saved state
(w, t, room) = World.Rented();
t.Grant( Tenant, room, Friend, DrnRoomRight.Open | DrnRoomRight.Lock );
t.CreateRoom( Owner, "hall", "Loft", new[] { "d2" }, out loft );
t.Offer( Owner, loft, Other, 250, Day );
var lease = t.LeaseOf( room );
lease.OverdueSince = 7; lease.OverdueSeconds = 8; lease.LastTried = 9; lease.Ending = true;
var json = w.Save();
w.Load( json ); t = w.T;
lease = t.LeaseOf( room );
Check( w.Save() == json, "state round-trips unchanged" );
Check( lease is { TenantId: Tenant, Rent: 100, IntervalSeconds: Hour, PaidUntil: Hour, OverdueSince: 7, OverdueSeconds: 8, LastTried: 9, Ending: true }
	&& t.RoomOfDoor( "d1" ) is { Owner: Owner } r && r.Id == room && t.Rights( Friend, room ) == (DrnRoomRight.Open | DrnRoomRight.Lock)
	&& t.State.Offers.Single() is { TenantId: Other, Rent: 250, IntervalSeconds: Day } && t.State.NextId > 2, "and keeps every field" );

foreach ( var f in failures ) Console.WriteLine( "FAIL " + f );
Console.WriteLine( $"Tenancy: {count - failures.Count} of {count} checks passed" );
return failures.Count == 0 ? 0 : 1;

sealed class World
{
	public readonly Dictionary<string, long> Owners = new() { ["hall"] = 1 };
	private readonly Dictionary<long, int> money = new();
	// Outlives a restart, as the journal does.
	private readonly HashSet<string> paid = new();
	public bool Down;
	public DrnTenancy T;

	public World() => T = Make( new() );
	private DrnTenancy Make( DrnTenancyState state ) => new( state, b => Owners.GetValueOrDefault( b ), b => new[] { "d1", "d2" }, Charge );
	public int Money( long id ) => money.GetValueOrDefault( id, 1000 );
	public void Set( long id, int amount ) => money[id] = amount;
	private DrnCharge Charge( long payer, long payee, int amount, string key )
	{
		if ( Down ) return DrnCharge.Unavailable;
		if ( paid.Contains( key ) ) return DrnCharge.Paid;
		if ( Money( payer ) < amount ) return DrnCharge.Insufficient;
		Set( payer, Money( payer ) - amount );
		Set( payee, Money( payee ) + amount );
		paid.Add( key );
		return DrnCharge.Paid;
	}
	public string Save() => JsonSerializer.Serialize( T.State );
	public void Load( string json ) => T = Make( JsonSerializer.Deserialize<DrnTenancyState>( json ) );

	public static (World, DrnTenancy, string) Offered( int rent = 100 )
	{
		var w = new World();
		w.T.CreateRoom( 1, "hall", "Attic", new[] { "d1" }, out var room );
		w.T.Offer( 1, room, 2, rent, 3600 );
		return (w, w.T, room);
	}
	public static (World, DrnTenancy, string) Rented()
	{
		var (w, t, room) = Offered();
		t.Accept( 2, room, 100, 3600, 0 );
		return (w, t, room);
	}
}
