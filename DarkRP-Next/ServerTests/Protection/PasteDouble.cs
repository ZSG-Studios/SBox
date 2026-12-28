using System.Text.Json.Nodes;

public class DuplicationData { public JsonArray Objects { get; init; } }
#if !ENGINE
public static partial class Game { public static bool IsOnMenu { get; set; } public static Scene ActiveScene { get; set; } }
public struct Vector3
{
	public float x,y,z;
	public Vector3( float x, float y, float z ) => (this.x,this.y,this.z) = (x,y,z);
	public static Vector3 Up => new(0,0,1);
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new(a.x+b.x,a.y+b.y,a.z+b.z);
	public static Vector3 One => new(1,1,1);
	public static Vector3 operator /( Vector3 a, float scale ) => new(a.x/scale,a.y/scale,a.z/scale);
	public static Vector3 operator -( Vector3 a, Vector3 b ) => default;
	public static Vector3 operator *( Vector3 a, float scale ) => new(a.x*scale,a.y*scale,a.z*scale);
}
public struct Rotation { public float x,y,z,w; public static Rotation Identity => new() { w = 1 }; }
public struct Transform
{
	public static Transform Zero => new(default, Rotation.Identity);
	public Vector3 Position, Scale;
	public Vector3 Up => default;
	public Rotation Rotation;
	public Transform( Vector3 position, Rotation rotation ) => (Position,Rotation,Scale) = (position,rotation,Vector3.One);
	public Transform WithPosition(Vector3 position) => new(position, Rotation);
	public Transform ToWorld( Transform local ) => local;
}
public static partial class SceneUtility
{
	public static Dictionary<Guid,Guid> MakeIdGuidsUnique( JsonObject json ) => new();
}
public partial class Scene
{
	public List<GameObject> Created { get; } = new();
	public Action<GameObject> OnDeserialize;
	public Func<GameObject,bool> OnNetworkSpawn;
	public Action OnBatchEnd;
	public Scene Directory => this;
	public GameObject FindByGuid( Guid id ) => null;
	public Component FindComponentByGuid( Guid id ) => null;
	public IDisposable BatchGroup() => new Batch( this );
	private sealed class Batch( Scene scene ) : IDisposable
	{
		public void Dispose() => scene.OnBatchEnd?.Invoke();
	}
}
public partial class GameObject
{
	public string Name;
	public Transform WorldTransform;
	public GameObject() { }
	public GameObject( Scene scene, bool enabled )
	{
		Scene = scene;
		scene.Created.Add( this );
	}
	public class DeserializeOptions { public Transform TransformOverride; public bool DisableScripts; }
	public void Deserialize( JsonObject obj, DeserializeOptions options )
	{
		Components.Add( new Prop { GameObject = this, Model = Model.Load( obj["Components"]?[0]?["Model"]?.ToString() ) } );
		Scene.OnDeserialize?.Invoke( this );
	}
	public bool NetworkSpawn( bool enabled, Connection owner ) => Scene.OnNetworkSpawn?.Invoke( this ) ?? true;
}
#endif
