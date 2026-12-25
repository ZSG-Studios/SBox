// Stand-ins for the engine and the account around the host's layout handler.
using DarkRPNext;
using Sandbox;

namespace Sandbox
{
	class Scene { }
	static class Application { public static bool IsDedicatedServer = true; }
	static class Networking { public static bool IsHost = true; }
	static class RealTime { public static double NowDouble = 100; }
	static class Rpc { public static IDisposable FilterInclude( Connection owner ) => new MemoryStream(); }
	struct SteamIdValue { public long Value; }
	class Connection
	{
		public static readonly Dictionary<Guid, Connection> All = new();
		public static Connection Find( Guid id ) => All.GetValueOrDefault( id );
		public Guid Id = Guid.NewGuid();
		public SteamIdValue SteamId;
		public bool IsActive = true;
	}
	class NetworkAccess { public Connection Owner; }
	class Component { public bool Active = true; public NetworkAccess Network = new(); public Scene Scene; }
	class GameObject { public string PrefabInstanceSource; public bool IsDestroyed; }
	class BaseCombatWeapon : Component { public GameObject GameObject = new(); public PlayerInventory Inventory; public string DisplayName = ""; }
	class Toolgun : BaseCombatWeapon { public void SetToolMode( string mode ) { } }
	class ToolMode { public Type TargetType; public string ClassName = "", Name = ""; }
	class PlayerInventory : Component
	{
		public Player Player;
		public readonly List<BaseCombatWeapon> Weapons = new();
		public BaseCombatWeapon ActiveWeapon;
		public bool HasWeapon<T>() where T : BaseCombatWeapon => Weapons.OfType<T>().Any();
		public T GetWeapon<T>() where T : BaseCombatWeapon => Weapons.OfType<T>().FirstOrDefault();
		public void SwitchWeapon( BaseCombatWeapon weapon ) => ActiveWeapon = weapon;
	}
	class Player : Component
	{
		public static readonly Dictionary<Connection, Player> All = new();
		public float Health = 100;
		public PlayerInventory Bag;
		public static Player FindForConnection( Connection owner ) => All.GetValueOrDefault( owner );
		public static Player FindLocalPlayer() => null;
		public T GetComponent<T>() where T : class => Bag as T;
	}
	class TypeLibraryStandin
	{
		public IEnumerable<T> GetTypes<T>() => Array.Empty<T>();
		public T GetType<T>( string name ) where T : class => null;
	}
	class LanguageStandin { public string GetPhrase( string phrase ) => phrase; }
	static class Game { public static TypeLibraryStandin TypeLibrary = new(); public static LanguageStandin Language = new(); }
	static class Valid { public static bool IsValid( this Component component ) => component != null; }
}

namespace DarkRPNext
{
	static class DrnToolPolicy { public static bool Allows( string name ) => false; }
	static class DrnToolAccess { public static bool Allows( string name, Connection who ) => true; }
	// Weapon and tool shortcuts are not saved by this suite; only food keys are.
	static class DrnShortcuts
	{
		public static string Weapon( BaseCombatWeapon item ) => "";
		public static BaseCombatWeapon Owned( PlayerInventory bag, string key ) => null;
		public static string Tool( string key ) => null;
	}
	static class DrnLayoutReconcile
	{
		public static DrnLayout RetireGoneGear( DrnLayout layout, IReadOnlyDictionary<string, int> owned, Func<string, bool> equippable, out int count ) { count = 0; return null; }
	}
	static class DrnItems
	{
		public static bool TryGet( string product, out object item ) { item = null; return false; }
		public static (bool CanEquip, string Slot) Resolve( string product, bool fallback ) => (false, "");
	}
}

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal object Needs = new();
		internal Gear Equipment;
	}
	private sealed class Gear { public (string Product, int Unused)? InSlot( string slot ) => null; }
	private sealed class Profile { public Dictionary<string, int> Inventory = new(); }
	private sealed class Ledger : Dictionary<Guid, Profile> { public Profile Get( Guid id ) => TryGetValue( id, out var profile ) ? profile : null; }
	private sealed class Config { public bool Enabled( string feature ) => true; }
	private static class RpConfig { public static readonly Config Current = new(); public static bool EnsureLoaded() => true; }
	private sealed class Shop { public object ApprovalIdentity( string product ) => product; }
	private static class ShopStartup { public static Shop Get( Scene scene ) => new(); }
	private sealed class Food { public bool TryGetPoints( string product, out int points ) { points = 1; return product.StartsWith( "food." ); } }
	private readonly (Food Food, int Unused) needsSetup = (new Food(), 0);

	internal Scene Scene = new();
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Ledger Accounts = new();

	internal sealed record Reply( long Version, string Layout, string Status );
	internal Reply Last;
	private void ReceiveLayout( Guid owner, Guid request, long version, string layout, string status, string page, int start, int total,
		string tools, string stock, string availability ) => Last = new( version, layout, status );
	private void ReceiveLayoutAvailability( Guid owner, long version, string availability ) { }
	private void ReceiveLayoutTools( Guid owner, string tools ) { }

	// A machine joining the account: its own connection, session and pawn.
	internal Connection Join( long account )
	{
		var owner = new Connection { SteamId = new() { Value = account } };
		Connection.All[owner.Id] = owner;
		sessions[owner.Id] = new();
		Accounts[owner.Id] = new() { Inventory = new() { ["food.apple"] = 2, ["food.bread"] = 2 } };
		var pawn = Player.All[owner] = new Player { Scene = Scene };
		pawn.Bag = new PlayerInventory { Scene = Scene, Player = pawn };
		pawn.Network.Owner = pawn.Bag.Network.Owner = owner;
		return owner;
	}
	internal Reply Send( Connection owner, long expected, string operation, int cell = 0, string id = "" )
	{
		RealTime.NowDouble += 1;
		Last = null;
		HandleLayout( owner, Guid.NewGuid(), expected, operation, cell, 0, id );
		return Last;
	}

	private bool ProfileReady( Connection owner ) => true;
	private Player LivePawn( Connection owner ) => Player.FindForConnection( owner );
	private bool IsApprovedMeal( Session session, Profile profile, string product ) => product.StartsWith( "food." ) && profile.Inventory.GetValueOrDefault( product ) > 0;
	private bool IsConsumable( string product ) => false;
	private bool EquipmentEnabled() => true;
	private bool EquipmentShortcutEligible( Connection owner, Session session, Profile profile, string product ) => false;
	private (bool CanEquip, string Slot) ItemFor( Session session, Profile profile, string product ) => (false, "");
	private bool ItemRestricted( Connection owner, Session session, Profile profile, (bool CanEquip, string Slot) item ) => false;
	private string ToggleEquipmentShortcut( Connection owner, Session session, string product ) => "";
	private bool TryConsumeItem( Connection owner, string product, out string result ) { result = ""; return true; }
}
