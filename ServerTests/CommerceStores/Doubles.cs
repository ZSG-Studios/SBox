// Stand-ins for the engine and the services around the store code. None of them holds a store rule.
global using DarkRPNext;

public static class Application { public static bool IsDedicatedServer => true; }
public static class Networking { public static bool IsHost { get; set; } = true; }
public static class RealTime { public static double NowDouble = 1000; }
public struct RealTimeSince { public static implicit operator float( RealTimeSince x ) => 1; public static implicit operator RealTimeSince( float x ) => default; }
public static class Log
{
	public static readonly List<string> Lines = new();
	public static void Warning( string text ) => Lines.Add( text );
	public static void Info( string text ) => Lines.Add( text );
	public static void Error( object error ) => Lines.Add( error?.ToString() );
}
public static class FileSystem { public static readonly MemoryData Data = new(); }
public sealed class MemoryData : DrnStandins.TextFiles { }

public record struct Vector3( float x, float y, float z )
{
	public static Vector3 Up => new( 0, 0, 1 );
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
	public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
	public static Vector3 operator *( Vector3 a, float f ) => new( a.x * f, a.y * f, a.z * f );
	public float Length => MathF.Sqrt( x * x + y * y + z * z );
	public Vector3 Normal => Length > 0 ? this * (1 / Length) : this;
	public Vector3 WithZ( float value ) => new( x, y, value );
	public float Distance( Vector3 other ) => (this - other).Length;
}
public record struct Rotation( float Angle )
{
	public static Rotation FromYaw( float yaw ) => new( yaw );
	public static Rotation LookAt( Vector3 v ) => new( MathF.Atan2( v.y, v.x ) * 180 / MathF.PI );
	public float Yaw() => Angle;
}
public record struct EyeTransform( Vector3 Position, Vector3 Forward, Rotation Rotation );

public class GameObject
{
	public Vector3 WorldPosition;
	public bool Destroyed;
	public bool IsAncestor( GameObject other ) => false;
	public void Destroy() => Destroyed = true;
}
public record struct TraceResult( bool Hit, float Distance, GameObject GameObject, Vector3 Normal, Vector3 HitPosition, bool StartedSolid );
public sealed class Trace
{
	public TraceResult Result;
	public Trace Ray( Vector3 from, Vector3 to ) => this;
	public Trace IgnoreGameObjectHierarchy( GameObject go ) => this;
	public TraceResult Run() => Result;
}
public sealed class Scene { public Trace Trace = new(); }

public record struct SteamId( long Value ) { public override string ToString() => Value.ToString(); }
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId;
	public string DisplayName;
	public bool IsActive => true;
	public static Connection Find( Guid id ) => All.FirstOrDefault( x => x.Id == id );
}
public sealed class Network { public Connection Owner; }
public sealed class Player
{
	public GameObject GameObject = new();
	public Vector3 WorldPosition;
	public float Health = 100;
	public Scene Scene;
	public Network Network = new();
	public EyeTransform EyeTransform => new( WorldPosition + Vector3.Up * 40, new Vector3( 1, 0, 0 ), default );
}
public static class Rpc
{
	public static IDisposable FilterInclude( Connection c ) => new Nothing();
	private sealed class Nothing : IDisposable { public void Dispose() { } }
}

namespace DarkRPNext
{
	public sealed class DrnStoreSite
	{
		public const string DefaultCounterModel = "models/drn/store/counter.vmdl";
		public Guid SiteKey = Guid.NewGuid();
		public GameObject GameObject = new();
		public Scene Scene;
		public DrnStoreKind Kind;
		public DrnStoreMode Mode = DrnStoreMode.City;
		public double GraceEnds;
		public int Markup = 25;
		public string BusinessId = "shop.one";
		public string DisplayTitle = "Corner Store";
		public Vector3 WorldPosition => GameObject.WorldPosition;
	}
	public sealed class DrnStoreShelf
	{
		public GameObject GameObject = new();
		public string ProductId, ProductName;
		public int Price, Stock;
		public Vector3 WorldPosition => GameObject.WorldPosition;
	}

