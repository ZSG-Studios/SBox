// Stand-ins for what the Property page files touch. They hold test state and record requests; they decide nothing.
global using Sandbox;
global using Sandbox.UI;
global using DarkRPNext;
global using DarkRPNext.Client;

public record struct Vector3( float x, float y, float z )
{
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
	public static Vector3 operator *( Vector3 a, float s ) => new( a.x * s, a.y * s, a.z * s );
}

public static class Log
{
	public static void Info( object line ) { }
}

namespace Sandbox
{
	[AttributeUsage( AttributeTargets.Method )]
	public sealed class ConCmdAttribute : Attribute { public ConCmdAttribute( string name ) { } public string Help { get; set; } }

	public static class RealTime { public static double NowDouble = 100; }

	public struct RealTimeSince
	{
		private double at;
		public static implicit operator RealTimeSince( float seconds ) => new() { at = RealTime.NowDouble - seconds };
		public static implicit operator float( RealTimeSince since ) => (float)(RealTime.NowDouble - since.at);
	}

	public record struct SteamId( long Value );

	public sealed class Connection
	{
		public static Connection Local;
		public static readonly List<Connection> All = new();
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
		public string DisplayName;
		public bool IsActive = true;
	}

	public sealed class Components
	{
		public object Item;
		public T Get<T>() => Item is T t ? t : default;
	}
	public sealed class GameObject
	{
		public Guid Id = Guid.NewGuid();
		public Components Components = new();
		public bool IsValid() => true;
	}

	public sealed class Eye { public Vector3 Position; public Turn Rotation; public Vector3 Forward => new( 1, 0, 0 ); }
	public struct Turn { }
	public sealed class Player
	{
		public static Player Current;
		public static Player FindLocalPlayer() => Current;
		public bool Active = true;
		public float Health = 100;
		public Eye EyeTransform = new();
		public GameObject GameObject = new();
		public bool IsValid() => true;
	}

	public sealed class TraceResult { public bool Hit; public bool StartedSolid; public GameObject GameObject; }
	public sealed class SceneTrace
	{
		public GameObject Aim;
		public SceneTrace Ray( Vector3 from, Vector3 to ) => this;
		public SceneTrace IgnoreGameObjectHierarchy( GameObject self ) => this;
		public TraceResult Run() => new() { Hit = Aim != null, GameObject = Aim };
	}
	public sealed class Scene { public SceneTrace Trace = new(); public bool IsValid() => true; }
	public static class Game { public static Scene ActiveScene = new(); }
	public static class NullSafe
	{
		public static bool IsValid( this Scene scene ) => scene != null;
	}
}

namespace Sandbox.UI
{
	public struct PanelBox { public object Rect; }
	// Enough of a panel for the page's layout calls; nothing is laid out here, so there is nothing to find or scroll.
	public class Panel
	{
		public System.Collections.Generic.IEnumerable<Panel> Descendants => System.Array.Empty<Panel>();
		public System.Collections.Generic.IEnumerable<Panel> AncestorsAndSelf => new[] { this };
		public bool IsVisible => true;
		public bool HasScrollY => false;
		public PanelBox Box => default;
		public bool HasClass( string name ) => false;
		public void SetClass( string name, bool on ) { }
		public void ScrollIntoView( object rect ) { }
	}
}

namespace DarkRPNext
{
	public enum PropertyDoorOwnership { Unknown, ForSale, Owned, City }
	public enum PropertyMarketReason { None, NotForSale, Owned, NoPrice, Funds, Unavailable, Disabled, Stale, Pending, NotOwner, Limit, Tenanted }

	internal sealed record DrnPropertySummary( GameObject GameObject, string DoorKey, string GroupId,
		PropertyDoorOwnership Ownership, string OwnerName, long OwnerSteamId, string PropertyTitle, int Price, bool Locked );

	internal static class DrnPropertyDoors
	{
		public static List<DrnPropertySummary> Doors = new();
		public static IReadOnlyList<DrnPropertySummary> Summaries( Scene scene ) => Doors.ToArray();
		public static bool TryGetSummary( GameObject go, out DrnPropertySummary door )
		{
			door = Doors.FirstOrDefault( d => d.GameObject == go );
			return door != null;
		}
	}

	public sealed class PropertyDoorInteraction
	{
		public bool Active = true;
		public readonly List<bool> Requests = new();
		public bool IsValid() => true;
		public void RequestLockState( bool locked ) => Requests.Add( locked );
	}
}

namespace DarkRPNext.Client
{
	public static class DrnDevSession { public static bool Active; }

	public static class DrnTabs { public readonly record struct Tab( string Id, string Text, string Icon = null, string Count = null, bool Disabled = false ); }
	public static class DrnBadge { public enum Tone { Neutral, Success, Warning, Accent } }
	public static class DrnPage { public enum Status { Ready, Loading, Empty, Error } }

