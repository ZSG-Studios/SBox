// Minimal scene and clock for exercising the production host ledger without starting the editor.
public interface ISceneEvent<T> { }
public class Component
{
	public GameObject GameObject { get; set; }
	public Component Network => this;
	public bool Active { get; set; } = true;
	public Scene Scene => GameObject.Scene;
	public Connection Owner { get; set; }
	public T GetComponent<T>() where T : class => GameObject?.GetComponent<T>();
}
public class MapInstance : Component { }
public class PhysicsFilter : Component { }
public class PropertyDoorMarker : Component { }
public class Joint : Component { public enum AttachmentMode { Auto, LocalFrames } public GameObject Object1, Object2, AnchorBody, Body; }
public class Rigidbody : Component { public bool Gravity; public float GravityScale; public bool Enabled = true, MotionEnabled = true; public HashSet<Joint> Joints = new(); }
public class Collider : Component { public HashSet<Joint> Joints = new(); }
public class Terrain : Component { }
public class Ownable : Component
{
	public static Ownable Set( GameObject go, Connection actor ) {
		var item = go.Item ??= new() { GameObject = go };
		DarkRPNext.BuildLedger.Get( go.Scene )?.Register( item, actor );
		return item;
	}
}
public class Connection( long id )
{
	public readonly record struct AccountId( long Value )
	{
		public static implicit operator long( AccountId id ) => id.Value;
	}
	public AccountId SteamId => new( id );
	public Guid Id { get; } = Guid.NewGuid();
	public bool IsHost { get; set; }
	public string DisplayName { get; set; } = "";
	public static Connection Host { get; set; } = new( 1 ) { IsHost = true };
	public static List<Connection> All { get; } = new();
	public static Action<Guid> OnLookup;
	public static Connection Find( Guid id )
	{
		OnLookup?.Invoke( id );
		return All.FirstOrDefault( c => c.Id == id );
	}
}
public partial class GameObject
{
	public Guid Id { get; } = Guid.NewGuid();
	public Scene Scene { get; set; }
	public GameObject Parent { get; set; }
	public GameObject Root => Parent is null or global::Scene ? this : Parent.Root;
	public Ownable Item { get; set; }
	public HashSet<string> Tags { get; } = new();
	public List<GameObject> Children { get; } = new();
	public bool PendingDestruction;
	public bool IsDestroyed => Destroyed || PendingDestruction;
	public bool Enabled => true;
	public ComponentBag Components { get; } = new();
	public bool Destroyed { get; private set; }
	public void SetParent( GameObject parent, bool keepWorld = true )
	{
		Parent?.Children.Remove( this );
		Parent = parent;
		parent?.Children.Add( this );
	}
	public void Destroy()
	{
		Destroyed = true;
		foreach ( var child in Children ) child.Destroy();
	}
	public Player FindPlayer() => null;
	public T GetComponent<T>( bool disabled = false ) where T : class => Item as T ?? Components.OfType<T>().FirstOrDefault();
	public T GetComponentInParent<T>( bool disabled ) where T : class => GetComponent<T>( disabled ) ?? Parent?.GetComponentInParent<T>( disabled );
	public IEnumerable<GameObject> GetAllObjects( bool enabled ) => Children.SelectMany( c => c.GetAllObjects( enabled ) ).Prepend( this );
}
public static class Helpers
{
	public static readonly HashSet<(Guid, GameObject)> Grants = new();
	public static bool IsValid( this object obj ) => obj is not null and not GameObject { Destroyed: true } and not Component { GameObject.Destroyed: true };
	public static bool Has( this HashSet<string> tags, string key ) => tags.Contains( key );
}
public partial class Scene : GameObject { }
public class GameObjectSystem<T> where T : class
{
	public Scene Scene { get; }
	private static T current;
	public static T Current => current;
	public GameObjectSystem( Scene scene ) { Scene = scene; current = this as T; }
	protected enum Stage { StartUpdate, FinishUpdate }
	public static T Get( Scene scene ) => current;
	public virtual void Dispose() { }
	public Action Tick { get; private set; }
	protected void Listen( Stage stage, int order, Action callback, string name ) => Tick = callback;
}
public static class Networking { public static bool IsHost = true; }
public static class RealTime { public static double NowDouble; }
public record struct RealTimeSince( double Start )
{
	public static implicit operator RealTimeSince( int value ) => new( RealTime.NowDouble - value );
	public static implicit operator double( RealTimeSince value ) => RealTime.NowDouble - value.Start;
}
public class RpConfig
{
	public static bool Loaded = true;
	public static bool EnsureLoaded() => Loaded;
	public static RpSettings Current { get; set; } = new();
}
public class RpSettings
{
	public int MaxProps { get; set; } = 50;
	public int PropShareSeconds { get; set; } = 600;
	public int MaxPropRecipients { get; set; } = 8;
	public int DisconnectGraceSeconds => 10;
	public bool Building { get; set; } = true;
	public bool Enabled( string name ) => name == "Building" ? Building : name is "PropProtection" or "Characters";
}
