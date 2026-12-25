// Stand-ins for the engine and the modules the card actions ask. They hold state and record calls; no rules of their own.
global using Sandbox;

namespace Sandbox
{
	public class ContextMenuAttribute : Attribute { public int Order; }
	public static class Rpc
	{
		public static Connection Caller;
		public class HostAttribute : Attribute { }
	}
	public class Menu
	{
		public List<string> Options = new();
		public Dictionary<string, Action> Clicks = new();
	}
	public class ContextMenuBuilder
	{
		public GameObject Target;
		public Menu Menu = new();
		string prefix = "";
		public ContextMenuBuilder( GameObject target ) => Target = target;
		public void AddOption( string text, Action clicked, string icon = null ) { Menu.Options.Add( prefix + text ); Menu.Clicks[prefix + text] = clicked; }
		public ContextMenuBuilder AddSubmenu( string text, string icon = null ) => new( Target ) { Menu = Menu, prefix = prefix + text + "/" };
	}

	public record struct Color( float r, float g, float b, float a )
	{
		public static Color White => new( 1, 1, 1, 1 );
		public static Color Black => new( 0, 0, 0, 1 );
		public static Color Red => new( 1, 0, 0, 1 );
		public static Color Orange => new( 1, 0.5f, 0, 1 );
		public static Color Yellow => new( 1, 1, 0, 1 );
		public static Color Green => new( 0, 1, 0, 1 );
		public static Color Blue => new( 0, 0, 1, 1 );
		public static Color Magenta => new( 1, 0, 1, 1 );
	}
	public class Material
	{
		public string ResourcePath; public static Material Load( string path ) => path.Contains( "missing" ) ? null : new Material { ResourcePath = path };
	}

	public class Connection
	{
		public static Connection Host;
		public Guid Id = Guid.NewGuid();
		public bool IsHost, Admin;
	}
	public static class Permissions
	{
		public const string Admin = "admin";
		public static bool Has( Connection connection, string permission ) => connection.Admin;
	}
	public static class Networking { public static bool IsHost = true; }
	public static class Time { public static double NowDouble; }

	public class Network
	{
		public GameObject Owner, RootGameObject;
		public int Refreshes;
		public void Refresh( Component component = null ) => Refreshes++;
	}
	public class Scene { }
	public class Tags : HashSet<string> { public bool Has( string tag ) => Contains( tag ); }
	public class Component
	{
		public GameObject GameObject;
		public Network Network => GameObject.Network;
		public Scene Scene => GameObject.Scene;
		public T GetComponent<T>() where T : class => GameObject.GetComponent<T>();
	}
	public class Rigidbody : Component { public bool MotionEnabled = true; }
	public class ModelRenderer : Component { public Color Tint; public Material MaterialOverride; }
	public class Prop : ModelRenderer { }
	public class Ownable : Component { public Connection Owner; }
	public enum FindMode { EverythingInSelf }
	public class GameObject
	{
		public string Name = "crate";
		public DarkRPNext.Vector3 WorldPosition;
		public Scene Scene;
		public bool IsDestroyed, IsProxy;
		public Tags Tags = new();
		public Network Network = new();
		public List<Component> Parts = new();
		public ComponentList Components => new( this );
		public T Add<T>() where T : Component, new() { var part = new T { GameObject = this }; Parts.Add( part ); return part; }
		public T GetComponent<T>( bool includeDisabled = false ) where T : class => Parts.OfType<T>().FirstOrDefault();
		public IEnumerable<T> GetComponentsInChildren<T>() => Parts.OfType<T>();
	}
	public class ComponentList( GameObject go )
	{
		public T Get<T>( FindMode mode ) where T : class => go.GetComponent<T>();
	}
	public static class Extensions
	{
		// As in the engine, these may be asked of nothing, so they cannot be instance members.
		public static bool IsValid( this GameObject go ) => go is not null && !go.IsDestroyed;
		public static bool IsValid( this Component part ) => part is not null && !part.GameObject.IsDestroyed;
		public static Player FindPlayer( this GameObject go ) => go.GetComponent<Player>();
	}
	public class Player : Component
	{
		public float Health = 100;
		public static Dictionary<Connection, Player> All = new();
		public static Player FindForConnection( Connection connection ) => All.GetValueOrDefault( connection );
	}
}

namespace DarkRPNext
{
	public enum DrnPartyPermission { Physgun, Tool }
	public enum DrnBuildRefusal { BuildingOff, ToolNotApproved, MaterialNotAllowed, NotYours, CityProperty }
	public static class DrnBuildRefusals
	{
		public static List<DrnBuildRefusal> Sent = new();
		public static void Send( Connection actor, DrnBuildRefusal reason ) => Sent.Add( reason );
	}
	public static class BuildLedger { public static bool Active( Connection actor ) => true; }
	public static class DrnBuildAccess { public static bool On = true; public static bool BuildingEnabled() => On; }
	public static class DrnCityLock { public static bool IsCity( GameObject go ) => go.Tags.Has( "drn_city" ); }
	public static class DrnPropGrants
	{
		public static HashSet<DrnPartyPermission> Granted = new();
		public static List<DrnPartyPermission> Asked = new();
		public static bool HasAccess( GameObject target, Connection actor, DrnPartyPermission right )
		{
			Asked.Add( right );
			return actor.Admin || target.GetComponent<Ownable>().Owner == actor || Granted.Contains( right );
		}
	}
	public static class DrnMaterialPolicy
	{
		public record Choice( string Path, string Title );
		public static IReadOnlyList<Choice> Choices() => [new( "materials/default.vmat", "Default material" )];
		public static bool Allows( string path ) => path.StartsWith( "materials/" );
	}
	public record struct Vector3( float x, float y, float z );
	public enum DrnLogCategory { Building, Staff }
	public static class DrnAdminLog
	{
		public static List<(string Action, Connection Actor, string Detail, Connection Target)> Entries = new();
		public static List<Vector3?> Places = new();
		public static void Write( DrnLogCategory category, string action, Connection actor, string detail, Connection target = null, Vector3? at = null )
		{
			if ( category == DrnLogCategory.Staff ) Places.Add( at );
			Entries.Add( (action, actor, detail, target) );
		}
	}
}
