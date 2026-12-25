// Engine and surrounding-service stand-ins. Nothing here is under test.
global using Sandbox;
global using DarkRPNext;

namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z )
	{
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public float Length => MathF.Sqrt( x * x + y * y + z * z );
		public bool IsFinite => float.IsFinite( x + y + z );
		public float Distance( Vector3 o ) => (this - o).Length;
	}
	public record struct Transform( Vector3 Position );
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Game { public static bool IsOnMenu; public static Scene ActiveScene; }
	public static class RealTime { public static double NowDouble = 100; }
	public struct RealTimeSince
	{
		private double start;
		public static implicit operator RealTimeSince( float s ) => new() { start = RealTime.NowDouble - s };
		public static implicit operator float( RealTimeSince t ) => (float)(RealTime.NowDouble - t.start);
	}
	public struct TimeSince
	{
		private double start;
		public static implicit operator TimeSince( float s ) => new() { start = RealTime.NowDouble - s };
		public static implicit operator float( TimeSince t ) => (float)(RealTime.NowDouble - t.start);
	}
	public static class Log
	{
		public static readonly List<string> Warnings = new();
		public static void Warning( string m ) => Warnings.Add( m );
		public static void Info( string m ) { }
	}
	[Flags] public enum ConVarFlags { Server = 1, Admin = 2 }
	[AttributeUsage( AttributeTargets.All )] public sealed class ConCmdAttribute( string name, ConVarFlags flags ) : Attribute { public string Help { get; set; } }
	[AttributeUsage( AttributeTargets.All )] public sealed class PropertyAttribute : Attribute { }
	public sealed class TitleAttribute( string t ) : Attribute { }
	public sealed class CategoryAttribute( string c ) : Attribute { }
	public sealed class HideAttribute : Attribute { }
	public record struct SteamId( long Value ) { public static implicit operator long( SteamId id ) => id.Value; }
	public sealed class Connection( long account )
	{
		public static readonly List<Connection> All = new();
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id { get; } = Guid.NewGuid();
		public SteamId SteamId => new( account );
		public bool IsActive = true;
		public bool IsHost;
	}
	public static class Rpc
	{
		public static IDisposable FilterInclude( Connection c ) => new Scope();
		private sealed class Scope : IDisposable { public void Dispose() { } }
	}

	public sealed class Disk : DrnStandins.TextFiles
	{
		// Reading a file that is not there throws here.
		public override string ReadAllText( string p ) => Files[p];
	}
	public static class FileSystem { public static Disk Data = new(); }

	public enum Stage { StartUpdate }
	public interface ISceneStartup { void OnHostInitialize() { } }
	public class GameObjectSystem<T> where T : GameObjectSystem<T>
	{
		public GameObjectSystem( Scene scene ) { Scene = scene; }
		public Scene Scene { get; }
		public Action Listener;
		protected void Listen( Stage stage, int order, Action run, string name ) => Listener = run;
		public static T Get( Scene scene ) => scene.Systems.OfType<T>().FirstOrDefault();
	}
	public class Scene
	{
		public bool IsEditor;
		public readonly List<object> Systems = new();
		public readonly List<GameObject> Objects = new();
		public SceneDirectory Directory => new( this );
		public IEnumerable<T> GetAllComponents<T>() where T : class => Objects.Where( o => !o.IsDestroyed ).SelectMany( o => o.Parts ).OfType<T>();
	}
	public sealed class SceneDirectory( Scene scene ) { public GameObject FindByGuid( Guid id ) => scene.Objects.FirstOrDefault( o => o.Id == id && !o.IsDestroyed ); }

	public class Component
	{
		public GameObject GameObject;
		public bool Active = true;
		public Scene Scene => GameObject.Scene;
		protected virtual void OnFixedUpdate() { }
		public void Fixed() => OnFixedUpdate();
	}
	public interface ISitTarget { }
	public class BaseChair : Component, ISitTarget
	{
		public Player Occupant;
		public bool IsOccupied => Occupant is not null;
		public Player GetOccupant() => Occupant;
		public void Eject( Player p ) { if ( Occupant == p ) { Occupant = null; p.Seat = null; } }
	}
	public class FourWheelVehicle : Component { public BaseChair Seat; }
	public class Rigidbody : Component { public Vector3 Velocity; }
	public class PlayerController : Component { }
	public class Ownable : Component
	{
		public Connection Owner;
		public static void Set( GameObject go, Connection owner ) => (go.GetComponent<Ownable>() ?? go.AddComponent<Ownable>()).Owner = owner;
	}

	[Flags] public enum GameObjectFlags { NotSaved = 1 }
	public sealed class Tags { public readonly HashSet<string> All = new(); public void Add( string t ) => All.Add( t ); }
	public sealed class PrefabFile { public string Path; public Action<GameObject> Build; }
	public struct CloneConfig { public Transform Transform; public bool StartEnabled; }
	public static class ResourceLibrary
	{
		public static readonly Dictionary<string, PrefabFile> Prefabs = new();
		public static T Get<T>( string path ) where T : class => Prefabs.GetValueOrDefault( path ) as T;
	}
	public class GameObject
	{
		public static bool SpawnFails;
		public Scene Scene;
		public Guid Id = Guid.NewGuid();
		public string Name;
		public GameObject Parent;
		public readonly List<GameObject> Children = new();
		public readonly List<Component> Parts = new();
		public bool Enabled, IsDestroyed;
		public GameObjectFlags Flags;
		public readonly Tags Tags = new();
		public Vector3 WorldPosition;
		public GameObject( Scene scene, GameObject parent = null )
		{
			Scene = scene; Parent = parent; scene.Objects.Add( this ); parent?.Children.Add( this );
		}
		public GameObject Root => Parent is null ? this : Parent.Root;
		private IEnumerable<GameObject> Tree => new[] { this }.Concat( Children.SelectMany( c => c.Tree ) );
		public T AddComponent<T>() where T : Component, new() { var c = new T { GameObject = this }; Parts.Add( c ); return c; }
		public T GetComponent<T>( bool disabled = false ) where T : class => Parts.OfType<T>().FirstOrDefault();
		public IEnumerable<T> GetComponents<T>( bool disabled = false ) => Parts.OfType<T>();
		public IEnumerable<T> GetComponentsInChildren<T>( bool disabled = false ) => Tree.SelectMany( g => g.Parts ).OfType<T>();
		public void Destroy() { foreach ( var g in Tree.ToArray() ) g.IsDestroyed = true; }
		public bool NetworkSpawn( bool active, object owner ) => !SpawnFails;
		public static GameObject Clone( PrefabFile prefab, CloneConfig config )
		{
			var go = new GameObject( Game.ActiveScene ) { WorldPosition = config.Transform.Position };
			prefab.Build( go );
			return go;
		}
	}
	public static class Validity
	{
		public static bool IsValid( this GameObject g ) => g is { IsDestroyed: false };
		public static bool IsValid( this Component c ) => c is { GameObject.IsDestroyed: false };
		public static bool IsValid( this Player p ) => p is not null;
	}

	public class PlayerData { }
	public class Player
	{
		public GameObject GameObject;
		public PlayerController Controller;
		public PlayerData PlayerData = new();
		public Connection Owner;
		public Player Network => this;
		public Scene Scene => GameObject.Scene;
		public bool Active = true;
		public float Health = 100;
		public BaseChair Seat;
		public bool IsSeated => Seat is not null;
		public Vector3 WorldPosition { get => GameObject.WorldPosition; set => GameObject.WorldPosition = value; }
		public T GetComponentInParent<T>( bool disabled ) where T : class => Seat as T;
		public T GetComponent<T>() where T : class => this as T;
	}
}
namespace Sandbox.Movement { }

