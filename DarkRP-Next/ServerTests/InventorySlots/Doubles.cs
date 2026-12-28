// Stand-ins for what the copied host methods touch: the engine, the account, the store and the item registry.
using DarkRPNext;

static class Application { public static bool IsDedicatedServer = true; }
static class Networking { public static bool IsHost = true; }
static class RealTime { public static double NowDouble; }

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public bool IsActive = true;
	public (long Value, int Unused) SteamId;
}

static class Rpc
{
	public static Connection Target;
	private sealed class Scope : IDisposable { public void Dispose() => Target = null; }
	public static IDisposable FilterInclude( Connection to ) { Target = to; return new Scope(); }
}

sealed class Player
{
	public static readonly Dictionary<Connection, Player> All = new();
	public static Player FindForConnection( Connection c ) => All.GetValueOrDefault( c );
	public object Scene;
	public float Health = 100, Armour, MaxArmour = 100;
	public (Connection Owner, int Unused) Network;
	public bool IsValid() => true;
}

sealed class BaseCombatWeapon { }

sealed class Profile { public readonly Dictionary<string, int> Inventory = new(); public long Sequence = 7, Account; public string Job = "drn.citizen"; }
static class Accounts
{
	public static readonly Dictionary<Guid, Profile> All = new();
	public static Profile Get( Guid id ) => All.GetValueOrDefault( id );
}

static class DrnEquipmentStore
{
	public static bool Fail;
	public static long Revision;
	public static bool TryCommit( long account, long expected, string raw, out long saved )
	{
		saved = Fail ? expected : ++Revision;
		return !Fail;
	}
}

static class DrnItems
{
	public static readonly Dictionary<string, DrnItemDefinition> Defined = new();
	public static IReadOnlyList<DrnEquipmentSlotDefinition> Slots => DrnEquipmentSlotDefinition.BuiltIn;
	public static DrnEquipmentSlotDefinition GetSlot( string id ) => Slots.FirstOrDefault( s => s.Id == id );
	public static DrnItemDefinition Resolve( string product, bool meal ) => Defined.GetValueOrDefault( product ) ?? new() { Id = product };
}

static class Rp
{
	public static class Server
	{
		public static readonly HashSet<string> Capabilities = new();
		public static bool HasStaffCapability( Connection c, string capability ) => Capabilities.Contains( capability );
	}
}

