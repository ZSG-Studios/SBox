// Engine, Theme and host stand-ins. The host side records every request; a check answers it when it wants to.
// The partial classes at the end stand in for what each .razor file declares (base class, parameters) and give the
// checks a way to call the page's private members.
global using Sandbox;
using System.Text.Json;
using Sandbox.UI;

namespace Sandbox
{
	public static class RealTime { public static double NowDouble = 1000; }
	public struct RealTimeSince
	{
		private double start;
		public static implicit operator RealTimeSince( float seconds ) => new() { start = RealTime.NowDouble - seconds };
		public static implicit operator float( RealTimeSince s ) => (float)(RealTime.NowDouble - s.start);
	}
	public struct RealTimeUntil
	{
		private double end;
		public static implicit operator RealTimeUntil( float seconds ) => new() { end = RealTime.NowDouble + seconds };
		public static implicit operator float( RealTimeUntil u ) => (float)(u.end - RealTime.NowDouble);
	}
	public class ParameterAttribute : Attribute { }
	public sealed class ConCmdAttribute( string name ) : Attribute { public string Name = name; public string Help { get; set; } }
	public static class Log { public static void Info( object o ) { } public static void Warning( object o ) { } }
	public static class Clipboard { public static void SetText( string s ) { } }
	public static class ValidExtensions { public static bool IsValid( this object o ) => o switch { null => false, Panel p => p.IsValid, _ => true }; }
}

namespace Sandbox.Platform { public static class Unused { } }

namespace Sandbox.UI
{
	public enum DisplayMode { None, Flex }
	public class Styles { public DisplayMode? Display; }
	public class Panel
	{
		public bool IsValid { get; set; } = true;
		public bool IsDeleting;
		public bool IsVisible = true;
		public Styles Style = new();
		public List<Panel> Children = new();
		public HashSet<string> Classes = new();
		public PanelAdd Add => new( this );
		public T AddChild<T>() where T : Panel, new() { var c = new T(); Children.Add( c ); return c; }
		public void AddClass( string c ) => Classes.Add( c );
		public void SetClass( string c, bool on ) { if ( on ) Classes.Add( c ); else Classes.Remove( c ); }
		public IEnumerable<Panel> Tree() => Children.SelectMany( c => c.Tree() ).Prepend( this );
		public virtual void Tick() { }
		public virtual void Delete( bool immediate = false ) { IsValid = false; IsDeleting = true; }
		public virtual void OnDeleted() { }
		public void StateHasChanged() { }
	}
	public readonly struct PanelAdd( Panel owner )
	{
		public Panel Panel( string css ) { var p = owner.AddChild<Panel>(); p.AddClass( css ); return p; }
	}
	public class Label : Panel { public string Text = ""; }
	public class TextEntry : Panel { public string Text = ""; }
	public static class InputFocus { public static Panel Current; }
}

namespace Sandbox
{
	public record struct SteamId( long Value ) { public override string ToString() => Value.ToString(); }
	public class Friend { public void OpenInOverlay() { } }
	public class Connection
	{
		public static List<Connection> All = new();
		public static Connection Local;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
		public string DisplayName;
		public bool IsActive = true;
		public Friend FriendInfo = new();
		public static Connection Join( long account, string name ) { var c = new Connection { SteamId = new( account ), DisplayName = name }; All.Add( c ); return c; }
	}
	public class Scene
	{
		public List<object> Components = new();
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>();
	}
}

namespace DarkRPNext
{
	public static class Game { public static Scene ActiveScene = new(); }

	/// <summary>The report host: every request a page sends is recorded as "name|arguments".</summary>
	public class GameManager
	{
		public static GameManager Current = new();
		public static List<string> Sent = new();
		public static List<Guid> Requests = new();
		private static void Note( Guid request, string line ) { Sent.Add( line ); Requests.Add( request ); }

