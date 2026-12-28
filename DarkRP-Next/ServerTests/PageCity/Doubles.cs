// Stand-ins for the engine and game types the compiled City files touch. They record what the page asks for; they
// decide nothing the page decides.
global using Sandbox;
global using Sandbox.UI;
global using DarkRPNext;
global using DarkRPNext.Client;

public static class Log { public static void Info( object line ) { } }

/// <summary>Every request the page sends, in order.</summary>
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
	public bool HasLocalRecipient( Guid id ) => Connection.Local?.Id == id;
	public static void OpenBallot() => Sent.Add( "ballot" );
	public static void StandForReviewedElection( Guid window ) => Sent.Add( "stand", window );
	public static void RoleplayCommand( string command ) => Sent.Add( "rp", command );
	public static void ScreenRoleplayCommand( string command ) => Sent.Add( "rp", command );
	public static void ReadLawPage( int page, Guid token ) => Sent.Add( "laws", page, token );
	public static void RequestGovernmentStatus( Guid token ) => Sent.Add( "gov", token );
	public static void RequestMayorChoices( Guid token ) => Sent.Add( "choices", token );
	public static void RequestGovernmentAction( DrnGovernmentAction action, Guid target, string text, int number, int amount, Guid token ) =>
		Sent.Add( "act", action, target, text, number, amount, token );
	public static void RequestBusinessDirectory( Guid token ) { }
	public static void RequestCityBudget( Guid token ) { }
	public static void RequestCityBudgetChange( int tax, DrnCityBudgetLine[] lines, Guid token ) { }
	public static void RequestCityBudgetLog( Guid token ) { }
	public static void RequestCityPay( Guid token ) { }
	public static void RequestCityDismiss( string business, Guid token ) { }
	public static void RequestCityAppoint( string business, long player, Guid token ) { }

	public static event Action<Guid, int, bool, string> LawPageReply { add { } remove { } }
	public static event Action<Guid, DrnGovernmentStatus> GovernmentStatusReply { add { } remove { } }
	public static event Action<Guid, DrnGovernmentAction, DrnGovernmentRefusal, string> GovernmentResultReply { add { } remove { } }
	public static event Action<Guid, IReadOnlyList<DrnMayorChoice>, IReadOnlyList<DrnMayorChoice>> MayorChoicesReply { add { } remove { } }
	public static event Action<int> BusinessDirectoryReply { add { } remove { } }
	public static event Action<long> CityBudgetReply { add { } remove { } }
	public static event Action<short> BusinessResultReply { add { } remove { } }
	public static event Action<byte> CityBudgetLogReply { add { } remove { } }
	public static event Action<char> CityPayReply { add { } remove { } }
	public static event Action EmsCallsChanged { add { } remove { } }
}

public readonly record struct DrnCityBudgetLine( string Target, int Amount );
public enum DrnBusinessGroup { Store, Medical, Service, Government }

namespace Sandbox
{
	[AttributeUsage( AttributeTargets.Method )]
	public sealed class ConCmdAttribute : Attribute { public ConCmdAttribute( string name ) { } public string Help { get; set; } }

	public enum NetFlags { HostOnly }
	public static class Rpc
	{
		public sealed class HostAttribute : Attribute { }
		public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } }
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
		public static Task DelaySeconds( float seconds )
		{
			var source = new TaskCompletionSource();
			waiting.Enqueue( source );
			return source.Task;
		}
		/// <summary>Finish every delay, including the ones those continuations start.</summary>
		public static void Pump() { while ( waiting.Count > 0 ) waiting.Dequeue().SetResult(); }
	}

	public static class Networking { public static bool IsActive = true; }

	public record struct SteamId( long Value );
	public sealed class Connection
	{
		public static Connection Local;
		public static readonly List<Connection> All = new();
		public Guid Id = Guid.NewGuid();
		public bool IsActive = true;
		public SteamId SteamId;
		public string DisplayName = "";
	}
}

