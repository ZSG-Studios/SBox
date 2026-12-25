// Small scene doubles for the real CleanupSystem. They model parents, flags, ids and events only: no engine, no network.
global using Sandbox;
global using Sandbox.Diagnostics;
using System.Text.Json.Nodes;

namespace Sandbox.UI { internal static class Marker { } }

namespace Sandbox.Diagnostics
{
	public static class Assert { public static void True( bool ok, string message ) { if ( !ok ) throw new Exception( message ); } }
}

namespace Sandbox
{
	[Flags]
	public enum GameObjectFlags { None = 0, Hidden = 1, NotSaved = 2, Bone = 4, Attachment = 8, DontDestroyOnLoad = 16, Loading = 32, NotNetworked = 64 }
	public static class FlagExtensions { public static bool Contains( this GameObjectFlags f, GameObjectFlags x ) => (f & x) == x; }

	public interface IValid { bool IsValid { get; } }
	public static class ValidExtensions { public static bool IsValid( this IValid o ) => o is not null && o.IsValid; }

	public class Component : IValid
	{
		public GameObject GameObject { get; internal set; }
		public Scene Scene => GameObject.Scene;
		public bool IsValid => GameObject is { IsDestroyed: false };
	}

	public class ComponentList( GameObject owner )
	{
		internal readonly List<Component> Items = new();
		public T Get<T>( bool includeDisabled = false ) where T : class => Items.OfType<T>().FirstOrDefault();
		internal GameObject Owner => owner;
	}

	public class GameObject : IValid
	{
		public Guid Id = Guid.NewGuid();
		public string Name = "";
		public GameObjectFlags Flags;
		public GameObject Parent { get; private set; }
		public Scene Scene { get; protected set; }
		public List<GameObject> Children { get; } = new();
		public ComponentList Components { get; }
		public bool IsDestroyed { get; private set; }
		public bool IsValid => !IsDestroyed;
		public bool IsNetworkRoot;

		protected GameObject() => Components = new( this );
		// As in the engine, no parent means the active scene's root.
		public GameObject( GameObject parent ) : this()
		{
			Parent = parent ?? Game.ActiveScene;
			Scene = Parent.Scene;
			Parent.Children.Add( this );
		}

		public T AddComponent<T>() where T : Component, new()
		{
			var c = new T { GameObject = this };
			Components.Items.Add( c );
			return c;
		}
		public T GetComponent<T>() where T : class => Components.Get<T>();
		public T GetComponentInParent<T>( bool includeDisabled, bool includeSelf ) where T : class
		{
			for ( var o = includeSelf ? this : Parent; o is not null; o = o.Parent )
				if ( o.Components.Get<T>( true ) is { } found ) return found;
			return null;
		}
		public IEnumerable<GameObject> SelfAndDescendants() => Children.ToArray().SelectMany( c => c.SelfAndDescendants() ).Prepend( this );

		public void Destroy()
		{
			foreach ( var child in Children.ToArray() ) child.Destroy();
			IsDestroyed = true;
			Parent?.Children.Remove( this );
		}

		public JsonObject Serialize() => new()
		{
			["__guid"] = Id, ["Name"] = Name,
			["Children"] = new JsonArray( Children.Select( c => (JsonNode)c.Serialize() ).ToArray() )
		};
		public void Deserialize( JsonObject node )
		{
			Id = (Guid)node["__guid"];
			Name = (string)node["Name"];
			foreach ( var child in node["Children"].AsArray() ) new GameObject( this ).Deserialize( child.AsObject() );
		}
	}

	public class Directory( Scene scene )
	{
		public GameObject FindByGuid( Guid id ) => scene.SelfAndDescendants().FirstOrDefault( o => o.Id == id );
		public IEnumerable<GameObject> FindByName( string name ) => scene.SelfAndDescendants().Where( o => o.Name == name ).ToArray();
	}

	public class Scene : GameObject
	{
		public bool IsEditor;
		public Directory Directory { get; }
		internal readonly List<GameObjectSystem> Systems = new();
		public Scene() { Scene = this; Directory = new( this ); }
		// The engine lists the scene itself too, which CleanupSystem has to skip.
		public IEnumerable<GameObject> GetAllObjects( bool enabledOnly ) => SelfAndDescendants().ToArray();
		public IEnumerable<T> GetAllComponents<T>() => SelfAndDescendants().SelectMany( o => o.Components.Items ).OfType<T>().ToArray();
		public IEnumerable<T> GetComponentsInChildren<T>( bool includeDisabled ) => GetAllComponents<T>();
		public void RunEvent<T>( Action<T> action )
		{
			foreach ( var target in Systems.OfType<T>().Concat( GetAllComponents<T>() ).ToArray() ) action( target );
		}
	}