		public static event Action<Guid, int, int, int, int> QueueSnapshotReply;
		public static event Action<Guid, int> ReviewPauseReply;
		public static event Action<Guid, bool> ReportClaimResult, ReportResolutionResult, ReportDetailsResult, StaffDraftResult;
		public static event Action StaffChoicesInvalidated;
		public static void Snapshot( Guid r, int open, int unclaimed, int help, int oldest ) => QueueSnapshotReply?.Invoke( r, open, unclaimed, help, oldest );
		public static void Pause( Guid r, int s ) => ReviewPauseReply?.Invoke( r, s );
		public static void Claimed( Guid r, bool ok ) => ReportClaimResult?.Invoke( r, ok );
		public static void Resolved( Guid r, bool ok ) => ReportResolutionResult?.Invoke( r, ok );
		public static void Draft( Guid r, bool ok ) => StaffDraftResult?.Invoke( r, ok );
		public static void Invalidate() => StaffChoicesInvalidated?.Invoke();

		public static void ReadQueueSnapshot( Guid r, bool french ) => Note( r, "snapshot" );
		public static void ReadReviewPause( Guid r, bool french ) => Note( r, "pause" );
		public static void ChangeReportClaimLocalized( string id, bool release, bool french, Guid r ) => Note( r, $"claim|{id}|{release}" );
		public static void RenewReportClaim( string id, bool french, Guid r ) => Note( r, $"renew|{id}" );
		public static void RequestReportDetails( string id, bool french, Guid r ) => Note( r, $"details|{id}" );
		public static void ResolveReportWithOutcome( string id, string outcome, bool french, Guid r ) => Note( r, $"resolve|{id}|{outcome}" );
		public static void AcknowledgeReviewRequest( string id, bool french ) => Note( default, $"accept|{id}" );
		public static void SendStaffDraft( string text, bool french, Guid r ) => Note( r, $"message|{text}" );
	}

	public static class DrnStaffAdmin
	{
		/// <summary>Every staff admin request, in order.</summary>
		public static List<(Guid Id, string Op, string First, string Second, int Value)> Sent = new();
		public static event Action<Guid, bool, string, string> Replied;
		public static event Action AccessChanged;
		public static bool Send( Guid id, string op, string first, string second, int value ) { Sent.Add( (id, op, first, second, value) ); return true; }
		public static void DevReply( Guid id, bool ok, string message, string json ) => Replied?.Invoke( id, ok, message, json );
		public static void Reply( Guid id, object payload, string message = "", bool ok = true ) =>
			Replied?.Invoke( id, ok, message, payload is null ? "" : JsonSerializer.Serialize( payload, payload.GetType() ) );
		public static void Change() => AccessChanged?.Invoke();
	}
}

namespace DarkRPNext.Api
{
	/// <summary>The public report lookups: each call is recorded and its callback kept for the check to answer.</summary>
	public static class ReportActions
	{
		public sealed record AlertSnapshot( int Queue, int Answers );
		public static List<string> Sent = new();
		public static Action<bool, bool, bool, bool> Access;
		public static Action<IReadOnlyList<string>> Choices;
		public static Action<int, int, int, int> Room;
		public static Action<AlertSnapshot> Alerts;
		private sealed class Handle : IDisposable { public void Dispose() { } }
		private static bool Note( string line, out IDisposable handle ) { Sent.Add( line ); handle = new Handle(); return true; }
		private static bool Note( string line ) { Sent.Add( line ); return true; }

		public static bool TryRequestStaffAccessSnapshot( Action<bool, bool, bool, bool> reply, out IDisposable h ) { Access = reply; return Note( "access", out h ); }
		public static bool TryRequestClaimRoom( bool french, Action<int, int, int, int> reply, out IDisposable h ) { Room = reply; return Note( "room", out h ); }
		public static bool TryRequestUnclaimedChoices( int page, bool help, bool french, Action<IReadOnlyList<string>> reply, out IDisposable h ) { Choices = reply; return Note( $"unclaimed|{page}", out h ); }
		public static bool TryRequestMyClaimChoices( int page, bool help, bool french, Action<IReadOnlyList<string>> reply, out IDisposable h ) { Choices = reply; return Note( $"mine|{page}", out h ); }
		public static bool TryRequestHelpQueueChoices( int page, bool french, Action<IReadOnlyList<string>> reply, out IDisposable h ) { Choices = reply; return Note( $"help|{page}", out h ); }
		public static bool TryRequestReviewRequestChoices( int page, bool french, Action<IReadOnlyList<string>> reply, out IDisposable h ) { Choices = reply; return Note( $"invited|{page}", out h ); }
		public static bool TryRequestHistoryChoices( int page, string filter, bool french, Action<IReadOnlyList<string>> reply, out IDisposable h ) { Choices = reply; return Note( $"history|{filter}|{page}", out h ); }
		public static bool TryRequestReview( string id, bool french ) => Note( $"review|{id}" );
		public static bool TryRequestReportTrail( string id, int page, bool french ) => Note( $"trail|{id}" );
		public static bool TryDeclineReviewRequest( string id, bool french ) => Note( $"decline|{id}" );
		public static bool TrySetReviewAvailability( bool on, bool french ) => Note( $"reviews|{on}" );
		public static bool TryRequestStaffAlertSnapshot( Action<AlertSnapshot> reply, out IDisposable h ) { Alerts = reply; return Note( "alerts", out h ); }
		public static bool TrySetStaffQueueAlerts( bool on, bool french ) => Note( $"queue-alerts|{on}" );
		public static bool TrySetClaimAnswerAlerts( bool on, bool french ) => Note( $"answer-alerts|{on}" );
	}
}

