// A small stand-in for the engine: objects, components, cloning, traces, the nav mesh and RPC markers. No store rules.
global using DarkRPNext;
global using Sandbox;

namespace Sandbox { }

public static class Application { public static bool IsDedicatedServer { get; set; } = true; }
public static class Networking { public static bool IsHost { get; set; } = true; }
public static class Game
{
	public static bool IsOnMenu => false;
	public static Scene ActiveScene;
	public static Lang Language;
	public sealed class Lang { public string GetPhrase( string key ) => null; }
}
public static class RealTime { public static double NowDouble = 1000; }
public struct RealTimeSince
{
	private double start;
	public static implicit operator float( RealTimeSince x ) => (float)(RealTime.NowDouble - x.start);
	public static implicit operator RealTimeSince( float x ) => new() { start = RealTime.NowDouble - x };
}
public static class Log
{
	public static readonly List<string> Lines = new();
	public static void Warning( string text ) => Lines.Add( text );
	public static void Info( string text ) => Lines.Add( text );
	public static void Error( object error ) => Lines.Add( error?.ToString() );
}
public static class FileSystem { public static readonly MemoryData Data = new(); }
public sealed class MemoryData : DrnStandins.TextFiles
{
	public bool ReadOnly;
	public override void WriteAllText( string path, string text ) => Files[path] = ReadOnly ? throw new IOException( "disk full" ) : text;
}

public record struct Vector3( float x, float y, float z )
{
	public static Vector3 Up => new( 0, 0, 1 );
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
	public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
	public static Vector3 operator *( Vector3 a, float f ) => new( a.x * f, a.y * f, a.z * f );
	public float Length => MathF.Sqrt( x * x + y * y + z * z );
	public Vector3 Normal => Length > 0 ? this * (1 / Length) : this;
	public Vector3 WithZ( float value ) => new( x, y, value );
	public float Distance( Vector3 other ) => (this - other).Length;
}
public record struct Rotation( float Angle )
{
	public static Rotation FromYaw( float yaw ) => new( yaw );
	public static Rotation LookAt( Vector3 v ) => new( MathF.Atan2( v.y, v.x ) * 180 / MathF.PI );
	public float Yaw() => Angle;
	public Vector3 Forward => this * new Vector3( 1, 0, 0 );
	public Vector3 Backward => this * new Vector3( -1, 0, 0 );
	public static Vector3 operator *( Rotation r, Vector3 v )
	{
		var (s, c) = MathF.SinCos( r.Angle * MathF.PI / 180 );
		return new( v.x * c - v.y * s, v.x * s + v.y * c, v.z );
	}
}
public record struct Transform( Vector3 Position, Rotation Rotation );
public record struct EyeTransform( Vector3 Position, Vector3 Forward, Rotation Rotation );
public record struct Color( string Name );

[Flags] public enum GameObjectFlags { None = 0, NotSaved = 1, NotNetworked = 2 }
public enum FindMode { EverythingInSelfAndDescendants }
public sealed class CloneConfig { public Transform Transform; public bool StartEnabled; }
public sealed class PrefabFile { public Action<GameObject> Build; }
public static class ResourceLibrary
{
	public static readonly Dictionary<string, object> Items = new();
	public static T Get<T>( string path ) where T : class => Items.GetValueOrDefault( path ) as T;
}

public class Component
{
	public GameObject GameObject;
	public Scene Scene => GameObject.Scene;
	public Vector3 WorldPosition => GameObject.WorldPosition;
	public bool Enabled = true;
	public bool Destroyed;
	public bool Active => !Destroyed && Enabled && GameObject.Enabled && !GameObject.Destroyed;
	public ComponentList Components => GameObject.Components;
	public void Destroy() { Destroyed = true; GameObject.Components.Items.Remove( this ); }

	public interface IPressable
	{
		public record struct Tooltip( string Name, string Icon, string Description );
		public record struct Event( Component Source );
		Tooltip? GetTooltip( Event e );
		bool CanPress( Event e );
		bool Press( Event e );
	}
}
public sealed class ComponentList
{
	private readonly GameObject owner;
	public readonly List<Component> Items = new();
	public ComponentList( GameObject go ) => owner = go;
	public T Create<T>() where T : Component, new() { var c = new T { GameObject = owner }; Items.Add( c ); return c; }
	public IEnumerable<T> GetAll<T>( FindMode mode = default ) where T : Component =>
		Items.OfType<T>().Concat( owner.Children.SelectMany( x => x.Components.GetAll<T>( mode ) ) );
	public T Get<T>( FindMode mode = default ) where T : Component => GetAll<T>( mode ).FirstOrDefault();
}
public class GameObject
{
	public Guid Id = Guid.NewGuid();
	public string Name;
	public readonly HashSet<string> Tags = new();
	public GameObjectFlags Flags;
	public Scene Scene;
	public bool Enabled = true, Destroyed, Networked;
	public Vector3 WorldPosition;
	public Rotation WorldRotation;
	public GameObject Parent;
	public readonly List<GameObject> Children = new();
	public readonly ComponentList Components;
	public static bool NetworkFails;
	public GameObject() => Components = new( this );
	public Transform WorldTransform
	{
		get => new( WorldPosition, WorldRotation );
		set { WorldPosition = value.Position; WorldRotation = value.Rotation; }
	}
	public void SetParent( GameObject parent, bool keepWorld ) { Parent = parent; parent.Children.Add( this ); }
	public bool IsAncestor( GameObject other ) => Parent is not null && (Parent == other || Parent.IsAncestor( other ));
	public void NetworkSpawn()
	{
		if ( NetworkFails ) throw new InvalidOperationException( "not networked" );
		Networked = true;
	}
	public void Destroy()
	{
		Destroyed = true;
		foreach ( var child in Children ) child.Destroy();
		Scene?.Objects.Remove( this );
	}
	public static GameObject Clone( PrefabFile prefab, CloneConfig config ) => Make( prefab.Build, config );
	public static GameObject Clone( string prefab, CloneConfig config ) =>
		ResourceLibrary.Get<PrefabFile>( prefab ) is { } file ? Make( file.Build, config ) : null;
	private static GameObject Make( Action<GameObject> build, CloneConfig config )
	{
		var go = Game.ActiveScene.CreateObject( config.StartEnabled );
		go.WorldTransform = config.Transform;
		build( go );
		return go;
	}
}

