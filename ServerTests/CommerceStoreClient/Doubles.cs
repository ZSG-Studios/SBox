// The client's surroundings: the connection, scene, language, RPC markers and the private reply panel. No store rules.
global using DarkRPNext;

public static class Application { public static bool IsDedicatedServer { get; set; } }
public static class Game
{
	public static Scene ActiveScene;
	public static Lang Language;
	public sealed class Lang { public string GetPhrase( string key ) => null; }
}
public sealed class Scene { public bool IsDestroyed, IsEditor; }
public static class Validity { public static bool IsValid( this Scene x ) => x is not null; }
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public static Connection Local;
	public Guid Id = Guid.NewGuid();
	public bool IsActive = true;
	public static Connection Find( Guid id ) => All.FirstOrDefault( x => x.Id == id );
}
public sealed class ConCmdAttribute( string name ) : Attribute { public string Name = name; public string Help; }
public enum NetFlags { HostOnly }
public static class Rpc
{
	public static Connection Caller;
	public sealed class HostAttribute : Attribute { }
	public sealed class BroadcastAttribute( NetFlags flags ) : Attribute { public NetFlags Flags = flags; }
}
namespace DarkRPNext
{
	internal static class DrnDevSession { internal static bool Active = true; }
}
namespace DarkRPNext.Client
{
	internal static class CityOverlay { internal sealed record Audience( GameManager Owner, Connection Local, Guid Id ); }
	internal sealed class PrivateReplies
	{
		internal readonly List<string> Texts = new();
		internal static PrivateReplies Deliver( PrivateReplies view, GameManager owner, Guid id, string text, bool receipt )
		{
			view ??= new();
			view.Texts.Add( text );
			return view;
		}
	}
}
public sealed partial class GameManager
{
	private static GameManager Current;
	private Scene Scene = new();
	private Guid localTicket;
	private static bool DevStoreBuyerValid( string buyer ) => !string.IsNullOrWhiteSpace( buyer ) && buyer.Length <= 64;
	private static bool DevStoreBusinessValid( string business ) => StoreBusinessId( business );

	// What would go to the host.
	private readonly List<string> asked = new();
	partial void DevStoreOpen( Connection caller, Guid site ) => asked.Add( "open" );
	partial void DevStoreQuote( Connection caller, Guid site, string productId, Guid request ) => asked.Add( "quote " + productId );
	partial void DevStoreConfirm( Connection caller, Guid code ) => asked.Add( "confirm" );
	partial void DevStoreCancel( Connection caller, Guid code ) => asked.Add( "cancel" );
	partial void DevStoreEdit( Connection caller, string action, string kind, string id, string title ) => asked.Add( "edit " + action );
	partial void DevStoreStaff( Connection caller, string action, string productId, int amount ) => asked.Add( $"staff {action} {productId} {amount}" );
	partial void DevStoreTrade( Connection caller, string productId, Guid request ) => asked.Add( "trade " + productId );
	partial void DevStoreStockList( Connection caller, string business, Guid request ) => asked.Add( "list " + business );
	partial void DevStoreStockChange( Connection caller, string action, string business, string productId, int amount, Guid request ) => asked.Add( $"{action} {productId} {amount}" );
}
