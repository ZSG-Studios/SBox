// Mechanic, courier and taxi jobs. NPC placement, vans, shipments and the real business money (Business suite)
// are not covered.
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var count = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }
	const DrnServiceRefusal Ok = DrnServiceRefusal.None;

	var game = new GameManager();
	Connection customer = game.Join( 1, "Cust" ), mech = game.Join( 2, "Mech" ), other = game.Join( 3, "Other" ), courier = game.Join( 4, "Cory" );
	var garage = game.Post( DrnServicePostKind.Mechanic, "garage", "g1", 0 );
	var depot = game.Post( DrnServicePostKind.Dispatcher, "cour", "d1", 0 );
	Businesses.Types["garage"] = "service.mechanic";
	Businesses.Types["cour"] = "service.courier";
	Businesses.Fees["repair"] = 200;
	Businesses.Fees["refuel"] = 100;
	var car = new DrnVehicleCondition { Condition = 50, Fuel = 100 };
	game.Car = car;
	var here = new Player();
	var away = new Player { WorldPosition = new( 100000, 0, 0 ) };

	// ---- mechanic with staff on duty ----
	Businesses.Staff = DrnBusinessStaffing.Staff;
	Businesses.Duty.Add( (mech, "garage") );
	Check( game.Request( customer, away, "repair", 0 ) == DrnServiceRefusal.TooFar, "only at the garage" );
	Check( game.Request( customer, here, "refuel", 0 ) == DrnServiceRefusal.NothingToDo, "a full tank costs nothing and opens no job" );
	Check( game.Request( customer, here, "repair", 0 ) == Ok && Businesses.Paid.Count == 0, "a request opens a job and takes no money" );
	var job = game.OpenRepair;
	Check( game.Request( customer, here, "repair", 0 ) == DrnServiceRefusal.AlreadyActive, "one request per customer" );
	Check( game.Accept( customer, job ) == DrnServiceRefusal.OwnJob && game.Accept( other, job ) == DrnServiceRefusal.NotOnDuty, "not your own, and on duty only" );
	Check( game.Accept( mech, job ) == Ok && game.Accept( other, job ) == DrnServiceRefusal.Taken, "one mechanic takes it" );
	Check( game.Do( mech, away ) == DrnServiceRefusal.TooFar && Businesses.Paid.Count == 0, "work needs the car beside you" );
	var quoted = DrnServiceRules.TopUpPrice( 200, 50 )!.Value;
	Businesses.Fees["repair"] = 100000;
	Check( game.Do( mech, here ) == Ok && Businesses.Paid.Single() == (customer, quoted) && car.Condition == 100, "never more than the customer agreed to" );
	Check( game.Do( mech, here ) == DrnServiceRefusal.NoSuchJob && Businesses.Paid.Count == 1, "paid once" );
	Businesses.Fees["repair"] = 200;
	car.Condition = 50;
	Businesses.PayResult = DrnBusinessRefusal.NotEnoughMoney;
	game.Request( customer, here, "repair", 0 ); game.Accept( mech, game.OpenRepair );
	Check( game.Do( mech, here ) == DrnServiceRefusal.NotEnoughMoney && car.Condition == 50 && !game.HasRepairs, "no money, no repair, job closed" );
	Businesses.PayResult = DrnBusinessRefusal.Unavailable;
	game.Request( customer, here, "repair", 0 ); game.Accept( mech, game.OpenRepair );
	Check( game.Do( mech, here ) == DrnServiceRefusal.Unavailable && game.HasRepairs, "an unreachable ledger keeps the job" );
	Businesses.PayResult = DrnBusinessRefusal.None;
	Check( game.CancelRepair( mech ) == Ok && game.HasRepairs && game.Accept( mech, game.OpenRepair ) == Ok, "a mechanic who drops it reopens it" );
	Check( game.CancelRepair( customer ) == Ok && !game.HasRepairs && game.CancelRepair( customer ) == DrnServiceRefusal.NoSuchJob, "the customer withdraws it" );
	game.Request( customer, here, "repair", 0 );
	game.Expire( 100000 );
	Check( !game.HasRepairs, "an unanswered request lapses" );

	// ---- NPC mechanic ----
	Businesses.Staff = DrnBusinessStaffing.Npc;
	Businesses.Duty.Clear();
	Businesses.Fees["repair"] = 100000;
	Businesses.BaseFee = 200;
	Businesses.Paid.Clear();
	Check( game.Request( customer, here, "repair", 0 ) == Ok && Businesses.Paid.Single() == (customer, quoted) && car.Condition == 100 && !game.HasRepairs,
		"with nobody on duty the NPC repairs at once at the base fee, not the owner's" );
	car.Condition = 50;
	Businesses.NpcFallback = false;
	Check( game.Request( customer, here, "repair", 0 ) == DrnServiceRefusal.NoStaff && car.Condition == 50, "a type without an NPC fallback says there is no staff" );
	Businesses.NpcFallback = true;

	// ---- courier ----
	Businesses.Paid.Clear();
	Check( game.Take( courier, here, 0 ) == DrnServiceRefusal.NotOnDuty, "on duty only" );
	Businesses.Duty.Add( (courier, "cour") );
	Check( game.Take( courier, away, 0 ) == DrnServiceRefusal.TooFar, "at the depot" );
	Check( game.Take( courier, here, 0 ) == DrnServiceRefusal.NoRecipients, "no door to deliver to" );
	var door = game.Post( DrnServicePostKind.Recipient, "cour", "r1", 3000 );
	Check( game.Take( courier, here, 0 ) == Ok && game.Take( courier, here, 0 ) == DrnServiceRefusal.AlreadyActive, "one parcel at a time" );
	var there = new Player { WorldPosition = door.Position };
	var wrong = game.Post( DrnServicePostKind.Recipient, "cour", "r2", 3000 );
	Check( game.Deliver( courier, there, wrong, 500 ) == DrnServiceRefusal.NoSuchJob, "only the addressed door" );
	Check( game.Deliver( courier, here, door, 500 ) == DrnServiceRefusal.TooFar, "at the door" );
	Check( game.Deliver( courier, there, door, 0 ) == DrnServiceRefusal.TooSoon && Businesses.Credited.Count == 0, "faster than a courier can travel is refused" );
	Check( game.Deliver( courier, there, door, 500 ) == Ok && Businesses.Credited.Count == 1 && Businesses.Credited[0] > 0, "delivered and paid" );
	Check( game.Deliver( courier, there, door, 501 ) == DrnServiceRefusal.NoSuchJob && Businesses.Credited.Count == 1, "paid once" );
	game.Take( courier, here, 0 );
	Check( game.CancelParcel( courier ) == Ok && game.CancelParcel( courier ) == DrnServiceRefusal.NoSuchJob, "cancel" );
	game.Take( courier, here, 0 );
	Businesses.Duty.Remove( (courier, "cour") );
	game.Expire( 1 );
	Check( !game.HasParcels, "going off duty returns the parcel" );
	Businesses.Duty.Add( (courier, "cour") );
	game.Take( courier, here, 0 );
	game.Expire( 100000 );
	Check( !game.HasParcels, "a late parcel goes back" );

	TaxiChecks.Run( game, Check );

	Console.WriteLine( $"ServiceJobs passed {count} checks" );
} );

