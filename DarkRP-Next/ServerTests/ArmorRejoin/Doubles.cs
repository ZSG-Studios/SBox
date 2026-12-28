// Stand-ins for the engine, the account and everything around the copied equipment methods.
using DarkRPNext;

static class Application { public static bool IsDedicatedServer = true; }
static class Networking { public static bool IsHost = true; }
static class RealTime { public static double NowDouble = 100; }

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public (long Value, int Unused) SteamId;
}

sealed class NetworkAccess { public Connection Owner; }
sealed class Player
{
	public object Scene;
	public float Health = 100, Armour, MaxArmour = 100;
	public NetworkAccess Network = new();
	public static readonly Dictionary<Connection, Player> All = new();
	public static Player FindForConnection( Connection c ) => All.GetValueOrDefault( c );
}
static class Valid { public static bool IsValid( this Player player ) => player is not null; }
sealed class BaseCombatWeapon { }

static class DrnItems
{
	public static DrnItemDefinition Resolve( string product, bool meal ) => new() { Id = product, ArmorPoints = 50 };
}

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal Connection Owner;
		internal double EquipmentRetry, WearSaveAt;
		internal DrnEquipmentState Equipment;
		internal long EquipmentRevision = -1, ShapeRevision = -1, ReconciledSequence = -1;
		internal Player EquipmentPawn;
		internal bool ArmorApplied, WearPending;
		internal Guid SuspendedArmor;
		internal float AppliedArmour, WearCarry;
		internal Dictionary<Guid, (string Product, int Condition)> WearFloor;
		internal Dictionary<string, BaseCombatWeapon> GrantedWeapons;
	}
	private sealed class PendingWear
	{
		internal Dictionary<Guid, (string Product, int Condition)> Floor;
		internal LinkedListNode<long> Retry;
	}
	private const double WearSaveInterval = 2.0;
	private readonly Dictionary<long, PendingWear> disconnectedWear = new();
	private readonly LinkedList<long> wearRetries = new();
	private double nextWearRetry;

	internal object Scene = new();
	private readonly Dictionary<Guid, Session> sessions = new();

	partial void LeaveEquipment( Connection owner, Session departing );
	private bool OwnsActiveScene() => true;
	private bool ProfileReady( Connection c ) => true;
	private void SendEquipmentUpdate( Connection c, Session s, Guid request, string status ) { }
	private void PushShortcutAvailability( Connection c, Session s ) { }
	private Task GrantWeaponsAfterLoadout( Session s, Player pawn ) => Task.CompletedTask;

	// ---------- the test's side ----------
	internal (Connection Owner, Player Pawn) Join( long account )
	{
		var owner = new Connection { SteamId = (account, 0) };
		sessions[owner.Id] = new() { Owner = owner };
		return (owner, Spawn( owner ));
	}
	// What EquipmentSpawned does around its job and ownership recheck (ServerTests/EquipmentRules).
	internal Player Spawn( Connection owner )
	{
		var pawn = Player.All[owner] = new Player { Scene = Scene };
		pawn.Network.Owner = owner;
		var session = sessions[owner.Id];
		if ( LoadEquipment( owner, session ) ) AttachPawn( session, pawn );
		return pawn;
	}
	internal void Hurt( Player pawn, float armour )
	{
		pawn.Armour -= armour;
		SampleWear( sessions[pawn.Network.Owner.Id], pawn, false );
	}
	internal void Die( Player pawn ) { pawn.Health = 0; EquipmentDied( pawn ); }
	internal void Leave( Connection owner )
	{
		LeaveEquipment( owner, sessions[owner.Id] );
		sessions.Remove( owner.Id );
	}
	internal void Stop() => SaveWearOnShutdown();
}
