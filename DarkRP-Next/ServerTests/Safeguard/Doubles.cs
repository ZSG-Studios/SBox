// Engine and city doubles for the three host files under test. Only members they use.
global using DarkRPNext;

public class Scene
{
	public bool IsDestroyed;
	public GameObjectSystemBase[] Systems = [];
}

public class Component { public GameObject GameObject; public bool IsValidComponent = true; }

public sealed class TrailRenderer : Component { }
public sealed class MapInstance : Component { }

public sealed class ComponentList( GameObject owner )
{
	public T Get<T>( FindMode mode ) where T : class =>
		owner.GetComponent<T>() ?? ((mode & FindMode.InAncestors) != 0 ? owner.Parent?.Components.Get<T>( mode ) : null);
}

[Flags] public enum FindMode { Enabled = 1, Disabled = 2, InSelf = 4, InAncestors = 8, EverythingInSelf = 16 }

public class GameObject
{
	public Scene Scene = Game.ActiveScene;
	public bool IsDestroyed;
	public string Name = "";
	public GameObject Parent;
	public Vector3 WorldPosition;
	public readonly List<Component> Parts = [];
	public readonly TagSet Tags = new();
	public GameObject Root => Parent?.Root ?? this;
	public readonly List<GameObject> Children = [];
	public IEnumerable<GameObject> GetAllObjects( bool enabled ) => Children.SelectMany( c => c.GetAllObjects( enabled ) ).Prepend( this );
	public ComponentList Components => new( this );
	public T GetComponent<T>( bool disabled = false ) where T : class => Parts.OfType<T>().FirstOrDefault();
	public T[] GetComponentsInChildren<T>( bool disabled ) => Parts.OfType<T>().ToArray();
	public T Add<T>() where T : Component, new() { var c = new T { GameObject = this }; Parts.Add( c ); return c; }
}

public sealed class TagSet
{
	private readonly HashSet<string> set = [];
	public void Add( string tag ) => set.Add( tag );
	public bool Has( string tag ) => set.Contains( tag );
}

public struct Vector3 { }

public static class Extensions
{
	public static bool IsValid( this GameObject go ) => go is not null && !go.IsDestroyed;
	public static bool IsValid( this Component c ) => c is not null && c.IsValidComponent;
	public static bool IsValid( this Scene s ) => s is not null && !s.IsDestroyed;
	public static bool IsValid( this object o ) => o is not null;
	public static Player FindPlayer( this GameObject go ) => go.GetComponent<Player>();

	// Stock HasAccess with our hook (Tools/Sandbox/hooks): the host, then our answer by the asking method's name, then the
	// owner rule (admins are exempt). The checks' own calls stand for a tool asking.
	public static bool HasAccess( this GameObject go, Connection caller, [System.Runtime.CompilerServices.CallerMemberName] string asking = null )
	{
		if ( caller.IsHost ) return true;
		if ( DrnSandboxHooks.Access( go, caller, asking == "Run" ? "CanTarget" : asking ) is { } answer ) return answer;
		var owner = go.GetComponent<Ownable>()?.Owner;
		return owner is null || owner == caller || Permissions.Has( caller, Permissions.Admin );
	}

	// A removal is what Sandbox's inspector asks it as.
	public static bool Allows( this GameObject go, string asked, Connection caller ) =>
		asked == "delete" ? DeleteInspectedObject( go, caller ) : throw new ArgumentException( asked );

	static bool DeleteInspectedObject( GameObject go, Connection caller ) => go.HasAccess( caller );
}

public sealed class Ownable : Component { public Connection Owner; public static bool OwnershipChecks = true; }

public static class Time { public static float Now; }
public sealed class RemoverTool : ToolMode { }
public struct RealTimeSince
{
	public float Value;
	public static implicit operator RealTimeSince( float seconds ) => new() { Value = seconds };
	public static implicit operator float( RealTimeSince since ) => since.Value;
}

public struct SteamId( long value )
{
	public long Value = value;
	public static implicit operator long( SteamId id ) => id.Value;
}

public sealed class Connection
{
	public static readonly List<Connection> All = [];
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId;
	public bool Admin;
	public bool IsHost;
}

