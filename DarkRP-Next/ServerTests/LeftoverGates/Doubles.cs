global using Sandbox;
global using DarkRPNext;
namespace DarkRPNext
{
	public enum DrnStoreRefusal { None, Busy, QuoteExpired, Changed, TooFar, Closed, NoPermit, NoStaff, OutOfStock, Declined, Capacity, Funds }
	public enum DrnStoreMode { Npc, Staffed }
	public static class DrnStoreRules { public const float UseDistance = 150; }
}

namespace Sandbox
{
	public struct Vector3
	{
		public float x, y, z;
		public Vector3( float x, float y, float z ) { this.x = x; this.y = y; this.z = z; }
		public static Vector3 Up => new( 0, 0, 1 );
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator *( Vector3 a, float s ) => new( a.x * s, a.y * s, a.z * s );
		public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) );
	}
	public sealed class GameObject
	{
		public Vector3 WorldPosition;
		public bool IsAncestor( GameObject other ) => false;
	}
	public static class Validity { public static bool IsValid( this GameObject go ) => go is not null; }
	public struct TraceResult { public bool Hit; public float Distance; public GameObject GameObject; }
	public sealed class Trace
	{
		public bool Wall;
		public Trace Ray( Vector3 from, Vector3 to ) => this;
		public Trace IgnoreGameObjectHierarchy( GameObject go ) => this;
		public TraceResult Run() => Wall ? new TraceResult { Hit = true, Distance = 1, GameObject = new GameObject() } : default;
	}
	public sealed class Scene { public Trace Trace = new(); }
	public static class Log { public static void Info( string s ) { } public static void Warning( string s ) { } public static void Error( Exception e ) => throw e; }
}

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public (long Value, int _) SteamId = (76561198000000001, 0);
	public bool Live = true;
	public bool IsHost;
	public static Connection Find( Guid id ) => null;
}

// ---- store ----
public sealed class Player
{
	public Vector3 WorldPosition;
	public GameObject GameObject = new();
	public (Vector3 Position, int _) EyeTransform => (WorldPosition + Vector3.Up * 64, 0);
	public bool IsValid() => true;
}
public sealed class Profile { public long Account; public Guid Receipt; public Dictionary<string, int> Inventory = new(); }
public sealed class Ledger
{
	public Profile Buyer = new() { Account = 1 };
	public int Debits;
	public Profile Get( Guid id ) => Buyer;
	public bool TryPurchase( Guid id, string product, int cost, int limit, Guid receipt )
	{
		Debits++;
		Buyer.Receipt = receipt;
		Buyer.Inventory[product] = Buyer.Inventory.GetValueOrDefault( product ) + 1;
		return true;
	}
}
public sealed record Product( string Id );
public sealed record ShopPrice( int Cost, int StockLimit );
public sealed record Quote( Profile Buyer, object Settings, Product Product, ShopPrice Price, object Approval, object Registration, Guid Receipt );
public sealed class Quotes
{
	public readonly Dictionary<string, Quote> Held = new();
	public Quote Take( Guid owner, string code, double now ) => Held.Remove( code, out var q ) ? q : null;
}
public sealed class ShopStartup
{
	private static readonly ShopStartup Instance = new();
	public static ShopStartup Get( Scene scene ) => Instance;
	public object ApprovalIdentity( string id ) => this;
}
public static class CompiledProducts { public static object Find( string id ) => null; }
public sealed class StoreBusinessStaff { public static StoreBusinessStaff Current; }
public static class PurchaseAdmissionRules { public static bool CanBuy( Scene scene, Connection c, string id, int cost, int held ) => true; }
public static class PurchaseQuotes
{
	public static int StackLimit( ShopPrice price, object settings ) => price.StockLimit;
	public static object CapacityRefusal( Profile buyer, object settings, string id ) => null;
}
public sealed record Purchase( long Account, Guid Receipt, string Id, int Cost, int Held );
public static class PurchaseEvents { public static void Publish( Scene scene, Purchase purchase ) { } }
public static class RpConfig
{
	public static readonly Settings Current = new();
	public static bool EnsureLoaded() => true;
}
public sealed class Settings { public bool Enabled( string feature ) => true; }
public static class RealTime { public static double NowDouble = 100; }

// ---- chat ----
public sealed class ChatMessageEvent { public Connection Sender; public string Message; public bool Suppress; }
public static class Application { public static bool IsDedicatedServer => true; }
public static class Networking { public static bool IsHost => true; }
public sealed class ChatPolicy { public bool IsValidMessage( string text ) => !string.IsNullOrWhiteSpace( text ); }
public sealed class ChatConfig { public ChatPolicy Current = new(); }
public sealed class Timeouts { public bool IsTimedOut( long account, DateTimeOffset now ) => false; }
public static class DrnStaffAdmin
{
	public static readonly HashSet<Connection> Muted = new();
	public static bool IsStaffMuted( Connection c ) => Muted.Contains( c );
}
public static class DrnCommsHost
{
	public static readonly List<string> Notices = new();
	public static void Notice( Connection to, string icon, string text, int seconds ) => Notices.Add( text );
}
public static class DrnChatChannels
{
	public static int Calls;
	public static bool TryMatch( string text, out Action<Connection, string> channel, out string body )
	{
		channel = ( _, _ ) => Calls++;
		body = text.StartsWith( "/p " ) ? text[3..] : null;
		return body is not null;
	}
}