// Stand-ins.
public sealed class Connection
{
	public static List<Connection> All = new();
	public Guid Id = Guid.NewGuid();
	public (long Value, int Unused) SteamId;
	public string DisplayName;
	public bool IsActive = true;
}
public sealed class Player { public Vector3 WorldPosition; }

namespace DarkRPNext
{
	public static class Businesses
	{
		public static readonly Dictionary<string, string> Types = new();
		public static readonly Dictionary<string, int> Fees = new();
		public static readonly HashSet<(Connection, string)> Duty = new();
		public static readonly List<(Connection, int)> Paid = new();
		public static readonly List<int> Credited = new();
		public static readonly List<(string, Connection, Connection, int)> PaidTo = new();
		public static IEnumerable<string> OfType( string type ) => Types.Where( x => x.Value == type ).Select( x => x.Key );
		public static DrnBusinessStaffing Staff;
		public static DrnBusinessRefusal PayResult;
		public static bool NpcFallback = true, LedgerReady = true;
		public static int BaseFee;
		internal static BusinessDouble Get( string id ) => Types.TryGetValue( id, out var t ) ? new( t ) : null;
		public static int? Fee( string id, string work ) => Fees.TryGetValue( work, out var fee ) ? fee : null;
		public static DrnBusinessStaffing Staffing( string id ) => Staff;
		internal static TypeDouble TypeOf( string id ) => new( NpcFallback );
		public static bool IsOnDuty( Connection c, string id ) => Duty.Contains( (c, id) );
		public static bool Can( Connection c, string id, DrnBusinessPermission p ) => true;
		public static DrnBusinessRefusal PayService( string id, Connection worker, Connection customer, int price, Guid receipt )
		{
			if ( PayResult == DrnBusinessRefusal.None ) { Paid.Add( (customer, price) ); PaidTo.Add( (id, worker, customer, price) ); }
			return PayResult;
		}
		public static DrnBusinessRefusal CreditService( string id, Connection worker, int pay, Guid receipt ) { Credited.Add( pay ); return PayResult; }
	}
	internal sealed record BusinessDouble( string Type ) { public bool Open => true; }
	internal sealed record FeeDouble( int Fee );
	internal sealed record TypeDouble( bool NpcFallback ) { public FeeDouble Service( string work ) => new( Businesses.BaseFee ); }
	internal static class BusinessPayouts { public static Guid Receipt( string key ) => Guid.NewGuid(); }
	internal static class DrnActivitiesHost { public static void Record( Connection c, string metric ) { } }
	internal static class DrnActivityMetrics { public const string Repair = "repair", Delivery = "delivery", Fare = "fare"; }
}