public static class Permissions
{
	public const string Admin = "admin";
	public static bool Has( Connection c, string permission ) => c.Admin;
}

public static class Game
{
	public static Scene ActiveScene;
}

public static class Networking { public static bool IsHost = true; }
public static class Application { public static bool IsDedicatedServer = true; }
public static class Log
{
	public static readonly List<string> Warnings = [];
	public static void Warning( Exception e, string message ) { }
	public static void Warning( string message ) => Warnings.Add( message );
}

public static class FileSystem { public static readonly DataFiles Data = new(); }
public sealed class DataFiles
{
	public readonly Dictionary<string, string> Files = [];
	public bool FileExists( string path ) => Files.ContainsKey( path );
	public string ReadAllText( string path ) => Files[path];
}
public static class RealTime
{
	public static double NowDouble;
	public static float Now => (float)NowDouble;
}

public enum NetFlags { HostOnly = 1 }
public static class Rpc
{
	[AttributeUsage( AttributeTargets.Method )]
	public sealed class BroadcastAttribute( NetFlags flags = default ) : Attribute { public NetFlags Flags = flags; }
	public static Connection Last;
	public static IDisposable FilterInclude( Connection c ) { Last = c; return null; }
	public static Connection Caller;
}

public enum Stage { StartUpdate }

public class GameObjectSystemBase { }

public class GameObjectSystem<T> : GameObjectSystemBase where T : GameObjectSystemBase
{
	public Scene Scene;
	public Action Tick;
	public GameObjectSystem( Scene scene ) { Scene = scene; scene.Systems = [.. scene.Systems, this]; }
	protected void Listen( Stage stage, int order, Action action, string name ) => Tick = action;
	public static T Get( Scene scene ) => scene?.Systems.OfType<T>().FirstOrDefault();
	public virtual void Dispose() { }
}

public class ToolMode : Component
{
	public ToolMode() => GameObject = new GameObject();
	public bool Destroyed;
	public Scene Scene = Game.ActiveScene;
	public Player Player;
}

public sealed class Player : Component
{
	public static readonly Dictionary<Connection, Player> Pawns = new();
	public static Player FindForConnection( Connection c ) => c is null ? null : Pawns.GetValueOrDefault( c );
	public Scene Scene => GameObject.Scene;
	public bool Active = true;
	public float Health = 100;
	public NetworkInfo Network = new();
}

public sealed class NetworkInfo { public Connection Owner; }

public interface IToolActionEvents
{
	public sealed class ActionData
	{
		public ToolMode Tool;
		public Connection Player;
		public bool Cancelled;
	}
	void OnToolAction( ActionData e );
}

public static class Global
{
	public interface ISpawnEvents
	{
		public sealed class SpawnData
		{
			public ISpawner Spawner;
			public Connection Player;
			public bool Cancelled;
		}
		void OnSpawn( SpawnData e );
	}
}

public class ISpawner
{
	public Task Loading = Task.CompletedTask;
	public bool IsReady = true;
	public GameObject Prefab;
}
public sealed class PropSpawner : ISpawner { public object Model; }
public sealed class MountSpawner : ISpawner { public object Model; }
public sealed class DuplicatorSpawner : ISpawner { }
public sealed class BuilderSpawner : ISpawner { public string Data; }
public sealed class EntitySpawner : ISpawner { }
public sealed class MountPrefabSpawner : ISpawner { }

public sealed class GameManager
{
	public static GameManager Current;
	public Scene Scene = Game.ActiveScene;
	public readonly HashSet<(long, long)> Interior = [];
	public bool BusinessInteriorAllows( long owner, Connection actor, Vector3 at ) => Interior.Contains( (owner, actor.SteamId.Value) );
}

namespace DarkRPNext
{
	// The toolgun's owner check lives in DrnBuildAccess.Selection, which these checks do not reach.
	internal sealed partial class DrnBuildAccess
	{
		internal static bool AdmitsActor( Scene scene, Connection owner, Connection caller, out object bag ) { bag = null; return true; }
	}