public sealed partial class GameManager
{
	public sealed class Site
	{
		public Guid SiteKey = Guid.NewGuid();
		public Scene Scene;
		public GameObject GameObject = new() { WorldPosition = new Vector3( 80, 0, 0 ) };
		public DarkRPNext.DrnStoreMode Mode;
		public string BusinessId;
		public bool IsValid() => true;
	}
	public sealed class Stock { public int Units( string id ) => 1; }
	public sealed class Spec { public string Id = "general_2"; }
	public sealed class StoreSpawn
	{
		public Site Site = new();
		public Spec Spec = new();
		public List<Shelf> Shelves = new();
		public GameObject Clerk;
		public Stock Stock;
	}
	public sealed class Shelf { public GameObject GameObject = new(); public bool IsValid() => true; }
	private sealed record StoreOffer( Guid Code, Guid Site, string SiteId, int Base, int Markup, int Cost, DarkRPNext.DrnStoreMode Mode, string BusinessId, Guid Seller );

	public readonly Scene Scene = new();
	public readonly Ledger Accounts = new();
	public readonly Player Pawn = new();
	public (bool, DarkRPNext.DrnStoreRefusal) Answer;
	private readonly List<StoreSpawn> storeSpawns = new();
	private readonly Dictionary<Guid, StoreOffer> storeOffers = new();
	private readonly Dictionary<Guid, double> storeNextRequest = new();
	private readonly Dictionary<Guid, object> storeTrades = new();
	private readonly Quotes storeQuotes = new();
	private bool checkingPurchase;

	public Guid Quote( Connection buyer )
	{
		var spawn = new StoreSpawn { Site = new Site { Scene = Scene } };
		storeSpawns.Add( spawn );
		var code = Guid.NewGuid();
		storeQuotes.Held[code.ToString( "N" )] = new Quote( Accounts.Buyer, RpConfig.Current, new Product( "drn.apple" ), new ShopPrice( 10, 5 ),
			ShopStartup.Get( Scene ), null, Guid.NewGuid() );
		storeOffers[buyer.Id] = new StoreOffer( code, spawn.Site.SiteKey, spawn.Spec.Id, 10, 0, 10, DarkRPNext.DrnStoreMode.Npc, null, Guid.Empty );
		return code;
	}
	public void Confirm( Connection buyer, Guid code ) => StoreConfirmOnHost( buyer, code );

	private bool StoreCarConfirmOnHost( Connection caller, Guid code ) => false;
	private DarkRPNext.DrnStoreRefusal StoreActor( Connection caller, out Player pawn, out Profile profile, out Settings settings )
	{
		(pawn, profile, settings) = (Pawn, Accounts.Buyer, RpConfig.Current);
		return DarkRPNext.DrnStoreRefusal.None;
	}
	private void SendStorePurchase( Connection caller, Guid code, bool bought, DarkRPNext.DrnStoreRefusal why, string id ) => Answer = (bought, why);
	private StoreSpawn TradeStore( Connection caller, Player pawn, Guid site, string id, out Connection seller ) { seller = null; return null; }
	private static bool StoreSells( DarkRPNext.DrnStoreMode mode ) => true;
	private bool StoreNeedsPermit( StoreSpawn spawn, Connection caller ) => false;
	private Connection StoreSeller( StoreSpawn spawn, Connection caller ) => null;
	private (Product Product, ShopPrice Price)? StoreListing( ShopStartup shop, Spec spec, string id ) => (new Product( id ), new ShopPrice( 10, 5 ));
	private int? StoreSellPrice( StoreSpawn spawn, int price, string id ) => price;
	private bool IsActiveBuyer( Connection caller ) => true;
	private static string PurchaseLimitReason( Profile buyer, Settings settings, string id, int cost ) => null;
	private void ProfileUnavailable( Connection caller ) { }
	private void PayStaffedSale( StoreSpawn spawn, StoreOffer offer, Connection seller, Guid receipt, string id ) { }
	private void StoreRecordSale( long seller ) { }
	private void PayStoreMarkup( StoreOffer offer, Guid receipt, string id ) { }

	// ---- chat ----
	private sealed class Session { }
	public int Relayed;
	private bool loadingChat, chatLoaded = true;
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Timeouts chatTimeouts = new();
	private readonly ChatConfig chatConfig = new();
	public void Join( Connection c ) => sessions[c.Id] = new Session();
	private bool ProfileReady( Connection c ) => sessions.ContainsKey( c.Id );
	private void LoadChatPolicy() { }
}

// ---- scoreboard ----
public sealed record Row( Guid Id, string Name, bool Self, Connection Player )
{
	public long Account => Player.SteamId.Value;
}
public sealed partial class DrnScoreboard
{
	private bool open = true;
	private bool ViewerCurrent => true;
	private readonly Panel Panel = new();
	private Row expanded;
	private void StateHasChanged() { }
	public Row Show( Connection who, string name ) => expanded = new Row( who.Id, name, false, who );
	public void Press( Row row, DrnSanctionKind kind ) => Sanction( row, kind );
}
public sealed class Panel { public bool IsDeleting; public bool IsValid() => true; }
public static class DrnRosterModel { public static bool Live( Connection c ) => c.Live; }
public static class Notices { public static void AddNotice( string icon, string text, int seconds ) { } }
public static class DrnStaffAdminAccess
{
	public static readonly HashSet<string> Capabilities = new();
	public static bool Has( string capability ) => Capabilities.Contains( capability );
}
public static class DrnStaffSanctionDialog
{
	public static readonly List<(string, string, DrnSanctionKind)> Opened = new();
	public static void Open( Panel source, string target, string name, DrnSanctionKind kind, Action<bool, string> done ) => Opened.Add( (target, name, kind) );
}

