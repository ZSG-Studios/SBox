global using Sandbox;
using DarkRPNext;
using DarkRPNext.Api;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( "FAILED: " + what );
		checks++;
	}

	var host = GameManager.Current = new GameManager();
	var member = new Connection { SteamId = (76561198000000001, 0) };
	var session = host.Add( member );
	Businesses.Record = new BusinessRecord
	{
		Members = [new( member.SteamId.Value, "officer" )],
		Roles = [new( "chief", 0, "drn.police" ), new( "officer", 1, "drn.police" ), new( "cadet", 2, "" )]
	};
	void Role( string id ) => Businesses.Record = new BusinessRecord { Members = [new( member.SteamId.Value, id )], Roles = Businesses.Record.Roles };
	void Shift( bool on )
	{
		Businesses.OnDuty = on;
		host.Duty( "drn.police", member.SteamId.Value, on );
	}

	// Duty only: asking for it, as rp job and the Jobs page do, is refused.
	Check( host.Ask( member, "drn.police" ).StartsWith( "Job unavailable" ) && session.CustomJob is null, "the police job can't be joined by asking" );

	Shift( true );
	Check( session.ActiveCustomJob == "drn.police", "going on duty as an officer takes up the police job" );
	Shift( false );
	Check( session.ActiveCustomJob is null, "going off duty, they hold the job no longer" );
	host.Sweep();
	Check( session.CustomJob is null, "and the job sweep returns them to Citizen" );

	// Held only while on duty, even before anything switches them back.
	Shift( true );
	Businesses.OnDuty = false;
	Check( session.ActiveCustomJob is null, "a shift that ended without a switch no longer holds the job" );
	Businesses.OnDuty = true;
	Check( session.ActiveCustomJob == "drn.police", "it holds again on the same shift" );
	Role( "cadet" );
	Check( session.ActiveCustomJob is null, "a role without the job no longer holds it" );
	Shift( false );

	host.Sweep();
	Shift( true );
	Check( session.CustomJob is null, "a role without a job changes nothing on duty" );
	Shift( false );

	Role( "chief" );
	Shift( true );
	Check( session.ActiveCustomJob == "drn.police", "the Chief role holds the same job" );
	Shift( false );
	host.Sweep();

	Role( "officer" );
	host.Pawn.Health = 0;
	Shift( true );
	Check( session.CustomJob is null && host.Replies[^1] == "On duty. Spawn to start your job.", "not spawned: the job waits" );
	host.Pawn.Health = 100;
	Shift( false );

	var stranger = new Connection { SteamId = (76561198000000002, 0) };
	var other = host.Add( stranger );
	Businesses.OnDuty = true;
	host.Duty( "drn.police", stranger.SteamId.Value, true );
	Check( other.CustomJob is null, "someone with no role at the department gets no job from duty" );

	// No job salary: the job is in the active set a salary file may name, and none is configured for it.
	var active = new HashSet<string>( StringComparer.Ordinal ) { "drn.citizen", "drn.courier", "drn.police" };
	Check( CityJobs.Is( "drn.police" ) && !SalaryPolicy.Defaults.TryGetAmount( "drn.police", active, out var none ) && none == 0,
		"no police salary by default" );
	var owners = SalaryPolicy.Parse( "{\"Amounts\":{\"drn.citizen\":50}}", active );
	Check( owners.TryGetAmount( "drn.citizen", active, out var citizen ) && citizen == 50 && !owners.TryGetAmount( "drn.police", active, out _ ),
		"a salary file for other jobs gives police none" );

	// R-49: only the police job carries the handcuffs and baton.
	var gear = new[] { "weapons/police/handcuffs.prefab", "weapons/police/baton.prefab" };
	Check( GameManager.JobLoadout( "drn.police" ).SequenceEqual( gear ), "police get handcuffs and the baton by default" );
	Check( GameManager.JobLoadout( "drn.citizen" ).Count == 0 && GameManager.JobLoadout( "drn.courier" ).Count == 0, "no other job does" );
	GameManager.Configured = Array.Empty<string>();
	Check( GameManager.JobLoadout( "drn.police" ).Count == 0, "a server owner can list none" );
	GameManager.Configured = new[] { gear[1] };
	Check( GameManager.JobLoadout( "drn.police" ).SequenceEqual( new[] { gear[1] } ), "or replace the list" );

	Console.WriteLine( $"Passed {checks} police job checks." );
} );

namespace Sandbox
{
	public sealed class Connection { public Guid Id = Guid.NewGuid(); public (long Value, int Unused) SteamId; }
	public sealed class Scene { }
	public static class RealTime { public static double NowDouble = 100; }
	public static class FileSystem { public static Disk Data = new(); }
	public sealed class Disk { public bool FileExists( string path ) => false; public string ReadAllText( string path ) => null; }
}

public enum JobId { Citizen, Courier }

public sealed class Player
{
	public float Health = 100;
	public object PlayerData = new();
	public bool IsValid() => true;
}

public record Member( long Account, string RoleId );
public record Role( string Id, int Rank, string JobId );
public sealed class BusinessRecord { public long Owner; public Member[] Members; public Role[] Roles; }

