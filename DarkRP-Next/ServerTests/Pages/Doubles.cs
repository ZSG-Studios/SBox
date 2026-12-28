// Stand-ins for the engine and game types the compiled page files touch. They hold test state; they decide nothing
// the pages themselves decide.
global using System.Text.Json;
global using Sandbox;
global using Sandbox.UI;
global using DarkRPNext;
global using DarkRPNext.Client;

public record struct Vector3( float x, float y, float z )
{
	public static Vector3 Zero => default;
	public bool IsFinite => float.IsFinite( x ) && float.IsFinite( y ) && float.IsFinite( z );
}

public static class Log
{
	public static readonly List<string> Lines = new();
	public static void Info( object line ) => Lines.Add( line?.ToString() );
}

namespace Sandbox
{
	[AttributeUsage( AttributeTargets.Method )]
	public sealed class ConCmdAttribute : Attribute { public ConCmdAttribute( string name ) { } public string Help { get; set; } }

	public static class RealTime { public static double NowDouble; }

	public struct RealTimeSince
	{
		private double at;
		public static implicit operator RealTimeSince( float seconds ) => new() { at = RealTime.NowDouble - seconds };
		public static implicit operator float( RealTimeSince since ) => (float)(RealTime.NowDouble - since.at);
	}

	public sealed partial class Connection
	{
		public static Connection Local;
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
	}
	public record struct SteamId( long Value );

	public sealed partial class Player
	{
		public static Player Current;
		public static Player FindLocalPlayer() => Current;
		public Vector3 WorldPosition;
		public Eyes EyeTransform = new();
	}
	public static class PlayerValid { public static bool IsValid( this Player player ) => player != null; }
	public sealed class Eyes { public Turn Rotation = new(); }
	public sealed class Turn { public float Value; public float Yaw() => Value; }

	public sealed class Language { public string GetPhrase( string key ) => null; }
	public sealed class MapInstance { public bool Active = true; public string MapName; public bool IsValid() => true; }
	public sealed class Scene
	{
		public readonly List<object> Components = new();
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>();
	}
	public static class Game { public static Scene ActiveScene; public static Language Language = new(); }
	public static class FileSystem { public static readonly Files Mounted = new(); }
	public sealed class Files
	{
		public readonly Dictionary<string, string> Content = new();
		public bool FileExists( string path ) => Content.ContainsKey( path );
		public string ReadAllText( string path ) => Content[path];
	}
	public static class Json { public static T Deserialize<T>( string text ) => JsonSerializer.Deserialize<T>( text ); }
}

namespace Sandbox.UI
{
	public sealed class Panel
	{
		public Box Box = new();
	}
	public sealed class Box { public Rect Rect; }
	public record struct Rect( float Width, float Height );
	public static class PanelValid { public static bool IsValid( this Panel panel ) => panel != null; }
}

namespace DarkRPNext
{
}

namespace DarkRPNext.Api
{
	public static class CourierActions
	{
		public static Vector3? Destination;
		public static bool TryGetDestination( out Vector3 at ) { at = Destination ?? default; return Destination.HasValue; }
	}
}

namespace DarkRPNext.Client
{
	public static class DrnDevSession { public static bool Active; }

	public static class DrnTabs { public readonly record struct Tab( string Id, string Text, string Icon = null, int Count = 0, bool Disabled = false ); }
	public static class DrnBadge { public enum Tone { Neutral, Success, Warning, Accent, Danger } }
	public static class DrnPage { public enum Status { Ready, Loading, Empty, Error } }
	public static class DrnMenu { public static bool Opens = true; public static readonly List<string> Shown = new(); public static bool ShowPage( string id ) { if ( Opens ) Shown.Add( id ); return Opens; } public static bool TryOpenPage( string id ) => ShowPage( id ); }

	public abstract class CityOverlay
	{
		/// <summary>Moved on by the tests: a reconnect, a new session or a closed menu retires every binding.</summary>
		public static int Session;
		public static bool HasSession( GameManager game, Guid connection ) => game != null;
		public sealed class Audience
		{
			private readonly int session = Session;
			public Connection Local { get; }
			public Guid Id { get; }
			public bool IsCurrent => IsBound;
			public Audience( GameManager game, Connection connection, Guid id ) { Local = connection; Id = id; }
			public bool IsBound => session == Session;
		}
	}

