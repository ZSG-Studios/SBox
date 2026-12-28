// The engine as Safeguard's scripts see it: objects with tags and components, bodies with a velocity, players, grabs,
// a scene, collision rules and two clocks the checks move. Nothing here decides anything.
global using Sandbox;

namespace Sandbox
{
	public static class Clock { public static double Now = 100; }
	public static class RealTime { public static double Now => Clock.Now; }
	public struct RealTimeSince
	{
		private double start;
		public static implicit operator RealTimeSince( float seconds ) => new() { start = Clock.Now - seconds };
		public static implicit operator float( RealTimeSince since ) => (float)(Clock.Now - since.start);
	}

	public record struct Vector3( float x, float y, float z )
	{
		public static Vector3 Zero => default;
		public float Length => MathF.Sqrt( x * x + y * y + z * z );
		public float Distance( Vector3 o ) => (this - o).Length;
		public Vector3 WithZ( float value ) => new( x, y, value );
		public bool IsFinite => float.IsFinite( x ) && float.IsFinite( y ) && float.IsFinite( z );
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public static Vector3 operator *( Vector3 a, float s ) => new( a.x * s, a.y * s, a.z * s );
	}
	public struct Rotation { public bool Broken; public readonly bool IsFinite => !Broken; }
	public record struct BBox( Vector3 Mins, Vector3 Maxs )
	{
		public Vector3 Center => (Mins + Maxs) * 0.5f;
		public Vector3 Size => Maxs - Mins;
		public bool Overlaps( BBox o ) => Mins.x <= o.Maxs.x && Maxs.x >= o.Mins.x && Mins.y <= o.Maxs.y && Maxs.y >= o.Mins.y && Mins.z <= o.Maxs.z && Maxs.z >= o.Mins.z;
	}

	public enum FindMode { EnabledInSelfAndDescendants, EverythingInSelfAndDescendants, EverythingInSelf }
	[Flags] public enum ComponentFlags { None = 0, NotNetworked = 1, NotSaved = 2, NotCloned = 4, Hidden = 8 }

	public class Component
	{
		public GameObject GameObject;
		public ComponentFlags Flags;
		public bool Active = true, Destroyed;
		public Scene Scene => GameObject.Scene;
		public ComponentList Components => GameObject.Components;
		public Vector3 WorldPosition => GameObject.WorldPosition;
		protected virtual void OnAwake() { }
		public void Awaken() => OnAwake();
		public void Destroy() { Destroyed = true; GameObject.All.Remove( this ); }
		public interface IDamageable
		{
			public class DamageEvent { public bool Cancelled; public float AcceptedDamage = 50; public GameObject Victim; public DamageInfo DamageInfo; }
		}
	}

	public class Tags
	{
		private readonly HashSet<string> set = new();
		public bool Has( string tag, bool ancestors = true ) => set.Contains( tag );
		public void Add( string tag ) => set.Add( tag );
		public void Remove( string tag ) => set.Remove( tag );
	}

	public class NetworkState { public bool Active = true; public int Refreshes; public void Refresh() => Refreshes++; }

	public class GameObject
	{
		public string Name = "prop";
		public Scene Scene;
		public GameObject Parent;
		public GameObject Root => Parent?.Root ?? this;
		public Tags Tags = new();
		public NetworkState Network = new();
		public bool IsDestroyed;
		public Vector3 WorldPosition;
		public Rotation WorldRotation;
		public Vector3 Half = new( 20, 20, 20 );
		public List<Component> All = new();
		public ComponentList Components => new( this );
		public GameObject( Scene scene ) { Scene = scene; scene.Objects.Add( this ); }
		public T AddComponent<T>() where T : Component, new() { var c = new T { GameObject = this }; All.Add( c ); c.Awaken(); return c; }
		public T GetComponent<T>( bool includeDisabled = false ) where T : class => All.OfType<T>().FirstOrDefault();
		public BBox GetBounds() => new( WorldPosition - Half, WorldPosition + Half );
		public void Destroy() { IsDestroyed = true; Scene.Objects.Remove( this ); }
	}

	// One object per prop: its own components stand for its whole hierarchy.
	public readonly struct ComponentList( GameObject owner )
	{
		public T Get<T>( FindMode mode = default ) where T : class => owner.All.OfType<T>().FirstOrDefault();
		public IEnumerable<Component> GetAll( FindMode mode = default ) => owner.All.ToArray();
		public IEnumerable<T> GetAll<T>( FindMode mode = default ) where T : class => owner.All.OfType<T>().ToArray();
	}

	public static class Valid
	{
		public static bool IsValid( this GameObject o ) => o is { IsDestroyed: false };
		public static bool IsValid( this Component c ) => c is { Destroyed: false, GameObject.IsDestroyed: false };
		public static bool IsValid( this Scene s ) => s is { IsDestroyed: false };
	}

