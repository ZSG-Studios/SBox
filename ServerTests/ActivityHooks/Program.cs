// R-67: a paid fare, a player mechanic's paid repair and a courier delivery each count once for the player who did it.
// Unpaid work, refuels, NPC drivers and a shipment with no pay count nothing. Activities' counting is its own suite's.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	var worker = new Connection();
	var customer = new Connection();
	string Seen() => string.Join( ",", DrnActivitiesHost.Calls.Select( x => (x.Who == worker ? "" : "wrong-player:") + x.Metric ) );
	GameManager Fresh()
	{
		DrnActivitiesHost.Calls.Clear();
		var game = new GameManager();
		game.Businesses.Pay = BusinessResult.Ok;
		return game;
	}

	// Fares
	var game = Fresh();
	game.Fare( new TaxiCall { Driver = worker, Customer = customer } );
	Check( Seen() == "Fare", "a paid fare counts for the driver" );
	game = Fresh();
	game.Businesses.Pay = BusinessResult.NoMoney;
	game.Fare( new TaxiCall { Driver = worker, Customer = customer } );
	Check( Seen() == "", "an unpaid fare does not" );
	game = Fresh();
	game.Fare( new TaxiCall { Driver = null, Customer = customer } );
	Check( Seen() == "", "the NPC taxi counts for nobody" );
	game = Fresh();
	game.OffDuty = true;
	game.Fare( new TaxiCall { Driver = worker, Customer = customer } );
	Check( Seen() == "", "a driver no longer serving gets no count" );

	// Repairs
	game = Fresh();
	var car = new Vehicle();
	game.Repair( worker, customer, car, "repair" );
	Check( Seen() == "Repair" && car.Repaired == 1, "a paid repair counts for the mechanic" );
	game = Fresh();
	car = new Vehicle();
	game.Repair( worker, customer, car, "refuel" );
	Check( Seen() == "" && car.Refuelled == 1, "a refuel does not" );
	game = Fresh();
	game.Businesses.Pay = BusinessResult.NoMoney;
	game.Repair( worker, customer, new Vehicle(), "repair" );
	Check( Seen() == "", "an unpaid repair does not" );

	// Courier: NPC parcels and player-ordered shipments, both through the hand-over request.
	game = Fresh();
	game.Parcel( worker, pay: 40, shipment: false );
	Check( game.HandOver( worker ) == DrnServiceRefusal.None && Seen() == "Delivery", "a parcel delivery counts" );
	game.HandOver( worker );
	Check( Seen() == "Delivery", "once only" );
	game = Fresh();
	game.Parcel( worker, pay: 40, shipment: true );
	Check( game.HandOver( worker ) == DrnServiceRefusal.None && Seen() == "Delivery", "a paid store shipment counts" );
	game = Fresh();
	game.Parcel( worker, pay: 0, shipment: true );
	game.HandOver( worker );
	Check( Seen() == "", "a shipment with no pay does not" );
	game = Fresh();
	game.Businesses.Pay = BusinessResult.NoMoney;
	game.Parcel( worker, pay: 40, shipment: false );
	game.HandOver( worker );
	Check( Seen() == "", "a refused delivery payment does not" );

	foreach ( var shipment in new[] { false, true } )
	{
		game = Fresh();
		game.CourierJob = true;
		game.Parcel( worker, pay: 40, shipment );
		game.HandOver( worker );
		Check( Seen() == "Delivery", "one metric per published parcel" );
	}

	// Nothing is published for a delivery that paid nothing.
	foreach ( var (pay, result, shipment) in new[] { (0, BusinessResult.Ok, true), (40, BusinessResult.NoMoney, false), (40, BusinessResult.NoMoney, true) } )
	{
		game = Fresh();
		game.CourierJob = true;
		game.Businesses.Pay = result;
		game.Parcel( worker, pay, shipment );
		game.HandOver( worker );
		Check( Seen() == "", "an unpaid delivery is neither published nor counted" );
	}

	Console.WriteLine( $"ActivityHooks: {passed} checks passed" );
} );

