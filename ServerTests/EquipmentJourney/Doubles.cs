// Stand-ins for the engine, the account, the store and the item registry around the copied host methods.
using DarkRPNext;

static class Application { public static bool IsDedicatedServer = true; }
static class Networking { public static bool IsHost = true; }
static class RealTime { public static double NowDouble = 100; }
static class Log { public static void Warning( string text ) { } }

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public bool IsActive = true;
	public (long Value, int Unused) SteamId;
}

static class Rpc
{
	private sealed class Scope : IDisposable { public void Dispose() { } }
	public static IDisposable FilterInclude( Connection to ) => new Scope();
}

sealed record Net( Connection Owner );

sealed class Player
{
	public static readonly Dictionary<Connection, Player> All = new();
	public static Player FindForConnection( Connection c ) => All.GetValueOrDefault( c );
	public object Scene;
	public float Health = 100, Armour, MaxArmour = 100;
	public Net Network;
}

static class PlayerValid { public static bool IsValid( this Player player ) => player is not null; }

sealed class BaseCombatWeapon { }
sealed class Profile { public readonly Dictionary<string, int> Inventory = new(); public long Sequence = 7, Account; public string Job = "drn.citizen"; }
static class Accounts
{
	public static readonly Dictionary<Guid, Profile> All = new();
	public static Profile Get( Guid id ) => All.GetValueOrDefault( id );
}

// One record per account with a revision, as the real store keeps it on disk.
static class DrnEquipmentStore
{
	public static bool Fail;
	public static readonly Dictionary<long, (long Revision, string Raw)> Records = new();
	public static bool TryRead( long account, out long revision, out string raw )
	{
		(revision, raw) = Records.TryGetValue( account, out var r ) ? r : (0, "");
		return !Fail;
	}
	public static bool TryCommit( long account, long expected, string raw, out long saved )
	{
		saved = expected;
		if ( Fail || expected != (Records.TryGetValue( account, out var r ) ? r.Revision : 0) ) return false;
		Records[account] = (saved = expected + 1, raw);
		return true;
	}
}

static class DrnItems
{
	public static int Generation = 1;
	public static readonly Dictionary<string, DrnItemDefinition> Defined = new();
	public static IReadOnlyList<DrnEquipmentSlotDefinition> Slots => DrnEquipmentSlotDefinition.BuiltIn;
	public static DrnEquipmentSlotDefinition GetSlot( string id ) => Slots.FirstOrDefault( s => s.Id == id );
	public static DrnItemDefinition Resolve( string product, bool meal ) => Defined.GetValueOrDefault( product ) ?? new() { Id = product };
}

static class Rp { public static class Server { public static bool HasStaffCapability( Connection c, string capability ) => false; } }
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
		internal Connection Owner;
		internal double EquipmentNext, EquipmentRetry, WearSaveAt, EquipmentPawnCheck;
		internal Guid EquipmentRequestId, SuspendedArmor;
		internal DrnEquipmentState Equipment;
		internal long EquipmentRevision = -1, ShapeRevision = -1, ReconciledSequence = -1;
		internal int ReconciledGeneration = -1;
		internal string ReconciledJob;
		internal Player EquipmentPawn;
		internal bool ArmorApplied, WearPending;
		internal float AppliedArmour, WearCarry;
		internal Dictionary<Guid, (string Product, int Condition)> WearFloor;
		internal HashSet<Guid> GrantedWeapons;
	}

	private const double WearSaveInterval = 2.0;
	internal object Scene = new();
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly ProfileList profiles = new();
	internal string LastStatus;
	internal IReadOnlyList<DrnTrackedUnitView> LastUnits;

	private sealed class ProfileList { public Func<long, string, int> ReservedUnits; }
	private int ReservedFor( long account, string product ) => 0;
	private bool OwnsActiveScene() => true;
	private bool EquipmentEnabled() => true;
	private bool ProfileReady( Connection c ) => c is not null && Accounts.Get( c.Id ) is not null;
	private bool CurrentEquipmentSession( Connection c, Session s ) => ReferenceEquals( sessions.GetValueOrDefault( c.Id ), s );
	private DrnItemDefinition ItemFor( Session s, Profile p, string product ) => DrnItems.Resolve( product, false );
	private static string SessionJobId( Profile p, Session s ) => p.Job;
	private string ItemName( string id, ProductCatalog products ) => "";
	private void SyncWeapons( Session s, Player pawn ) { }
	private void PushShortcutAvailability( Connection c, Session s ) { }
	private Task GrantWeaponsAfterLoadout( Session s, Player pawn ) => Task.CompletedTask;
	partial void LeaveEquipment( Connection owner, Session departing );

	private void ReceiveEquipment( Guid owner, Guid request, long revision, string slots, string units, string status )
	{
		LastStatus = status;
		LastUnits = DrnInventoryWire.DecodeUnits( units );
	}

	// ---------- the test's side ----------
	internal (Connection Owner, Player Pawn) Join( long account, Profile profile )
	{
		var owner = new Connection { SteamId = (account, 0) };
		Accounts.All[owner.Id] = profile;
		sessions[owner.Id] = new() { Owner = owner };
		return (owner, Spawn( owner ));
	}
	internal Player Spawn( Connection owner )
	{
		var pawn = Player.All[owner] = new Player { Scene = Scene, Network = new( owner ) };
		EquipmentSpawned( pawn );
		return pawn;
	}
	internal void Die( Player pawn ) { pawn.Health = 0; EquipmentDied( pawn ); }
	internal void Leave( Connection owner )
	{
		LeaveEquipment( owner, sessions[owner.Id] );
		sessions.Remove( owner.Id );
		Accounts.All.Remove( owner.Id );
		Player.All.Remove( owner );
		owner.IsActive = false;
	}
	internal string Send( Connection owner, string operation, string slot = "armor", string product = "" )
	{
		RealTime.NowDouble += 1;
		LastStatus = null;
		HandleEquipment( owner, Guid.NewGuid(), Math.Max( 0, sessions[owner.Id].ShapeRevision ), operation, slot, product, Guid.Empty );
		return LastStatus;
	}
}