namespace DarkRPNext
{
	internal sealed record OwnedVehicleModel( string Id, string Prefab );
	internal static class OwnedVehicleModels
	{
		internal static readonly OwnedVehicleModel[] All = { new( "drn.buggy", "buggy.prefab" ), new( "drn.van", "van.prefab" ), new( "drn.ghost", "missing.prefab" ) };
		internal static OwnedVehicleModel Find( string id ) => All.FirstOrDefault( m => m.Id == id );
	}
	internal sealed class RpSettings
	{
		internal readonly HashSet<string> Off = new();
		internal bool Enabled( string module ) => !Off.Contains( module );
		internal bool VehicleDisabled( string id ) => false;
	}
	internal static class RpConfig { internal static RpSettings Current = new(); }
	internal sealed partial class GarageBindings( Scene scene ) : GameObjectSystem<GarageBindings>( scene ), ISceneStartup
	{
		private Guid[] orderedIds;
		private bool initialized, bindingBusy;
		private object pending;
		partial void PrepareStartupAssignments();
		/// <summary>Stands in for an admin binding the authored car to an account with these members.</summary>
		internal void Bind( FourWheelVehicle car, params GameObject[] members ) =>
			assigned[car] = new( 1, "drn.buggy", "", members, null, car.GameObject.Id, car.Seat, car.Seat.GameObject );
	}
}

