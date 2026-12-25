// Stand-ins for the services around the store code: accounts, shop, garage, activities, permits, courier shipments, NPCs.
public sealed class Network { public Connection Owner; }
public sealed class Player
{
	public static Player Local;
	public Scene Scene;
	public static Player FindLocalPlayer() => Local;
	public GameObject GameObject = new();
	public Vector3 WorldPosition;
	public float Health = 100;
	public PlayerController Controller = new() { GameObject = new() };
	public Network Network = new();
	public EyeTransform EyeTransform => new( WorldPosition + Vector3.Up * 40, new Vector3( 1, 0, 0 ), default );
}

namespace DarkRPNext
{
	public sealed class DrnBusinessNpc : Component
	{
		public float Yaw;
		public string Greeting = "Hello";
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
	internal static class PurchaseAdmissionRules { internal static bool CanBuy( Scene scene, Connection c, string id, int cost, int held ) => true; }
	internal static class PurchaseEvents { internal static void Publish( Scene scene, PurchaseEvent e ) { } }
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
		public static string NormalizeMapId( string name ) => (name ?? "").Trim().ToLowerInvariant();
	}
	internal sealed record AccountPosition( long Account, int Sequence, int Balance, Guid Receipt ) { public bool Valid => Account > 0 && Balance >= 0; }
	internal sealed class Profile
	{
		public long Account;
		public int Sequence, Balance, Cash;
		public Guid Receipt;
		public Dictionary<string, int> Inventory = new();
		public Dictionary<Guid, OpenProcess> Processes = new();
		public Profile Copy() => new() { Account = Account, Sequence = Sequence, Balance = Balance, Cash = Cash, Receipt = Receipt, Inventory = new( Inventory ) };
	}
	internal sealed record OpenProcess( string Items, string ProductId, int Quantity, long Due );
	// The inputs of the one process the checks open.
	internal static class ProfileJournal { internal static IReadOnlyList<KeyValuePair<string, int>> ParseProcessItems( string items ) => [new( items, 2 )]; }
	public enum DrnActivityMetrics { Sale }
	public static class DrnActivitiesHost { public static void Record( long account, DrnActivityMetrics metric ) { } }
	internal enum OwnedVehicleResult { Applied, Repeated, Refused, Full, Failed }
	internal sealed record OwnedVehicleModel( string Id, string Name, string Prefab );
	internal static class OwnedVehicleModels
	{
		internal static OwnedVehicleModel Find( string id ) => id is "drn.buggy" or "drn.van" or "drn.ambulance"
			? new( id, id[4..], $"prefabs/{id[4..]}.prefab" ) : null;
	}
	internal static class Services
	{
		internal static Action<Guid, string, Connection> ShipmentArrived;
		internal static int? ShippingFee( int units ) => null;
		internal static bool CanPostShipment( string business, string site ) => false;
		internal static bool PostShipment( Guid id, string business, string site, string title, Vector3 at, string what ) => false;
	}
}
namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		public static Permits Government = new();
		public sealed class Permits { public bool HasPermit( Connection c, string id ) => false; }
	}
}

public sealed partial class GameManager
{
	internal static GameManager Current { get; set; }
	public Scene Scene { get; } = new();
	private sealed record Session( Route Route );
	private sealed record Route( int Ticket );
	private readonly Dictionary<Guid, Session> sessions = new();
	private bool checkingPurchase;
	private AccountBook Accounts = new();

	private bool ProfileReady( Connection c ) => c is not null && sessions.ContainsKey( c.Id );
	private bool IsActiveBuyer( Connection c ) => ProfileReady( c ) && Connection.All.Contains( c );
	private readonly Dictionary<Guid, Player> pawns = new();
	private Player FindLivePlayer( Connection c ) => c is null ? null : pawns.GetValueOrDefault( c.Id );
	private void ProfileUnavailable( Connection c ) => sessions.Remove( c.Id );
	private static class Permissions
	{
		public const int Admin = 1;
		public static readonly HashSet<Guid> Admins = new();
		public static bool Has( Connection c, int level ) => Admins.Contains( c.Id );
	}

	private sealed class AccountBook
	{
		public readonly Dictionary<Guid, Profile> Profiles = new();
		public Profile Get( Guid session ) => Profiles.GetValueOrDefault( session );
		public bool TryPurchase( Guid session, string id, int cost, int limit, Guid receipt ) => false;
	}

	// What the host sends back.
	private readonly List<string> sent = new();
	private void Note( string text ) => sent.Add( text );
	private void ReceiveStoreRefusal( Guid to, Guid request, byte why ) => Note( $"refused {(DrnStoreRefusal)why}" );
	private void ReceiveStorePurchase( Guid to, Guid code, bool bought, byte why, string id ) => Note( "purchase" );
	private string openedRows;
	private void ReceiveStoreOpened( Guid to, Guid site, string title, byte kind, byte mode, int markup, string rows ) { openedRows = rows; Note( "opened " + title ); }
	private void ReceiveStoreReview( Guid to, Guid request, string id, int cost, Guid code ) => Note( "review" );
	private void ReceiveStoreMessage( Guid to, int ticket, int status, string[] note ) => Note( "say " + string.Join( " ", note ) );
	private void ReceiveStoreTradeResult( Guid to, Guid request, byte why, string id, string buyer ) => Note( "trade" );
	private void ReceiveStoreStaffResult( Guid to, Guid request, byte why, string id ) => Note( "staff" );
	private void ReceiveStoreStock( Guid to, Guid request, string business, string rows ) => Note( "stock" );
	private int ReplyStatus( Connection c ) => 0;
	private void PublishCourierGuide( Connection c ) { }
	private void Reply( Connection c, string text ) => Note( text );

	// Vehicles' garage (ServerTests/Vehicles runs the real grant).
	private const int OwnedVehicleLimit = 10;
	private bool VehicleSwitchedOff( string id ) => false;
	private static OwnedVehicleResult CanGrantVehicle( long account, string id ) => OwnedVehicleResult.Applied;
	private static OwnedVehicleResult GrantVehicle( long account, string model, Guid receipt, long actor, out Guid car ) { car = default; return OwnedVehicleResult.Failed; }
}
