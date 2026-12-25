// Stand-ins for the engine and game types the Jobs page touches. They record requests; they decide nothing.
global using Sandbox;
global using DarkRPNext;
global using DarkRPNext.Client;

namespace Sandbox
{
	public static class RealTime { public static double NowDouble; }
	public record struct SteamId( long Value );
	public sealed class Connection
	{
		public static Connection Local;
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
	}
}

namespace Sandbox.UI
{
	public sealed class Panel { }
}

public sealed class PlayerData
{
	public static PlayerData Data = new();
	public string PublicJobId = "drn.citizen";
	public static PlayerData For( Connection connection ) => Data;
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public static readonly List<string> Sent = new();
	public static object LocalJobRevision = new();
	public static string LocalJobTitle;
	public static (long? Wallet, long? Gross, int? IntervalSeconds) LocalHudEconomy;
	public static Guid ListingToken, DetailRequest, OpeningsRequest, ApplicationsRequest, ActionRequest;
	public static int ListingPage;

	internal static string ListingField( string value, int max ) => value ?? "";

	public static event Action<Guid, int, bool, string> JobListingReply;
	public static event Action<Guid, DrnJobDetailStatus, DrnJobDetail> JobDetailReply;
	public static event Action<Guid, IReadOnlyList<DrnBusinessOpeningRow>> BusinessOpeningsReply;
	public static event Action<Guid, DrnBusinessAction, DrnBusinessRefusal, string> BusinessResultReply;
	public static event Action<Guid, string, IReadOnlyList<DrnBusinessApplicationRow>> BusinessApplicationsReply;

	public static void ReadJobListing( int page, Guid token ) { ListingPage = page; ListingToken = token; Sent.Add( $"listing {page}" ); }
	public static void RoleplayCommand( string command ) => Sent.Add( "rp " + command );
	public static void ScreenRoleplayCommand( string command ) => Sent.Add( "rp " + command );
	public static void RequestJobDetail( string id, Guid request ) { DetailRequest = request; Sent.Add( "detail " + id ); }
	public static void RequestBusinessOpenings( Guid request ) { OpeningsRequest = request; Sent.Add( "openings" ); }
	public static void RequestBusinessApplications( string business, Guid request ) { ApplicationsRequest = request; Sent.Add( "applications" ); }
	public static void RequestBusinessJoin( string business, Guid request ) { ActionRequest = request; Sent.Add( "join " + business ); }
	public static void RequestBusinessApply( string business, string role, Guid request, string note ) { ActionRequest = request; Sent.Add( $"apply {business} {role} [{note}]" ); }
	public static void RequestApplicationWithdraw( Guid id, Guid request ) { ActionRequest = request; Sent.Add( "withdraw " + id ); }

	public static void Listing( Guid token, int page, bool next, string payload ) => JobListingReply?.Invoke( token, page, next, payload );
	public static void Detail( Guid request, DrnJobDetailStatus status, DrnJobDetail job ) => JobDetailReply?.Invoke( request, status, job );
	public static void Openings( Guid request, params DrnBusinessOpeningRow[] rows ) => BusinessOpeningsReply?.Invoke( request, rows );
	public static void Applications( Guid request, params DrnBusinessApplicationRow[] rows ) => BusinessApplicationsReply?.Invoke( request, "", rows );
	public static void Result( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal ) => BusinessResultReply?.Invoke( request, action, refusal, "" );
	public static bool Listening => JobListingReply != null || JobDetailReply != null || BusinessOpeningsReply != null
		|| BusinessResultReply != null || BusinessApplicationsReply != null;
}

namespace DarkRPNext.Api
{
	public static class JobActions
	{
		public static bool Accepts = true;
		public static bool TryApply( string id, bool confirm ) { if ( Accepts ) GameManager.Sent.Add( "optional " + id ); return Accepts; }
		public static bool TryWatchOpening( string id, bool french ) { if ( Accepts ) GameManager.Sent.Add( "watch " + id ); return Accepts; }
		public static bool TryCancelOpeningWatch( bool french ) { if ( Accepts ) GameManager.Sent.Add( "unwatch" ); return Accepts; }
	}

	public static class CourierActions
	{
		public static void RequestOpeningAlert( bool french = false ) => GameManager.Sent.Add( "courier watch" );
		public static void CancelOpeningAlert( bool french = false ) => GameManager.Sent.Add( "courier unwatch" );
	}
}

namespace DarkRPNext.Client
{
	public static class DrnDevSession { public static bool Active; }
	public static class DrnDevPageState
	{
		public enum Forced { None, Loading, Error }
		public static int Revision;
		public static Forced For( string key ) => Forced.None;
	}
	public static class CityOverlay
	{
		public static bool HasSession( GameManager manager, Guid local ) => manager != null;
		public sealed class Audience
		{
			public GameManager Owner { get; }
			public Connection Local { get; }
			public Guid Id { get; }
			public Audience( GameManager owner, Connection local, Guid id ) { Owner = owner; Local = local; Id = id; }
			public bool IsBound => Connection.Local == Local && GameManager.Current == Owner;
		}
	}
	public static class DrnPage { public enum Status { Ready, Loading, Empty, Error } }
	public static class DrnBadge { public enum Tone { Neutral, Success, Warning, Danger } }
	public class DrnThemedPanel
	{
		public bool IsDeleting;
		public bool IsVisible = true;
		public bool IsValid() => true;
		public void AddClass( string name ) { }
		public virtual void Tick() { }
		protected virtual int BuildHash() => 0;
		public virtual void OnDeleted() { IsDeleting = true; }
	}
}
