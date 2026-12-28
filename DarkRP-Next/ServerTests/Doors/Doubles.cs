// Small scene doubles for the real garage, hatch and keypad sources: ids, flags, components, RPC caller and clocks only.
// No engine, no network and no physics. A trace answers what the test says it answers.
global using Sandbox;
using DarkRPNext;

namespace Sandbox
{
	public class SyncAttribute : Attribute { }
	public class SkipHotloadAttribute : Attribute { }
	public static class Rpc { public class HostAttribute : Attribute { } public static Connection Caller; }
	public static class SignalInput { public class BoolAttribute : Attribute { public string Id; } }
	public static class Log { public static List<string> Warnings = new(); public static void Warning( string m ) => Warnings.Add( m ); }
	public static class Time { public static double NowDouble; }
	public static class RealTime { public static double NowDouble; }
	public static class Game { public static Scene ActiveScene; }
	public static class Networking { public static bool IsHost = true; }

	public record struct Vector3( float x, float y, float z )
	{
		public static readonly Vector3 Zero = default;
		public static readonly Vector3 Up = new( 0, 0, 1 );
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public float Dot( Vector3 b ) => x * b.x + y * b.y + z * b.z;
		public float Distance( Vector3 b ) => MathF.Sqrt( (this - b).Dot( this - b ) );
	}
	public record struct Rotation( Vector3 Forward ) { public static Rotation LookAt( Vector3 forward, Vector3 up ) => new( forward ); }
	public record struct Transform( Vector3 Position, Rotation Rotation );
	public record struct BBox( Vector3 Center, Vector3 Size ) { public static BBox FromPositionAndSize( Vector3 c, Vector3 s ) => new( c, s ); }
	public record struct TraceResult( bool Hit, bool StartedSolid );
	public class TraceBuilder
	{
		public Func<Vector3, bool> Solid = _ => false;
		private Vector3 at;
		public TraceBuilder Box( BBox box, Vector3 from, Vector3 to ) { at = from; return this; }
		public TraceResult Run() => new( Solid( at ), false );
	}

	[Flags] public enum GameObjectFlags { None = 0, NotSaved = 1 }
	public static class FlagExtensions { public static bool Contains( this GameObjectFlags f, GameObjectFlags x ) => (f & x) == x; }
	public enum NetworkMode { Never }
	public enum OwnerTransfer { Fixed }
	public enum FindMode { EverythingInSelf }
	public enum Stage { StartUpdate, FinishUpdate }

	public interface IValid { bool IsValid { get; } }
	public static class ValidExtensions { public static bool IsValid( this IValid o ) => o is not null && o.IsValid; }

	public interface ISceneEvent<T> { }
	public class Scene
	{
		public bool IsEditor;
		public List<object> Systems = new();
		public List<object> Listeners = new();
		public List<GameObject> Objects = new();
		public TraceBuilder Trace = new();
		public T Get<T>() where T : class => Systems.OfType<T>().FirstOrDefault();
		public void RunEvent<T>( Action<T> run ) { foreach ( var l in Listeners.OfType<T>() ) run( l ); }
		public GameObject CreateObject( bool enabled = true ) => new( this ) { Enabled = enabled };
	}

	public class Tags
	{
		private readonly HashSet<string> set = new();
		public void Add( string tag ) => set.Add( tag );
		public bool Has( string tag ) => set.Contains( tag );
	}

	public class Network
	{
		public bool Active;
		public Connection Owner;
		public int Refreshes;
		public void Refresh() => Refreshes++;
		public void SetOwnerTransfer( OwnerTransfer t ) { }
	}

	public class CloneConfig { public bool StartEnabled; }

