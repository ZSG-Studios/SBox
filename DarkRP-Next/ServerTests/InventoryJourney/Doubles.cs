// Stand-ins for the engine, the account and everything around the two layout handlers. One player, in one process:
// the client's LayoutRequest runs the host handler at once and the host's reply comes straight back.
using DarkRPNext;
using DarkRPNext.Client;
using Sandbox;

namespace Sandbox
{
	class Scene { }
	static class Application { public static bool IsDedicatedServer; }
	static class Networking { public static bool IsHost = true; }
	static class RealTime { public static double NowDouble = 100; }
	[Flags] enum NetFlags { HostOnly = 1 }
	static class Rpc
	{
		[AttributeUsage( AttributeTargets.Method )] public sealed class HostAttribute : Attribute { }
		[AttributeUsage( AttributeTargets.Method )] public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } }
		public static Connection Caller => Connection.Local;
		public static IDisposable FilterInclude( Connection owner ) => new MemoryStream();
	}
	struct SteamIdValue { public long Value; }
	class Connection
	{
		public static Connection Local;
		public static Connection Find( Guid id ) => Local?.Id == id ? Local : null;
		public Guid Id = Guid.NewGuid();
		public SteamIdValue SteamId = new() { Value = 76561198000000006 };
		public bool IsActive = true;
	}
	class NetworkAccess { public Connection Owner; }
	class Component
	{
		public bool Active = true;
		public NetworkAccess Network = new();
		public Scene Scene;
	}
	class GameObject { public string PrefabInstanceSource; public bool IsDestroyed; }
	class BaseCombatWeapon : Component { public GameObject GameObject = new(); public PlayerInventory Inventory; public string DisplayName = ""; }
	class Toolgun : BaseCombatWeapon { public void SetToolMode( string mode ) => throw new Exception( "a tool mode was set" ); }
	class ToolMode { public Type TargetType; public string ClassName = "", Name = ""; }
	class PlayerInventory : Component
	{
		public Player Player;
		public readonly List<BaseCombatWeapon> Weapons = new();
		public BaseCombatWeapon ActiveWeapon;
		public int Switches;
		public bool HasWeapon<T>() where T : BaseCombatWeapon => Weapons.OfType<T>().Any();
		public T GetWeapon<T>() where T : BaseCombatWeapon => Weapons.OfType<T>().FirstOrDefault();
		public void SwitchWeapon( BaseCombatWeapon weapon ) { ActiveWeapon = weapon; Switches++; }
	}
	class Player : Component
	{
		public static Player Local;
		public float Health = 100;
		public PlayerInventory Bag;
		public static Player FindForConnection( Connection owner ) => Local;
		public static Player FindLocalPlayer() => Local;
		public T GetComponent<T>() where T : class => Bag as T;
	}
	class TypeLibraryStandin
	{
		public IEnumerable<T> GetTypes<T>() => Array.Empty<T>();
		public T GetType<T>( string name ) where T : class => null;
	}
	class LanguageStandin { public string GetPhrase( string phrase ) => phrase; }
	static class Game { public static TypeLibraryStandin TypeLibrary = new(); public static LanguageStandin Language = new(); }
	static class Valid
	{
		public static bool IsValid( this Component component ) => component != null;
	}
}

namespace DarkRPNext
{
	static class DrnToolPolicy { public static bool Allows( string name ) => false; }
	static class DrnToolAccess { public static bool Allows( string name, Connection who ) => true; }
	// Storage has its own suite (Gameplay: LayoutStoreChecks).
	static class DrnLayoutStore
	{
		public static long Revision;
		public static string Raw = "";
		public static bool TryRead( long account, out long revision, out string raw ) { revision = Revision; raw = Raw; return true; }
		public static bool TryCommit( long account, long expected, string next, out long saved )
		{
			saved = Revision;
			if ( expected != Revision ) return false;
			Raw = next;
			saved = ++Revision;
			return true;
		}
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

namespace DarkRPNext.Client
{
	// The notification card a refused hotbar edit raises; the queue rules are ServerTests/Notify.
	static class DrnNotify
	{
		public static readonly List<string> Shown = new();
		public static bool Show( DrnNotifyKind kind, string title, string detail = null, string key = null ) { Shown.Add( title ); return true; }
	}