public record struct SteamId( long Value );
public sealed class Connection { public SteamId SteamId => new( 1 ); }
public struct Vector3 { public float Distance( Vector3 other ) => 0; }
public sealed class Player { public Vector3 WorldPosition; }
public enum DrnServiceRefusal { None, Unavailable, NoSuchJob, NotOnDuty, NoVehicle, TooFar, TooSoon, NothingToDo, NoMoney }
public enum BusinessResult { Ok, NoMoney }
public enum DrnServiceAction { FareEnd, RepairDo }
public enum DrnActivityMetrics { Fare, Repair, Delivery }
public static class DrnActivitiesHost
{
	public static List<(Connection Who, DrnActivityMetrics Metric)> Calls = new();
	public static bool Record( Connection who, DrnActivityMetrics metric ) { Calls.Add( (who, metric) ); return true; }
}
public static class Log { public static void Info( string s ) { } public static void Warning( string s ) { } }
public static class DrnServiceText { public static string Reason( DrnServiceRefusal r ) => r.ToString(); }
public static class DrnServiceRules { public static int? TopUpPrice( int fee, float gauge ) => fee; }
public static class ServicesSettings { public const float WorkRange = 100, HandoverRange = 100; }
namespace DarkRPNext { public static class Services { public static Action<Guid, string, Connection> ShipmentArrived; } }

public sealed class Businesses
{
	public BusinessResult Pay;
	public BusinessResult PayService( string business, Connection performer, Connection customer, int price, Guid receipt ) => Pay;
	public BusinessResult CreditService( string business, Connection performer, int pay, Guid receipt ) => Pay;
	public bool IsOnDuty( Connection who, string business ) => true;
	public int? Fee( string business, string work ) => 30;
}
public sealed class Vehicle
{
	public int Repaired, Refuelled;
	public Vector3 WorldPosition;
	public bool IsValid() => true;
	public void Repair() => Repaired++;
	public void Refuel() => Refuelled++;
}
public sealed class TaxiCall { public Guid Id = Guid.NewGuid(); public Connection Driver, Customer; public string Business = "taxi"; public float Metered; }
public sealed class RepairJob { public Guid Id = Guid.NewGuid(); public Connection Mechanic, Customer; public string Business = "mechanic", Work; public Vehicle Vehicle; public int Quoted = 30; }
public sealed class ServicePostSpec { public string Id = "post"; public Vector3 Position; }
public sealed class ParcelJob
{
	public Guid Id = Guid.NewGuid(), Shipment;
	public Connection Courier;
	public string Business = "courier";
	public ServicePostSpec Recipient = new();
	public int Pay;
	public double Expires = 100, ReadyAt;
}
public sealed class Shipment { public Guid Id; public Vector3 Door; public string Site = "site", Store = "store"; }

public sealed partial class GameManager
{
	partial void ReadCourierMoney( Connection courier, ref long money );
	partial void ParcelDelivered( Connection courier, Guid receipt, long moneyBefore, ref bool published );
	public Businesses Businesses = new();
	public bool OffDuty;
	// As Core does it: a built-in courier's parcel is published, and Activities' observer counts that once.
	public bool CourierJob;
	partial void ParcelDelivered( Connection courier, Guid receipt, long moneyBefore, ref bool published )
	{
		if ( !CourierJob ) return;
		published = true;
		DrnActivitiesHost.Record( courier, DrnActivityMetrics.Delivery );
	}
	private readonly Dictionary<Guid, TaxiCall> taxiCalls = new();
	private readonly Dictionary<Guid, RepairJob> repairJobs = new();
	private readonly Dictionary<Guid, ParcelJob> parcels = new();
	private readonly Dictionary<Guid, Shipment> shipments = new();

	private int CurrentFare( TaxiCall call, double now ) => 25;
	private bool Serving( Connection who, string business ) => !OffDuty;
	private DrnServiceRefusal FromBusiness( BusinessResult r ) => r == BusinessResult.Ok ? DrnServiceRefusal.None : DrnServiceRefusal.NoMoney;
	private Guid ServiceReceipt( string kind, Guid id ) => id;
	private void NotifyService( Connection to, DrnServiceAction action, DrnServiceRefusal result, string text ) { }
	private float Gauge( Vehicle vehicle, string work ) => 0;
	private bool ParcelJobCurrent( ParcelJob parcel ) => true;
	private void SaveShipments() { }

	public void Fare( TaxiCall call ) { taxiCalls[call.Id] = call; ChargeFare( call, 0, out _ ); }
	public void Repair( Connection mechanic, Connection customer, Vehicle car, string work )
	{
		var job = new RepairJob { Mechanic = mechanic, Customer = customer, Vehicle = car, Work = work };
		repairJobs[job.Id] = job;
		RepairDoOnHost( mechanic, new Player(), out _ );
	}
	public void Parcel( Connection courier, int pay, bool shipment )
	{
		var parcel = new ParcelJob { Courier = courier, Pay = pay };
		if ( shipment ) { parcel.Shipment = Guid.NewGuid(); shipments[parcel.Shipment] = new Shipment { Id = parcel.Shipment }; }
		parcels[parcel.Id] = parcel;
	}
	public DrnServiceRefusal HandOver( Connection courier ) => CourierHandOverOnHost( courier, new Player(), 0, out _ );
}