	public abstract class CityOverlay
	{
		public static int Session;
		public static bool HasSession( GameManager game, Guid connection ) => game != null;
		public sealed class Audience
		{
			private readonly int session = Session;
			public Connection Local { get; }
			public Audience( GameManager game, Connection connection, Guid id ) => Local = connection;
			public bool IsBound => session == Session;
		}
	}

	public sealed partial class GameManager
	{
		public static GameManager Current = new();
		internal static string ListingField( string value, int max ) => value ?? "";

		public static readonly List<Guid> AccessReads = new();
		public static readonly List<(string Property, long Account, DrnAccessRight Right, bool Allow, Guid Token, Guid Review)> Changes = new();
		public static event Action<Guid, DrnPropertyAccessStatus, IReadOnlyList<DrnPropertyAccess>> MyPropertyAccessReply;
		public static event Action<Guid, string, long, DrnPropertyAccessResult> PropertyAccessChangeReply;
		public static void RequestMyPropertyAccess( Guid token ) => AccessReads.Add( token );
		public static void RequestPropertyAccessChange( string property, long account, DrnAccessRight right, bool allow, Guid token, Guid review )
			=> Changes.Add( (property, account, right, allow, token, review) );
		public static void Access( Guid token, DrnPropertyAccessStatus status, IReadOnlyList<DrnPropertyAccess> rows )
			=> MyPropertyAccessReply?.Invoke( token, status, rows );
		public static void Changed( Guid token, string property, long account, DrnPropertyAccessResult result )
			=> PropertyAccessChangeReply?.Invoke( token, property, account, result );

		public static readonly List<Guid> Quotes = new(), Purchases = new(), Releases = new(), ReleaseConfirms = new();
		// Room rentals: nothing answers here (ServerTests/Tenancy covers the rules).
		public static event Action<Guid, DrnTenancyResult, DrnTenancyView> TenancyReply { add { } remove { } }
		public static void RequestTenancy( Guid request, DrnTenancyAction action, string target = "", long player = 0, int amount = 0, long intervalSeconds = 0, string text = "" ) { }
		public bool TryDevTenancy( Guid request, DrnTenancyAction action, string target, long player, int amount, long intervalSeconds, string text ) => false;
		public IReadOnlyList<(long Id, string Name)> TenancyDevPlayers() => Array.Empty<(long, string)>();
		public static event Action<Guid, Guid, int, string, PropertyMarketReason> PropertyQuoteReply;
		public static event Action<Guid, bool, PropertyMarketReason> PropertyPurchaseResult;
		public static event Action<Guid, Guid, int, string, PropertyMarketReason> PropertyReleaseReply;
		public static event Action<Guid, bool, int, PropertyMarketReason> PropertyReleaseResult;
		public static void RequestPropertyQuote( Guid token ) => Quotes.Add( token );
		public static void RequestPropertyRelease( Guid token ) => Releases.Add( token );
		public static void ConfirmPropertyPurchase( Guid code ) => Purchases.Add( code );
		public static void ConfirmPropertyRelease( Guid code ) => ReleaseConfirms.Add( code );
		public static void Quote( Guid token, Guid code, int amount, string title, PropertyMarketReason reason )
			=> PropertyQuoteReply?.Invoke( token, code, amount, title, reason );
		public static void Purchase( Guid code, bool done, PropertyMarketReason reason ) => PropertyPurchaseResult?.Invoke( code, done, reason );
		public static void Release( Guid token, Guid code, int amount, string title, PropertyMarketReason reason )
			=> PropertyReleaseReply?.Invoke( token, code, amount, title, reason );
		public static void Released( Guid code, bool done, int refund, PropertyMarketReason reason )
			=> PropertyReleaseResult?.Invoke( code, done, refund, reason );
		public static int Listeners => (MyPropertyAccessReply?.GetInvocationList().Length ?? 0)
			+ (PropertyAccessChangeReply?.GetInvocationList().Length ?? 0) + (PropertyQuoteReply?.GetInvocationList().Length ?? 0)
			+ (PropertyPurchaseResult?.GetInvocationList().Length ?? 0) + (PropertyReleaseReply?.GetInvocationList().Length ?? 0)
			+ (PropertyReleaseResult?.GetInvocationList().Length ?? 0);
	}

	// The engine panel members the page uses.
	public class DrnThemedPanel : Sandbox.UI.Panel
	{
		public bool IsValid = true;
		public bool IsDeleting;
		public bool IsVisible = true;
		public int Redraws;
		protected void AddClass( string name ) { }
		protected void StateHasChanged() => Redraws++;
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
		protected virtual int BuildHash() => 0;
	}
	public partial class DrnPropertyPage : DrnThemedPanel { }
}
