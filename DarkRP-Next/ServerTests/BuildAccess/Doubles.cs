// Minimal engine doubles for the BuildAccess host rules. Only members the compiled sources use.
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

public class Scene { }

public class Component { public GameObject GameObject { get; set; } }

public sealed class ComponentList
{
	internal readonly List<Component> Items = new();
	public IEnumerable<Component> GetAll() => Items;
}

public class GameObject
{
	public Scene Scene { get; set; } = Game.ActiveScene;
	public bool IsDestroyed { get; set; }
	public bool IsPrefabInstance { get; set; }
	public string PrefabInstanceSource { get; set; }
	public ComponentList Components { get; } = new();
	public List<GameObject> Children { get; } = new();

	public IEnumerable<GameObject> GetAllObjects( bool enabledOnly )
	{
		yield return this;
		foreach ( var child in Children )
			foreach ( var go in child.GetAllObjects( enabledOnly ) ) yield return go;
	}

	public T Add<T>() where T : Component, new()
	{
		var component = new T { GameObject = this };
		Components.Items.Add( component );
		return component;
	}
}

public static class ValidityExtensions
{
	public static bool IsValid( this GameObject go ) => go is not null && !go.IsDestroyed;
	public static bool IsValid( this Component component ) => component is not null;
	public static bool IsValid( this ToolMode tool ) => tool is not null && !tool.Destroyed;
}

public static class Game
{
	public static Scene ActiveScene { get; set; }
	public static TypeLibraryDouble TypeLibrary { get; } = new();
}

// Capability and prohibited component types named by BuildingTools.
public class MotorEntity : Component { }
public class WheelEntity : Component { }
public class LengthConstraintEntity : Component { }
public class ThrusterEntity : Component { }
public class HoverballEntity : Component { }
public class HoverballMorphs : Component { }
public class BalloonEntity : Component { }
public class EmitterEntity : Component { }
public class TrailRenderer : Component { }
public class EntitySpawnerEntity : Component { }
public class BaseCombatWeapon : Component { }

public class ToolMode : Component { public bool Destroyed; }

[AttributeUsage( AttributeTargets.Property )] public sealed class PropertyAttribute : Attribute { }
[AttributeUsage( AttributeTargets.Property )] public sealed class ClientEditableAttribute : Attribute { }

[AttributeUsage( AttributeTargets.Property )]
public sealed class RangeAttribute( float min, float max, bool clamped = true ) : Attribute
{
	public float Min { get; } = min;
	public float Max { get; } = max;
	public bool Clamped { get; } = clamped;
}

public record struct Color( float r, float g, float b, float a );
public record struct Vector2( float x, float y );
public record struct Vector3( float x, float y, float z );
public record struct Angles( float pitch, float yaw, float roll );
public record struct Rotation( float x, float y, float z, float w );

// TypeLibrary over reflection, shaped like the engine's TypeDescription/PropertyDescription.
public sealed class TypeLibraryDouble
{
	public TypeDescription GetType( Type type ) => type is null || Unknown.Contains( type ) ? null : new TypeDescription( type );
	internal readonly HashSet<Type> Unknown = new();
}

public sealed class TypeDescription( Type type )
{
	public IEnumerable<PropertyDescription> Properties =>
		type.GetProperties( BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static )
			.Select( p => new PropertyDescription( p ) );
}

public sealed class PropertyDescription( PropertyInfo info )
{
	public string Name => info.Name;
	public bool IsStatic => (info.GetMethod ?? info.SetMethod).IsStatic;
	public bool CanRead => info.CanRead;
	public bool CanWrite => info.CanWrite;
	public Type PropertyType => info.PropertyType;
	public bool HasAttribute<T>() where T : Attribute => info.GetCustomAttribute<T>() is not null;
	public T GetCustomAttribute<T>() where T : Attribute => info.GetCustomAttribute<T>();
	public object GetValue( object target )
	{
		try { return info.GetValue( target ); }
		catch ( TargetInvocationException e ) { throw e.InnerException ?? e; }
	}
}

public static class Json
{
	static readonly JsonSerializerOptions options = new()
	{
		IncludeFields = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals | JsonNumberHandling.AllowReadingFromString,
		Converters = { new JsonStringEnumConverter() },
	};
	public static object FromNode( JsonNode node, Type type ) => node.Deserialize( type, options );
}
