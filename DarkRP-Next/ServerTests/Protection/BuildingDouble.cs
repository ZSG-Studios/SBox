using System.Text.Json.Nodes;

#if !ENGINE

public interface ISceneStartup { void OnHostInitialize(); }
public static class Application { public static bool IsDedicatedServer { get; set; } }
public class ConCmdAttribute : Attribute
{
	public ConCmdAttribute( string name, ConVarFlags flags = default ) { }
	public string Help { get; set; }
}
public static class Log
{
	public static void Info( string message ) { }
	public static void Warning( string message ) { }
}
public static class Json
{
	public static Model Resolved;
	public static object FromNode( JsonNode value, Type type ) => System.Text.Json.JsonSerializer.Deserialize( value, type );
	public static T Deserialize<T>( string json ) where T : class => Resolved as T;
}
public record struct ResourceId( Guid Guid )
{
	public static readonly Guid Chair = Guid.NewGuid();
	public static ResourceId Get( Model model ) => new( model.ResourcePath == "models/chair.vmdl" ? Chair : Guid.Empty );
}
#endif