	// The hook's other questions, not reached by these checks.
	internal static class DrnWiringGuard { public static bool Refuses( Connection caller, GameObject end, bool connecting ) => false; }
	internal static class DrnCityChanges { public static void Watch( Connection actor, GameObject target, string what ) { } }
	internal static class DrnSpawnPolicy { public static bool Allows( string type, string path ) => false; }

	// Nobody in these checks holds Blueprint.
	internal static class DrnSpawnRules { public static bool HoldsBlueprint( Connection player ) => false; }

	public sealed class RpSettings
	{
		public bool Building = true, PropProtection = true, Characters = true;
		public int PropShareSeconds = 600, MaxPropRecipients = 8;
		public bool Enabled( string module ) => module switch
		{
			"Building" => Building, "PropProtection" => PropProtection, "Characters" => Characters, _ => false
		};
	}

	public static class RpConfig
	{
		public static RpSettings Current = new();
		public static bool EnsureLoaded() => Current is not null;
	}

	internal sealed class BuildLedger
	{
		public static bool Enabled => RpConfig.Current.PropProtection;
		public static bool Active( Connection c ) => c is not null && c.SteamId.Value > 0 && Connection.Find( c.Id ) == c;
		public static readonly HashSet<GameObject> Paid = [];
		public static bool Missing;
		public static BuildLedger Get( Scene scene ) => Missing ? null : new();
		public bool IsPaid( GameObject go ) => Paid.Contains( go );
		public static readonly Dictionary<GameObject, GameObject> Attached = [];
		public static IEnumerable<GameObject> RemovalTargets( IEnumerable<GameObject> roots ) =>
			roots.SelectMany( go => Attached.TryGetValue( go, out var other ) ? new[] { go, other } : new[] { go } );
		public long? OwnerAccount( GameObject go ) => go.GetComponent<Ownable>()?.Owner?.SteamId.Value;
	}

	// The real book and rules (PartyBook.cs) over files in memory; only the host lookup is replaced.
	internal static class DrnParties
	{
		public static readonly Dictionary<string, byte[]> Files = [];
		public static PartyBook Book;
		public static PartyPolicy Policy = new();
		public static void Load()
		{
			Book = new PartyBook( new PartyStore(
				root => Files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => root + "/" + k[(root.Length + 1)..].Split( '/' )[0] ).Distinct(),
				dir => Files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k[(dir.Length + 1)..] ).Where( k => !k.Contains( '/' ) ),
				path => Files.TryGetValue( path, out var bytes ) ? System.Text.Encoding.UTF8.GetString( bytes ) : null,
				( path, bytes ) => Files.Add( path, bytes ),
				path => Files.Remove( path ) ) );
			Book.Load();
		}
		public static bool Allows( long owner, long actor, DrnPartyPermission permission ) => Book.Allows( owner, actor, permission, true );
	}

	public sealed class DrnCityLock
	{
		public static readonly HashSet<GameObject> City = [];
		public static bool IsCity( GameObject go ) => City.Contains( go );
	}

	internal static class DrnBuildRules { public static void Install() { } }
	internal static class DrnBuildHooks { public static void Install() { } }
	internal static class DrnToolSettings
	{
		public static bool Result = true;
		public static bool Valid( ToolMode mode ) => Result;
	}
	internal static class DrnMaterialPolicy { public static bool Allows( string path ) => path == "ok"; }
	internal static class BuildingModels { public static bool Allows( Player pawn, object model ) => (string)model == "ok"; }
	internal static class BuildingTools { public static bool Allows( Type type ) => type == typeof( Component ) || type == typeof( TrailRenderer ); }

	namespace Api
	{
		public static class Rp
		{
			public static class Jobs
			{
				public static readonly Dictionary<Connection, string> Held = [];
				public static bool TryGetCurrent( Connection c, out string job ) => Held.TryGetValue( c, out job );
			}
			public static class Government
			{
				public static bool Lockdown;
				public static Connection Police;
				public static bool LockdownBlocksSpawning( Scene s ) => Lockdown;
				public static bool IsPoliceOnDuty( Connection c ) => c == Police;
			}
			public static class CityOffice
			{
				public static Connection Mayor;
				public static bool IsMayor( Connection c ) => c == Mayor;
			}
		}
	}
}
