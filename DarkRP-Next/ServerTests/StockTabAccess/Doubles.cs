public enum DrnStoreRefusal { None, Unavailable, Busy, NoPermission }
public enum DrnBusinessPermission { Sell, Stock, Prices }
public sealed class Connection { public Guid Id = Guid.NewGuid(); public static Connection Local = new(); }
public sealed class DrnStoreSite { public string SiteId = "drn.dev_store"; }
public static class DrnStoreRules { public static string PackStock( string rows ) => rows; }
public static class Rpc { public static IDisposable FilterInclude( Connection c ) => new Nothing(); private sealed class Nothing : IDisposable { public void Dispose() { } } }
/// <summary>The business book: what each account may do, and who is on duty (which stock and prices never ask).</summary>
public static class Businesses
{
	public static bool LedgerReady = true;
	public static readonly HashSet<(Connection, DrnBusinessPermission)> Allowed = new();
	public static bool Can( Connection who, string business, DrnBusinessPermission p ) => Allowed.Contains( (who, p) );
}
public sealed partial class Adapter { }
public sealed partial class GameManager
{
	public DrnStoreRefusal Answer;
	public bool Listed, Changed;
	public static (bool Owner, bool Employee, bool OnDuty, int Markup) DevBusinessState;
	private object Scene;
	private object StoreForBusiness( Connection caller, string business, out Adapter staff, out DrnStoreRefusal refusal )
	{ staff = new Adapter(); refusal = DrnStoreRefusal.None; return this; }
	private bool StoreStaffCheck( Adapter staff, Func<Adapter, bool> ask ) => ask( staff );
	private void SendStoreStaffResult( Connection c, Guid request, DrnStoreRefusal refusal, string product ) => Answer = refusal;
	private void ReceiveStoreStock( Guid to, Guid request, string business, string rows ) => Listed = true;
	private string StoreStockRows( object spawn ) => "rows";
	private DrnStoreRefusal StoreRestockCore( Connection c, object spawn, Adapter staff, string product, int amount, out int left ) { left = 0; Changed = true; return DrnStoreRefusal.None; }
	private DrnStoreRefusal StorePriceCore( Connection c, object spawn, string product, int amount, out int price ) { price = amount; Changed = true; return DrnStoreRefusal.None; }
	private object DevSessionFor( Connection c ) => this;
	private bool DevPaced( object dev ) => true;
	private DrnStoreSite DevTestStore( object scene ) => new();
	public void List( Connection c ) { Listed = false; Answer = DrnStoreRefusal.None; StoreStockListOnHost( c, "shop", Guid.NewGuid() ); }
	public void Change( Connection c, string action ) { Changed = false; StoreStockChangeOnHost( c, action, "shop", "goods.apple", 7, Guid.NewGuid() ); }
	public DrnStoreRefusal Dev() { DevStockStore( Connection.Local, "dev.store", out var refusal ); return refusal; }
}
