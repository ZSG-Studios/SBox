global using System.Text.Json;

namespace Sandbox
{
	public class Component { public bool IsValid() => true; }
	public sealed class RequireComponentAttribute : Attribute { }
	public class GameObjectSystem<T> { public GameObjectSystem( Scene scene ) { } }
	public sealed class Scene { }
	public static class Json
	{
		public static string Serialize( object value ) => JsonSerializer.Serialize( value );
		public static T Deserialize<T>( string text ) => JsonSerializer.Deserialize<T>( text );
	}
}
