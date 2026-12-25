

namespace DarkRPNext { }
public enum DrnStoreKind { General, Car }
public enum DrnStoreRefusal { None, Unavailable, Busy, TooFar, Closed, Changed, QuoteExpired, NoPermit, NoStaff, OutOfStock, Declined, Capacity, Funds, NotListed, NoPermission, NoBuyer }
public enum DrnStoreMode { Closed, City, OwnerAway, Grace, Staffed }
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public Guid Id = Guid.NewGuid(); public SteamId SteamId; public string DisplayName;
	public Connection() : this( 7, "Buyer" ) { }
	public Connection( ulong account, string name ) { SteamId = new( account ); DisplayName = name; }
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
}
public readonly record struct SteamId( ulong Value );
public readonly record struct Vector3( float X ) { public float Distance( Vector3 other ) => Math.Abs( X - other.X ); }
public sealed class PlayerController { public bool IsValid() => true; }
public sealed class Player
{
	public float X; public float Health = 100; public PlayerController Controller = new();
	public Vector3 WorldPosition => new( X );
	public bool IsValid() => true;
	public static Player Local;
	public static Player FindLocalPlayer() => Local;
}
public sealed class Profile
{
	public long Account = 7; public Guid Receipt; public int Balance = 100, Cash;
	public Dictionary<string, int> Inventory = new();
}
public sealed class RpSettings { public int MaxInventoryUnits = 10, MaxInventoryStacks = 5, MaxUnitsPerStack = 0; public static RpSettings Value = new(); }
public static class RpConfig { public static RpSettings Current => RpSettings.Value; }
public static class RealTime { public static double NowDouble = 100; }
public static class Log { public static void Info( string _ ) { } public static void Error( Exception _ ) { } }
public sealed record Product( string Id );
public sealed record ShopPrice( int Cost, int StockLimit );
public readonly record struct Listing( Product Product, ShopPrice Price );
public sealed record PurchaseQuote( Product Product, ShopPrice Price, Profile Buyer, RpSettings Settings, Guid Receipt, object Approval, object Registration ) { public Guid Code; }
public sealed class Quotes
{
	private PurchaseQuote pending;
	public PurchaseQuote Issue( Guid session, Profile buyer, Product product, ShopPrice terms, RpSettings settings, double now, object approval )
		=> pending = buyer.Balance < terms.Cost ? null : new PurchaseQuote( product, terms, buyer, settings, Guid.NewGuid(), approval, null ) { Code = Guid.NewGuid() };
	public PurchaseQuote Take( Guid session, string code, double now ) { var q = pending; pending = null; return q; }
	public void Cancel( Guid session ) => pending = null;
}
public static class PurchaseQuotes
{
	public static string CapacityRefusal( Profile b, RpSettings s, string id ) => PurchaseRules.CapacityRefusal( b, s, id );
	public static int StackLimit( ShopPrice price, RpSettings settings ) => price.StockLimit;
}
public sealed class Shop
{
	public static Shop Value = new();
	public object ApprovalIdentity( string id ) => null;
}
public static class ShopStartup { public static Shop Get( object scene ) => Shop.Value; }
public static class CompiledProducts { public static object Find( string id ) => null; }
public static class PurchaseAdmissionRules { public static bool CanBuy( object scene, Connection c, string id, int cost, int held ) => true; }
public static class PurchaseEvents { public static void Publish( object scene, PurchaseEvent e ) { } }
public sealed record PurchaseEvent( long Account, Guid Receipt, string Id, int Cost, int Held );
public sealed class StoreBusinessStaff
{
	public static StoreBusinessStaff Current;
	public Connection Seller;
	public bool CanSell( string business, Connection who ) => ReferenceEquals( who, Seller );
}
public sealed class Site
{
	public DrnStoreMode Mode = DrnStoreMode.City; public string BusinessId = "shop.one"; public GameObject GameObject = new();
	public Guid SiteKey = Guid.NewGuid(); public string DisplayTitle = "Shop"; public DrnStoreKind Kind; public int Markup = 25; public object Scene;
	public Vector3 WorldPosition => new( GameObject.X ); public bool IsValid() => true;
}
public sealed class GameObject { public float X; public bool IsValid() => true; }
public sealed class Shelf { public GameObject GameObject = new(); public bool IsValid() => true; }
public sealed class StoreSpawn
{
	public Site Site = new(); public Spec Spec = new(); public Stock Stock; public List<Shelf> Shelves = new();
}
public sealed class Stock { public int Units( string id ) => 1; }
public sealed record Spec { public DrnStoreKind Kind = DrnStoreKind.General; public string Id = "downtown.general_1"; }
public sealed record Row( string ProductId, string Name, int Price );
public static class DrnStoreRules { public const float StaffServeDistance = 300; public static string Pack( List<Row> rows ) => string.Join( ",", rows.Select( r => r.ProductId ) ); }
public static class StoreSites { public const float DefaultTradeDistance = 200; public const double DefaultTradeSeconds = 60; }
public sealed record StoreFile( float TradeDistance, double TradeSeconds );
public static class Rpc { public static IDisposable FilterInclude( Connection c ) => new Nothing(); private sealed class Nothing : IDisposable { public void Dispose() { } } }
public static class Component { public interface IPressable { public readonly record struct Event( object Source ); bool Press( Event e ); } }
public sealed partial class ShelfUse : Component.IPressable { public bool Active = true; public Guid Site; public object Found = new(); private object FindSite() => Found; }
public sealed partial class CounterUse : Component.IPressable { public bool Active = true; public Guid Site; public object Found = new(); private object FindSite() => Found; }

public sealed partial class GameManager
{
	public static GameManager Current;
	public static readonly List<Guid> Opened = new();
	public static void RequestStoreOpen( Guid site ) => Opened.Add( site );