	public class GameObject : IValid
	{
		public static Func<GameObject> CloneFactory;
		public static bool SpawnFails;
		public Guid Id = Guid.NewGuid();
		public string Name;
		public GameObjectFlags Flags;
		public readonly Tags Tags = new();
		public readonly Network Network = new();
		public readonly List<Component> All = new();
		public Scene Scene;
		public GameObject Parent;
		public GameObject Root => Parent?.Root ?? this;
		public bool Enabled = true;
		public bool Active => !IsDestroyed && Enabled;
		public bool IsDestroyed { get; private set; }
		public bool IsValid => !IsDestroyed;
		public NetworkMode NetworkMode;
		public Vector3 WorldPosition;
		public Rotation WorldRotation;
		public Transform WorldTransform { set { WorldPosition = value.Position; WorldRotation = value.Rotation; } }
		public GameObject Components => this;

		public GameObject( Scene scene ) { Scene = scene; scene.Objects.Add( this ); }
		public static GameObject Clone( string prefab, CloneConfig config ) => CloneFactory?.Invoke();
		public T AddComponent<T>() where T : Component, new() { var c = new T { GameObject = this }; All.Add( c ); c.Started(); return c; }
		public T GetComponent<T>( bool includeDisabled = false ) where T : class => All.OfType<T>().FirstOrDefault( x => x is not Component { Destroyed: true } );
		public bool NetworkSpawn( bool enable, Connection owner ) { if ( SpawnFails ) return false; Enabled |= enable; Network.Active = true; return true; }
		public void SetParent( GameObject parent, bool keepWorld ) => Parent = parent;
		public void Destroy() { IsDestroyed = true; foreach ( var c in All ) c.Destroyed = true; }
	}

	public class Component : IValid
	{
		public interface IPressable
		{
			public record struct Event( object Source );
			public record struct Tooltip( string Title, string Icon, string Description );
			bool CanPress( Event e ) => true;
			Tooltip? GetTooltip( Event e ) => null;
			bool Press( Event e );
		}

		public GameObject GameObject;
		public bool Destroyed;
		public bool Enabled = true;
		public Scene Scene => GameObject.Scene;
		public bool Active => !Destroyed && Enabled && GameObject.Active;
		public bool IsProxy => false;
		public bool IsValid => !Destroyed && GameObject is { IsDestroyed: false };
		public Vector3 WorldPosition => GameObject.WorldPosition;
		public T GetComponent<T>() where T : class => GameObject.GetComponent<T>();
		public void Destroy() => Destroyed = true;
		internal void Started() => OnStart();
		internal void Frame() => OnUpdate();
		protected virtual void OnStart() { }
		protected virtual void OnUpdate() { }
	}

	public class BoxCollider : Component { public Vector3 Scale, Center; public bool Static; }
	public class Rigidbody : Component { public bool MotionEnabled = true; }
	public class MapInstance : IValid { public event Action OnMapUnloaded; public bool IsValid => true; public void Unload() => OnMapUnloaded?.Invoke(); }

	public class GameObjectSystem
	{
		public readonly Scene Scene;
		public Action Tick;
		public GameObjectSystem( Scene scene ) { Scene = scene; scene.Systems.Add( this ); }
		protected void Listen( Stage stage, int order, Action action, string name ) => Tick = action;
		public virtual void Dispose() { }
	}
	public class GameObjectSystem<T> : GameObjectSystem { public GameObjectSystem( Scene scene ) : base( scene ) { } }

	public class Connection
	{
		public static readonly List<Connection> All = new();
		public static Connection Local;
		public Guid Id = Guid.NewGuid();
		public bool IsActive = true;
		public static Connection Find( Guid id ) => All.Find( c => c.Id == id );
	}
}

