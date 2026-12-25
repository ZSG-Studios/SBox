global using DarkRPNext;

return GameManager.Run();

public enum JobId { Citizen, Courier }
public static class Application { public static bool IsDedicatedServer = true; }
public static class Networking { public static bool IsHost = true; }
public static class Time { public static double NowDouble = 100; }
public static class RealTime { public static double NowDouble = 100; }
public sealed class Scene { }
public record struct SteamId( long Value );
public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId;
	public bool IsActive = true;
}
public sealed class Player { public float Health = 100; public object PlayerData = new(); public bool IsValid() => true; }
public sealed class Route { public void Cancel() { } }
public sealed record Profile( long Account, JobId Job );
public sealed class RuleDenial { }
public record struct JobAdmission( long Account, string JobId, int Occupied, int MaxOccupants );

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal Connection Owner;
		internal string CustomJob, WatchedJob;
		internal Func<string, bool> CustomApproval;
		internal double NextRequest;
		internal readonly Route Route = new();
	}
	private sealed class Book
	{
		public readonly Dictionary<Guid, Profile> Rows = new();
		public Profile Get( Guid id ) => Rows.GetValueOrDefault( id );
		public bool Commit( Guid id, Profile from, Profile to ) { if ( !ReferenceEquals( Rows[id], from ) ) return false; Rows[id] = to; return true; }
	}
	private sealed class Switches { public bool CanSwitch( string job, double? elapsed ) => true; }
	private sealed record Holder<T>( T Current );
	private sealed class Builtin { public int? CourierLimit = 1; }

	internal static GameManager Current;
	public Scene Scene = new();
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Book Accounts = new();
	private Book profiles => Accounts;
	private bool admitting, publishingJob, switchLoadAttempted = true, cityDutyAdmission;
	private readonly Dictionary<long, double> lastJobAdmission = new();
	private readonly Holder<Switches> jobSwitches = new( new() );
	private readonly Holder<Builtin> builtinJobs = new( new() );
	private readonly Dictionary<Guid, string> replies = new();

	private bool ProfileReady( Connection c ) => c is not null && sessions.ContainsKey( c.Id );
	private Player FindLivePlayer( Connection c ) => pawns.GetValueOrDefault( c.Id );
	private readonly Dictionary<Guid, Player> pawns = new();
	private bool IsCurrentPlayerData( object data, Connection c ) => ReferenceEquals( data, pawns[c.Id].PlayerData );
	private bool OnDutyAsJob( long account, string job ) => false;
	private string JobRejoinNotice( long account, string job, bool french ) => null;
	partial void ReadJobRejoinNotice( long account, string destination, ref string notice );
	private int JobRejoinWait( long account, string destination, double now ) => 0;
	private void LoadJobSwitches() { }
	private bool IsBuiltinJobEnabled( JobId job ) => true;
	private void ClearJobWatch( Session session ) { }
	partial void CheckJobSwitch( long account, string destination, ref bool denied );
	partial void CommittedJobSwitch( long account, string previous, string destination );
	partial void LogJobRefused( Connection actor, string jobId, string reason );
	private void ShowAddonJobPage( Connection actor, int page, bool french ) { }
	private void Reply( Connection c, string text ) => replies[c.Id] = text;

	private Connection Join( long account )
	{
		var c = new Connection { SteamId = new( account ) };
		Connection.All.Add( c );
		sessions[c.Id] = new Session { Owner = c };
		Accounts.Rows[c.Id] = new( account, JobId.Citizen );
		pawns[c.Id] = new Player();
		return c;
	}

	public static int Run()
	{
		var failures = 0;
		var count = 0;
		void Check( bool ok, string what ) { count++; if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } }
		GameManager World( int seats )
		{
			Connection.All.Clear();
			JobCatalogStartup.Instance = new() { Seats = seats };
			return Current = new GameManager();
		}
		void Later() { Time.NowDouble += 1; RealTime.NowDouble += 1; }
		const string job = "city.medic";
		int Holders( GameManager m ) => m.Occupancy( job );
		void Ask( GameManager m, Connection c ) { Later(); m.HandleAddonJob( c, job ); }
		string Said( GameManager m, Connection c ) => m.replies.GetValueOrDefault( c.Id ) ?? "";

		// ---- the courier job's limit
		{
			var m = World( 1 );
			var (a, b) = (m.Join( 1 ), m.Join( 2 ));
			string Courier( Connection c ) => m.SwitchBuiltinJob( c, m.Accounts.Get( c.Id ), JobId.Courier );
			var first = Courier( a );
			var second = Courier( b );
			Check( first == "Courier work." && second == "Job change unavailable. Try again later.", "courier: the first gets it, the second is told no" );
			Check( m.CourierOccupancy() == 1 && m.Accounts.Get( b.Id ).Job == JobId.Citizen, "courier: exactly one holds the seat; the other stays a citizen" );
			m.SwitchBuiltinJob( a, m.Accounts.Get( a.Id ), JobId.Citizen );
			Check( Courier( b ) == "Courier work." && m.CourierOccupancy() == 1, "courier: once freed, the other can take it" );
		}

		// ---- a city job's last seat, both orders
		foreach ( var secondFirst in new[] { false, true } )
		{
			var m = World( 2 );
			var (holder, a, b) = (m.Join( 1 ), m.Join( 2 ), m.Join( 3 ));
			Ask( m, holder );
			var (x, y) = secondFirst ? (b, a) : (a, b);
			Ask( m, x );
			Ask( m, y );
			Check( Said( m, x ).StartsWith( "Joined Medic." ) && Said( m, y ).StartsWith( "Job unavailable." ), "city job: one of the two is admitted, the other told to check openings" );
			Check( Holders( m ) == 2 && m.sessions[y.Id].CustomJob is null, "city job: the seats are not exceeded" );
		}

		// ---- the second request arrives while the first one's rules are still running
		{
			var m = World( 1 );
			var (a, b) = (m.Join( 1 ), m.Join( 2 ));
			var nested = 0;
			JobCatalogStartup.Instance.Rules.Run = _ => { if ( nested++ == 0 ) m.HandleAddonJob( b, job ); return null; };
			Ask( m, a );
			Check( Said( m, a ).StartsWith( "Joined" ) && m.sessions[b.Id].CustomJob is null && Holders( m ) == 1, "arriving mid-admission: not admitted alongside" );
			Ask( m, b );
			Check( Said( m, b ).StartsWith( "Job unavailable." ) && Holders( m ) == 1, "and refused when asked again" );
		}

		// ---- the seat is filled between the first check and the commit
		{
			var m = World( 1 );
			var (a, b) = (m.Join( 1 ), m.Join( 2 ));
			JobCatalogStartup.Instance.Rules.Run = _ =>
			{
				m.sessions[b.Id].CustomJob = job;
				m.sessions[b.Id].CustomApproval = id => id == job;
				return null;
			};
			Ask( m, a );
			Check( Said( m, a ).StartsWith( "Job unavailable." ) && m.sessions[a.Id].CustomJob is null && Holders( m ) == 1, "seats are counted again before committing" );
		}

		Console.WriteLine( failures == 0 ? $"LastSeat passed {count} checks" : $"{failures} of {count} checks FAILED" );
		return failures == 0 ? 0 : 1;
	}
}