public sealed partial class GameManager
{
	private sealed partial class Session { }
	private readonly Dictionary<Guid, Session> sessions = new();
	internal static GameManager Current;
	internal Scene Scene;
	private readonly Dictionary<Connection, Player> pawns = new();

	internal PartyPolicy PartySettings = PartyPolicy.Parse( "{}" );
	internal PartyBook LoadedPartyBook;

	/// <summary>Where the placement helper puts a car; null is a blocked spot (the engine traces live in GarageSpawnPose).</summary>
	internal static Transform? Pose = new Transform( new Vector3( 120, 0, 0 ) );
	private static Transform? GarageSpawnPose( Scene scene, Player pawn ) => Pose;

	private bool ProfileReady( Connection c ) => c is not null && sessions.ContainsKey( c.Id );
	private Player FindLivePlayer( Connection c ) => c is not null && pawns.GetValueOrDefault( c ) is { Health: > 0 } p ? p : null;
	private bool IsCurrentPlayerData( PlayerData data, Connection c ) => data is not null;

	private (string Direction, int Distance)? located;
	private bool? visit;
	private void ReceiveOwnedLocation( Guid to, Guid request, string direction, int distance ) => located = (direction, distance);
	private void ReceivePassengerVisit( Guid to, Guid request, Guid pawn, Guid root, Guid part, bool approved ) => visit = approved;

	internal Connection Join( long account )
	{
		var c = new Connection( account );
		Connection.All.Add( c );
		sessions[c.Id] = new();
		var go = new GameObject( Scene );
		var player = new Player { GameObject = go, Owner = c };
		player.Controller = go.AddComponent<PlayerController>();
		// The pawn's controller is not part of any car until it sits in one.
		pawns[c] = player;
		return c;
	}
	internal void Leave( Connection c ) { Connection.All.Remove( c ); c.IsActive = false; sessions.Remove( c.Id ); }
	internal Player Pawn( Connection c ) => pawns[c];
	internal (string Status, string[] Rows) Garage( Connection c, string action, Guid car )
	{
		var status = "none";
		var rows = "";
		OwnedGarage( c, action, car == default ? "" : car.ToString( "N" ), ref status, ref rows );
		return (status, rows.Split( '\n', StringSplitOptions.RemoveEmptyEntries ));
	}
	internal (string Direction, int Distance)? Locate( Connection c, Guid car )
	{
		located = null;
		return TryLocateOwned( c, car.ToString( "N" ), Guid.NewGuid() ) ? located : null;
	}
	internal bool? Visit( Connection c, Guid pawn, Guid root, Guid part, Guid? request = null )
	{
		visit = null;
		SendPassengerVisit( c, request ?? Guid.NewGuid(), pawn, root, part );
		return visit;
	}
}