namespace Sandbox.UI
{
	public class Panel
	{
		public bool IsDeleting;
		public bool IsVisible = true;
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
	public readonly record struct NoticeboardDefinition( int SchemaVersion, string Id, string Prompt, string Heading, string Message );
	public static class NoticeboardCatalog
	{
		public static NoticeboardDefinition[] Mounted = Array.Empty<NoticeboardDefinition>();
		public static string Error;
		public static bool TryDiscover( NoticeboardDefinition[] builtIn, out IReadOnlyList<NoticeboardDefinition> found, out string error )
		{
			error = Error;
			found = Mounted;
			return Error == null;
		}
	}
}

namespace DarkRPNext.Api
{
	public static class CivicActions { public static bool TryRequestPollResult() { Sent.Add( "poll-result" ); return true; } }
	public static class CityGuide
	{
		public static bool TryRequestBulletin( bool open ) { Sent.Add( "bulletin" ); return true; }
		public static bool TryRequestNearbyNotice() { Sent.Add( "board" ); return true; }
		public static bool TryRequestCityEvent( bool open ) { Sent.Add( "event" ); return true; }
		public static bool TryRequestEventVenue( bool open ) { Sent.Add( "venue" ); return true; }
		public static bool TryRequestEventAttendance( bool open ) { Sent.Add( "attendance" ); return true; }
		public static bool TryJoinCityEvent( bool open ) { Sent.Add( "join" ); return true; }
		public static bool TryRequestEventWaitlist( bool open ) { Sent.Add( "waitlist" ); return true; }
		public static bool TryLeaveCityEvent( bool open ) { Sent.Add( "leave" ); return true; }
		public static bool TryRequestVolunteerStatus() { Sent.Add( "volunteer-status" ); return true; }
	}
}

namespace DarkRPNext.Client
{
	public static class DrnDevSession { public static bool Active; }
	public static class PrivateReplies { public static string WithReplyKeys( string text ) => text; }
	public static class DrnMenu
	{
		public static void Toggle() => Sent.Add( "menu-toggle" );
		public static bool ShowPage( string id ) => true;
	}
	public static class CityOverlay
	{
		public sealed class Audience( GameManager manager, Connection local, Guid id )
		{
			public Connection Local => local;
			public bool IsBound => ReferenceEquals( GameManager.Current, manager ) && ReferenceEquals( Connection.Local, local ) && local.Id == id && local.IsActive;
		}
	}
	public sealed class DrnPage : Panel
	{
		public enum Status { Ready, Loading, Empty, Error }
		public void ScrollToTop() { }
	}
	public static class DrnTabs { public sealed record Tab( string Id, string Label, string Icon = null ); }

	// The other tabs' members the compiled files call; their own suites or none cover them.
	public partial class DrnCityPage : Panel
	{
		private const string PlacesTab = "places", MapTab = "map", BudgetTab = "budget";
		private int placesLoad = 0, budgetLoad = 0;
		// Read by the .razor, which this suite does not compile; @ref assigns page there.
		private object ReadByMarkup => (confirmRepeal, confirmChoice);
		private void MountPage( DrnPage shown ) => page = shown;
		private void TickPlaces() { }
		private void TickMap() { }
		private void TickBudget() { }
		private void OpenPlaces() { }
		private void OpenBudget() { }
		private void RequestPlaces( bool quiet ) { }
		private void RequestBudget() { }
		private DrnPage.Status PlacesState() => DrnPage.Status.Ready;
		private string PlacesStateTitle() => null;
		private string PlacesStateDetail() => null;
		private DrnPage.Status BudgetState() => DrnPage.Status.Ready;
		private string BudgetStateTitle() => null;
		private string BudgetStateDetail() => null;
		private void ReceivePlaces( int x ) { }
		private void ReceiveBudget( long x ) { }
		private void ReceiveBusinessResult( short x ) { }
		private void ReceiveBudgetLog( byte x ) { }
		private void ReceivePay( char x ) { }
		private void CallsChanged() { }
	}
}
