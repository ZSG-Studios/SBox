// Stand-ins for the engine types DowntownGlass.cs touches. A shape of the engine, not the engine: collision,
// traces and replication are whatever the check says they are.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sandbox
{
	public sealed class SyncAttribute : Attribute { }
	public static class Rpc
	{
		public sealed class HostAttribute : Attribute { }
		public static Connection Caller;
	}
	public sealed class Connection { public bool IsActive = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Game
	{
		public static bool IsOnMenu;
		public static Scene ActiveScene;
	}
	public struct TimeSince
	{
		public static float Now;
		private float start;
		public static implicit operator TimeSince( float ago ) => new() { start = Now - ago };
		public static implicit operator float( TimeSince since ) => Now - since.start;
	}
	public struct Vector3( float x, float y, float z )
	{
		public float x = x, y = y, z = z;
		public static Vector3 Zero => default;
		public readonly bool IsFinite => float.IsFinite( x ) && float.IsFinite( y ) && float.IsFinite( z );
		public readonly float LengthSquared => x * x + y * y + z * z;
		public readonly float Distance( Vector3 to ) => MathF.Sqrt( (to - this).LengthSquared );
		public static float Dot( Vector3 a, Vector3 b ) => a.x * b.x + a.y * b.y + a.z * b.z;
		public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public static Vector3 operator -( Vector3 a ) => new( -a.x, -a.y, -a.z );
		public static Vector3 operator *( Vector3 a, float f ) => new( a.x * f, a.y * f, a.z * f );
	}
	// Panes in the checks face +x and are never turned.
	public struct Rotation { public readonly Vector3 Forward => new( 1, 0, 0 ); }
	public struct Transform( Vector3 position, Vector3 forward, Vector3 scale )
	{
		public Vector3 Position = position, Forward = forward;
		private Vector3 size = scale;
		public readonly Vector3 PointToLocal( Vector3 p ) => new( (p.x - Position.x) / size.x, (p.y - Position.y) / size.y, (p.z - Position.z) / size.z );
		public readonly Vector3 PointToWorld( Vector3 p ) => Position + new Vector3( p.x * size.x, p.y * size.y, p.z * size.z );
	}
	public struct BBox { public static BBox FromPositionAndSize( Vector3 center, Vector3 size ) => default; }
	public struct DamageInfo
	{
		public float Damage;
		public Vector3 Position, Origin, Normal;
		public Vector3? Impulse;
	}
	public sealed class TraceResult { public bool Hit, StartedSolid; public float Distance; }
	public sealed class SceneTrace
	{
		/// <summary>Something standing in the pane's opening.</summary>
		public bool Blocked;
		/// <summary>A wall this far along the eye ray.</summary>
		public float? Wall;
		private bool box;
		public SceneTrace Ray( Vector3 from, Vector3 to ) { box = false; return this; }
		public SceneTrace Box( BBox size, Vector3 from, Vector3 to ) { box = true; return this; }
		public SceneTrace Rotated( Rotation rotation ) => this;
		public SceneTrace IgnoreGameObjectHierarchy( GameObject go ) => this;
		public SceneTrace IgnoreStatic() => this;
		public SceneTrace WithoutTags( string tag ) => this;
		public TraceResult Run() => box ? new() { Hit = Blocked } : new() { Hit = Wall.HasValue, Distance = Wall ?? 0 };
	}
	public sealed class Scene
	{
		public bool IsDestroyed, IsLoading, IsEditor;
		public SceneTrace Trace = new();
		public bool IsValid() => true;
	}
	public sealed class ComponentList
	{
		internal readonly List<Component> All = new();
		public IEnumerable<Component> GetAll() => All;
	}
	public sealed class GameObject
	{
		public string Name = "pane";
		public bool IsDestroyed;
		public ComponentList Components = new();
		public bool IsValid() => !IsDestroyed;
		public T Add<T>( T component ) where T : Component { component.GameObject = this; Components.All.Add( component ); return component; }
		public T Get<T>() => Components.All.OfType<T>().FirstOrDefault();
	}
	public class Component
	{
		public interface IDamageable { void OnDamage( in DamageInfo damage ); }
		public GameObject GameObject;
		public Scene Scene;
		public bool Enabled = true, IsProxy;
		public bool IsValid => true;
		public bool Active => Enabled;
		public Vector3 WorldPosition, WorldScale = new( 1, 1, 1 );
		public Rotation WorldRotation;
		public Transform WorldTransform => new( WorldPosition, WorldRotation.Forward, WorldScale );
		public T GetComponent<T>() => GameObject.Get<T>();
		protected virtual void OnStart() { }
		protected virtual void OnRefresh() { }
		protected virtual void OnUpdate() { }
	}
	public static class ValidExtensions { public static bool IsValid( this Component component ) => component is not null; }
	public sealed class ModelRenderer : Component { }
	public sealed class BoxCollider : Component { public bool IsTrigger; }
}

public sealed class Toolgun : Sandbox.Component { }
public sealed class PlayerInventory : Sandbox.Component { public Sandbox.Component ActiveWeapon; }
public sealed class NetworkAccessor { public Sandbox.Connection Owner; }
public sealed class Player : Sandbox.Component
{
	public float Health = 100;
	public NetworkAccessor Network = new();
	public Sandbox.Transform EyeTransform;
}
public sealed class GameManager
{
	public static GameManager Current = new();
	public Player Pawn;
	public Player WindowUpgradePlayer( Sandbox.Connection caller, bool begin ) => Pawn;
}

namespace DarkRPNext
{
	internal static class DowntownHost { internal static bool Active = true; }

	// The pane's own private members, reached from the checks.
	internal sealed partial class DowntownGlass
	{
		private void RestoreSaved() { }
		internal bool Broken => IsBroken;
		internal void Start() => OnStart();
		internal void ToolRepair() => RequestToolRepair();
		internal bool Fit( WindowUpgrade kind ) => TryApplyUpgrade( kind );
	}
}