	internal sealed record ProductDefinition( string Id, string DisplayName );
	internal readonly record struct ShopPrice( int Cost, int StockLimit );
	internal sealed class ProductCatalog { public List<ProductDefinition> Products = new(); }
	internal sealed class ShopStartup
	{
		internal static ShopStartup Value;
		internal static ShopStartup Get( object scene ) => Value;
		internal readonly Dictionary<string, (ProductDefinition Product, ShopPrice Price, object Approval)> Listed = new();
		internal void List( string id, string name, int cost, int limit = 5 ) => Listed[id] = (new( id, name ), new( cost, limit ), new object());
		internal bool TryGet( string id, out ProductDefinition product, out ShopPrice price )
		{
			var found = Listed.TryGetValue( id ?? "", out var row );
			product = row.Product;
			price = row.Price;
			return found;
		}
		internal bool TryGetApprovedProducts( out ProductCatalog products )
		{
			products = new() { Products = Listed.Values.Select( x => x.Product ).ToList() };
			return true;
		}
		internal object ApprovalIdentity( string id ) => Listed.TryGetValue( id, out var row ) ? row.Approval : null;
	}
	internal static class DrnConsumables { internal static bool TryGet( string id, out object value ) { value = null; return id.StartsWith( "food." ); } }
	internal sealed record Item( string Category );
	internal static class DrnItems
	{
		internal static Item Resolve( string id, bool consumable ) => new( id.StartsWith( "gun." ) ? DrnItemCategories.Weapons
			: consumable ? DrnItemCategories.Consumables : DrnItemCategories.Materials );
	}
	internal static class CompiledProducts { internal static IDisposable Find( string id ) => null; }
	internal static class PurchaseAdmissionRules
	{
		internal static bool Allow = true;
		internal static bool CanBuy( Scene scene, Connection c, string id, int cost, int held ) => Allow;
	}
	internal static class PurchaseEvents
	{
		internal static readonly List<PurchaseEvent> Sent = new();
		internal static void Publish( Scene scene, PurchaseEvent e ) => Sent.Add( e );
	}
	internal sealed record PurchaseEvent( long Account, Guid Receipt, string Id, int Cost, int Held );

	internal sealed class RpSettings
	{
		public int MaxInventoryUnits = 0, MaxInventoryStacks = 0, MaxUnitsPerStack = 0;
		public bool Enabled( string module ) => true;
	}
	internal static class RpConfig
	{
		public static readonly RpSettings Current = new();
		public static bool EnsureLoaded() => true;
	}
	internal sealed record AccountPosition( long Account, int Sequence, int Balance, Guid Receipt ) { public bool Valid => Account > 0 && Balance >= 0; }
	internal sealed class Profile
	{
		public long Account;
		public int Sequence, Balance, Cash;
		public Guid Receipt;
		public Dictionary<string, int> Inventory = new();
		public Profile Copy() => new() { Account = Account, Sequence = Sequence, Balance = Balance, Cash = Cash, Receipt = Receipt, Inventory = new( Inventory ) };
	}

	public enum DrnActivityMetrics { Sale }
	public static class DrnActivitiesHost
	{
		public static readonly List<long> Sales = new();
		public static void Record( long account, DrnActivityMetrics metric ) => Sales.Add( account );
	}
	internal enum OwnedVehicleResult { Applied, Repeated, Refused, Full, Failed }
	internal sealed record OwnedVehicleModel( string Id, string Name );
	internal static class OwnedVehicleModels { internal static OwnedVehicleModel Find( string id ) => id == "drn.hatchback" ? new( id, "Yellow hatchback" ) : null; }
}
namespace DarkRPNext.Services { }
namespace DarkRPNext.Api
{
	public static class Rp
	{
		public static Permits Government = new();
		public sealed class Permits
		{
			public bool Gun;
			public bool HasPermit( Connection c, string id ) => Gun;
		}
	}
}

public sealed partial class GameManager
{
	private static GameManager Current;
	private Scene Scene = new();
	private sealed record Session( Route Route );
	private sealed record Route( int Ticket );
	private readonly Dictionary<Guid, Session> sessions = new();
	private bool checkingPurchase;
	private AccountBook Accounts;

	private bool OwnsActiveScene() => true;
	private bool ProfileReady( Connection c ) => c is not null && sessions.ContainsKey( c.Id );
	private bool IsActiveBuyer( Connection c ) => ProfileReady( c ) && Connection.All.Contains( c );
	private Player FindLivePlayer( Connection c ) => c is null ? null : pawns.GetValueOrDefault( c.Id );
	private readonly Dictionary<Guid, Player> pawns = new();
	private void ProfileUnavailable( Connection c ) => sessions.Remove( c.Id );

