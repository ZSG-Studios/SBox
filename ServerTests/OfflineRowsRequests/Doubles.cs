// Stand-ins for the engine, the title lookup, profiles, shop and files. Replies are recorded with their recipient.
global using DarkRPNext;

public readonly record struct SteamId( long Value )
{
	public static implicit operator long( SteamId id ) => id.Value;
}
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId;
	public bool IsActive = true;
	public bool Ready = true;
	public string DisplayName = "";
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
}
public static class Application { public static bool IsDedicatedServer = true; }
public static class Networking { public static bool IsHost = true; }
public static class RealTime { public static double NowDouble; }
public static class Log
{
	public static void Info( object o ) { }
	public static void Warning( object o ) { }
	public static void Error( object o ) { }
}
public static class Rpc
{
	public static Connection Filter;
	public static IDisposable FilterInclude( Connection only ) { Filter = only; return new Scope(); }
	private sealed class Scope : IDisposable { public void Dispose() => Filter = null; }
}
public sealed class RpSettings
{
	public HashSet<string> Off = new();
	public int MaxInventoryUnits, MaxInventoryStacks, MaxUnitsPerStack;
	public bool Enabled( string module ) => !Off.Contains( module );
}
public static class RpConfig
{
	public static RpSettings Current = new();
	public static bool EnsureLoaded() => true;
}
public sealed class Scene { }

public static class FileSystem
{
	public static readonly Disk Data = new();
	public sealed class Disk
	{
		public readonly SortedDictionary<string, string> Files = new( StringComparer.Ordinal );
		public bool FailWrites;
		public bool DirectoryExists( string folder ) => Files.Keys.Any( f => f.StartsWith( folder + "/" ) );
		public IEnumerable<string> FindFile( string folder, string pattern ) => Files.Keys.Where( f => f.StartsWith( folder + "/" ) ).Select( f => f[(folder.Length + 1)..] ).Reverse();
		public string ReadAllText( string path ) => Files[path];
		public void CreateDirectory( string folder ) { }
		public bool FileExists( string path ) => Files.ContainsKey( path );
		public void WriteAllText( string path, string text )
		{
			if ( FailWrites ) throw new IOException( "disk full" );
			Files[path] = text;
		}
	}
}

// ---- property titles: ownership is this stand-in's; the request handling around it is the product's.
namespace DarkRPNext
{
	internal sealed record TitleKey( string GroupId );
	internal sealed record Title( TitleKey Key, long Owner, int Revision, IReadOnlyList<(long Account, PropertyAction Action)> Grants );
	internal sealed record Group( string Title );
	internal sealed record Door( Group Group );
	internal readonly record struct PropertyDoorTitle( Title Title, string Target, Door Door );
	internal enum PropertyLookupStatus { Unavailable, Found }
	internal sealed class SharingPolicy { public bool ShowAccessList = true; }

	internal sealed partial class PropertyTitleLookup
	{
		internal static PropertyTitleLookup Instance = new();
		internal static PropertyTitleLookup Get( Scene scene ) => Instance;
		internal Scene Scene;
		internal bool Live = true, sharingReady = true, GrantsOn = true;
		internal SharingPolicy sharing = new();
		internal readonly Dictionary<string, Title> Titles = new();
		internal int Writes;
		internal PropertyLookupStatus Lookup( string target, out PropertyDoorTitle observed )
		{
			observed = Titles.TryGetValue( target, out var t ) ? new PropertyDoorTitle( t, target, new( new( "Group " + target ) ) ) : default;
			return observed.Title is null ? PropertyLookupStatus.Unavailable : PropertyLookupStatus.Found;
		}
		internal bool CanListAccess( Connection c, string target, PropertyDoorTitle t ) => t.Title.Owner == c.SteamId.Value;
		internal bool CanGrant( PropertyAction action ) => GrantsOn;
		internal PropertyDecision Check( Connection c, string target, PropertyDoorTitle t, PropertyAction action ) =>
			Titles[target].Owner == c.SteamId.Value ? PropertyDecision.Owner : PropertyDecision.Denied;
		internal bool SetCoOwner( Connection c, string target, PropertyDoorTitle listed, long account, PropertyAction action, bool allow )
		{
			var now = Titles[target];
			if ( !ReferenceEquals( now, listed.Title ) ) return false;
			Writes++;
			var has = now.Grants.Contains( (account, action) );
			if ( has == allow ) return true;
			var grants = now.Grants.Where( g => g != (account, action) ).ToList();
			if ( allow ) grants.Add( (account, action) );
			Titles[target] = now with { Revision = now.Revision + 1, Grants = grants };
			return true;
		}
	}
	internal sealed class PropertyBindings
	{
		internal static PropertyBindings Instance = new();
		internal static PropertyBindings Get( Scene scene ) => Instance;
		internal IEnumerable<(TitleKey Key, string Target, int Unused)> BoundGroups() => PropertyTitleLookup.Instance.Titles.Values.ToArray().Select( t => (t.Key, t.Key.GroupId, 0) );
		internal bool TryResolve( string target, out int a, out int b, bool c, out string label ) { a = b = 0; label = "Label " + target; return true; }
	}