namespace DarkRPNext
{
	internal static class AddonMetadata { internal static bool ValidId( string id ) => id is { Length: > 0 }; }
	internal static class CityJobs { internal static bool Is( string id ) => false; }
	internal sealed class RpSettings { internal bool Enabled( string module ) => true; }
	internal static class RpConfig { internal static RpSettings Current = new(); internal static bool EnsureLoaded() => true; }
	internal sealed class AdmissionRules
	{
		internal Func<JobAdmission, RuleDenial> Run = _ => null;
		internal RuleDenial Evaluate( JobAdmission context ) => Run( context );
	}
	internal sealed partial class JobCatalogStartup
	{
		internal static JobCatalogStartup Instance;
		internal int Seats;
		internal readonly AdmissionRules Rules = new();
		private bool evaluating;
		private readonly object published = new(), identity = new();
		private Scene Scene = new();
		private JobApproval Lookup( string id ) => new( id, "Medic", Seats );
		private static JobCatalogStartup For( Scene scene ) => Instance;
		internal static object ApprovalIdentity( Scene scene, string id ) => Instance.identity;
	}
}

namespace DarkRPNext.Api
{
	public static class AddonJobCatalog { public static readonly object Current = new(); }
	public sealed record ApprovedJob( string DisplayName );
	public sealed record BuiltinJob( JobId Id, string Description );
	public static class Rp
	{
		public static class Jobs
		{
			public static string GetCanonicalId( JobId job ) => job == JobId.Courier ? "drn.courier" : "drn.citizen";
			public static IEnumerable<BuiltinJob> GetAll() => [new( JobId.Citizen, "Citizen." ), new( JobId.Courier, "Courier work." )];
		}
		public static class Server
		{
			public static bool TryGetApprovedJob( Scene scene, string id, out ApprovedJob job, out int limit )
			{
				job = new( "Medic" );
				limit = JobCatalogStartup.Instance.Seats;
				return true;
			}
			public static bool CanEnterJob( Scene scene, Connection actor, string id, int occupied, out RuleDenial denial ) =>
				JobCatalogStartup.Instance.CanEnter( actor, id, occupied, out denial );
		}
	}
}