	public Connection Buyer;
	public Connection Staff;
	public readonly Profile Profile = new();
	public readonly Player Pawn = new();
	public readonly Player StaffPawn = new();
	public readonly StoreSpawn Store = new();
	public readonly List<(bool Bought, DrnStoreRefusal Why)> Answers = new();
	public readonly List<(Guid Buyer, Guid Site)> OpenedFor = new();
	public readonly List<string> Told = new();
	public DrnStoreRefusal Refused;
	public Guid Reviewed;
	public int ReviewedCost, Debits;
	public ulong SoldBy;
	public readonly object Scene = new();
	private readonly Quotes storeQuotes = new();
	private readonly Dictionary<Guid, StoreOffer> storeOffers = new();
	private readonly Dictionary<Guid, object> storeCarOffers = new();
	private readonly Dictionary<Guid, double> storeNextRequest = new();
	private readonly List<StoreSpawn> storeSpawns = new();
	private readonly StoreFile storeConfig = null;
	private bool checkingPurchase;
	private bool WrittenOnly => checkingPurchase;
	private AccountBook Accounts;

	public GameManager()
	{
		Connection.All.Clear();
		Buyer = new Connection( 7, "Buyer" );
		Staff = new Connection( 9, "Clerk Ann" );
		Connection.All.AddRange( new[] { Buyer, Staff } );
		Store.Site.Scene = Scene;
		Store.Shelves.Add( new Shelf() );
		storeSpawns.Add( Store );
		Accounts = new AccountBook( this );
		StoreBusinessStaff.Current = null;
		Player.Local = Pawn;
	}

	/// <summary>The store screen's two requests: a review of one unit, then its confirmation.</summary>
	public void Buy( Guid site )
	{
		Refused = DrnStoreRefusal.None;
		Reviewed = Guid.Empty;
		StoreQuoteOnHost( Buyer, site, "goods.apple", Guid.NewGuid() );
		if ( Reviewed != Guid.Empty ) StoreConfirmOnHost( Buyer, Reviewed );
	}

	public void Offer( string buyer ) => StoreTradeOnHost( Staff, buyer, "goods.apple" );

	private sealed class AccountBook( GameManager owner )
	{
		public Profile Get( Guid session ) => owner.Profile;
		public bool TryPurchase( Guid session, string id, int cost, int limit, Guid receipt )
		{
			owner.Debits++;
			owner.Profile.Balance -= cost;
			owner.Profile.Inventory[id] = owner.Profile.Inventory.GetValueOrDefault( id ) + 1;
			owner.Profile.Receipt = receipt;
			return true;
		}
	}

	private bool StoreCarConfirmOnHost( Connection caller, Guid code ) => false;
	private void StoreCarQuoteOnHost( Connection caller, StoreSpawn spawn, string id, Guid request ) { }
	private DrnStoreRefusal StoreActor( Connection caller, out Player pawn, out Profile profile, out RpSettings settings )
	{ pawn = ReferenceEquals( caller, Staff ) ? StaffPawn : Pawn; profile = Profile; settings = RpConfig.Current; return DrnStoreRefusal.None; }
	private Player FindLivePlayer( Connection c ) => ReferenceEquals( c, Staff ) ? StaffPawn : Pawn;
	private void SendStorePurchase( Connection caller, Guid code, bool bought, DrnStoreRefusal refusal, string id ) => Answers.Add( (bought, refusal) );
	private void SendStoreRefusal( Connection caller, Guid request, DrnStoreRefusal refusal ) => Refused = refusal;
	private void ReceiveStoreReview( Guid to, Guid request, string product, int cost, Guid code ) { Reviewed = code; ReviewedCost = cost; }
	private void ReceiveStoreOpened( Guid to, Guid site, string title, byte kind, byte mode, int markup, string rows ) => OpenedFor.Add( (to, site) );
	private void ReceiveStoreTradeResult( Guid to, Guid request, byte refusal, string product, string buyer ) { }
	private void StoreSay( Connection to, params string[] note ) => Told.Add( note[0] );
	private void StoreSayReason( Connection to, DrnStoreRefusal why ) => Told.Add( why.ToString() );
	private StoreSpawn SpawnFor( Guid site ) => site == Store.Site.SiteKey ? Store : null;
	private List<Row> StoreRows( StoreSpawn spawn, Profile profile ) => new() { new Row( "goods.apple", "Apple", 7 ) };
	// Distance only: the game also traces for a wall between.
	private bool Reaches( Player pawn, StoreSpawn spawn, GameObject target, float height ) => Math.Abs( pawn.X - target.X ) <= 100;
	// No staff member is at the counter in these scenes, so a staffed sale needs the trade.
	private Connection StoreSeller( StoreSpawn spawn, Connection buyer ) => null;
	private static bool StoreSells( DrnStoreMode mode ) => mode is DrnStoreMode.City or DrnStoreMode.OwnerAway or DrnStoreMode.Staffed;
	private bool StoreNeedsPermit( StoreSpawn spawn, Connection caller ) => false;
	private Listing? StoreListing( Shop shop, object spec, string id ) => new( new Product( id ), new ShopPrice( 5, 99 ) );
	private int? StoreSellPrice( StoreSpawn spawn, int baseCost, string id ) => 7;
	private bool IsActiveBuyer( Connection caller ) => true;
	private void ProfileUnavailable( Connection caller ) { }
	private void PayStaffedSale( StoreSpawn spawn, StoreOffer offer, Connection seller, Guid receipt, string id ) => SoldBy = seller.SteamId.Value;
	private void StoreRecordSale( ulong seller ) { }
	private void PayStoreMarkup( StoreOffer offer, Guid receipt, string id ) { }
}