namespace DarkRPNext.Client
{
	public static class DrnDevSession { public static bool Active; }
	public static class DrnMenu { public static bool FrenchSelected() => false; }
	public static class DrnTheme { public static int Revision; }
	public static class DrnFormat
	{
		public static string Number( long n ) => n.ToString();
		public static string Duration( long s ) => s + " s";
		public static string Count( int n, string word ) => $"{n} {word}{(n == 1 ? "" : "s")}";
	}
	public static class Notices { public static List<string> Shown = new(); public static void AddNotice( string icon, string text, float seconds ) => Shown.Add( text ); }
	public static class DrnRosterModel
	{
		public sealed class Row { public Guid Id; public string Name, Job = "Citizen"; public long Account; public bool Staff, Self; }
		public static List<Row> Rows = new();
		public static bool ViewerIsStaff;
		public static IReadOnlyList<Row> Snapshot() => Rows;
		public static bool Live( Connection c ) => c.IsActive;
	}
	public class StaffInbox
	{
		public sealed record UpdateText( int Sequence, string Text, double Expires );
		public List<UpdateText> Entries = new();
		public int Revision;
		public bool IsCurrent() => true;
	}
	public static class DrnStaffCamera
	{
		public static DrnStaffView Mode;
		public static string TargetName = "";
		public static void Hook() { }
		public static void End() => Mode = DrnStaffView.None;
	}
	public static class DrnStaffOverlay { public static void Hook() { } public static void Stop() { } }
	internal static class DrnStaffAdminDev
	{
		internal readonly record struct Answer( bool Ok, string Message, string Json );
		internal static string State => "ok";
		internal static Answer Handle( string op, string first, string second, int value ) => new( false, "not used", "" );
	}
	public static class CityOverlay { public static bool HasLiveRecipient( GameManager m, Guid id ) => true; }
	public static class DrnConfirm
	{
		public static List<(string Title, Action Yes)> Opened = new();
		public static void Open( Panel from, string title, string detail, string action, Action yes, bool danger = true ) => Opened.Add( (title, yes) );
	}
	public static class DrnPage { public enum Status { Loading, Ready, Empty, Error } }
	public class DrnTabs : Panel
	{
		public sealed record Tab( string Id, string Label, string Icon = null );
		public bool Chips;
		public IReadOnlyList<Tab> Items;
		public string Selected;
		public Action<string> Changed;
	}
	public class DrnButton : Panel
	{
		public enum Kind { Secondary, Primary, Ghost, Danger }
		public string Text, Icon;
		public Kind Variant;
		public bool Disabled;
		public Action Pressed;
	}
	public class DrnField : Panel { public string Label, Placeholder, Value; public int MaxLength; public Action<string> Changed; }
	public class DrnOverlayHost : Panel
	{
		public Panel Source;
		public bool Closed;
		protected bool Attach( Panel source ) { Source = source; return source is not null; }
		public void Close() { Closed = true; Delete(); }
		protected void Cancel() => Close();
		internal static Panel AddIcon( Panel to, string icon, string css ) => to.Add.Panel( css );
		internal static Label AddText( Panel to, string text, string css ) { var l = to.AddChild<Label>(); l.Text = text; l.AddClass( css ); return l; }
		protected int Navigate( IReadOnlyList<Panel> items, int at, Action<Panel> press ) => at;
	}
	public partial class DrnReportsPage
	{
		internal const string ListenHostDetail = "listen host";
		internal static bool ListenHostOnly = false;
		internal static bool TakeReply( string message ) => false;
	}