	// ---- profiles and the receipt journal
	internal sealed record Profile( long Account, long Balance, long Cash, Dictionary<string, int> Inventory, Guid Receipt );
	internal sealed partial class ProfileJournal
	{
		internal readonly Dictionary<long, List<ReceiptActivity>> Rows = new();
		internal IReadOnlyList<ReceiptActivity> RecentReceipts( long account, int count ) =>
			Rows.TryGetValue( account, out var r ) ? r.Take( count ).ToArray() : Array.Empty<ReceiptActivity>();
	}
	internal sealed partial class Profiles
	{
		internal bool exclusiveWrite;
		internal readonly HashSet<Guid> busy = new();
		internal ProfileJournal store = new();
		internal Profile Get( Guid session ) => Connection.Find( session ) is { Ready: true } c ? new( c.SteamId.Value, 0, 0, new(), default ) : null;
	}
}

// ---- shop, products, inventory categories
public sealed record ProductDefinition( string Id, string DisplayName );
public readonly record struct ShopPrice( int Cost );
public sealed class ShopStartup
{
	public static ShopStartup Instance = new();
	public static ShopStartup Get( Scene scene ) => Instance;
	public readonly Dictionary<string, (ProductDefinition Product, ShopPrice Price, object Approval)> Listed = new();
	public void List( string id, int cost, string name = null ) => Listed[id] = (new( id, name ), new( cost ), new object());
	public object ApprovalIdentity( string id ) => Listed.TryGetValue( id, out var l ) ? l.Approval : null;
	public bool TryGet( string id, out ProductDefinition product, out ShopPrice price )
	{
		var found = Listed.TryGetValue( id, out var l );
		product = l.Product; price = l.Price;
		return found;
	}
}
public readonly record struct CompiledProduct( string Id, string DisplayName );
public static class CompiledProducts
{
	public static readonly List<CompiledProduct> Entries = new();
	public static object Find( string id ) => null;
}
public sealed record Business( string Name );
public sealed class BusinessBook
{
	public readonly Dictionary<string, Business> All = new();
	public Business Get( string id ) => All.GetValueOrDefault( id );
}
public sealed class Names
{
	public readonly Dictionary<Guid, string> All = new();
	public string Get( Guid id ) => All.GetValueOrDefault( id );
}
public static class DrnItemCategories { public const string Consumables = "consumables", Materials = "materials", Weapons = "weapons", Armor = "armor", Gear = "gear", Tools = "tools"; }
public sealed record ItemInfo( string Category );
public static class DrnItems
{
	public static ItemInfo Resolve( string id, bool meal ) => new( meal ? DrnItemCategories.Consumables
		: id.StartsWith( "drn.pistol" ) ? DrnItemCategories.Weapons : "other" );
}
internal sealed record PurchaseQuote( Guid Code, Guid Session, Profile Buyer, RpSettings Settings, ProductDefinition Product, ShopPrice Price, object Approval, object Registration );
internal sealed class PurchaseQuotes
{
	internal const int Lifetime = 30;
	internal static int StackMax = 10, RoomLeft = 100;
	internal static int StackLimit( ShopPrice price, RpSettings settings ) => StackMax;
	internal static (int Units, int Stacks) FreeRoom( Profile buyer, RpSettings settings ) => (RoomLeft - buyer.Inventory.Values.Sum(), 10);
	internal static string CapacityRefusal( Profile buyer, RpSettings settings, string id ) =>
		settings.MaxInventoryUnits > 0 && buyer.Inventory.Values.Sum() >= settings.MaxInventoryUnits ? "Your inventory is full." : null;
}
internal static class PurchaseAdmissionRules
{
	internal static Func<int, bool> Allow = _ => true;
	internal static bool CanBuy( Scene scene, Connection c, string id, int cost, int held ) => Allow( held );
}
internal static class PurchaseEvents
{
	internal static readonly List<(long Account, Guid Receipt, string Product, int Cost, int Held)> Published = new();
	internal static void Publish( Scene scene, (long, Guid, string, int, int) sale ) => Published.Add( sale );
}
internal sealed class AccountStore
{
	internal readonly Dictionary<Guid, Profile> All = new();
	internal Profile Get( Guid session ) => All.GetValueOrDefault( session );
	internal readonly List<Guid> Receipts = new();
	internal Action<int> AfterWrite;
	internal bool Throw;
	internal bool TryPurchase( Guid session, string product, int cost, int limit, Guid receipt )
	{

		if ( Throw ) throw new IOException( "no acknowledgement" );
		var p = All[session];
		var held = p.Inventory.GetValueOrDefault( product );
		if ( p.Balance + p.Cash < cost || held >= limit || Receipts.Contains( receipt ) ) return false;
		var cash = Math.Min( p.Cash, cost );
		All[session] = p with { Cash = p.Cash - cash, Balance = p.Balance - (cost - cash), Receipt = receipt,
			Inventory = new( p.Inventory ) { [product] = held + 1 } };
		Receipts.Add( receipt );
		AfterWrite?.Invoke( Receipts.Count );
		return true;
	}
}