	public sealed class CivicViewer { public bool Current = true; }

	public sealed partial class GameManager
	{
		public static GameManager Current = new();
		public static readonly List<(int Page, Guid Request)> ReceiptRequests = new();
		public static event Action<Guid, DrnReceiptsStatus, int, bool, IReadOnlyList<DrnReceipt>> MyReceiptsReply;
		public static int ReceiptListeners => MyReceiptsReply?.GetInvocationList().Length ?? 0;
		public static void RequestMyReceipts( int page, Guid request ) => ReceiptRequests.Add( (page, request) );
		public static void Reply( Guid request, DrnReceiptsStatus status, int page, bool more, IReadOnlyList<DrnReceipt> rows )
			=> MyReceiptsReply?.Invoke( request, status, page, more, rows );

		public static DrnServicesState LocalServices = new();
		public static int ServiceRequests;
		public static void RequestServices() => ServiceRequests++;
		public static readonly List<PartyPin> Pins = new();
		public static List<PartyPin> LocalPartyPins() => Pins;
	}
	public sealed record PartyPin( long Account, string Name, bool Leader, Vector3 Position );
	public sealed record Parcel( Guid Id, Vector3 Drop );
	public sealed class DrnServicesState { public Parcel Parcel; }

	// The rest of the Payments page that the receipts file calls into.
	public partial class DrnPaymentsPage
	{
		private const double ReplySeconds = 6;
		private bool showDonate;
		private void OpenDonate() { }
		partial void TickReceipts( double now );
		partial void HashReceipts( ref HashCode hash );
		partial void RefreshReceipts();
		partial void UnsubscribeReceipts();
	}
}

namespace DarkRPNext
{
	public enum DrnEmsCallState : byte { Waiting, Accepted, NpcDispatched }
	public sealed record DrnEmsCall( Guid Id, string PatientName, DrnEmsCallState State, long Responder, string ResponderName, long Fee, float X, float Y, float Z );
	public static class DrnMedicalText { public static string CallState( DrnEmsCallState state ) => state == DrnEmsCallState.Waiting ? "Waiting for help" : state.ToString(); }
	public enum DrnStoreMode { Npc, Staffed, Grace, Closed, City }
	public static class DrnStoreRules { public static string KindName( int kind ) => "Store"; }
	public sealed class DrnStoreSite
	{
		public string SiteId, DisplayTitle;
		public int Kind;
		public DrnStoreMode Mode;
		public Vector3 WorldPosition;
		public bool IsValid() => true;
		public static IEnumerable<DrnStoreSite> In( Scene scene ) => scene.GetAllComponents<DrnStoreSite>();
	}
	public sealed record DrnPlacePost( string PostId, string Type, string Name, string Business, Vector3 Position );
	public sealed record DrnPlaceAtm( string Id, string Name, Vector3 Position );
	public static class DrnPlaces
	{
		public static IEnumerable<DrnPlacePost> Posts( Scene scene ) => scene.GetAllComponents<DrnPlacePost>();
		public static IEnumerable<DrnPlaceAtm> Atms( Scene scene ) => scene.GetAllComponents<DrnPlaceAtm>();
	}
}

namespace DarkRPNext.Client
{
	// The rest of the City page that the compiled files call into.
	public partial class DrnCityPage
	{
		private const float ReplyTimeout = 6f;
		private const string PermitsTab = "permits";
		private static string pendingTab;
		private static string WrittenOnly => pendingTab;
		private static DrnCityPage livePage = null;
		public bool IsDeleting;
		public bool IsVisible = true;
		private string tab = "places";
		private Panel mapArea = new();
		private Guid budgetDirectoryToken = default;
		private int redraws;
		public static bool Online = true;
		public static readonly List<Guid> DirectoryAsks = new();
		private bool DevHeld => false;
		private static bool Connected() => Online;
		private static CivicViewer Viewer() => new();
		private void Changed() => redraws++;
		private void AskDirectory( Guid token ) => DirectoryAsks.Add( token );
		private void ReceiveBudgetTargets( IReadOnlyList<DrnBusinessDirectoryRow> rows ) { }
	}
	public static class PageValid { public static bool IsValid( this DrnCityPage page ) => page != null; }
	public sealed partial class GameManager
	{
		public static List<DrnEmsCall> LocalEmsCalls = new();
	}
}

