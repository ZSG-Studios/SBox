using System.Text.Json;

public interface ISpawner { GameObject Prefab => null; }
public class PropSpawner : ISpawner { public Model Model => null; }
public class MountSpawner : ISpawner { public Model Model => null; }
public class BuilderSpawner : ISpawner { }
public sealed partial class DuplicatorSpawner( string json ) : ISpawner
{
	public DuplicationData Dupe { get; } = new() { Objects = System.Text.Json.Nodes.JsonNode.Parse( json ).AsArray() };
	public DuplicatorSpawner BuilderBlocks => this;
	public bool TooDeep { get; set; }
	public T ReadObjects<T>( Func<JsonElement, T> read )
	{
		using var doc = JsonDocument.Parse( json );
		return read( doc.RootElement );
	}
}
public class ToolMode
{
	public Player Player { get; set; }
	public bool Enabled { get; set; } = true;
	public bool Destroyed { get; private set; }
	public void Destroy() => Destroyed = true;
	public static bool IsWorldObject( GameObject go ) => go.Tags.Has( "world" );
}
public class ManualLink : Component { public GameObject Body { get; set; } }
public enum ToolInput { Primary, Reload, Secondary }
public interface IToolActionEvents
{
	public class ActionData
	{
		public ToolMode Tool { get; init; }
		public Connection Player { get; init; }
		public ToolInput Input { get; init; }
		public bool UpdatingExisting { get; init; }
		public bool Cancelled { get; set; }
	}
	public class PostActionData : ActionData { public List<GameObject> CreatedObjects { get; init; } }
	void OnToolAction( ActionData e );
	void OnPostToolAction( PostActionData e );
}
public partial class BuilderProp : Component { }
public class BuilderTool : ToolMode { }
public class BaseConstraintToolMode : ToolMode { }
public class BalloonEntity : Component { public Prop Prop; }
public partial class ThrusterEntity : Component { }
public partial class EmitterEntity : Component { }
public partial class HoverballEntity : Component { }
public class WheelEntity : Component { }
public partial class CameraEntity : Component { }
public class DynamiteEntity : Component { }
public partial class PointLightEntity : Component { }
public class SpotLightEntity : Component { }
public partial class BalloonTool : ToolMode { }
public partial class ButtonTool : ToolMode { }
public partial class ThrusterTool : ToolMode { }
public partial class EmitterTool : ToolMode { }
public partial class HoverballTool : ToolMode { }
public partial class WheelTool : ToolMode { }
public partial class CameraTool : ToolMode { }
public partial class LightTool : ToolMode { }
public class FourWheelVehicle : Component { }
#if !ENGINE
namespace Sandbox.Npcs { public class BaseNpc : Component { } }
#endif
namespace Sandbox.UI
{
	public static partial class Notices
	{
#if ENGINE
		public static void AddNotice( string icon, Color color, string text, float seconds = 5 ) { }
#endif
		public static Color DefaultColor => default;
		public static readonly List<(Connection Target, string Text)> Sent = new();
		public static void SendNotice( Connection target, string icon, Color iconColor, string text, float seconds = 5 )
			=> Sent.Add( (target, text) );
		public static void SendLocalizedNotice( Connection actor, string icon, Color color, string text, Dictionary<string,string> tokens, int seconds ) { }
	}
}

#if !ENGINE
public class ComponentBag : List<Component>
{
	public Action OnNextScan;
	public IEnumerable<Component> GetAll()
	{
		var callback = OnNextScan;
		OnNextScan = null;
		callback?.Invoke();
		return this;
	}
}
public class Prop : Component { public Color Tint; public Model Model { get; set; } }
public class Model
{
	public Model Data => this;
	public Model Bounds => this;
	public Model Mins => this;
	public float z => 0;
	public bool Explosive => false;
	public Model Physics => this;
	public List<int> Parts => null;
	public string ResourcePath { get; init; }
	public bool IsError { get; init; }
	public static Model Load( string name ) => name is "models/chair.vmdl" or "models/table.vmdl"
		? new Model { ResourcePath = name } : null;
}
public static class TypeLibrary
{
	public record Info( Type TargetType )
	{
		public bool IsAbstract => TargetType.IsAbstract;
		public bool IsGenericType => TargetType.IsGenericType;
	}
	public static Info GetType<T>( string name, bool exact ) => name switch
	{
		"Prop" => GetType( name ),
		"MotorEntity" => new( typeof( MotorEntity ) ),
		"thruster" => new( typeof( ThrusterEntity ) ), // ThrusterEntity's Sandbox alias in saved graphs.
		_ => null
	};
	public static Info GetType( string name ) => new( name == "Prop" ? typeof( Prop ) : typeof( BuilderProp ) );
}
public static class TestLists
{
	public static List<T> GetOrCreate<T>( this Dictionary<long,List<T>> rows, long key )
		=> rows.TryGetValue( key, out var list ) ? list : rows[key] = new();
}
public record struct Color(float r, float g, float b, float a) { public static Color White => new(1,1,1,1); public static Color Red => default; }

public enum ConVarFlags { Replicated, Server, GameSetting, Admin = 4 }
public class ConVarAttribute : Attribute { public ConVarAttribute( string key, ConVarFlags flags ) { } public string Help { get; set; } }
public class RangeAttribute : Attribute { public RangeAttribute( int min, int max ) { } }
public class TitleAttribute : Attribute { public TitleAttribute( string title ) { } }
public class GroupAttribute : Attribute { public GroupAttribute( string group ) { } }
public class OrderAttribute : Attribute { public OrderAttribute( int order ) { } }
#endif