public sealed partial class GameManager
{
	partial void ReadCourierMoney( Connection courier, ref long money );
	partial void ParcelDelivered( Connection courier, Guid receipt, long moneyBefore, ref bool published );
	private const string MechanicType = "service.mechanic", CourierType = "service.courier", TaxiType = "service.taxi";
	private readonly ServicesConfig servicesConfig = new();
	private ServicesPolicy ServicesSettings => servicesConfig.Current;
	private readonly List<ServicePostSpec> servicePosts = new();
	private readonly Dictionary<Guid, RepairJob> repairJobs = new();
	private readonly Dictionary<Guid, Parcel> parcels = new();
	private readonly Dictionary<Guid, object> shipments = new();
	private readonly Dictionary<Guid, object> sessions = new();
	private readonly ProfileDouble profiles = new();
	private sealed class ProfileDouble { public object Get( Guid id ) => null; }
	private string SessionJobId( object profile, object session ) => "";
	private static string BusinessRoleJob( string business, long account ) => "";
	private bool TakeShipment( Connection c, ServicePostSpec depot, double now, out string detail ) { detail = ""; return false; }
	private void PushServices( Connection c, bool force ) { }
	private void NotifyService( Connection c, DrnServiceAction action, DrnServiceRefusal refusal, string text ) { }
	public DrnVehicleCondition Car;
	private DrnVehicleCondition CustomerVehicle( Connection c, Player pawn, Vector3 at ) => Car;
	private static string VehicleName( DrnVehicleCondition v ) => "Car";

	public Connection Join( long account, string name ) { var c = new Connection { SteamId = (account, 0), DisplayName = name }; Connection.All.Add( c ); return c; }
	internal ServicePostSpec Post( DrnServicePostKind kind, string business, string id, float x )
	{
		var post = new ServicePostSpec( id, kind, business, "Door", "", new Vector3( x, 0, 0 ), 0 );
		servicePosts.Add( post );
		return post;
	}
	public DrnServiceRefusal Request( Connection c, Player p, string work, double now ) => RepairRequestOnHost( c, p, "", work, now, out _ );
	public DrnServiceRefusal Accept( Connection c, Guid job ) => RepairAcceptOnHost( c, job );
	public DrnServiceRefusal Do( Connection c, Player p ) => RepairDoOnHost( c, p, out _ );
	public DrnServiceRefusal CancelRepair( Connection c ) => RepairCancelOnHost( c );
	public Guid OpenRepair => repairJobs.Keys.Single();
	public bool HasRepairs => repairJobs.Count > 0;
	public bool HasParcels => parcels.Count > 0;
	public DrnServiceRefusal Take( Connection c, Player p, double now ) => CourierTakeOnHost( c, p, "", null, now, out _ );
	internal DrnServiceRefusal Deliver( Connection c, Player p, ServicePostSpec at, double now ) => CourierDeliverOnHost( c, p, at, now, out _ );
	public DrnServiceRefusal CancelParcel( Connection c ) => CourierCancelOnHost( c );
	public void Expire( double now ) => ExpireServiceJobs( now );
}