public struct Color
{
	public float r, g, b;
	public Color( float r, float g, float b ) { this.r = r; this.g = g; this.b = b; }
	public static Color White => new( 1, 1, 1 );
}

public enum SyncFlags { FromHost }
[AttributeUsage( AttributeTargets.Property )]
public sealed class SyncAttribute : Attribute { public SyncAttribute( SyncFlags flags ) { } }

public sealed partial class PlayerData
{
	public bool Active = true;
	public Scene Scene;
	public Network Network = new();
}
public sealed class Network { public Connection Owner; }
public static class PlayerDataValid { public static bool IsValid( this PlayerData data ) => data != null; }

namespace Sandbox
{
	public static class Networking { public static bool IsActive = true; }
	public sealed partial class Player
	{
		public Network Network = new();
		public PlayerData PlayerData;
		public bool Tintable = true;
		public readonly List<(int Preset, int Worn, Guid Request)> Applies = new();
		public bool HasTintableClothing() => Tintable;
		public Func<bool> CaptureTintWardrobe() => () => true;
		public void RequestReviewedAppearance( int preset, int worn, bool force, Guid request ) => Applies.Add( (preset, worn, request) );
	}
}

namespace DarkRPNext.Api
{
	public readonly record struct AppearancePreset( int Id, string Hue, float Intensity );
	public static class AppearancePresets
	{
		public static Action<IReadOnlyList<AppearancePreset>, int> Waiting;
		public static int Asks;
		public static bool TryRequestPaletteStatus( Action<IReadOnlyList<AppearancePreset>, int> reply, out IDisposable request )
		{
			Asks++;
			Waiting = reply;
			request = new Handle();
			return true;
		}
		private sealed class Handle : IDisposable { public void Dispose() { } }
	}
}

namespace DarkRPNext.Client
{
	public static class DrnFocus { public static bool Has = true; }
	public static class DrnPlayerSettings
	{
		public static int Revision;
		public static readonly Dictionary<int, int> Saved = new();
		public static int AppearanceFavorite( int slot ) => Saved.GetValueOrDefault( slot );
		public static bool SetAppearanceFavorite( int slot, int preset ) { Saved[slot] = preset; Revision++; return true; }
	}
	public class DrnThemedPanel
	{
		public bool IsDeleting;
		public StyleSheets StyleSheet = new();
		protected void AddClass( string name ) { }
		public void StateHasChanged() { }
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
		protected virtual int BuildHash() => 0;
	}
	public sealed class StyleSheets { public void Load( string path ) { } }
	public static class ThemedValid { public static bool IsValid( this DrnThemedPanel panel ) => panel != null; }

	public enum DrnAppearanceRefusal { None, Disabled, LightOnly, BasePaletteOnly, ColourOff, Cooldown, OutfitChanged, UniformRequired, Unchanged }
	public sealed partial class GameManager
	{
		public static object LocalJobRevision = new();
		public static string LocalJobTitle = "";
		public static readonly List<Guid> UniformAsks = new(), RequiredAsks = new();
		public static void ReadCurrentUniformTint( Guid request, bool wear ) => UniformAsks.Add( request );
		public static void RequestCurrentUniformRequired( Guid request ) => RequiredAsks.Add( request );
		public static event Action<Guid, bool> ReviewedAppearanceResult;
		public static event Action<Guid, int> CurrentUniformTintReply;
		public static event Action<Guid, bool, bool, int> CurrentUniformRequiredReply;
		public static event Action<Guid, DrnAppearanceRefusal, int> ReviewedAppearanceRefusal;
		public static void Applied( Guid request, bool ok ) => ReviewedAppearanceResult?.Invoke( request, ok );
		public static void Uniform( Guid request, int preset ) => CurrentUniformTintReply?.Invoke( request, preset );
		public static void Required( Guid request, bool known, bool required, int preset ) => CurrentUniformRequiredReply?.Invoke( request, known, required, preset );
		public static void Refused( Guid request, DrnAppearanceRefusal code, int wait ) => ReviewedAppearanceRefusal?.Invoke( request, code, wait );
		public static int AppearanceListeners => (ReviewedAppearanceResult?.GetInvocationList().Length ?? 0) + (CurrentUniformTintReply?.GetInvocationList().Length ?? 0)
			+ (CurrentUniformRequiredReply?.GetInvocationList().Length ?? 0) + (ReviewedAppearanceRefusal?.GetInvocationList().Length ?? 0);
	}

}