public static class Businesses
{
	public static BusinessRecord Record;
	public static bool OnDuty;
	public static BusinessRecord Get( string id ) => Record;
	public static bool IsOnDuty( Connection who, string id ) => OnDuty;
}

namespace DarkRPNext
{
	internal static class NamespacedId { internal static bool IsValid( string id ) => AddonMetadata.ValidId( id ); }
	internal record struct JobApproval( string Id, string Title, int Seats );
	internal sealed class RpSettings { internal bool Enabled( string module ) => true; }
	internal static class RpConfig { internal static RpSettings Current = new(); internal static bool EnsureLoaded() => true; }
	internal static class JobCatalogStartup
	{
		internal static object ApprovalIdentity( Scene scene, string id ) => CityJobs.Identity( id );
	}
}

namespace DarkRPNext.Api
{
	public static class AddonJobCatalog { public static readonly object Current = new(); }
	public record ApprovedJob( string DisplayName );
	public static class Rp
	{
		public static class Server
		{
			public static bool TryGetApprovedJob( Scene scene, string id, out ApprovedJob job, out int limit )
			{
				job = new( DarkRPNext.CityJobs.Find( id )?.Title );
				limit = DarkRPNext.CityJobs.MaxSeats;
				return DarkRPNext.CityJobs.Is( id );
			}
			public static bool CanEnterJob( Scene scene, Connection actor, string id, int occupied, out string denial ) { denial = null; return true; }
		}
		public static class Jobs { public static string GetCanonicalId( JobId job ) => job == JobId.Courier ? "drn.courier" : "drn.citizen"; }
	}
}

public sealed partial class GameManager
{
	internal static IReadOnlyList<string> Configured;
	static partial void ReadJobLoadout( string jobId, ref IReadOnlyList<string> weapons ) { if ( jobId == "drn.police" && Configured is not null ) weapons = Configured; }
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public sealed class Route { public void Cancel() { } }
	public sealed class Session
	{
		public Connection Owner;
		public Route Route = new();
		public string CustomJob, WatchedJob;
		public Func<string, bool> CustomApproval;
		public string ActiveCustomJob => CustomJob is { } id && CustomApproval?.Invoke( id ) == true ? id : null;
		public void ClearCustomJob() { CustomJob = null; CustomApproval = null; }
	}
	public record Profile( long Account, JobId Job );
	public sealed class AccountStore
	{
		public readonly Dictionary<Guid, Profile> Rows = new();
		public Profile Get( Guid id ) => Rows.GetValueOrDefault( id );
		public bool Commit( Guid id, Profile before, Profile after ) { Rows[id] = after; return true; }
	}

	public Scene Scene = new();
	public AccountStore Accounts = new();
	private AccountStore profiles => Accounts;
	public readonly Dictionary<Guid, Session> sessions = new();
	private readonly List<Connection> online = new();
	public Player Pawn = new();
	public readonly List<string> Replies = new();
	private bool admitting, cityDutyAdmission, returningFromDuty;
	private readonly Dictionary<(string Business, long Account), string> dutyJobs = new();
	private readonly Dictionary<long, string> dutyLabels = new();

	public Session Add( Connection who )
	{
		online.Add( who );
		Accounts.Rows[who.Id] = new( who.SteamId.Value, JobId.Citizen );
		return sessions[who.Id] = new Session { Owner = who };
	}
	// What the duty event does: the label, then the switch.
	public void Duty( string business, long account, bool on )
	{
		if ( on ) dutyLabels[account] = business;
		ApplyBusinessDuty( business, account, on );
		if ( !on ) dutyLabels.Remove( account );
	}
	public string Ask( Connection who, string id ) => ApplyJob( who, sessions[who.Id], id, false );

	private Connection UniqueJobMember( long account ) => online.SingleOrDefault( c => c.SteamId.Value == account );
	private bool ProfileReady( Connection c ) => true;
	private string SessionJobId( Profile profile, Session session ) => session.ActiveCustomJob ?? Rp.Jobs.GetCanonicalId( profile.Job );
	private bool CurrentApplicant( Connection actor, Session session ) => true;
	private Player FindLivePlayer( Connection actor ) => Pawn;
	private bool IsCurrentPlayerData( object data, Connection owner ) => true;
	private bool LiveWorker( Connection actor ) => Pawn.Health > 0;
	private string JobRejoinNotice( long account, string id, bool french ) => null;
	private double nextJobCheck;
	public void Sweep() { RealTime.NowDouble += 1.1; ReconcileJobs(); }
	private bool ObserveWatchTime( double now ) => true;
	private void ReconcileCouriers() { }
	private void CheckJobWatch( Session session, double now ) { }
	private void CheckCourierWatch( Session session, double now ) { }
	private void CheckJobSwitch( long account, string id, ref bool blocked ) { }
	private void CommittedJobSwitch( long account, string from, string to ) { }
	private void ClearJobWatch( Session session ) { }
	private string SwitchBuiltinJob( Connection actor, Profile profile, JobId job )
	{
		sessions[actor.Id].ClearCustomJob();
		return job == JobId.Citizen ? "citizen" : "courier";
	}
	private void Reply( Connection to, string text ) => Replies.Add( text );
}
