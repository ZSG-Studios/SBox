

namespace DarkRPNext { }
public enum DrnStoreRefusal { None, Unavailable, Busy, TooFar, Closed, Changed, QuoteExpired, NoPermit, NoStaff, OutOfStock, Declined, Capacity, Funds }
public enum DrnStoreMode { Closed, City, OwnerAway, Grace, Staffed }
public sealed class Connection { public Guid Id = Guid.NewGuid(); public SteamId SteamId = new( 7 ); public static Connection Find( Guid id ) => null; }
public readonly record struct SteamId( ulong Value );
public sealed class Player { public float X; public bool IsValid() => true; }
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
public sealed record Listing( Product Product, ShopPrice Price );
public sealed record PurchaseQuote( Product Product, ShopPrice Price, Profile Buyer, RpSettings Settings, Guid Receipt, object Approval, object Registration );
public sealed class Quotes
{
	public PurchaseQuote Pending, Last;
	public PurchaseQuote Take( Guid session, string code, double now ) { var q = Pending; Last = q ?? Last; Pending = null; return q; }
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
public sealed class StoreBusinessStaff { public static StoreBusinessStaff Current => null; }
public sealed class Site { public DrnStoreMode Mode = DrnStoreMode.City; public string BusinessId = "shop.one"; public GameObject GameObject = new(); }
public sealed class GameObject { public float X; public bool IsValid() => true; }
public sealed class Shelf { public GameObject GameObject = new(); public bool IsValid() => true; }
public sealed class StoreSpawn
{
	public Site Site = new(); public object Spec; public Stock Stock; public List<Shelf> Shelves = new();
}
public sealed class Stock { public int Units( string id ) => 1; }

public sealed partial class GameManager
{
	public readonly Connection Buyer = new();
	public readonly Profile Profile = new();
	public readonly Player Pawn = new();
	public readonly StoreSpawn Store = new();
	public readonly List<(bool Bought, DrnStoreRefusal Why)> Answers = new();
	public int Debits;
	private readonly object Scene = new();
	private readonly Quotes storeQuotes = new();
	private readonly Dictionary<Guid, StoreOffer> storeOffers = new();
	private readonly Dictionary<Guid, double> storeNextRequest = new();
	private readonly Dictionary<Guid, object> storeTrades = new();
	private bool checkingPurchase;
	private bool WrittenOnly => checkingPurchase;
	private AccountBook Accounts;

	/// <summary>A reviewed offer for one apple at $7, as the host leaves it after the quote.</summary>
	public Guid Offer()
	{
		Accounts = new AccountBook( this );
		var code = Guid.NewGuid();
		storeOffers[Buyer.Id] = new StoreOffer( code, Guid.Empty, "downtown.general_1", 5, 25, 7, DrnStoreMode.City, "shop.one" );
		storeQuotes.Pending = new PurchaseQuote( new Product( "goods.apple" ), new ShopPrice( 7, 99 ), Profile, RpConfig.Current, Guid.NewGuid(), null, null );
		return code;
	}

	public void Confirm( Guid code ) => StoreConfirmOnHost( Buyer, code );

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
	private DrnStoreRefusal StoreActor( Connection caller, out Player pawn, out Profile profile, out RpSettings settings )
	{ pawn = Pawn; profile = Profile; settings = RpConfig.Current; return DrnStoreRefusal.None; }
	private void SendStorePurchase( Connection caller, Guid code, bool bought, DrnStoreRefusal refusal, string id ) => Answers.Add( (bought, refusal) );
	private StoreSpawn SpawnFor( Guid site ) => Store;
	// Distance only: the game also traces for a wall between.
	private bool Reaches( Player pawn, StoreSpawn spawn, GameObject target, float height ) => Math.Abs( pawn.X - target.X ) <= 100;
	private StoreSpawn TradeStore( Connection caller, Player pawn, Guid site, string id, out Connection seller ) { seller = null; return null; }
	private Connection StoreSeller( StoreSpawn spawn, Connection buyer ) => null;
	private static bool StoreSells( DrnStoreMode mode ) => mode is DrnStoreMode.City or DrnStoreMode.OwnerAway or DrnStoreMode.Staffed;
	private bool StoreNeedsPermit( StoreSpawn spawn, Connection caller ) => false;
	private Listing StoreListing( Shop shop, object spec, string id ) => new( storeQuotes.Last.Product, new ShopPrice( 5, 99 ) );
	private int? StoreSellPrice( StoreSpawn spawn, int baseCost, string id ) => 7;
	private bool IsActiveBuyer( Connection caller ) => true;
	private void ProfileUnavailable( Connection caller ) { }
	private void PayStaffedSale( StoreSpawn spawn, StoreOffer offer, Connection seller, Guid receipt, string id ) { }
	private void StoreRecordSale( ulong seller ) { }
	private void PayStoreMarkup( StoreOffer offer, Guid receipt, string id ) { }
}
