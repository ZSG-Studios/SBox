using DarkRPNext;

public readonly record struct SteamId( long Value );
public sealed class Connection
{
	public Connection( long id ) => SteamId = new SteamId( id );
	public SteamId SteamId { get; }
}
public sealed class Player { public Vector3 WorldPosition; }
public static class Networking { public static bool IsHost => true; }
public enum DrnActivityMetrics { Delivery }
public static class DrnActivitiesHost { public static void Record( Connection who, DrnActivityMetrics what ) { } }

// The parts of GameManager that Shipments.Server.cs uses; the Parcel fields are those of GameManager.Services.Server.cs.
public sealed partial class GameManager
{
	public static GameManager Current;

	private sealed class Parcel
	{
		internal Guid Id;
		internal string Business;
		internal Connection Courier;
		internal ServicePostSpec Recipient;
		internal int Pay;
		internal double ReadyAt, Expires;
		internal Guid Shipment;
		internal string DispatcherJob = null;
	}

	public sealed class Ledger
	{
		public readonly Dictionary<Guid, int> Paid = new();
		public object Get( string business ) => business;
		public bool IsOnDuty( Connection who, string business ) => true;
		public DrnBusinessRefusal CreditService( string business, Connection who, int amount, Guid receipt )
		{
			Paid.TryAdd( receipt, amount );
			return DrnBusinessRefusal.None;
		}
	}

	private readonly Ledger Businesses = new();
	private readonly Dictionary<Guid, Parcel> parcels = new();
	private readonly ServicesPolicy ServicesSettings = new();
	private IReadOnlyList<ServicePostSpec> servicePosts = Array.Empty<ServicePostSpec>();
	private string servicesMap;
	private double now = 1000;
	private long BusinessNow => (long)now;

	private static readonly ServicePostSpec Depot = new( "depot", DrnServicePostKind.Dispatcher, "drn.courier", "Depot", "", new Vector3( 0, 0, 0 ), 0 );
	private bool IsType( string business, string type ) => business == "drn.courier";
	private const string CourierType = "service.courier";
	private static Guid ServiceReceipt( string purpose, Guid job ) => job;
	private static DrnServiceRefusal FromBusiness( DrnBusinessRefusal r ) => r == DrnBusinessRefusal.None ? DrnServiceRefusal.None : DrnServiceRefusal.Unavailable;
	private DrnServiceRefusal CourierDeliverOnHost( Connection caller, Player pawn, ServicePostSpec post, double at, out string detail ) => throw new InvalidOperationException( "not a shipment" );

	public IReadOnlyDictionary<Guid, int> Credits => Businesses.Paid;
	public void Start( string map )
	{
		servicesMap = map;
		servicePosts = new[] { Depot };
		LoadShipments( map );
	}
	public bool Take( Connection who ) => TakeShipment( who, Depot, now, out _ );
	public DrnServiceRefusal HandOver( Connection who, Vector3 at )
	{
		now += 600; // past the travel time, inside the parcel time
		return CourierHandOverOnHost( who, new Player { WorldPosition = at }, now, out _ );
	}
}