	// ---- what the .razor files declare, and the checks' way in ----

	public partial class DrnStaffQueuePage : Panel
	{
		public Action Switcher;
		public string FocusCase;
		public DrnPage.Status State => state;
		public string StateTitle => stateTitle;
		public (int Open, int Unclaimed, int Help, int Claims, int Limit) Totals => (open, unclaimed, help, claims, claimLimit);
		public IReadOnlyList<string> Ids => ids;
		public string Selected => selected;
		internal DrnStaffCaseText.CaseView View => view;
		public string[] History => history;
		public string Said => status ?? DarkRPNext.Client.DrnNotify.Shown.LastOrDefault( c => c.Key == "staff-queue" )?.Title;
		public bool Busy => busy;
		public string ListError => listError;
		public int PageNumber => page;
		public void Open() { Tick(); }
		public void Choose( string id ) => Pick( id );
		public void Show( string tab ) => SetFilter( tab );
		public void Turn( int delta ) => Page( delta );
		public void PressClaim( bool release = false ) => Claim( release );
		public void PressRenew() => Renew();
		public void PressAsk() => AskReporter();
		public void PressResolve( string outcome ) => Resolve( outcome );
		public void PressHistory() => ToggleHistory();
		public void PressInvitation( bool accept ) => Invitation( accept );
		public void Close() => OnDeleted();
	}
	public partial class DrnStaffPlayersPage : Panel
	{
		public Action Switcher;
		public Action<long, string> ReportRequested;
		public Action<string> CaseRequested;
		public DrnPage.Status State => state;
		public IReadOnlyList<string> HistoryIds => historyIds;
		public int HistoryAt => historyPage;
		public IEnumerable<string> Names( string search ) { query = search; return Players().Select( r => r.Name ).ToArray(); }
		internal void Filter( string id ) => SetHistoryFilter( id );
		public void Turn( int delta ) => HistoryPage( delta );
		internal void Press( DrnRosterModel.Row row, DrnSanctionKind kind ) { Pick( row ); Sanction( row, kind ); }
		internal void PressReport( DrnRosterModel.Row row ) => Report( row );
		public Guid ChosenId => chosen;
		public void Close() => OnDeleted();
	}
	public partial class DrnStaffUpdatesPage : Panel
	{
		public Action Switcher;
		public DrnPage.Status State => state;
		public void Type( string text ) { draft ??= new TextEntry(); draft.Text = text; }
		public string Draft => draft?.Text;
		public string Said => Status;
		public void PressSend() => Send();
		public (string From, string Text)[] List() => Updates().Select( u => (u.From, u.Text) ).ToArray();
		public (int Queue, int Answers) Switches => (queueAlerts, answerAlerts);
		public void PressQueueAlerts() => ToggleQueueAlerts();
		public void Close() => OnDeleted();
	}
	public partial class DrnStaffAdminPage : Panel
	{
		public Action Switcher;
		public DrnPage.Status State => state;
		public string StateTitle => stateTitle;
		public string Tab => tab;
		public string Said => notice ?? DarkRPNext.Client.DrnNotify.Shown.LastOrDefault( c => c.Key == "staff-admin" )?.Title;
		public DrnStaffOverview OverviewData => overview;
		public DrnStaffPlayer[] PlayerRows => players;
		public DrnStaffLookup[] Matches => lookups;
		public DrnStaffLookup Match => SelectedLookup;
		public string Query => lookupQuery;
		public string LookupSays => lookupMessage;
		public string LogAccount => logPlayer;
		public string[] TabIds => TabItems().Select( t => t.Id ).ToArray();
		public void Type( string q ) => Search( q );
		public void LookUp() => RunLookup();
		public void History( string account ) => ShowHistory( account );
		internal void Sanction( Panel from, string target, string name, DrnSanctionKind kind ) => OpenSanction( from, target, name, kind );
		internal void Lift( Panel from, DrnStaffSanction s ) => ConfirmLift( from, s );
	}
}