public sealed partial class GameManager
{
	private sealed partial class Session { }
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Names characterNames = new();
	private readonly Profiles profiles = new();
	private readonly BusinessBook businessBook = new();
	private readonly Scene Scene = new();
	private static bool ProfileReady( Connection c ) => c.Ready;
	private static bool IsShopConsumable( string id ) => id.StartsWith( "drn.apple" );

	// Recorded replies: who the send was filtered to, and what it carried.
	public readonly List<(Connection To, Guid Recipient, DrnPropertyAccessStatus Status, string Rows)> AccessLists = new();
	public readonly List<(Connection To, Guid Recipient, DrnPropertyAccessResult Result)> AccessChanges = new();
	public readonly List<(Connection To, Guid Recipient, DrnReceiptsStatus Status, bool More, string Rows)> Receipts = new();
	public readonly List<(Connection To, int Quantity, int Maximum, long Total)> Quantities = new();
	private void ReceiveMyPropertyAccess( Guid recipient, Guid request, byte status, string rows ) => AccessLists.Add( (Rpc.Filter, recipient, (DrnPropertyAccessStatus)status, rows) );
	private void ReceivePropertyAccessChange( Guid recipient, Guid request, string property, long account, byte result ) => AccessChanges.Add( (Rpc.Filter, recipient, (DrnPropertyAccessResult)result) );
	private void ReceiveMyReceipts( Guid recipient, Guid request, byte status, int page, bool more, string rows ) => Receipts.Add( (Rpc.Filter, recipient, (DrnReceiptsStatus)status, more, rows) );
	private void ReceiveShopQuantity( Guid recipient, Guid request, Guid code, int quantity, int maximum, long total ) => Quantities.Add( (Rpc.Filter, quantity, maximum, total) );

	// Server's side of the shop review and first unit, reduced to what the quantity hooks see.
	private bool checkingPurchase;
	private readonly AccountStore Accounts = new();
	private PurchaseQuote issued;
	private bool IsActiveBuyer( Connection c ) => c.IsActive && c.Ready && Connection.All.Contains( c );
	private void ProfileUnavailable( Connection c ) => c.Ready = false;
	partial void ShopQuoteIssued( Connection caller, Guid request, PurchaseQuote quote );
	partial void ShopQuoteCompleted( Connection caller, PurchaseQuote quote, ProductDefinition product, ShopPrice price, ref string message );
	private void IssuePurchaseQuote( Connection caller, string productId, Guid request = default )
	{
		var shop = ShopStartup.Instance;
		shop.TryGet( productId, out var product, out var price );
		issued = new( Guid.NewGuid(), caller.Id, Accounts.Get( caller.Id ), RpConfig.Current, product, price, shop.ApprovalIdentity( productId ), null );
		using ( Rpc.FilterInclude( caller ) ) ShopQuoteIssued( caller, request, issued );
	}

	// Test entry points.
	public void Join( Connection c ) { sessions[c.Id] = new Session(); Connection.All.Add( c ); }
	public void Name( Connection c, string name ) => characterNames.All[c.Id] = name;
	public void Business_( string id, string name ) => businessBook.All[id] = new( name );
	internal ProfileJournal Journal => profiles.store;
	internal Profiles Sessions => profiles;
	internal AccountStore Money => Accounts;
	public void List( Connection c, Guid request ) => PropertyAccessListOnHost( c, request );
	public void Change( Connection c, string property, long account, byte right, bool allow, Guid review ) => PropertyAccessChangeOnHost( c, property, account, right, allow, Guid.NewGuid(), review );
	public void ReadReceipts( Connection c, int page ) => MyReceiptsOnHost( c, page, Guid.NewGuid() );
	public void Review( Connection c, string product, int quantity ) => ShopQuantityReview( c, product, quantity, Guid.NewGuid() );
	// Confirm: the first unit as Server commits it, then the product's hook buys the rest.
	public string Confirm( Connection c )
	{
		var q = issued;
		if ( !Accounts.TryPurchase( c.Id, q.Product.Id, q.Price.Cost, PurchaseQuotes.StackMax, Guid.NewGuid() ) ) return "declined";
		var message = "one";
		ShopQuoteCompleted( c, q, q.Product, q.Price, ref message );
		return message;
	}
}