	public class Scene
	{
		public bool IsDestroyed;
		public List<GameObject> Objects = new();
		public IEnumerable<GameObject> GetAllObjects( bool enabled ) => Objects.ToArray();
		public PhysicsWorld PhysicsWorld = new();
		public IEnumerable<T> GetAllComponents<T>() where T : class => Objects.SelectMany( o => o.All ).OfType<T>().ToArray();
		public IEnumerable<GameObject> FindInPhysics( BBox box ) => Objects.Where( o => o.GetBounds().Overlaps( box ) ).ToArray();
	}
	public class PhysicsWorld
	{
		public bool IsValid = true;
		public Sandbox.Physics.CollisionRules CollisionRules = new();
		public int Writes;
		public Sandbox.Physics.CollisionRules.Result GetCollisionRule( string a, string b ) =>
			CollisionRules.Pairs.TryGetValue( new( a, b ), out var r ) ? r : Sandbox.Physics.CollisionRules.Result.Collide;
	}

	public static class Game { public static Scene ActiveScene; }
	public static class FileSystem { public static readonly DrnStandins.TextFiles Data = new(); }
	public static class Networking { public static bool IsHost = true; }
	public static class Log
	{
		public static List<string> Lines = new();
		public static void Info( string s ) => Lines.Add( s );
		public static void Warning( string s ) => Lines.Add( s );
	}

	public class Connection
	{
		public static List<Connection> All = new();
		public Guid Id = Guid.NewGuid();
		public string DisplayName = "Ada";
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	}

	public class Rigidbody : Component
	{
		public Vector3 Velocity, AngularVelocity;
		public bool MotionEnabled = true, Sleeping;
		public new Vector3 WorldPosition => GameObject.WorldPosition;
	}
	public class Collider : Component { }
	public class MapInstance : Component { }
	public class Terrain : Component { }
	public class BaseCombatWeapon : Component { }
	public class Ownable : Component { public Connection Owner; public static bool OwnershipChecks = true; }
	public class Seat : BaseChair { private Player occupant; public Player Occupant { get => occupant; set { occupant = value; IsOccupied = value is not null; } } public Player GetOccupant() => occupant; }
	public class FourWheelVehicle : Component { public Seat Seat; }
	public class BaseChair : Component { public bool IsOccupied; }
	public class Joint : Component { public GameObject Body, AnchorBody; }
	public class VerletRope : Component { public GameObject Attachment; }
	public class ManualLink : Component { public GameObject Body; }
	public record struct Color( float r, float g, float b ) { public static Color Red => new( 1, 0, 0 ); }
	public static class Notices
	{
		public static void SendLocalizedNotice( Connection to, string icon, Color color, string key, Dictionary<string, string> args, float seconds ) { }
	}

	public class PlayerController { public GameObject GroundObject; public float BodyRadius = 16, CurrentHeight = 72; }
	public class Player : Component { public float Health = 100; public PlayerController Controller = new(); }
	public class PlayerCarry : Component { public GameObject Held; }
	public struct GrabState
	{
		public bool Active, Pulling;
		public GameObject GameObject;
		public readonly bool IsValid() => GameObject.IsValid();
	}
	public class Physgun : Component { public GrabState _state, _stateHovered; }

	public interface IPhysgunEvent { void OnPhysgunPickup(); void OnPhysgunDrop(); }
	public interface ICarryEvent { void OnCarryPickup( Player player ); void OnCarryDrop( Player player, bool thrown ); }
	public static class DamageBlame
	{
		public static HashSet<GameObject> Thrown = new();
		public static Vector3? GetThrownVelocity( GameObject go ) => Thrown.Contains( go ) ? Vector3.Zero : null;
	}

	public static class DamageTags { public const string Impact = "impact", Crush = "crush", Fall = "fall", Explosion = "explosion"; }
	public class DamageInfo { public HashSet<string> Tags = new(); public GameObject Attacker, Weapon; }
}

namespace Sandbox.Physics
{
	public class CollisionRules
	{
		public enum Result { Collide, Trigger, Ignore }
		public struct Pair( string a, string b ) : IEquatable<Pair>
		{
			public string A = a, B = b;
			public readonly bool Equals( Pair o ) => (A == o.A && B == o.B) || (A == o.B && B == o.A);
			public override readonly int GetHashCode() => (A?.GetHashCode() ?? 0) ^ (B?.GetHashCode() ?? 0);
		}
		public Dictionary<string, Result> Defaults = new();
		public Dictionary<Pair, Result> Pairs = new();
	}
}

// The parts of Safeguard that are not under test.
public sealed class SafeguardFixtures
{
	public HashSet<GameObject> Contacts = new();
	public void CollectFixtureContacts( Scene scene, HashSet<GameObject> into ) { into.Clear(); into.UnionWith( Contacts ); }
}
public static class SafeguardProtectionHost { public static void Mark( Scene scene, bool on ) { } }
public sealed class SafeguardHost
{
	public Scene Scene => Game.ActiveScene;
	public bool LockPicking { get; set; } = true;
	public bool Protection { get; set; }
	public bool SetSavedRule( string key, int value ) => SafeguardAdminRules.SetRule( this, key, value );
	public sealed class Physic { public SafeguardPhysicsRules Rules { get; } = new(); }
	public Physic Physics { get; } = new();
	public int Seconds = 600, Limit = 8;
	public void ApplyLimit( int value ) => Limit = value;
}
