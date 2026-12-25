// Stand-ins for the engine, the account and everything around the copied equipment methods (after ArmorRejoin).
using DarkRPNext;

static class Application { public static bool IsDedicatedServer = true; }
static class Networking { public static bool IsHost = true; }
static class RealTime { public static double NowDouble = 100; }

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public (long Value, int Unused) SteamId;
}

public sealed class NetworkAccess { public Connection Owner; }
public sealed class Player
{
	public Scene Scene;
	public PlayerData PlayerData = new();
	public float Health = 100, Armour, MaxArmour = 100;
	public NetworkAccess Network = new();
	public static readonly Dictionary<Connection, Player> All = new();
	public static Player FindForConnection( Connection c ) => All.GetValueOrDefault( c );
}
static class Valid
{
	public static bool IsValid( this Player player ) => player is not null;
	public static bool IsValid( this PlayerData data ) => data is not null;
}
sealed class BaseCombatWeapon { }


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

	internal Scene Scene = new();
	internal static GameManager Current;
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

// ---------- what the worn-armor files add ----------
public sealed class Scene { }
public sealed partial class PlayerData { }
[AttributeUsage( AttributeTargets.Property )] sealed class SyncAttribute( SyncFlags flags ) : Attribute { public SyncFlags Flags = flags; }
enum SyncFlags { FromHost }
class GameObjectSystem( Scene scene )
{
	public enum Stage { StartUpdate }
	public Scene Scene = scene;
	public Action Tick;
	public int Order;
	protected void Listen( Stage stage, int order, Action run, string name ) { Order = order; Tick = run; }
}
sealed record ProductDefinition( int Version, string Id, string Name, string Description );
static class CompiledProducts
{
	public static readonly List<ProductDefinition> All = new();
	public static string Refuse;
	sealed class Handle : IDisposable { public void Dispose() { } }
	public static bool TryRegister( ProductDefinition product, out IDisposable registration, out string error )
	{
		registration = new Handle(); error = product.Id == Refuse ? "taken" : null;
		if ( error is null ) All.Add( product );
		return error is null;
	}
}
public sealed partial class GameManager
{
	/// <summary>Swap what the stored record wears, the way the equip request does: change it, then apply.</summary>
	internal void Wear( Player pawn, string product )
	{
		var session = sessions[pawn.Network.Owner.Id];
		session.Equipment = product is null
			? session.Equipment.Unequip( "armor", FullCondition, out _ )
			: session.Equipment.Equip( "armor", product, Guid.Empty, 1, FullCondition, Guid.NewGuid, out _ );
		ApplyArmor( session, pawn );
	}
	internal void Unreadable( Player pawn ) { var s = sessions[pawn.Network.Owner.Id]; s.Equipment = null; s.ArmorApplied = false; }
	internal void NotApplied( Player pawn ) => sessions[pawn.Network.Owner.Id].ArmorApplied = false;
	internal void Despawn( Player pawn ) => sessions[pawn.Network.Owner.Id].EquipmentPawn = null;
}