static class RpConfig { public static Settings Current = new(); public sealed class Settings { public bool CanDiscardProduct( string id ) => true; } }
sealed class ProductCatalog { public (DrnItemDefinition Definition, string Unused) Resolve( string id ) => (null, null); }
sealed class ShopStartup
{
	public static ShopStartup Get( object scene ) => null;
	public bool TryGetApprovedProducts( out ProductCatalog products ) { products = null; return false; }
}
static class NameExtensions { public static string DisplayName( this DrnItemDefinition item ) => ""; }

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal double EquipmentNext, BrowseNext, EquipmentRetry, WearSaveAt;
		internal Guid EquipmentRequestId, BrowseRequestId, SuspendedArmor;
		internal DrnEquipmentState Equipment;
		internal long EquipmentRevision = -1, ShapeRevision = -1;
		internal Player EquipmentPawn;
		internal bool ArmorApplied, WearPending;
		internal float AppliedArmour, WearCarry;
		internal Dictionary<Guid, (string Product, int Condition)> WearFloor;
		internal HashSet<string> ProtectedDiscards = null;
	}

	private const double WearSaveInterval = 2.0;
	private const int InventoryBrowseMax = 64;
	internal object Scene = new();
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly ProfileList profiles = new();
	private readonly Labels inventoryLabels = new();
	internal bool Enabled = true;
	internal int WeaponSyncs, ShortcutPushes;
	internal readonly Dictionary<long, HashSet<string>> Favorites = new();

	private sealed class ProfileList { public Func<long, string, int> ReservedUnits; }
	private sealed class Labels { public bool TryRefresh( out string error ) { error = null; return true; } public string Get( string id, bool french ) => null; }

	private bool EquipmentEnabled() => Enabled;
	private bool ProfileReady( Connection c ) => c is not null && Accounts.Get( c.Id ) is not null;
	private bool CurrentEquipmentSession( Connection c, Session s ) => ReferenceEquals( sessions.GetValueOrDefault( c.Id ), s );
	private bool LoadEquipment( Connection c, Session s )
	{
		if ( s.Equipment is null ) { s.Equipment = DrnEquipmentState.Empty; s.EquipmentRevision = s.ShapeRevision = DrnEquipmentStore.Revision; }
		return true;
	}
	// The job and ownership recheck of a reconcile is ServerTests/EquipmentRules.
	private void ReconcileEquipment( Connection c, Session s, bool force, bool pushShortcuts = true ) { }
	private bool IsApprovedMeal( Session s, Profile p, string product ) => false;
	private DrnItemDefinition ItemFor( Session s, Profile p, string product ) => DrnItems.Resolve( product, false );
	private static string SessionJobId( Profile p, Session s ) => p.Job;
	private string ItemName( string id, ProductCatalog products ) => "";
	private DrnItemFlags FavoriteFlag( long account, string id ) =>
		Favorites.GetValueOrDefault( account )?.Contains( id ) == true ? DrnItemFlags.Favorite : DrnItemFlags.None;
	private int ReservedFor( long account, string product ) => 0;
	private void AttachPawn( Session s, Player pawn ) => s.EquipmentPawn = pawn;
	private void SyncWeapons( Session s, Player pawn ) => WeaponSyncs++;
	private void PushShortcutAvailability( Connection c, Session s ) => ShortcutPushes++;

	// ---------- what a client receives ----------
	internal sealed record Equipment( Connection To, long Revision, IReadOnlyList<DrnEquipmentSlotView> Slots, IReadOnlyList<DrnTrackedUnitView> Units, string Status );
	internal sealed record Browse( Connection To, long Revision, int Offset, int Total, IReadOnlyList<DrnInventoryRow> Rows, IReadOnlyList<string> Categories, string Status );
	internal Equipment LastEquipment;
	internal Browse LastBrowse;

	private void ReceiveEquipment( Guid owner, Guid request, long revision, string slots, string units, string status ) =>
		LastEquipment = new( Rpc.Target, revision, DrnInventoryWire.DecodeSlots( slots ), DrnInventoryWire.DecodeUnits( units ), status );
	private void ReceiveInventoryBrowse( Guid owner, Guid request, long revision, int offset, int total, string rows, string categories, string status ) =>
		LastBrowse = new( Rpc.Target, revision, offset, total, DrnInventoryWire.DecodeRows( rows ), DrnInventoryWire.DecodeCategories( categories ), status );

	// ---------- the test's side ----------
	internal (Connection Owner, Player Pawn, Profile Profile) Join( long account )
	{
		var owner = new Connection { SteamId = (account, 0) };
		var profile = Accounts.All[owner.Id] = new Profile { Account = account };
		sessions[owner.Id] = new();
		var pawn = Player.All[owner] = new Player { Scene = Scene, Network = (owner, 0) };
		return (owner, pawn, profile);
	}
	internal Equipment Send( Connection owner, string operation = "read", string slot = "", string product = "", long? expected = null, Guid request = default, double wait = 1 )
	{
		RealTime.NowDouble += wait;
		LastEquipment = null;
		HandleEquipment( owner, request == default ? Guid.NewGuid() : request, expected ?? Math.Max( 0, sessions[owner.Id].ShapeRevision ), operation, slot, product, Guid.Empty );
		return LastEquipment;
	}
	internal Browse Ask( Connection owner, string category = "", string query = "", int offset = 0, int count = 64 )
	{
		RealTime.NowDouble += 1;
		LastBrowse = null;
		HandleInventoryBrowse( owner, Guid.NewGuid(), offset, count, query, category, (int)DrnInventorySort.Name );
		return LastBrowse;
	}
	internal string Shortcut( Connection owner, string product ) => ToggleEquipmentShortcut( owner, sessions[owner.Id], product );
}