namespace Sandbox
{
	public sealed partial class Connection
	{
		public static readonly List<Connection> All = new();
		public bool IsActive = true;
		public string DisplayName;
	}
}

namespace DarkRPNext.Client
{
	public sealed partial class GameManager
	{
		public static event Action<Guid, DrnPropertyAccessStatus, IReadOnlyList<DrnPropertyAccess>> MyPropertyAccessReply;
		public static event Action<Guid, string, long, DrnPropertyAccessResult> PropertyAccessChangeReply;
		public static readonly List<Guid> AccessReads = new();
		public static readonly List<(string Property, long Account, DrnAccessRight Right, bool Allow, Guid Token, Guid Review)> Changes = new();
		public static void RequestMyPropertyAccess( Guid token ) => AccessReads.Add( token );
		public static string ListingField( string text, int max ) => (text ?? "").Replace( "\t", " " ).Replace( "\n", " " );
		public static void RequestPropertyAccessChange( string property, long account, DrnAccessRight right, bool allow, Guid token, Guid review )
			=> Changes.Add( (property, account, right, allow, token, review) );
		public static void AccessReply( Guid token, DrnPropertyAccessStatus status, IReadOnlyList<DrnPropertyAccess> rows ) => MyPropertyAccessReply?.Invoke( token, status, rows );
		public static void ChangeReply( Guid token, string property, long account, DrnPropertyAccessResult result ) => PropertyAccessChangeReply?.Invoke( token, property, account, result );
	}

	public partial class DrnPropertyPage
	{
		public bool IsValid => true;
		public bool IsDeleting;
		public bool IsVisible = true;
		private string tab = "access";
		private int signature;
		private int WrittenOnly => signature;
		private RealTimeSince sinceWait;
		private void StateHasChanged() { }
	}
}

namespace DarkRPNext.Client
{
	public sealed partial class GameManager
	{
		public static event Action<Guid, IReadOnlyList<DrnBusinessOpeningRow>> BusinessOpeningsReply;
		public static event Action<Guid, DrnBusinessAction, DrnBusinessRefusal, string> BusinessResultReply;
		public static event Action<Guid, string, IReadOnlyList<DrnBusinessApplicationRow>> BusinessApplicationsReply;
		public static readonly List<Guid> OpeningReads = new(), ApplicationReads = new();
		public static readonly List<(string What, string Business, string Role, Guid Token, string Note)> JobAsks = new();
		public static void RequestBusinessOpenings( Guid token ) => OpeningReads.Add( token );
		public static void RequestBusinessApplications( string business, Guid token ) => ApplicationReads.Add( token );
		public static void RequestBusinessJoin( string business, Guid token ) => JobAsks.Add( ("join", business, "", token, "") );
		public static void RequestBusinessApply( string business, string role, Guid token, string note ) => JobAsks.Add( ("apply", business, role, token, note) );
		public static void RequestApplicationWithdraw( Guid id, Guid token ) => JobAsks.Add( ("withdraw", id.ToString(), "", token, "") );
		public static void Openings( Guid token, IReadOnlyList<DrnBusinessOpeningRow> rows ) => BusinessOpeningsReply?.Invoke( token, rows );
		public static void Result( Guid token, DrnBusinessAction action, DrnBusinessRefusal refusal ) => BusinessResultReply?.Invoke( token, action, refusal, "" );
		public static void Applications( Guid token, IReadOnlyList<DrnBusinessApplicationRow> rows ) => BusinessApplicationsReply?.Invoke( token, "", rows );
	}

	public partial class DrnJobsPage
	{
		private const double ReplySeconds = 6;
		public bool IsDeleting;
		public bool IsVisible = true;
		private string filter = "";
		private long account = 7;
		private readonly int session = CityOverlay.Session;
		private bool Bound => session == CityOverlay.Session;
	}
	public static class JobsValid { public static bool IsValid( this DrnJobsPage page ) => page != null; }
}