	static class DrnHudMount { public static bool InSession( Scene scene, Connection owner ) => true; }
	static class DrnItemPresentation { public static string Name( string id ) => id[(id.IndexOf( '.' ) + 1)..].Replace( '_', ' ' ); }
	// The grid's rows: what the player owns, as the host's browse reply would describe it.
	static class DrnInventoryBrowser
	{
		public static readonly Dictionary<string, DrnInventoryRow> Rows = new();
		public static DrnInventoryRow Find( string id ) => Rows.GetValueOrDefault( id );
	}

	enum Zone { Item, Weapon, Equip, Hotbar, Ground }
	sealed record Cell( Zone Zone, string Id, int Index = -1 );

	// The page's own state around the copied members.
	sealed partial class Page
	{
		// Set by the page's "Back to inventory"; clicking the same item again clears it.
		private Cell viewDismissed;
		public Cell selected;
		private DrnLayout editorLayout, blockedLayout;
		private int carry = -1, keptCursor = -1, pendingFirst = -1, pendingLast = -1, inventorySession;
		private string confirmClear = "", dropNotice = "", useNotice = "", hotbarNotice = "";
		private object dragging;
		private bool swapEnds;
		public string Notice => hotbarNotice;
		private bool Allowed() => true;
		private void StateHasChanged() { }
		private void Answered( int session, PlayerInventory owner ) { }
		public void Click( Cell cell ) { SyncHotbarEditor(); Select( cell ); }
		public bool Keys( bool left = false, bool right = false, bool swap = false, bool pick = false, bool clear = false ) =>
			EditHotbar( left, right, swap, pick, clear );
		public void Refresh() => SyncHotbarEditor();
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

	public static GameManager Current;
	internal Scene Scene;
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Ledger Accounts = new();
	internal Dictionary<string, int> Owned => Accounts[Connection.Local.Id].Inventory;
	internal int Consumed, Toggled, Requests;

	internal void Join( Connection owner, Dictionary<string, int> inventory )
	{
		sessions[owner.Id] = new();
		Accounts[owner.Id] = new() { Inventory = inventory };
	}

	// What the editor's dev build does with the request: the same host handler, as a dedicated server.
	private void DevLayout( Connection caller, Guid request, long expected, string operation, int a, int b, string id )
	{
		Requests++;
		Application.IsDedicatedServer = true;
		try { HandleLayout( caller, request, expected, operation, a, b, id ); }
		finally { Application.IsDedicatedServer = false; }
	}

	private bool ProfileReady( Connection owner ) => true;
	private bool HasLocalRecipient( Guid recipient ) => Connection.Local?.Id == recipient;
	private Player LivePawn( Connection owner ) => Player.Local;
	private bool IsApprovedMeal( Session session, Profile profile, string product ) => product.StartsWith( "food." ) && profile.Inventory.GetValueOrDefault( product ) > 0;
	private bool IsConsumable( string product ) => false;
	private bool EquipmentEnabled() => true;
	private bool EquipmentShortcutEligible( Connection owner, Session session, Profile profile, string product ) => false;
	private (bool CanEquip, string Slot) ItemFor( Session session, Profile profile, string product ) => (false, "");
	private bool ItemRestricted( Connection owner, Session session, Profile profile, (bool CanEquip, string Slot) item ) => false;
	private string ToggleEquipmentShortcut( Connection owner, Session session, string product ) { Toggled++; return ""; }
	private bool TryConsumeItem( Connection owner, string product, out string result ) { Consumed++; result = ""; return true; }
}
