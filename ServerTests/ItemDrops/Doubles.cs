// Just enough engine and roleplay host for the real drop and pickup code. No networking, physics or storage.
global using Sandbox;
using DarkRPNext;

namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z )
	{
		public static Vector3 Up => new( 0, 0, 1 );
		public static Vector3 Down => new( 0, 0, -1 );
		public float Length => MathF.Sqrt( x * x + y * y + z * z );
		public Vector3 Normal => this * (1f / Length);
		public float Distance( Vector3 to ) => (this - to).Length;
		public Vector3 WithZ( float height ) => new( x, y, height );
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public static Vector3 operator *( Vector3 a, float s ) => new( a.x * s, a.y * s, a.z * s );
	}
	public readonly record struct Rotation( Vector3 Forward ) { public static Rotation FromYaw( float yaw ) => default; public static Rotation FromRoll( float roll ) => default; public static Rotation operator *( Rotation a, Rotation b ) => a; }
	public record struct Color( float r, float g, float b );
	public record struct Transform( Vector3 Position, Vector3 Forward );
	public struct BBox { public Vector3 Size, Mins, Center; public readonly BBox Rotate( in Rotation rotation ) => this; }

	public sealed class Model
	{
		public bool IsError;
		public BBox Bounds;
		public static Model Load( string path ) => new();
	}

	public sealed class SyncAttribute : Attribute { public SyncAttribute( SyncFlags flags ) { } }
	public enum SyncFlags { FromHost }
	public sealed class TitleAttribute : Attribute { public TitleAttribute( string text ) { } }
	public sealed class CategoryAttribute : Attribute { public CategoryAttribute( string text ) { } }
	public sealed class IconAttribute : Attribute { public IconAttribute( string text ) { } }
	public enum NetFlags { HostOnly }
	[Flags] public enum GameObjectFlags { None = 0, NotSaved = 2 }

	public static class Rpc
	{
		public sealed class HostAttribute : Attribute { }
		public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } }
		public static Connection Caller;
		public static IDisposable FilterInclude( Connection to ) => null;
	}

	public sealed class Connection
	{
		internal static readonly List<Connection> All = new();
		public Guid Id { get; } = Guid.NewGuid();
		public bool IsActive = true;
		public (long Value, int Unused) SteamId;
		public static Connection Find( Guid id ) => All.FirstOrDefault( x => x.Id == id && x.IsActive );
	}

	public static class Time { public static double NowDouble; }
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Game { public static class Random { public static float Float( float from, float to ) => from; } }
	public static class Log
	{
		public static void Info( object text ) { }
		public static void Error( object text ) { }
		public static void Warning( object text ) { }
	}

	public static class ValidExtensions
	{
		public static bool IsValid( this Component c ) => c is { GameObject.IsDestroyed: false };
		public static bool IsValid( this Weapon w ) => w is not null;
	}

	public class Component
	{
		public GameObject GameObject;
		public Vector3 WorldPosition => GameObject.WorldPosition;
		public Scene Scene => GameObject.Scene;
		public bool Active => GameObject is { Enabled: true, IsDestroyed: false };
		protected virtual void OnDestroy() { }
		internal void Destroyed() => OnDestroy();

		public interface IPressable
		{
			Tooltip? GetTooltip( Event e );
			bool CanPress( Event e );
			bool Press( Event e );
			public record struct Tooltip( string Title, string Icon, string Description );
			public record struct Event( object Source );
		}
	}

	public sealed class PlayerController { public bool IsValid() => true; }
	public sealed class ModelRenderer : Component { public Model Model; public Color Tint; }
	public sealed class BoxCollider : Component { public Vector3 Scale, Center; }

	public sealed class ComponentList( GameObject owner )
	{
		internal readonly List<Component> Items = new();
		public T Create<T>() where T : Component, new()
		{
			var made = new T { GameObject = owner };
			Items.Add( made );
			return made;
		}
	}

	public sealed class GameObject
	{
		public Guid Id = Guid.NewGuid();
		public string Name;
		public GameObjectFlags Flags;
		public Scene Scene;
		public bool Enabled, IsDestroyed;
		public Vector3 WorldPosition, LocalScale;
		public Rotation WorldRotation;
		public ComponentList Components;
		public GameObject() => Components = new( this );
		public void NetworkSpawn() { }
		public void Destroy()
		{
			if ( IsDestroyed ) return;
			IsDestroyed = true;
			foreach ( var component in Components.Items ) component.Destroyed();
			Scene.Objects.Remove( this );
		}
	}

	public sealed record TraceResult( bool Hit, Vector3 HitPosition, bool StartedSolid );

	public sealed class SceneTrace
	{
		public TraceResult Next = new( false, default, false );
		public SceneTrace Ray( Vector3 from, Vector3 to ) => this;
		public SceneTrace IgnoreGameObjectHierarchy( GameObject go ) => this;
		public SceneTrace WithoutTags( params string[] tags ) => this;
		public TraceResult Run() => Next;
	}

	public sealed class Scene
	{
		internal readonly List<GameObject> Objects = new();
		public SceneTrace Trace = new();
		public GameObject CreateObject( bool enabled )
		{
			var go = new GameObject { Scene = this, Enabled = enabled };
			Objects.Add( go );
			return go;
		}
		public IEnumerable<T> GetAll<T>() where T : Component =>
			Objects.Where( x => x.Enabled ).SelectMany( x => x.Components.Items ).OfType<T>().ToArray();
	}
}

