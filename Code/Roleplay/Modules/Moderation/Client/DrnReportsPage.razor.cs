using System;
using Sandbox;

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
	private bool staff = false;
	private string section = "mine";
	private string focusCase;
	private IDisposable staffRequest = null;

	private bool CanReport => enabled && slots > 0 && wait <= 0;

	private string ReportNote => !enabled ? "Reporting is off on this server."
		: wait > 0 ? $"Next report in {DrnFormat.Duration( wait )}."
		: slots <= 0 ? "You have no reports left right now."
		: "Only staff see it.";

	public override void Tick()
	{
		base.Tick();
		DrnReportLink.Pump();
		if ( !started ) { started = true; Read(); CheckStaff(); StartMine(); }
		TickMine();
		if ( caseRequest != null ) { var id = caseRequest; caseRequest = null; ShowCase( id ); }
		TickForm();
		if ( state == DrnPage.Status.Loading && deadline <= 0 ) Fail( "No reply from the server." );
	}

	private void Read()
	{
		Cancel();
		answers = 0;
		state = DrnPage.Status.Loading;
		stateTitle = "Loading reports…";
		stateDetail = null;
		deadline = 6f;
#if !SERVER
		if ( ListenHostOnly ) { Fail( ListenHostDetail ); return; }
		var french = DrnMenu.FrenchSelected();
		// One at a time: the host drops a second report request inside 0.25 s (DrnReportLink).
		DrnReportLink.Send( this, "counts", () =>
		{
			if ( !DarkRPNext.Api.ReportActions.TryRequestOwnReportCounts( Counts, out countsRequest ) ) Fail( "Not connected to a server." );
		}, dev => { var c = dev.OwnCounts(); Counts( c.Waiting, c.WithStaff ); } );
		DrnReportLink.Send( this, "room", () =>
		{
			if ( !DarkRPNext.Api.ReportActions.TryRequestOwnReportRoom( french, Room, out roomRequest ) ) Fail( "Not connected to a server." );
		}, dev => { var r = dev.OwnRoom(); Room( r.Enabled, r.Slots, r.Wait ); } );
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

	private static string caseRequest;

	/// <summary>Opens the M menu on Reports with this case chosen in the Reports queue (staff; the queue checks access).</summary>
	internal static bool OpenCase( string id )
	{
		if ( string.IsNullOrEmpty( id ) ) return false;
		caseRequest = id;
		if ( DrnMenu.ShowPage( "reports" ) ) return true;
		caseRequest = null;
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
		DrnReportLink.Send( this, "access", () =>
		{
			DarkRPNext.Api.ReportActions.TryRequestStaffAccessSnapshot( Access, out staffRequest );
		}, dev => Access( true, true, true, true ) );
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
		countsRequest?.Dispose();
		roomRequest?.Dispose();
		countsRequest = roomRequest = null;
	}

	public override void OnDeleted()
	{
		Cancel();
		StopMine();
		staffRequest?.Dispose();
		StopListening();
		if ( ReferenceEquals( openForm, this ) ) openForm = null;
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
