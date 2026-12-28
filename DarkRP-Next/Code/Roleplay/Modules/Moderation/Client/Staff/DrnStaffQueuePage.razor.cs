using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Staff · Reports queue. Queue totals on top, a filtered list of report IDs (three a page, as the host sends
/// them) beside the chosen case, and that case's actions. Every call is an existing host request; the host
/// checks staff access, claims and limits. Case text arrives as reply text, taken here through
/// <see cref="DrnStaffReplies"/> instead of a separate overlay.
/// </summary>
public partial class DrnStaffQueuePage
{
	internal enum Filter { Unclaimed, Mine, Help, Invited }

	private DrnPage.Status state = DrnPage.Status.Loading;
	private string stateTitle = "Loading the queue…", stateDetail;
	private bool canRead, canResolve;
	private bool started;
	private RealTimeUntil deadline;

	private int open = 0, unclaimed = 0, help = 0, oldest = -1;
	private int claims = 0, claimLimit = 0;
	private int reviewSeconds = -2;

	private Filter filter = Filter.Unclaimed;
	private int page = 1;
	private IReadOnlyList<string> ids = Array.Empty<string>();
	private bool listLoading;
	private RealTimeUntil listUntil = 0;
	private string listError;

	private string selected;
	private DrnStaffCaseText.CaseView view;
	private string[] rawCase;
	private bool caseLoading;
	private bool showHistory;
	private string[] history;
	private bool historyPending;

	private string status;
	private bool statusWarning;
	private bool busy;
	private bool pendingText;
	// The action in flight: whether it is a resolve, and whether the host's own line for it has been shown.
	private bool resolving, answered;
	private RealTimeUntil textUntil;
	private Guid actionRequest;

	private IDisposable accessRequest, listRequest, roomRequest, replies;
	private Guid snapshotRequest = Guid.Empty, pauseRequest = Guid.Empty;
	private RealTimeUntil reread = 0;
	private bool rereadPending;

	private static bool French => DrnMenu.FrenchSelected();

	public override void Tick()
	{
		base.Tick();
		DrnReportLink.Pump();
		if ( !started ) { started = true; Load(); }
		if ( state == DrnPage.Status.Loading && deadline <= 0 ) Fail( "The server didn't answer." );
		if ( busy && textUntil <= 0 ) { busy = false; Result( DrnNotifyKind.Error, "The server didn't answer. Try again." ); }
		if ( pendingText && textUntil <= 0 ) pendingText = false;
		if ( caseLoading && textUntil <= 0 ) { caseLoading = false; StateHasChanged(); }
		if ( listLoading && listUntil <= 0 ) { listLoading = false; listError = "The server didn't answer."; StateHasChanged(); }
		if ( rereadPending && reread <= 0 )
		{
			rereadPending = false;
			ReadPause();
		}
	}

	private void Load()
	{
		Stop();
		state = DrnPage.Status.Loading;
		stateTitle = "Loading the queue…";
		stateDetail = null;
		deadline = 8f;
#if !SERVER
		replies = DrnStaffReplies.Listen( TakeReply );
		GameManager.QueueSnapshotReply += Snapshot;
		GameManager.ReviewPauseReply += Pause;
		GameManager.ReportClaimResult += ActionResult;
		GameManager.ReportResolutionResult += ActionResult;
		GameManager.ReportDetailsResult += ActionResult;
		GameManager.StaffChoicesInvalidated += Invalidated;
		if ( DrnReportsPage.ListenHostOnly ) { Fail( DrnReportsPage.ListenHostDetail ); return; }
		DrnReportLink.Send( this, "access", () =>
		{
			if ( !DarkRPNext.Api.ReportActions.TryRequestStaffAccessSnapshot( Access, out accessRequest ) )
				Fail( "Not connected to a server." );
		}, dev => Access( true, true, true, true ) );
#else
		Fail( "Not connected to a server." );
#endif
	}

	private void Access( bool read, bool resolve, bool message, bool audit )
	{
		canRead = read;
		canResolve = resolve;
		if ( !read )
		{
			state = DrnPage.Status.Empty;
			stateTitle = "Staff only";
			stateDetail = "You don't have access to the report queue.";
			StateHasChanged();
			return;
		}
		state = DrnPage.Status.Ready;
		ReadTotals();
		ReadList();
		if ( !string.IsNullOrEmpty( FocusCase ) ) Pick( FocusCase );
		StateHasChanged();
	}

	private void ReadTotals()
	{
#if !SERVER
		var french = French;
		var snapshot = snapshotRequest = Guid.NewGuid();
		DrnReportLink.Send( this, "snapshot", () => GameManager.ReadQueueSnapshot( snapshot, french ),
			dev => { var s = dev.Snapshot(); Snapshot( snapshot, s.Open, s.Unclaimed, s.Help, s.Oldest ); } );
		ReadPause();
		roomRequest?.Dispose();
		if ( canResolve )
			DrnReportLink.Send( this, "claim-room", () =>
			{
				DarkRPNext.Api.ReportActions.TryRequestClaimRoom( french, Room, out roomRequest );
			}, dev => { var r = dev.ClaimRoom(); Room( r.Count, r.Limit, r.Lifetime, r.Soonest ); } );
#endif
	}

	private void ReadPause()
	{
#if !SERVER
		var french = French;
		var pause = pauseRequest = Guid.NewGuid();
		// The dev session has no second-review rota: reviews read as on.
		DrnReportLink.Send( this, "pause", () => GameManager.ReadReviewPause( pause, french ), dev => Pause( pause, devReviews ) );
#endif
	}

#if !SERVER
	// Dev session only: the second-review availability the stand-in reads back (0 on, -1 paused).
	private int devReviews;
#endif

	private void Room( int count, int limit, int lifetime, int soonest )
	{
		claims = count;
		claimLimit = limit;
		StateHasChanged();
	}

	private void Snapshot( Guid request, int o, int u, int h, int s )
	{
		if ( request != snapshotRequest ) return;
		open = o; unclaimed = u; help = h; oldest = s;
		StateHasChanged();
	}

	private void Pause( Guid request, int seconds )
	{
		if ( request != pauseRequest ) return;
		reviewSeconds = seconds;
		StateHasChanged();
	}

	private void ReadList()
	{
		listRequest?.Dispose();
		listRequest = null;
		peeking.Clear();
		listLoading = true;
		listError = null;
		listUntil = 10f;
		ids = Array.Empty<string>();
#if !SERVER
		var french = French;
		var which = filter;
		var at = page;
		DrnReportLink.Send( this, "list", () =>
		{
			var sent = which switch
			{
				Filter.Unclaimed => DarkRPNext.Api.ReportActions.TryRequestUnclaimedChoices( at, false, french, List, out listRequest ),
				Filter.Mine => DarkRPNext.Api.ReportActions.TryRequestMyClaimChoices( at, false, french, List, out listRequest ),
				Filter.Help => DarkRPNext.Api.ReportActions.TryRequestHelpQueueChoices( at, french, List, out listRequest ),
				_ => DarkRPNext.Api.ReportActions.TryRequestReviewRequestChoices( at, french, List, out listRequest )
			};
			if ( !sent ) { listLoading = false; listError = "Couldn't ask the server."; StateHasChanged(); }
		}, dev => List( which switch
		{
			Filter.Unclaimed => dev.Unclaimed( at ),
			Filter.Mine => dev.MyClaims( at ),
			Filter.Help => dev.HelpQueue( at ),
			_ => dev.Invitations( at )
		} ) );
#else
		listLoading = false;
		listError = "Not connected to a server.";
#endif
		StateHasChanged();
	}

	private void List( IReadOnlyList<string> reply )
	{
		listLoading = false;
		ids = reply?.Where( id => !string.IsNullOrEmpty( id ) ).ToArray() ?? Array.Empty<string>();
		if ( ids.Count == 0 && page > 1 ) { page--; ReadList(); return; }
		Peek();
		StateHasChanged();
	}

	// Cases read so far (by 32-hex ID), so list rows can show who was reported and why instead of a bare ID.
	private readonly Dictionary<string, DrnStaffCaseText.CaseView> known = new();
	private readonly HashSet<string> peeking = new();

	// Read each listed case once (read-only, never claims), one request at a time behind the page's own requests.
	private void Peek()
	{
#if !SERVER
		var french = French;
		foreach ( var id in ids )
		{
			if ( known.ContainsKey( id ) || id == selected || !peeking.Add( id ) ) continue;
			var key = id;
			DrnReportLink.Send( this, "peek-" + key, () =>
			{
				if ( !DarkRPNext.Api.ReportActions.TryRequestReview( key, french ) ) peeking.Remove( key );
			}, dev =>
			{
				if ( dev.Review( key ) is { } text && Guid.TryParseExact( key, "N", out var guid ) ) DrnReportLink.Deliver( guid, text );
				else peeking.Remove( key );
			} );
		}
#endif
	}

	/// <summary>A list row's title: the reported player once the case is known, else the short ID.</summary>
	private string RowTitle( string id ) => known.TryGetValue( id, out var c ) && c.Target > 0 ? PlayerName( c.Target ) : Short( id );

	/// <summary>A list row's second line: the reason and short ID once known.</summary>
	private string RowDetail( string id ) => known.TryGetValue( id, out var c ) ? $"{Short( id )} · {c.Reason}" : null;

	private void SetFilter( string id )
	{
		if ( !Enum.TryParse<Filter>( id, out var next ) || next == filter ) return;
		filter = next;
		page = 1;
		ClearCase();
		ReadList();
	}

	private void Page( int delta )
	{
		var next = Math.Clamp( page + delta, 1, 342 );
		if ( next == page ) return;
		page = next;
		ReadList();
	}

	private void ClearCase()
	{
		selected = null;
		view = null;
		rawCase = null;
		showHistory = false;
		history = null;
		status = null;
	}

	private void Pick( string id )
	{
		if ( busy || id == selected ) return;
		ClearCase();
		selected = id;
		ReadCase();
	}

	private void ReadCase()
	{
		if ( selected == null ) return;
		caseLoading = true;
		textUntil = 10f;
#if !SERVER
		var id = selected;
		var french = French;
		DrnReportLink.Send( this, "case", () =>
		{
			if ( !DarkRPNext.Api.ReportActions.TryRequestReview( id, french ) )
			{
				caseLoading = false;
				SetStatus( "Couldn't ask the server.", true );
			}
		}, dev =>
		{
			if ( dev.Review( id ) is { } text && Guid.TryParseExact( id, "N", out var key ) ) DrnReportLink.Deliver( key, text );
		} );
#endif
		StateHasChanged();
	}

	private void ToggleHistory()
	{
		showHistory = !showHistory;
		if ( showHistory && selected != null )
		{
			history = null;
			historyPending = true;
			textUntil = 10f;
#if !SERVER
			var id = selected;
			var french = French;
			DrnReportLink.Send( this, "trail", () => DarkRPNext.Api.ReportActions.TryRequestReportTrail( id, 1, french ),
				dev => DrnReportLink.Deliver( Guid.Empty, dev.Trail( id ) ) );
#endif
		}
		StateHasChanged();
	}

	// Reply text: the chosen case (reportId set), its trail, or the one-line answer to an action just sent.
	private bool TakeReply( Guid reportId, string message )
	{
		if ( !IsValid || IsDeleting ) return false;
		if ( reportId != Guid.Empty )
		{
			var key = reportId.ToString( "N" );
			var chosen = selected != null && key == selected;
			if ( !chosen && !peeking.Remove( key ) ) return false;
			var lines = DrnStaffCaseText.Lines( message );
			var parsed = DrnStaffCaseText.Parse( key, lines );
			if ( parsed != null ) known[key] = parsed;
			if ( chosen )
			{
				rawCase = lines;
				view = parsed;
				caseLoading = false;
			}
			StateHasChanged();
			return true;
		}
		if ( historyPending && DrnStaffCaseText.Trail( message ) is { } rows )
		{
			historyPending = false;
			history = rows;
			StateHasChanged();
			return true;
		}
		if ( pendingText )
		{
			pendingText = false;
			answered = true;
			Result( DrnNotifyKind.Info, message.Trim() );
			return true;
		}
		return false;
	}

	// The role, plus the Steam ID when the player is offline and has no name to show.
	private static string PersonDetail( string role, long account ) =>
		account > 0 && !Connection.All.Any( c => c.SteamId.Value == account ) ? $"{role} · {account}" : role;

	internal static string PlayerName( long account )
	{
		if ( account <= 0 ) return "Unknown player";
#if !SERVER
		if ( DrnReportLink.Dev ) return DrnReportsDev.PlayerName( account );
#endif
		var online = Connection.All.FirstOrDefault( c => c.SteamId.Value == account );
		return online != null ? $"{online.DisplayName}" : "Offline player";
	}

	// Actions ------------------------------------------------------------------

	private void Begin( string sending )
	{
		busy = true;
		pendingText = true;
		resolving = sending == "Resolving…";
		answered = false;
		textUntil = 10f;
		actionRequest = Guid.NewGuid();
		SetStatus( sending, false );
	}

#if !SERVER
	// One case action: the host answers with a result event and a one-line text; the dev session answers both itself.
	private void Act( string sending, Action<string, bool, Guid> live, Func<DrnReportsDev, string, (bool Ok, string Message)> standIn )
	{
		Begin( sending );
		var id = selected;
		var french = French;
		var request = actionRequest;
		DrnReportLink.Send( this, "action", () => live( id, french, request ), store =>
		{
			var (ok, message) = standIn( store, id );
			ActionResult( request, ok );
			DrnReportLink.Deliver( Guid.Empty, message );
		} );
	}
#endif

	private void Claim( bool release )
	{
		if ( busy || selected == null || !canResolve ) return;
#if !SERVER
		Act( release ? "Releasing…" : "Claiming…", ( id, french, request ) => GameManager.ChangeReportClaimLocalized( id, release, french, request ),
			( dev, id ) => dev.Claim( id, release ) );
#endif
	}

	private void Renew()
	{
		if ( busy || selected == null || !canResolve ) return;
#if !SERVER
		Act( "Renewing…", ( id, french, request ) => GameManager.RenewReportClaim( id, french, request ), ( dev, id ) => dev.Renew( id ) );
#endif
	}

	private void AskReporter()
	{
		if ( busy || selected == null || !canResolve ) return;
#if !SERVER
		Act( "Asking the reporter…", ( id, french, request ) => GameManager.RequestReportDetails( id, french, request ), ( dev, id ) => dev.AskDetails( id ) );
#endif
	}

	private void Resolve( string outcome )
	{
		if ( busy || selected == null || !canResolve ) return;
#if !SERVER
		Act( "Resolving…", ( id, french, request ) => GameManager.ResolveReportWithOutcome( id, outcome, french, request ),
			( dev, id ) => dev.Resolve( id, outcome ) );
#endif
	}

	private void Invitation( bool accept )
	{
		if ( busy || selected == null ) return;
		pendingText = true;
		textUntil = 10f;
		SetStatus( accept ? "Accepting…" : "Declining…", false );
#if !SERVER
		var id = selected;
		var french = French;
		DrnReportLink.Send( this, "invitation", () =>
		{
			if ( accept ) GameManager.AcknowledgeReviewRequest( id, french );
			else DarkRPNext.Api.ReportActions.TryDeclineReviewRequest( id, french );
		}, dev => DrnReportLink.Deliver( Guid.Empty, dev.Invitation( id, accept ).Message ) );
#endif
		if ( !accept ) { ClearCase(); ReadList(); }
	}

	private void ToggleReviews()
	{
		if ( reviewSeconds == -2 ) return;
#if !SERVER
		var pause = reviewSeconds == 0;
		var french = French;
		DrnReportLink.Send( this, "reviews", () => DarkRPNext.Api.ReportActions.TrySetReviewAvailability( !pause, french ),
			dev => devReviews = pause ? -1 : 0 );
		// The answer goes to the staff inbox as text; read the state back shortly.
		reviewSeconds = pause ? -1 : 0;
		reread = 1f;
		rereadPending = true;
#endif
		StateHasChanged();
	}

	private void ActionResult( Guid request, bool accepted )
	{
		if ( request == Guid.Empty || request != actionRequest ) return;
		busy = false;
		actionRequest = Guid.Empty;
		// The host also sends a one-line answer as text, before this result: keep it if it is here.
		if ( !answered ) Result( accepted ? DrnNotifyKind.Success : DrnNotifyKind.Warning,
			!accepted ? "Not done. The case may have changed." : resolving ? "Resolved." : "Done." );
		if ( accepted && resolving ) ClearCase();
		ReadTotals();
		ReadList();
		if ( selected != null ) ReadCase();
		StateHasChanged();
	}

	private void Invalidated()
	{
		ClearCase();
		Load();
	}

	private void SetStatus( string text, bool warning )
	{
		status = text;
		statusWarning = warning;
		StateHasChanged();
	}

	// The answer to an action: clear the pending line and notify.
	private void Result( DrnNotifyKind kind, string text )
	{
		SetStatus( null, false );
		DrnNotify.Show( kind, text, key: "staff-queue" );
	}

	private void Fail( string detail )
	{
		Stop();
		state = DrnPage.Status.Error;
		stateTitle = "Queue unavailable";
		stateDetail = detail;
		StateHasChanged();
	}

	private void Stop()
	{
		DrnReportLink.Forget( this );
		accessRequest?.Dispose();
		listRequest?.Dispose();
		roomRequest?.Dispose();
		replies?.Dispose();
		accessRequest = listRequest = roomRequest = replies = null;
#if !SERVER
		GameManager.QueueSnapshotReply -= Snapshot;
		GameManager.ReviewPauseReply -= Pause;
		GameManager.ReportClaimResult -= ActionResult;
		GameManager.ReportResolutionResult -= ActionResult;
		GameManager.ReportDetailsResult -= ActionResult;
		GameManager.StaffChoicesInvalidated -= Invalidated;
#endif
	}

	public override void OnDeleted()
	{
		Stop();
		base.OnDeleted();
	}

	private static string Short( string id ) => DrnStaffCaseText.Short( id );

	// Short enough for a stat tile: 45 s, 12 min, 3 h.
	private string OldestText => oldest < 0 ? "None" : oldest < 60 ? $"{oldest} s" : oldest < 3600 ? $"{oldest / 60} min" : $"{oldest / 3600} h";

	private string ReviewsText => reviewSeconds switch
	{
		-2 => "Unavailable",
		0 => "",
		-1 => "",
		_ => $"Paused {DrnFormat.Duration( reviewSeconds )}"
	};
}
