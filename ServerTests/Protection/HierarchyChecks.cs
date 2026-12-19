#if !ENGINE
using DarkRPNext;

public class MissingComponent : Component { }
public sealed class PrefabFile
{
	public bool IsValid = true, IsError;
	public object RootObject = new();
	public Scene SourceScene;
	public Func<GameObject> Create;
}
public partial class Scene { public PrefabFile Source; }
public static partial class SceneUtility
{
	public static Scene GetPrefabScene( PrefabFile file ) => file.SourceScene;
}
public sealed class CloneConfig { public Transform Transform; public bool StartEnabled; }
public partial class GameObject
{
	public bool IsPrefabInstanceRoot;
	public static GameObject Clone( PrefabFile file, CloneConfig config ) =>
		!config.StartEnabled ? file.Create() : throw new Exception( "prefab enabled before validation" );
}

internal static class HierarchyChecks
{
	internal static void Run( Player player, Connection host, Model good, Model bad, Action<bool,string> check )
	{
		var scene = player.Scene;
		var actor = player.Owner;
		var source = new Scene();
		source.Scene = source;
		var file = source.Source = new PrefabFile { SourceScene = source };
		Prop Add( GameObject go, Model model )
		{
			var prop = new Prop { GameObject = go, Model = model };
			go.Components.Add( prop );
			return prop;
		}
		Add( source, good );
		var child = new GameObject { Scene = source };
		child.SetParent( source );
		var second = Add( child, bad );
		second.Active = false;
		file.Create = () =>
		{
			var clone = new GameObject { Scene = scene };
			Add( clone, good );
			return clone;
		};
		bool Ready() => BuildingModels.TryPreparePrefab( player, file, out _ );
		check( !Ready(), "blocked inactive child denied" );
		second.Model = good;
		child.IsPrefabInstanceRoot = true;
		check( !Ready(), "unresolved nested prefab rejected" );
		child.IsPrefabInstanceRoot = false;
		foreach ( var component in new Component[] { new MissingComponent(), new BuilderProp() } )
		{
			component.GameObject = child;
			child.Components.Add( component );
			check( !Ready(), "unverifiable component rejected" );
			child.Components.Remove( component );
		}
		check( !BuildingModels.TryPrepareBuilder( player, out _ ), "restricted procedural builder unavailable" );
		source.Components.OnNextScan = () => throw new InvalidOperationException();
		check( !Ready(), "failed prefab scan denied" );
		check( BuildingModels.TryPreparePrefab( player, file, out var validate ), "resolved prefab accepted" );
		var live = file.Create();
		check( validate( [live] ) && !validate( [] ) && !validate( [live,live] ), "single live root required" );
		live.GetComponent<Prop>().Model = bad;
		check( !validate( [live] ), "live model changed after preflight" );
		live.GetComponent<Prop>().Model = good;
		BuildingModels.ReloadCommand( host );
		check( !validate( [live] ), "old prefab validation expires on reload" );
		live.Destroy();
	}
}
#endif
