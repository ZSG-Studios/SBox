using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Jobs page. Reads every listing page from the host (GameManager.ReadJobListing →
/// JobListingReply) and applies with rp citizen / rp courier for
/// built-in roles, JobActions.TryApply for optional jobs. The host decides; the page shows the job the
/// host reports back (PlayerData.PublicJobId).
/// </summary>
public partial class DrnJobsPage
{
	public sealed record Job( string Id, string Name, int Occupied, int Seats, long Salary, string Description, bool Current )
	{
		public bool Full => Seats > 0 && Occupied >= Seats && !Current;
	}

	private const int MaxPages = 25;
	private const double ReplySeconds = 6;

	private readonly List<Job> jobs = new();
	private Guid token;
	private int page;
	private bool loading;
	private bool failed;
	private double requestedAt;
	// The host paces listing requests at 0.25 s and drops faster ones silently, so later pages wait a little.
	private const double PageGap = 0.3;
	private const double PageRetrySeconds = 2;
	private const int PageRetries = 2;
	private int retries;
	private int queuedPage;
	private double queuedAt;
	private string filter = "";
	private string applying;
	private double applyingSince;
	private object applyRevision;
	private bool started;
	private CityOverlay.Audience audience;
	private long account;
	private object listedRevision;

	private bool Bound => audience?.IsBound == true && audience.Local.SteamId.Value == account;

	private bool SyncAudience()
	{
		if ( Bound ) return true;
		if ( started )
		{
			started = false;
			audience = null;
			Unsubscribe();
			UnsubscribeOpenings();
			UnsubscribeDetail();
			CloseDetail();
			jobs.Clear();
			openings.Clear();
			myApplications.Clear();
			openingVersion++;
			token = openingsRequest = myApplicationsRequest = openingAction = Guid.Empty;
			openingKey = openingStatusKey = noteFor = null;
			applyRevision = listedRevision = null;
			applying = null;
			courierStopAt = 0;
			noteText = filter = "";
			lastInterval = retries = queuedPage = page = 0;
			loading = failed = false;
		}
		if ( Connection.Local is not { } local || !CityOverlay.HasSession( GameManager.Current, local.Id ) ) return false;
		audience = new( GameManager.Current, local, local.Id );
		account = local.SteamId.Value;
		started = true;
		Reload();
		queuedAt = requestedAt = RealTime.NowDouble; // First read uses only the remaining shared wait.
		return true;
	}

	public DrnJobsPage() => AddClass( "drn-jobs-page" );

	private static string CurrentJobId => Connection.Local is { } local ? PlayerData.For( local )?.PublicJobId ?? "" : "";

#if !SERVER
	private static string CurrentTitle => GameManager.LocalJobTitle;
	private static (long? Wallet, long? Gross, int? IntervalSeconds) Economy => GameManager.LocalHudEconomy;
	private static object JobRevision => GameManager.LocalJobRevision;
#else
	private static string CurrentTitle => null;
	private static (long? Wallet, long? Gross, int? IntervalSeconds) Economy => default;
	private static object JobRevision => null;
#endif

	private string CurrentLine
	{
		get
		{
			// The host's salary notice can trail a job change, so fall back to the listed salary of the
			// current job and the last pay interval seen; the header never blinks out while it catches up.
			var (_, gross, interval) = Economy;
			if ( interval is { } known && known > 0 ) lastInterval = known;
			var current = CurrentJobId;
			var pay = gross ?? jobs.FirstOrDefault( j => j.Id == current )?.Salary;
			if ( pay is not { } amount || amount <= 0 ) return null;
			return lastInterval > 0
				? $"Salary {DrnFormat.Money( amount )} every {DrnFormat.Duration( lastInterval )}"
				: $"Salary {DrnFormat.Money( amount )}";
		}
	}

	private int lastInterval;

	// Dev-session forcing (rp_dev_page_state jobs) lives in the page's .Forced.cs file; these compile away without it.
	partial void ForcePageState( ref DrnPage.Status state );
	partial void TickForced();
	// The square cards' sizes (.Cards.cs).
	partial void TickCards();
	partial void HashCards( ref HashCode hash );

	private DrnPage.Status PageState
	{
		get
		{
			var state = Connection.Local is null || GameManager.Current is null || failed ? DrnPage.Status.Error
				: jobs.Count == 0 && loading ? DrnPage.Status.Loading
				: jobs.Count == 0 ? DrnPage.Status.Empty
				: DrnPage.Status.Ready;
			ForcePageState( ref state );
			return state;
		}
	}

	private string StateTitle => PageState switch
	{
		DrnPage.Status.Error when Connection.Local is null => "Not connected",
		DrnPage.Status.Error => "Jobs didn't load",
		DrnPage.Status.Empty => "No jobs on this server",
		_ => null,
	};

	private string StateDetail => PageState switch
	{
		DrnPage.Status.Error when Connection.Local is null => "Join a server to see its jobs.",
		DrnPage.Status.Error => "The server didn't answer.",
		_ => null,
	};

	private List<Job> Visible
	{
		get
		{
			var term = filter?.Trim() ?? "";
			var current = CurrentJobId;
			return jobs.Where( j => term.Length == 0 || j.Name.Contains( term, StringComparison.OrdinalIgnoreCase ) )
				.Select( j => j with { Current = current.Length > 0 ? j.Id == current : j.Current } )
				.OrderByDescending( j => j.Current ).ToList();
		}
	}

	private static string IconFor( Job job ) => DrnJobIcons.For( job.Id ).Icon;

	private static string Slots( Job job ) => job.Seats > 0 ? $"{job.Occupied}/{job.Seats} slots" : "Open to all";

	private static string Pay( Job job ) => $"{DrnFormat.Money( job.Salary )} salary";

	private static string Facts( Job job ) => job.Salary > 0 ? $"{Pay( job )} · {Slots( job )}" : Slots( job );

	private void Reload()
	{
		if ( !Bound ) return;
		listedRevision = JobRevision;
		token = Guid.Empty;
		retries = 0;
		LoadOpenings();
		LoadDetail();
		jobs.Clear();
		failed = false;
		QueuePage( 1 );
	}

	private void QueuePage( int number )
	{
		queuedPage = number;
		queuedAt = RealTime.NowDouble + PageGap;
		loading = true;
		requestedAt = queuedAt;
	}

	private void RequestPage( int number )
	{
		var now = RealTime.NowDouble;
		if ( !Bound || !double.IsFinite( now ) ) return;
		if ( !DrnListingPace.TryBegin( audience, account, now, out var due ) )
		{
			queuedAt = requestedAt = due;
			return;
		}
		var firstRead = page == 0;
		queuedPage = 0;
		page = number;
		token = Guid.NewGuid();
		loading = true;
		requestedAt = now;
		Subscribe();
#if !SERVER
		GameManager.ReadJobListing( number, token );
#endif
		// Only the editor answers inline. Give a connected host its full reply window.
		if ( firstRead && DrnDevSession.Active && loading && queuedPage == 0 && token != Guid.Empty )
			QueuePage( 1 );
	}

	private void ReceivePage( Guid reply, int number, bool hasNext, string payload )
	{
		if ( !Bound || reply == Guid.Empty || reply != token || number != page ) return;
		token = Guid.Empty;
		queuedPage = 0;
		retries = 0;
		if ( number == 1 ) jobs.Clear();
		foreach ( var job in Parse( payload ) )
			if ( jobs.All( j => j.Id != job.Id ) ) jobs.Add( job );
		if ( hasNext && number < MaxPages ) QueuePage( number + 1 );
		else loading = false;
	}

	/// <summary>Lines of "id\tname\toccupied\tseats\tsalary\tdescription[\tcurrent]". Bad lines are skipped.</summary>
	internal static IEnumerable<Job> Parse( string payload )
	{
		if ( string.IsNullOrEmpty( payload ) ) yield break;
		foreach ( var line in payload.Split( '\n' ) )
		{
			var f = line.Split( '\t' );
			if ( f.Length < 5 || !AddonMetadata.ValidId( f[0] ) || string.IsNullOrWhiteSpace( f[1] )
				|| !int.TryParse( f[2], NumberStyles.None, CultureInfo.InvariantCulture, out var occupied )
				|| !int.TryParse( f[3], NumberStyles.None, CultureInfo.InvariantCulture, out var seats )
				|| !long.TryParse( f[4], NumberStyles.None, CultureInfo.InvariantCulture, out var salary ) ) continue;
			yield return new Job( f[0], f[1].Trim(), occupied, seats, salary,
				f.Length > 5 ? f[5].Trim() : null, f.Length > 6 && f[6] == "1" );
		}
	}

	private void Apply( Job job )
	{
		if ( !Bound || applying != null || job.Id == CurrentJobId || job.Current || job.Full ) return;
		// Capture first: the editor dev host changes the job inside the send call.
		applyRevision = JobRevision;
		var sent = job.Id switch
		{
			"drn.citizen" => SendRoleplay( "citizen" ),
			"drn.courier" => SendRoleplay( "courier" ),
			_ => ApplyOptional( job.Id ),
		};
		if ( !sent )
		{
			Refuse( DrnNotifyKind.Error, "Couldn't send. Try again in a moment." );
			return;
		}
		applying = job.Id;
		applyingSince = RealTime.NowDouble;
	}

	private static bool SendRoleplay( string action )
	{
		GameManager.ScreenRoleplayCommand( action );
		return true;
	}

	private static bool ApplyOptional( string id )
	{
#if !SERVER
		return DarkRPNext.Api.JobActions.TryApply( id, false );
#else
		return false;
#endif
	}

	private static void Refuse( DrnNotifyKind kind, string text ) => DrnNotify.Show( kind, text, key: "job-apply" );

	public override void Tick()
	{
		base.Tick();
		if ( !SyncAudience() ) return;
		TickForced();
		TickCards();
		if ( applying == null && !ReferenceEquals( listedRevision, JobRevision ) ) Reload();
		TickOpenings();
		TickDetail();
		TickAlerts();
		var now = RealTime.NowDouble;
		if ( queuedPage > 0 && now >= queuedAt ) RequestPage( queuedPage );
		if ( loading && now - requestedAt > PageRetrySeconds )
		{
			// A request inside the host's 0.25 s pacing is dropped without a reply: ask again before giving up.
			if ( retries < PageRetries ) { retries++; QueuePage( page ); }
			else
			{
				retries = 0;
				loading = false;
				token = Guid.Empty;
				failed = jobs.Count == 0;
			}
		}
		if ( applying is { } id )
		{
			if ( CurrentJobId == id || !ReferenceEquals( applyRevision, JobRevision ) )
			{
				applying = null;
				Reload();
			}
			else if ( now - applyingSince > ReplySeconds )
			{
				applying = null;
				Refuse( DrnNotifyKind.Warning, "The server didn't take you on." );
			}
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( PageState );
		hash.Add( CurrentLine );
		hash.Add( CurrentJobId );
		hash.Add( filter );
		hash.Add( applying );
		foreach ( var job in jobs ) hash.Add( job );
		HashOpenings( ref hash );
		HashDetail( ref hash );
		hash.Add( alertedJob );
		hash.Add( courierAlerted );
		HashCards( ref hash );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		UnsubscribeDetail();
		UnsubscribeOpenings();
		base.OnDeleted();
	}

#if !SERVER
	private bool subscribed;
#endif

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.JobListingReply += ReceivePage;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.JobListingReply -= ReceivePage;
#endif
	}
}
