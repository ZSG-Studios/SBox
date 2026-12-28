using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Reports page. Reads your open report counts and reporting room through the public
/// <c>DarkRPNext.Api.ReportActions</c> lookups; the host decides everything. Each action closes the
/// menu first and opens its own panel: the report form, the report desk on your reports, or the
/// staff composer.
/// </summary>
public partial class DrnReportsPage
{
	private DrnPage.Status state = DrnPage.Status.Loading;
	private string stateTitle = "Loading reports…", stateDetail;
	// Server builds never receive the replies; the initial values keep that build warning-free.
	private int unclaimed = 0, claimed = 0, slots = 0, wait = -1;
	private bool enabled = false;
	private int answers;
	private IDisposable countsRequest, roomRequest;
	private RealTimeUntil deadline;
	private bool started;
	private sealed record ReportViewer( CityOverlay.Audience Audience, long Account )
	{
		internal bool Current => Audience.IsBound && Audience.Local.SteamId.Value == Account;
	}
	private static ReportViewer Viewer() => Connection.Local is { } local && GameManager.Current is { } manager
		? new( new CityOverlay.Audience( manager, local, local.Id ), local.SteamId.Value ) : null;
	private ReportViewer reportViewer;
	private static ReportViewer caseViewer, formViewer;
	private bool ReportCurrent => IsValid && !IsDeleting && reportViewer?.Current == true;
	private int summaryVersion;
	private int devRevision;

#if !SERVER
	// Other pages can pump the shared queue before this page gets its next tick.
	private void QueueReport( string key, Action live, Action<DrnReportsDev> dev )
	{
		var viewer = reportViewer;
		bool Current() => ReportCurrent && ReferenceEquals( reportViewer, viewer );
		DrnReportLink.Send( this, key, () => { if ( Current() ) live(); }, store => { if ( Current() ) dev( store ); } );
	}
#endif

	private void RetireReports()
	{
		reportViewer = null;
		started = false;
		DrnReportLink.Forget( this );
		if ( caseViewer?.Current != true ) { caseViewer = null; caseRequest = null; }
		if ( formViewer?.Current != true )
		{
			formViewer = null;
			formRequested = false;
			requestedAccount = 0;
			requestedName = null;
		}
		Cancel();
		StopMine();
		staffRequest?.Dispose();
		staffRequest = null;
		StopListening();
		if ( ReferenceEquals( openForm, this ) ) openForm = null;
		ClearMine();
		mineIds = Array.Empty<string>();
		mineFilter = Mine.Open;
		minePage = 1;
		mineError = null;
		mineLoading = false;
		detailsRequest = Guid.Empty;
		if ( noteEntry is { IsValid: true } ) noteEntry.Text = "";
		composing = staff = enabled = false;
		targetAccount = 0;
		targetName = statusText = focusCase = null;
		reasonIndex = -1;
		playerQuery = "";
		sending = DrnReportFormText.Sending.Idle;
		section = "mine";
		state = DrnPage.Status.Loading;
		unclaimed = claimed = slots = 0;
		wait = -1;
	}

	private bool staff = false;
	private string section = "mine";
	private string focusCase;
	private IDisposable staffRequest = null;

	private bool CanReport => ReportCurrent && enabled && slots > 0 && wait <= 0;

	private string ReportNote => !enabled ? "Reporting is off on this server."
		: wait > 0 ? $"Next report in {DrnFormat.Duration( wait )}."
		: slots <= 0 ? "You have no reports left right now."
		: "Only staff see it.";

	public override void Tick()
	{
		base.Tick();
		AttachReply();
		if ( started && !ReportCurrent ) RetireReports();
		if ( !started )
		{
			reportViewer = Viewer();
			if ( !ReportCurrent )
			{
				if ( state != DrnPage.Status.Error )
				{
#if !SERVER
					if ( ListenHostOnly ) { Fail( ListenHostDetail ); return; }
#endif
					Fail( "Not connected to a server." );
				}
				return;
			}
		}
		DrnReportLink.Pump();
		if ( !started ) { started = true; Read(); CheckStaff(); StartMine(); }
		if ( devRevision != DrnDevPageState.Revision ) Read();
		TickMine();
		if ( caseRequest != null )
		{
			var id = caseRequest;
			caseRequest = null;
			if ( caseViewer?.Current == true ) ShowCase( id );
			caseViewer = null;
		}
		TickForm();
		if ( state == DrnPage.Status.Loading && deadline <= 0 ) Fail( "The server didn't answer." );
	}

	private void Read()
	{
		Cancel();
		if ( !ReportCurrent ) return;
		answers = 0;
		state = DrnPage.Status.Loading;
		stateTitle = "Loading reports…";
		stateDetail = null;
		deadline = 6f;
		devRevision = DrnDevPageState.Revision;
		// A forced state sends nothing (rp_dev_page_state reports); Retry fails again until it is off.
		switch ( DrnDevPageState.For( "reports" ) )
		{
			case DrnDevPageState.Forced.Loading: deadline = float.MaxValue; return;
			case DrnDevPageState.Forced.Error: Fail( "The server didn't answer." ); return;
		}
#if !SERVER
		if ( ListenHostOnly ) { Fail( ListenHostDetail ); return; }
		var french = DrnMenu.FrenchSelected();
		// One at a time: the host drops a second report request inside 0.25 s (DrnReportLink).
		var version = summaryVersion;
		bool Current() => ReportCurrent && version == summaryVersion && state == DrnPage.Status.Loading;
		void OnCounts( int waiting, int assigned ) { if ( Current() ) Counts( waiting, assigned ); }
		void OnRoom( bool on, int left, int seconds ) { if ( Current() ) Room( on, left, seconds ); }
		QueueReport( "counts", () =>
		{
			if ( !Current() ) return;
			if ( !DarkRPNext.Api.ReportActions.TryRequestOwnReportCounts( OnCounts, out countsRequest ) ) Fail( "Not connected to a server." );
		}, dev => { var c = dev.OwnCounts(); OnCounts( c.Waiting, c.WithStaff ); } );
		QueueReport( "room", () =>
		{
			if ( !Current() ) return;
			if ( !DarkRPNext.Api.ReportActions.TryRequestOwnReportRoom( french, OnRoom, out roomRequest ) ) Fail( "Not connected to a server." );
		}, dev => { var r = dev.OwnRoom(); OnRoom( r.Enabled, r.Slots, r.Wait ); } );
#else
		Fail( "Not connected to a server." );
#endif
	}