	public interface ISceneEvent<T> { }
	public class SceneLoadOptions { }
	public class LoadingContext { }
	public interface ISceneStartup { void OnClientInitialize() { } }
	public interface ISceneLoadingEvents
	{
		void BeforeLoad( Scene scene, SceneLoadOptions options ) { }
		Task OnLoad( Scene scene, SceneLoadOptions options, LoadingContext context ) => Task.CompletedTask;
	}

	public class GameObjectSystem
	{
		public enum Stage { StartUpdate, FinishUpdate }
		public Scene Scene { get; }
		internal readonly List<Action> Listeners = new();
		public GameObjectSystem( Scene scene ) { Scene = scene; scene.Systems.Add( this ); }
		protected void Listen( Stage stage, int order, Action action, string name ) => Listeners.Add( action );
	}
	public class GameObjectSystem<T>( Scene scene ) : GameObjectSystem( scene ) where T : GameObjectSystem
	{
		public static T Current => Game.ActiveScene?.Systems.OfType<T>().FirstOrDefault();
	}

	public struct RealTimeSince
	{
		public static double Now;
		private double start;
		public static implicit operator float( RealTimeSince s ) => (float)(Now - s.start);
		public static implicit operator RealTimeSince( float age ) => new() { start = Now - age };
	}

	public class Connection { public Guid Id = Guid.NewGuid(); }
	public static class Networking { public static bool IsHost = true; }
	public enum NetFlags { HostOnly }
	public static class Rpc
	{
		public static Connection Caller;
		public sealed class HostAttribute : Attribute { }
		public sealed class BroadcastAttribute( NetFlags flags ) : Attribute { public NetFlags Flags => flags; }
	}
	public sealed class ConCmdAttribute( string name ) : Attribute { public string Name => name; }
	public static class Log { public static void Info( object o ) { } public static void Warning( object o ) => throw new Exception( "Unexpected warning: " + o ); }

	public sealed class LanguageDouble { public string GetPhrase( string key, Dictionary<string, object> data ) => key; }
	public static class Game { public static Scene ActiveScene; public static LanguageDouble Language = new(); }
	public struct Color { public static Color Red, Green; }

	public class MapInstance : Component { }
	public class Player : Component { }
	public class PlayerObserver : Component { }
	public class PlayerData : Component { }
	public class Ownable : Component { public Connection Owner; }
	public static class Permissions { public const string Admin = "admin"; public static Connection Staff; public static bool Has( Connection c, string p ) => p == Admin && c is not null && c == Staff; }
	public static class Notices
	{
		public static void AddNotice( string icon, Color color, string text ) { }
		public static void SendLocalizedNotice( Connection target, string icon, Color color, string phrase, Dictionary<string, string> tokens = null ) { }
	}
}

// The fields GameManager.StoreCleanup.Server.cs reads. StoreChecks pins them to the real StoreSpawn.
public sealed partial class GameManager
{
	public static GameManager Current;
	public Scene Scene;
	public static Connection FindPlayerWithName( string name ) => null;
	internal sealed class StoreSpawn
	{
		internal DarkRPNext.DrnStoreSite Site;
		internal GameObject Clerk;
		internal readonly List<DarkRPNext.DrnStoreShelf> Shelves = new();
		internal GameObject LotSign;
		internal GameObject LotBollards;
		internal readonly List<GameObject> LotCars = new();
	}
	private readonly List<StoreSpawn> storeSpawns = new();
	internal List<StoreSpawn> Stores => storeSpawns;
}

namespace DarkRPNext
{
	public interface IDrnSafePickup { }
	public class DrnStoreSite : Component { }
	public class DrnStoreShelf : Component { }
	internal sealed partial class DrnStoresSystem( Scene scene ) : GameObjectSystem( scene ) { }
	public class CustodyPointMarker : Component { }

	// The fields DowntownOverlay.Cleanup.cs reads. SourceChecks pins them to the real partial files.
	internal sealed partial class DowntownOverlay : GameObjectSystem
	{
		private readonly List<GameObject> roots = new();
		private readonly List<GameObject> garageRoots = new();
		private readonly List<GameObject> ladderRoots = new();
		private readonly List<GameObject> openLadderRoots = new();
		private MapInstance bound;
		public DowntownOverlay( Scene scene ) : base( scene ) { }
		internal Dictionary<string, List<GameObject>> Lists => new()
		{
			["roots"] = roots, ["garageRoots"] = garageRoots, ["ladderRoots"] = ladderRoots, ["openLadderRoots"] = openLadderRoots
		};
		internal void Bind( MapInstance map ) => bound = map;
	}
}