namespace DarkRPNext
{
	public interface IDrnSafePickup
	{
		string PickupKind { get; }
		bool TryAbsorb( IDrnSafePickup other );
		void OnPickupExpired( string reason );
	}

	public static class DrnWorldPickups
	{
		public const string PickupTag = "drn_pickup", GhostTag = "drn_ghost";
		internal static readonly List<IDrnSafePickup> Registered = new();
		public static bool RegisterPickup( IDrnSafePickup pickup ) { Registered.Add( pickup ); return true; }
	}

	// Stands in for the on-disk revision store, which the Gameplay suite checks. Outlives a GameManager, like the disk.
	internal sealed class DrnRevisionStore( string root, string magic, string extension )
	{
		internal static readonly Dictionary<(string, long), (long Revision, string Payload)> Files = new();
		internal static bool Refuse;
		internal string Magic => magic;
		internal string Extension => extension;
		/// <summary>Refuse the write that would empty this account's list.</summary>
		internal static long RefuseEmptying;

		internal bool TryRead( long account, out long revision, out string payload )
		{
			(revision, payload) = Files.GetValueOrDefault( (root, account), (0, "") );
			return true;
		}

		internal bool TryCommit( long account, long expected, string payload, out long revision )
		{
			revision = 0;
			if ( account == RefuseEmptying && payload == "-" ) return false;
			if ( Refuse || Files.GetValueOrDefault( (root, account) ).Revision != expected || payload is not { Length: > 0 } ) return false;
			revision = expected + 1;
			Files[(root, account)] = (revision, payload);
			return true;
		}
	}

	internal static class Purchase { internal static bool ValidProduct( string id ) => !string.IsNullOrEmpty( id ) && id.Length <= 64; }
	internal sealed record OpenProcess( string Items, string ProductId, int Quantity, long Due );
	internal static class ProfileJournal
	{
		internal const int MaxItemCredit = 64;
		internal static IReadOnlyList<KeyValuePair<string, int>> ParseProcessItems( string items ) => [];
	}

	internal sealed class Profile
	{
		internal long Account;
		internal Dictionary<string, int> Inventory = new();
		internal Dictionary<Guid, OpenProcess> Processes = new();
	}

	// The journal's contract (Profiles.Server.cs): a positive number is a fresh commitment, zero is refused or repeated.
	internal interface IInventoryDebitSession { int TryDebitItem( Guid session, Profile before, string productId, Guid receipt ); }
	internal interface IInventoryCreditSession
	{
		int TryCreditItem( Guid session, Profile before, string productId, int quantity, Guid receipt, Guid reference );
		bool HoldsItemReceipt( Guid session, Profile before, Guid receipt );
	}

	internal sealed class Accounts : IInventoryDebitSession, IInventoryCreditSession
	{
		internal readonly Dictionary<Guid, Profile> Ready = new();
		internal readonly HashSet<(long, Guid)> Receipts = new();
		internal bool Refuse, Throw;
		internal int ThrowAfterDebits = -1;
		private int sequence;

		internal Profile Get( Guid session ) => Ready.GetValueOrDefault( session );

