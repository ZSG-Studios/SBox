// Stand-ins for the engine and the host. They record what a page asks for; they decide nothing the page decides.
global using Sandbox;
global using Sandbox.UI;
global using DarkRPNext;
global using DarkRPNext.Client;

public static class Log { public static void Info( object line ) { } }

public static class Sent
{
	public static readonly List<(string What, object[] Args)> All = new();
	public static void Add( string what, params object[] args ) => All.Add( (what, args) );
	public static int Count( string what ) => All.Count( x => x.What == what );
	public static object[] Last( string what ) => All.Last( x => x.What == what ).Args;
}

public sealed partial class GameManager
{
	public static GameManager Current = new();
	public static IReadOnlyList<DrnMyBusiness> LocalBusinesses = new List<DrnMyBusiness>();
	public static IReadOnlyList<DrnBusinessInvite> LocalBusinessInvites = new List<DrnBusinessInvite>();

	public static void RequestMyBusinesses() => Sent.Add( "mine" );
	public static void RequestBusinessOverview( string id, Guid token ) => Sent.Add( "overview", id, token );
	public static void RequestBusinessLog( string id, Guid token ) => Sent.Add( "log", id, token );
	public static void RequestBusinessServices( string id, Guid token ) => Sent.Add( "services", id, token );
	public static void RequestBusinessFoundOptions( Guid token ) => Sent.Add( "found-options", token );
	public static void RequestBusinessRegister( string type, string name, Guid token ) => Sent.Add( "register", type, name, token );
	public static void RequestBusinessSetFee( string id, string service, int fee, Guid token ) => Sent.Add( "fee", id, service, fee, token );
	public static void RequestBusinessDuty( string id, bool on, Guid token ) => Sent.Add( "duty", id, on, token );
	public static void RequestBusinessDeposit( string id, int amount, Guid token ) => Sent.Add( "deposit", id, amount, token );
	public static void RequestBusinessWithdraw( string id, int amount, Guid token ) => Sent.Add( "withdraw", id, amount, token );
	public static void RequestBusinessQuit( string id, Guid token ) => Sent.Add( "quit", id, token );
	public static void RequestBusinessAnswerInvite( string id, bool accept, Guid token ) => Sent.Add( "answer", id, accept, token );
	public static void RequestBusinessSetRole( string id, long account, string role, Guid token ) => Sent.Add( "set-role", id, account, role, token );
	public static void RequestBusinessFire( string id, long account, Guid token ) => Sent.Add( "fire", id, account, token );
	public static void RequestBusinessInvite( string id, long account, string role, Guid token ) => Sent.Add( "invite", id, account, role, token );
	public static void RequestBusinessEditRole( string id, string role, int cut, int wage, int seats, Guid token ) => Sent.Add( "role", id, role, cut, wage, seats, token );
	public static void RequestBusinessSettings( string id, int markup, bool open, Guid token ) => Sent.Add( "settings", id, markup, open, token );
	public static void RequestStoreTrade( string steamId, string product, Guid token ) => Sent.Add( "trade", steamId, product, token );

	public static event Action<Guid, DrnBusinessAction, DrnBusinessRefusal, string> BusinessResultReply { add { } remove { } }
	public static event Action<Guid, DrnBusinessOverview, IReadOnlyList<DrnBusinessRoleRow>, IReadOnlyList<DrnBusinessStaffRow>> BusinessOverviewReply { add { } remove { } }
	public static event Action<Guid, string, IReadOnlyList<DrnBusinessLogRow>> BusinessLogReply { add { } remove { } }
	public static event Action<Guid, string, IReadOnlyList<DrnBusinessServiceRow>> BusinessServicesReply { add { } remove { } }
	public static event Action<Guid, DrnBusinessFoundOptions> BusinessFoundOptionsReply { add { } remove { } }
	public static event Action LocalBusinessesChanged { add { } remove { } }
	public static event Action<int> BusinessContractsReply { add { } remove { } }
	public static event Action<long> BusinessApplicationsReply { add { } remove { } }
}

public sealed class PlayerData { public string PublicJobLabel = ""; public static PlayerData For( Connection c ) => null; }
public sealed class Player
{
	public static Player Local;
	public static readonly Dictionary<Connection, Player> Pawns = new();
	public float Health = 100;
	public Vector3 WorldPosition;
	public static Player FindLocalPlayer() => Local;
	public static Player FindForConnection( Connection c ) => Pawns.GetValueOrDefault( c );
}
public static class PlayerValid { public static bool IsValid( this Player p ) => p != null; }

namespace Sandbox
{
	[AttributeUsage( AttributeTargets.Method )]
	public sealed class ConCmdAttribute : Attribute { public ConCmdAttribute( string name ) { } public string Help { get; set; } }
	public readonly record struct Vector3( float X )
	{
		public float Distance( Vector3 other ) => Math.Abs( X - other.X );
	}
	public static class RealTime { public static double NowDouble; }
	public struct RealTimeSince
	{
		private double at;
		public static implicit operator RealTimeSince( float seconds ) => new() { at = RealTime.NowDouble - seconds };
		public static implicit operator float( RealTimeSince since ) => (float)(RealTime.NowDouble - since.at);
	}
	public static class GameTask
	{
		private static readonly Queue<TaskCompletionSource> waiting = new();
		public static Task DelaySeconds( float seconds ) { var s = new TaskCompletionSource(); waiting.Enqueue( s ); return s.Task; }
		public static void Pump() { while ( waiting.Count > 0 ) waiting.Dequeue().SetResult(); }
	}
	public record struct SteamId( long Value );
	public sealed class Connection
	{
		public static Connection Local;
		public static readonly List<Connection> All = new();
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
		public string DisplayName = "";
	}
	public static class Game { public static object ActiveScene; }
}

