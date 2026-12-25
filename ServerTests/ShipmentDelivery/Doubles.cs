global using Sandbox;
using DarkRPNext;

public readonly struct Vector3
{
	public readonly float x, y, z;
	public Vector3( float x, float y, float z ) { this.x = x; this.y = y; this.z = z; }
	public bool IsFinite => float.IsFinite( x ) && float.IsFinite( y ) && float.IsFinite( z );
	public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) );
}
namespace Sandbox
{
	public static class FileSystem { public static Mem Data { get; } = new(); }
	public static class Log
	{
		public static readonly List<string> Lines = new();
		public static void Info( object m ) => Lines.Add( "info " + m );
		public static void Warning( object m ) => Lines.Add( "warn " + m );
		public static void Error( object m ) => Lines.Add( "error " + m );
	}
	public class Mem : DrnStandins.TextFiles
	{
		// Reading a file that is not there throws here.
		public override string ReadAllText( string p ) => Files[p];
	}
}

public readonly record struct SteamId( long Value );
public sealed class Connection
{
	public Connection( long id ) => SteamId = new SteamId( id );
	public SteamId SteamId { get; }
}
public sealed class Player { public Vector3 WorldPosition; }
public static class Networking { public static bool IsHost => true; }
public static class RealTime { public static double NowDouble = 1000; }
public enum DrnActivityMetrics { Delivery }
public static class DrnActivitiesHost { public static void Record( Connection who, DrnActivityMetrics what ) { } }
public static class ShopStartup { public static object Get( object scene ) => scene; }

public sealed class StoreSite
{
	public string BusinessId, DisplayTitle, SiteKey;
	public Vector3 WorldPosition;
}
public sealed record StoreSpec( string Id, DrnStoreKind Kind );
public sealed record StoreProduct( string Name, int Base );
public interface IStoreStaffBusiness { bool PayWholesale( string business, Connection who, int amount, Guid receipt ); }

public sealed class Ledger : IStoreStaffBusiness
{
	public int Funds = 1000;
	public readonly Dictionary<Guid, int> Charged = new(), Paid = new();
	public readonly HashSet<(long, string)> Duty = new();
	public bool LedgerReady => true;
	public DrnBusinessInfo Get( string business ) => new( true );
	public bool IsOnDuty( Connection who, string business ) => Duty.Contains( (who.SteamId.Value, business) );
	public DrnBusinessRefusal CreditService( string business, Connection who, int amount, Guid receipt )
	{
		Paid.TryAdd( receipt, amount );
		return DrnBusinessRefusal.None;
	}
	public bool PayWholesale( string business, Connection who, int amount, Guid receipt )
	{
		if ( Charged.ContainsKey( receipt ) ) return true;
		if ( amount > Funds ) return false;
		Funds -= amount;
		Charged[receipt] = amount;
		return true;
	}
}
public sealed record DrnBusinessInfo( bool Open );
public sealed class StoreBusiness
{
	public static readonly StoreBusiness Current = new();
	public bool Unsettled( Guid receipt ) => false;
}

public sealed partial class GameManager
{
	public static GameManager Current;

	private sealed class StoreSpawn
	{
		internal StoreSite Site;
		internal StoreSpec Spec;
		internal StoreStock Stock;
		internal double NextShelfLabel;
	}

	private sealed class StoreCarPayment
	{
		internal double NextTry;
		internal StoreCarPayment( Func<DrnStoreRefusal> again, Action paid, Guid receipt, int amount, string what ) { }
	}
	private const int StoreMaxRestock = 500;
	private const int StoreCarGrantRetrySeconds = 10;
	private readonly List<StoreCarPayment> storeCarPayments = new();
	private static (DrnStoreRefusal, bool) StoreCarPay( Func<DrnStoreRefusal> pay ) => (pay(), false);
	private StoreSpawn SpawnFor( string site ) => storeSpawns.FirstOrDefault( x => x.Site.SiteKey == site );
	private object Scene => this;
	private StoreProduct StoreItem( object shop, StoreSpawn spawn, string product ) => product == "drn.apple" ? new( "Apple", 3 ) : null;
	private readonly List<StoreSpawn> storeSpawns = new();

	public readonly Ledger Businesses = new();
	private readonly Dictionary<Guid, Parcel> parcels = new();
	private readonly ServicesPolicy ServicesSettings = new();
	private IReadOnlyList<ServicePostSpec> servicePosts = Array.Empty<ServicePostSpec>();
	private string servicesMap;
	private long BusinessNow => (long)RealTime.NowDouble;

	public static readonly Vector3 Depot = new( 0, 0, 0 ), Door = new( 2000, 0, 0 );
	public const string Store = "drn.food", Site = "downtown.general1";
	private const string CourierType = "service.courier";
	private bool IsType( string business, string type ) => business == "drn.courier";
	private bool ServiceOn( DrnServiceKind kind ) => true;
	private bool Serving( Connection who, string business ) => true;
	private string BusinessRoleJob( string business, long account ) => "";
	private bool HoldsServiceJob( Connection who, string job ) => true;
	private static Guid ServiceReceipt( string purpose, Guid job ) => job;
	private static DrnServiceRefusal FromBusiness( DrnBusinessRefusal r ) => r == DrnBusinessRefusal.None ? DrnServiceRefusal.None : DrnServiceRefusal.Unavailable;
	private DrnServiceRefusal CourierDeliverOnHost( Connection caller, Player pawn, ServicePostSpec post, double at, out string detail ) => throw new InvalidOperationException( "not a shipment" );

	private StoreSpawn spawn;
	public void Start( string map )
	{
		servicesMap = map;
		servicePosts = new[] { new ServicePostSpec( "depot", DrnServicePostKind.Dispatcher, "drn.courier", "Depot", "", Depot, 0 ) };
		LoadShipments( map );
		spawn = new StoreSpawn
		{
			Site = new StoreSite { BusinessId = Store, DisplayTitle = "Corner Store", SiteKey = Site, WorldPosition = Door },
			Spec = new StoreSpec( Site, default ),
			Stock = new StoreStock( Site )
		};
		spawn.Stock.Load( out _ );
		storeSpawns.Add( spawn );
		Current = this;
		AdvanceStoreShipments();
	}
	public int Units => spawn.Stock.Units( "drn.apple" );
	public int OnOrder => spawn.Stock.OnOrder( "drn.apple" );
	public DrnStoreRefusal Restock( Connection who, int units ) => StoreRestockCore( who, spawn, Businesses, "drn.apple", units, out _ );
	public DrnServiceRefusal Take( Connection who, Vector3 at ) =>
		CourierTakeOnHost( who, new Player { WorldPosition = at }, "drn.courier", null, RealTime.NowDouble, out _ );
	public DrnServiceRefusal Collect( Connection who, Vector3 at ) =>
		ShipmentCollectOnHost( who, new Player { WorldPosition = at }, RealTime.NowDouble, out _ );
	public DrnServiceRefusal HandOver( Connection who, Vector3 at ) =>
		CourierHandoverCurrent( who, new Player { WorldPosition = at }, RealTime.NowDouble, out _ );
	public void Tick() => AdvanceStoreShipments();
}