public sealed class Model
{
	public static readonly HashSet<string> Missing = new();
	public string Path;
	public bool IsError;
	public static Model Load( string path ) => new() { Path = path, IsError = Missing.Contains( path ) };
}
public sealed class ModelRenderer : Component { public string MaterialGroup; public object MaterialOverride; public Model Model; public Color Tint; }
public sealed class ModelCollider : Component { public Model Model; }
public sealed class Rigidbody : Component { }
public sealed class MapInstance : Component
{
	public bool UseMapFromLaunch = true, IsLoaded = true;
	public string MapName;
}
public sealed class NavMeshAgent : Component
{
	public Vector3? Target;
	public bool Throws;
	public void MoveTo( Vector3 at ) => Target = Throws ? throw new InvalidOperationException( "off the mesh" ) : at;
}
public sealed class NavMesh
{
	public bool IsEnabled = true;
	public Vector3? Closest;
	public Vector3? GetClosestPoint( Vector3 at ) => Closest ?? at;
}
public class PlayerController : Component { }

public record struct TraceResult( bool Hit, float Distance, GameObject GameObject, Vector3 Normal, Vector3 HitPosition, bool StartedSolid ) { public bool HasTag( string tag ) => false; }
public sealed class Trace
{
	public TraceResult Result;
	// A check that needs different answers per ray sets this; null from it means the usual Result.
	public Func<Vector3, Vector3, TraceResult?> PerRay;
	private Vector3 start, end;
	public Trace Ray( Vector3 from, Vector3 to ) { (start, end) = (from, to); return this; }
	public Trace IgnoreGameObjectHierarchy( GameObject go ) => this;
	public Trace IgnoreDynamic() => this;
	public Trace IgnoreKeyframed() => this;
	public Trace WithoutTags( params string[] tags ) => this;
	public TraceResult Run() => PerRay?.Invoke( start, end ) ?? Result;
}
public sealed class Scene
{
	public Trace Trace = new();
	public NavMesh NavMesh = new();
	public bool IsDestroyed;
	public readonly List<GameObject> Objects = new();
	public GameObject CreateObject( bool enabled = true )
	{
		var go = new GameObject { Scene = this, Enabled = enabled };
		Objects.Add( go );
		return go;
	}
	public IEnumerable<T> GetAll<T>() where T : Component => Objects.SelectMany( x => x.Components.Items ).OfType<T>().ToArray();
	public IEnumerable<T> GetAllComponents<T>() where T : Component => GetAll<T>();
}

public record struct SteamId( long Value ) { public override string ToString() => Value.ToString(); }
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId;
	public string DisplayName;
	public bool IsActive => true;
	public static Connection Find( Guid id ) => All.FirstOrDefault( x => x.Id == id );
}

[AttributeUsage( AttributeTargets.All )] public sealed class SyncAttribute( SyncFlags flags ) : Attribute { public SyncFlags Flags = flags; }
public enum SyncFlags { FromHost }
public sealed class TitleAttribute( string text ) : Attribute { public string Text = text; }
public sealed class CategoryAttribute( string text ) : Attribute { public string Text = text; }
public sealed class IconAttribute( string text ) : Attribute { public string Text = text; }
public sealed class ConCmdAttribute( string name ) : Attribute { public string Name = name; public string Help; }
public enum NetFlags { HostOnly }
public static class Rpc
{
	public static Connection Caller;
	public sealed class HostAttribute : Attribute { }
	public sealed class BroadcastAttribute( NetFlags flags ) : Attribute { public NetFlags Flags = flags; }
	public static IDisposable FilterInclude( Connection c ) => new Nothing();
	private sealed class Nothing : IDisposable { public void Dispose() { } }
}

public enum Stage { StartUpdate }
public abstract class GameObjectSystem<T>
{
	public Scene Scene { get; }
	public Action Listener;
	protected GameObjectSystem( Scene scene ) => Scene = scene;
	protected void Listen( Stage stage, int order, Action action, string name ) => Listener = action;
}
public sealed class CleanupEvent
{
	public Connection Client { get; init; }
	public List<GameObject> Objects { get; init; }
}
public interface ICleanupEvents { void OnCleaningUp( CleanupEvent e ) { } }

// As the engine: IsValid also answers for null.
public static class Validity
{
	public static bool IsValid( this GameObject x ) => x is { Destroyed: false };
	public static bool IsValid( this Component x ) => x is { Destroyed: false, GameObject.Destroyed: false };
	public static bool IsValid( this Player x ) => x is not null;
	public static bool IsValid( this Scene x ) => x is not null;
}