// ---- Stock Sandbox types the sources name. ----
public class PlayerController : Component { public bool EnablePressing = true; }
public class PlayerInventory : Component { public Component ActiveWeapon; }
public class Player : Component
{
	public static readonly List<Player> All = new();
	public int Health = 100;
	public PlayerController Controller;
	public Network Network => GameObject.Network;
	public Vector3? EyeAt;
	public (Vector3 Position, Vector3 Forward) EyeTransform => (EyeAt ?? WorldPosition, default);
	public GameObject Aim;
	public static Player FindForConnection( Connection c ) => All.Find( p => p.IsValid() && p.Network.Owner == c );
}
public class Ownable : Component
{
	public Connection Owner;
	public bool OwnedBy( Guid id ) => (Owner?.Id ?? Guid.Empty) == id;
}
public static class ControlContext { public static Player Player; }
public readonly record struct SignalEvent( float Analog, bool Down, bool Pressed, bool Released, Player Instigator );
public class SignalConnection { public Component Target; public string Input; public List<int> MidPips = new(); public bool DeliveredDown; }
public class SignalOutput { public List<SignalConnection> Connections = new(); }
public enum ButtonMode { Toggle, Hold }

// The same press, release and per-tick emit rules as the stock button and SignalOutput.Emit.
public class ButtonEntity : Component
{
	public ButtonMode Mode;
	public SignalOutput Pressed = new();
	public bool IsPressed;
	private Player world;
	private bool last;
	public void Press( Player p ) { world = p; IsPressed = true; }
	public void Release( Player p ) { if ( world.IsValid() && p != world ) return; IsPressed = false; }
	public void Tick()
	{
		var down = IsPressed;
		if ( !down && !last ) return;
		var e = new SignalEvent( down ? 1 : 0, down, down && !last, !down && last, world );
		last = down;
		var wire = Pressed.Connections[0];
		wire.DeliveredDown = down;
		ControlContext.Player = world;
		((DowntownGarageSignals)wire.Target).GarageButton( e );
		ControlContext.Player = null;
	}
}

public enum ToolInput { Primary }
public class ToolMode : Component { }
public class RemoverTool : ToolMode
{
	public GameObject Point;
	public int Effects;
	public GameObject TraceSelect() => Point;
	public void ShootEffects( GameObject point ) => Effects++;
}
public class Toolgun : Component { public Player Owner; public ToolMode Mode; public ToolMode GetCurrentMode() => Mode; }
public interface IToolActionEvents : ISceneEvent<IToolActionEvents>
{
	public class ActionData { public ToolMode Tool; public ToolInput Input; public Connection Player; public bool Cancelled; }
	public class PostActionData { public ToolMode Tool; public ToolInput Input; public Connection Player; }
	void OnToolAction( ActionData data ) { }
	void OnPostToolAction( PostActionData data ) { }
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public Scene Scene;
	public readonly Dictionary<Connection, Player> Pawns = new();
	private bool ProfileReady( Connection c ) => true;
	private Player FindLivePlayer( Connection c ) => Pawns.TryGetValue( c, out var p ) && p.IsValid() && p.Health > 0 ? p : null;
	public static readonly List<(Connection, DrnDoorRefusal)> Refusals = new();
	internal static void SendDoorRefusal( Connection c, GameObject door, DrnDoorRefusal reason ) => Refusals.Add( (c, reason) );
	internal bool AimsAtDowntownDoor( Connection c, GameObject target ) => FindLivePlayer( c ) is { } p && p.Aim == target;
}

// ---- DarkRP Next types outside the files under test. ----
public enum DrnBuildRefusal { NotYours }
public static class DrnBuildRefusals
{
	public static readonly List<DrnBuildRefusal> Sent = new();
	public static void Send( Connection caller, DrnBuildRefusal reason ) => Sent.Add( reason );
}
public static class DrnCityLock { public static readonly HashSet<GameObject> City = new(); public static bool IsCity( GameObject go ) => City.Contains( go ); }

namespace DarkRPNext
{
	public class CircuitDevice : Component, Component.IPressable { bool Component.IPressable.Press( Component.IPressable.Event e ) => true; }
	public static class DrnCircuitPreview
	{
		public static bool Supported( GameObject root ) => root.IsValid();
		public static Component Hardware( GameObject root ) => root.GetComponent<CircuitDevice>() is { Enabled: true } d ? d : null;
		public static bool HasHardware( GameObject root ) => root.GetComponent<CircuitDevice>() is not null;
	}
	internal static class DowntownHost { public static bool Active = true; public static bool MayRun = true; }
	internal static class DrnJobDoors
	{
		public static bool Allow = true;
		public static bool Allows( Scene scene, Connection caller, GameObject target, out string job ) { job = null; return Allow; }
	}