	private void Counts( int waiting, int withStaff )
	{
		if ( state != DrnPage.Status.Loading ) return;
		unclaimed = waiting;
		claimed = withStaff;
		Answered();
	}

	private void Room( bool on, int left, int seconds )
	{
		if ( state != DrnPage.Status.Loading ) return;
		enabled = on;
		slots = left;
		wait = seconds;
		Answered();
	}

	/// <summary>
	/// Only a dedicated server answers reports (GameManager.Reports.Server ActiveReporter). A player hosting the game
	/// on their own machine never gets an answer, so say so instead of waiting. The editor dev session answers itself.
	/// </summary>
#if !SERVER
	internal static bool ListenHostOnly => Networking.IsActive && Networking.IsHost && !Application.IsDedicatedServer && !DrnReportLink.Dev;
#endif

	internal const string ListenHostDetail = "Reports need a dedicated server. This game is hosted on your own machine.";

	// ReportPanel's reply card sits at the top of "My reports".
	// The razor page's @ref sets this in both builds but only the client reads it, so the server build would call it unused.
#pragma warning disable CS0169
	private Panel replyHost;
#pragma warning restore CS0169
#if !SERVER
	private static bool replyRequested;
#endif

	/// <summary>Opens the M menu on Reports to show the waiting reply. False when the menu cannot take it now.</summary>
	internal static bool ShowReply()
	{
#if !SERVER
		replyRequested = true;
#endif
		return DrnMenu.ShowPage( "reports" );
	}

#if !SERVER
	private static object WaitingReply => ReportPanel.Shown;
#else
	private static object WaitingReply => null;
#endif

	private void AttachReply()
	{
#if !SERVER
		if ( replyRequested && ReportPanel.Shown != null )
		{
			replyRequested = false;
			section = "mine";
			StateHasChanged();
		}
		if ( ReportPanel.Shown is { } reply && replyHost.IsValid() && reply.Parent != replyHost ) reply.Parent = replyHost;
#endif
	}

	private static string caseRequest;

	/// <summary>Opens the M menu on Reports with this case chosen in the Reports queue (staff; the queue checks access).</summary>
	internal static bool OpenCase( string id )
	{
		if ( string.IsNullOrEmpty( id ) ) return false;
		caseViewer = Viewer();
		caseRequest = id;
		if ( DrnMenu.ShowPage( "reports" ) ) return true;
		caseRequest = null;
		caseViewer = null;
		return false;
	}

	/// <summary>Opens the M menu on the staff Reports queue (the queue checks access; players land on My reports).</summary>
	internal static bool OpenQueue() => OpenCase( QueueOnly );

	// OpenCase marker for "the queue, no case chosen".
	private const string QueueOnly = "-";

	private void ShowCase( string id )
	{
		focusCase = id == QueueOnly ? null : id;
		section = "queue";
		StateHasChanged();
	}

	private void ReportFromPlayers( long account, string name )
	{
		section = "mine";
		if ( !CanReport ) { StateHasChanged(); return; }
		ShowForm();
		targetAccount = account;
		targetName = name;
		StateHasChanged();
	}

	// Staff sections show only when the host says this player can read reports.
	private void CheckStaff()
	{
#if !SERVER
		staffRequest?.Dispose();
		if ( ListenHostOnly ) return;
		var viewer = reportViewer;
		void OnAccess( bool read, bool resolve, bool message, bool audit )
		{
			if ( ReportCurrent && ReferenceEquals( reportViewer, viewer ) ) Access( read, resolve, message, audit );
		}
		QueueReport( "access", () =>
		{
			DarkRPNext.Api.ReportActions.TryRequestStaffAccessSnapshot( OnAccess, out staffRequest );
		}, dev => OnAccess( true, true, true, true ) );
#endif
	}

	private void Access( bool read, bool resolve, bool message, bool audit )
	{
		staff = read;
		if ( !staff ) section = "mine";
		StateHasChanged();
	}

	private void Answered()
	{
		if ( ++answers < 2 || state != DrnPage.Status.Loading ) return;
		state = DrnPage.Status.Ready;
		StateHasChanged();
	}

	private void Fail( string detail )
	{
		Cancel();
		state = DrnPage.Status.Error;
		stateTitle = "Reports unavailable";
		stateDetail = detail;
		StateHasChanged();
	}

	private void Cancel()
	{
		summaryVersion++;
		countsRequest?.Dispose();
		roomRequest?.Dispose();
		countsRequest = roomRequest = null;
	}

	public override void OnDeleted()
	{
		RetireReports();
		base.OnDeleted();
	}

	// Each action opens its own panel, which needs the menu closed first (as City does for the ballot).
	private void Report()
	{
		if ( !CanReport ) return;
		ShowForm();
	}

	private void WriteStaff()
	{
		CloseMenu();
		GameManager.ComposeStaffMessage();
	}

	private static void CloseMenu()
	{
		var scene = Game.ActiveScene;
		if ( scene.IsValid() && DrnMenu.IsOpen( scene ) ) DrnMenu.Toggle();
	}
}