		public int TryDebitItem( Guid session, Profile before, string productId, Guid receipt )
		{
			if ( ThrowAfterDebits == 0 ) throw new IOException( "disk" );
			if ( Refuse || before.Inventory.GetValueOrDefault( productId ) <= 0 || !Receipts.Add( (before.Account, receipt) ) ) return 0;
			before.Inventory[productId]--;
			if ( ThrowAfterDebits > 0 ) ThrowAfterDebits--;
			return ++sequence;
		}

		public bool HoldsItemReceipt( Guid session, Profile before, Guid receipt ) => Receipts.Contains( (before.Account, receipt) );

		public int TryCreditItem( Guid session, Profile before, string productId, int quantity, Guid receipt, Guid reference )
		{
			if ( Refuse || !Receipts.Add( (before.Account, receipt) ) ) return 0;
			before.Inventory[productId] = before.Inventory.GetValueOrDefault( productId ) + quantity;
			if ( Throw ) throw new IOException( "disk" );
			return ++sequence;
		}
	}

	internal sealed class RpSettings
	{
		internal bool DropsOn = true;
		internal int MaxInventoryUnits, MaxInventoryStacks, MaxUnitsPerStack;
		internal readonly HashSet<string> Locked = new();
		internal bool Enabled( string module ) => true;
		internal bool TryGetModule( string module, out bool on ) { on = DropsOn; return true; }
		internal bool CanDiscardProduct( string product ) => !Locked.Contains( product );
	}

	internal static class RpConfig
	{
		internal static RpSettings Current = new();
		internal static bool EnsureLoaded() => true;
	}

	public sealed class Weapon { }
	public sealed class PlayerInventory : Component { public Weapon ActiveWeapon; }

	internal sealed class ProductCatalog { }
	internal sealed class ShopStartup
	{
		internal static ShopStartup Get( Scene scene ) => null;
		internal bool TryGetApprovedProducts( out ProductCatalog products ) { products = null; return false; }
	}
}

public sealed class Player : Component
{
	public float Health = 100;
	public new Vector3 WorldPosition;
	public Rotation WorldRotation = new( new Vector3( 1, 0, 0 ) );
	public PlayerController Controller = new();
	public PlayerInventory Inventory;
	public static Player Local;
	public static Player FindLocalPlayer() => Local;
	public Transform EyeTransform => new( WorldPosition + Vector3.Up * 64, new Vector3( 1, 0, 0 ) );
	public T GetComponent<T>() where T : class => Inventory as T;
}

public sealed partial class GameManager
{
	public static GameManager Current;
	internal Scene Scene = new();
	internal Accounts Accounts { get; init; } = new();

	internal sealed class Session
	{
		internal Dictionary<string, Weapon> GrantedWeapons = new();
		internal HashSet<string> ProtectedDiscards = new();
	}

	internal readonly Dictionary<Guid, Session> sessions = new();
	internal readonly Dictionary<Guid, Player> pawns = new();
	internal readonly Dictionary<Guid, int> equipped = new();
	internal readonly HashSet<string> jobGear = new();
	internal readonly List<(Connection Caller, DrnItemDropRefusal Code, string Product, int Quantity)> results = new();
	internal readonly List<Guid> unavailable = new();

	internal bool SceneActive = true;
	private bool OwnsActiveScene() => SceneActive;
	private bool ProfileReady( Connection c ) => Accounts.Get( c.Id ) is not null;
	private void ProfileUnavailable( Connection c ) { unavailable.Add( c.Id ); Accounts.Ready.Remove( c.Id ); }
	private Player LivePawn( Connection c ) => pawns.GetValueOrDefault( c.Id ) is { Health: > 0 } p ? p : null;
	private DrnItemDefinition ItemFor( Session session, Profile profile, string product ) => new()
	{
		Id = product, Actions = jobGear.Contains( product ) ? DrnItemActions.Equip : DrnItemActions.Discard
	};
	private string ItemName( string id, ProductCatalog products ) => id;
	private int EquippedUnits( Connection owner, string product ) => equipped.GetValueOrDefault( owner.Id );
	private void ReconcileEquipment( Connection caller, Session session, bool spawned ) { }
	partial void JoinItemDrops( Connection owner );
	internal void Joined( Connection owner ) => JoinItemDrops( owner );
	partial void LogItemDrop( Connection caller, DrnItemDropRefusal code, string product, int quantity ) =>
		results.Add( (caller, code, product, quantity) );
}