namespace Sandbox.UI
{
	public class Panel
	{
		public bool IsDeleting;
		public void AddClass( string name ) { }
		public void StateHasChanged() { }
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
		protected virtual int BuildHash() => 0;
	}
	public static class PanelValid { public static bool IsValid( this Panel panel ) => panel != null; }
}

namespace DarkRPNext
{
	public sealed class DrnStoreSite
	{
		public static DrnStoreSite Found;
		public string SiteId = "gun.one";
		public float TradeDistance;
		public static DrnStoreSite Find( object scene, Guid id ) => Found;
	}
	public static class DrnStoreSiteValid { public static bool IsValid( this DrnStoreSite s ) => s != null; }
}

namespace DarkRPNext.Client
{
	public static class DrnDevSession { public static bool Active; }
	public static class DrnTabs { public sealed record Tab( string Id, string Label, string Icon = null, bool Disabled = false, string Badge = null, int? Count = null ); }
	public sealed class DrnPage : Panel { public enum Status { Ready, Loading, Empty, Error } }
	public static class DrnBadge { public enum Tone { Neutral, Accent, Success, Warning, Danger } }

	// The other Business partials (Care, Contracts, Applications) have their own rows; here they are absent.
	public partial class DrnBusinessPage : Panel
	{
		private bool ShowsCare = false, ShowsContracts = false;
		private readonly List<int> EmsCalls = new(), MyContractRows = new();
		private int OpenContracts = 0, PendingApplications = 0;
		private Load contractsState, applicationsState;
		private object WrittenOnly => (contractsState, applicationsState, offerAccount);
		private List<int> contracts = new(), applications = new();
		private long offerAccount;
		private Guid confirmCancelContract;
		private void TickCare() { }
		private void HashCare( ref HashCode hash ) { }
		private void UnsubscribeCare() { }
		private void LoadMyContracts() { }
		private void LoadContracts() { }
		private void TickContracts( double now ) { }
		private static string ContractDone( DrnBusinessAction a ) => null;
		private static bool IsContractAction( DrnBusinessAction a ) => false;
		private void ContractsChanged( DrnBusinessAction a ) { }
		private void ReceiveContracts( int x ) { }
		private void ReceiveContractsRefusal( Guid r, DrnBusinessAction a, DrnBusinessRefusal f, string b ) { }
		private int HashContracts() => 0;
		private void LoadApplications() { }
		private void TickApplications( double now ) { }
		private static string ApplicationDone( DrnBusinessAction a ) => null;
		private static bool IsApplicationAction( DrnBusinessAction a ) => false;
		private void ReceiveApplications( long x ) { }
		private void ReceiveApplicationsRefusal( Guid r, DrnBusinessAction a, DrnBusinessRefusal f, string b ) { }
		private int HashApplications() => 0;
	}

	// The City page around the Budget tab: connection, viewer, tab and the host requests.
	public partial class DrnCityPage : Panel
	{
		private sealed class CivicViewer { public bool Current = true; }
		private enum PlacesLoad { NotRead, Ready }
		private bool online = true, DevHeld = false;
		private const float ReplyTimeout = 6;
		private string tab = "budget";
		private PlacesLoad placesLoad;
		private IReadOnlyList<DrnBusinessDirectoryRow> places;
		private RealTimeSince sincePlacesReply, sincePay = default;
		private Guid payToken, dismissToken, appointToken;
		private IReadOnlyList<DrnCityPayRow> pay;
		private LogLoad payLoad;
		private string confirmDismiss, appointFor, appointForName;
		private long appointPlayer;
		private object Unread => (payLoad, appointForName, appointPlayer);
		private bool Connected() => online;
		private CivicViewer Viewer() => new();
		private void Changed() { }
		private void AskBudget( Guid t ) => Sent.Add( "budget", t );
		private void AskBudgetLog( Guid t ) => Sent.Add( "budget-log", t );
		private void AskDirectory( Guid t ) => Sent.Add( "directory", t );
		private void SendBudget( int tax, DrnCityBudgetLine[] lines, Guid t ) => Sent.Add( "budget-save", tax, lines, t );
		private void RequestPay() => Sent.Add( "pay" );
		private void TickPay() { }
		private bool TakeDismissResult( Guid r, DrnBusinessRefusal f ) => false;
		private bool TakeAppointResult( Guid r, DrnBusinessRefusal f ) => false;
		private static string GroupId( DrnBusinessGroup g ) => g.ToString().ToLowerInvariant();
		private static string GroupLabel( DrnBusinessGroup g ) => g.ToString();
		private static string GroupIcon( DrnBusinessGroup g ) => "groups";
	}

	public partial class DrnStoreScreen
	{
		private const double ReplySeconds = 6;
		private DrnStoreSnapshot Snapshot;
		private static void Notify( DrnNotifyKind kind, string text ) => DrnNotify.Show( kind, text, key: "store" );
		private void Subscribe() { }
	}
}

namespace DarkRPNext
{
	// DrnStores.cs compiles whole; these two neighbours are only used by its catalogue and wire readers, not by the pages here.
	public static class DrnItemCategories { public const string Weapons = "weapons", Armor = "armor", Gear = "gear", Tools = "tools", Materials = "materials", Consumables = "consumables", Misc = "misc"; }
	internal static class AddonMetadata { internal static bool ValidId( string id ) => !string.IsNullOrEmpty( id ); }
}