	public enum DrnDoorRefusal : byte { JobOnly, Locked, Lockdown, Sealed }
	internal enum PropertyAction { Lock }
	internal enum PropertyDecision { Denied, Owner, CoOwner, StaffOverride }
	internal enum PropertyLookupStatus { Found, MissingTitle }
	internal record struct PropertyGroup( string GroupId );
	internal record struct PropertyDoorBinding( string DoorKey, PropertyGroup Group );
	internal sealed class PropertySnapshot
	{
		public string Key = "k";
		public long? Owner = 1;
		public int Revision = 1;
		public List<string> Grants = new();
		public bool Follows( PropertySnapshot last ) => last.Key == Key && last.Revision == Revision - 1;
	}
	internal record struct PropertyDoorTitle( GameObject Target, PropertyDoorBinding Door, PropertySnapshot Title );
	internal sealed class PropertyTitleLookup
	{
		public static PropertyTitleLookup Current = new();
		public PropertyDoorTitle Title;
		public readonly Dictionary<Connection, PropertyDecision> Decisions = new();
		public static PropertyTitleLookup Get( Scene scene ) => Current;
		public PropertyLookupStatus Lookup( GameObject target, out PropertyDoorTitle result )
		{
			result = Title;
			return Title.Title is null ? PropertyLookupStatus.MissingTitle : PropertyLookupStatus.Found;
		}
		public PropertyDecision Check( Connection actor, GameObject target, PropertyDoorTitle expected, PropertyAction action ) =>
			Decisions.GetValueOrDefault( actor );
	}

	internal record DowntownOpening( string Id );

	internal sealed partial class DowntownOverlay : GameObjectSystem
	{
		public readonly List<GameObject> roots = new();
		public readonly List<DowntownOpening> activeOpenings = new();
		public readonly Dictionary<int, (DowntownDoor Door, GameObject Root)> verifiedLeaves = new();
		public MapInstance bound = new();
		private bool updating, removing, disposed;
		public readonly List<string> Warned = new();
		public DowntownOverlay( Scene scene ) : base( scene ) { }
		public MapInstance CurrentMap() => bound;
		private void WarnOnce( string message ) => Warned.Add( message );
		partial void InstallGarageButtons( MapInstance map );
		partial void RemoveGarageButtons();
		public void Install() => InstallGarageButtons( bound );
		public void Remove() => RemoveGarageButtons();
		internal bool TryUseDoor( Component door, int revision, Func<GameObject, bool> actorAims ) =>
			door is DowntownDoor d && d.Revision == revision && actorAims( d.GameObject );
	}

	internal sealed partial class DowntownDoor : Component
	{
		/// <summary>Set to let this door's room: only the tenant then has Lock, as RoomDoorRights answers.</summary>
		public Connection Tenant;
		partial void RoomRights( Connection caller, ref bool canUse, ref bool canLock )
		{
			if ( Tenant is not null ) canUse = canLock = ReferenceEquals( caller, Tenant );
		}
		public string JobDoorKey;
		public int Revision = 1;
		public bool IsMoving, IsOpen, IsLocked, sealedShut, cityDoor;
		public string groupId = "g";
		public int Moves, Pulls;
		public Connection Owner;
		private bool IsPublicHatch => false;
		private bool Unlocked( Connection c ) => Owner != null && c == Owner;
		private void Move( Connection caller = null, bool pull = false ) { Revision++; IsMoving = true; Moves++; if ( pull ) Pulls++; }
		private void Feedback( int stage ) { }
		public void Finish() { IsMoving = false; IsOpen = !IsOpen; }
	}
}