	private sealed class AccountBook
	{
		public readonly Dictionary<Guid, Profile> Profiles = new();
		public int Debits;
		public Profile Get( Guid session ) => Profiles.GetValueOrDefault( session );
		public bool TryPurchase( Guid session, string id, int cost, int limit, Guid receipt )
		{
			var next = Profiles[session].Copy();
			var cash = Math.Min( next.Cash, cost );
			if ( next.Balance < cost - cash ) return false;
			next.Cash -= cash;
			next.Balance -= cost - cash;
			next.Inventory[id] = next.Inventory.GetValueOrDefault( id ) + 1;
			next.Receipt = receipt;
			next.Sequence++;
			Profiles[session] = next;
			Debits++;
			return true;
		}
	}

	// What the host sends back.
	private readonly Dictionary<Guid, List<string>> sent = new();
	private void Note( Guid to, string text ) => (sent.TryGetValue( to, out var list ) ? list : sent[to] = new()).Add( text );
	private void ReceiveStoreRefusal( Guid to, Guid request, byte why ) => Note( to, $"refused {(DrnStoreRefusal)why}" );
	private void ReceiveStorePurchase( Guid to, Guid code, bool bought, byte why, string id ) => Note( to, $"purchase {bought} {(DrnStoreRefusal)why} {id}" );
	private string openedRows;
	private void ReceiveStoreOpened( Guid to, Guid site, string title, byte kind, byte mode, int markup, string rows ) { openedRows = rows; Note( to, "opened" ); }
	private Guid reviewCode;
	private int reviewCost;
	private void ReceiveStoreReview( Guid to, Guid request, string id, int cost, Guid code ) { reviewCode = code; reviewCost = cost; Note( to, $"review {id} {cost}" ); }
	private void ReceiveStoreMessage( Guid to, int ticket, int status, string[] note ) => Note( to, "say " + string.Join( " ", note ) );
	private void ReceiveStoreTradeResult( Guid to, Guid request, byte why, string id, string buyer ) => Note( to, $"trade {(DrnStoreRefusal)why}" );
	private void ReceiveStoreStaffResult( Guid to, Guid request, byte why, string id ) => Note( to, $"staff {(DrnStoreRefusal)why}" );
	private string stockPacked;
	private void ReceiveStoreStock( Guid to, Guid request, string business, string rows ) { stockPacked = rows; Note( to, "stock" ); }
	private int ReplyStatus( Connection c ) => 0;
	private void PublishCourierGuide( Connection c ) { }
	private void Reply( Connection c, string text ) => Note( c.Id, text );

	// Services' shipping: off unless a test sets a fee (ShipmentDelivery runs the real shipment path).
	private bool StoreCanShip( StoreSpawn spawn ) => false;
	private int? StoreShippingFee( int units ) => null;
	private bool StorePostShipment( StoreSpawn spawn, Guid receipt, string product, string name, int units ) => false;
	private bool StoreSiteSaved( StoreSpawn spawn ) => true;
	private void SaveStoreShelves( Connection caller, string site, IReadOnlyList<StoreShelfSpec> shelves, string done )
	{
		var spawn = storeSpawns[0];
		spawn.Spec = spawn.Spec with { Shelves = shelves };
		Note( caller.Id, done );
	}

	// Vehicles' garage: one car per receipt.
	private const int OwnedVehicleLimit = 10;
	private static bool garageFull;
	private static int grantFailures;
	private static readonly Dictionary<Guid, (long Account, string Model)> garage = new();
	private bool VehicleSwitchedOff( string id ) => false;
	private static OwnedVehicleResult CanGrantVehicle( long account, string id ) => garageFull ? OwnedVehicleResult.Full : OwnedVehicleResult.Applied;
	private static OwnedVehicleResult GrantVehicle( long account, string model, Guid receipt, long actor, out Guid car )
	{
		car = Guid.NewGuid();
		if ( grantFailures > 0 ) { grantFailures--; return OwnedVehicleResult.Failed; }
		return garage.TryAdd( receipt, (account, model) ) ? OwnedVehicleResult.Applied : OwnedVehicleResult.Repeated;
	}
}

// As the engine: IsValid also answers for null.
public static class Validity
{
	public static bool IsValid( this GameObject x ) => x is { Destroyed: false };
	public static bool IsValid( this Player x ) => x is not null;
	public static bool IsValid( this DarkRPNext.DrnStoreSite x ) => x is not null;
	public static bool IsValid( this DarkRPNext.DrnStoreShelf x ) => x is not null;
}
