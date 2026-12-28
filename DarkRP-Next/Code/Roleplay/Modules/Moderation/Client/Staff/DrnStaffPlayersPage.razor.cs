using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;
using Sandbox.Platform;
using Row = DarkRPNext.Client.DrnRosterModel.Row;

namespace DarkRPNext.Client;

/// <summary>
/// Staff · Player actions. Everyone online beside the chosen player and what staff can do to them, plus the
/// recent report activity (claims, releases, resolutions, withdrawals) that opens a case in the queue.
/// Warn, mute, kick and ban go through Staff Admin's sanctions dialog, like the roster; the host checks rank and audits.
/// </summary>
public partial class DrnStaffPlayersPage
{
	private string query = "";
	private Guid chosen;

	private DrnPage.Status state = DrnPage.Status.Loading;
	private string stateTitle = "Loading…", stateDetail;
	private bool started, canRead = false, canResolve = false;
	private RealTimeUntil deadline;
	private IDisposable accessRequest, historyRequest;

	private string historyFilter = "all";
	private int historyPage = 1;
	private IReadOnlyList<string> historyIds = Array.Empty<string>();
	private bool historyLoading;
	private RealTimeUntil historyUntil = 0;
	private string historyError;

	private static bool French => DrnMenu.FrenchSelected();

	private IEnumerable<Row> Players()
	{
		var term = (query ?? "").Trim();
		return DrnRosterModel.Snapshot()
			.Where( r => term.Length == 0 || r.Name.Contains( term, StringComparison.OrdinalIgnoreCase )
				|| r.Account.ToString().EndsWith( term, StringComparison.Ordinal ) )
			.OrderBy( r => r.Name, StringComparer.OrdinalIgnoreCase ).ThenBy( r => r.Account );
	}

	private Row Chosen => chosen == Guid.Empty ? null : DrnRosterModel.Snapshot().FirstOrDefault( r => r.Id == chosen );

	private static Connection Live( Row row ) =>
		row == null ? null : Connection.All.FirstOrDefault( c => c.Id == row.Id && DrnRosterModel.Live( c ) );

	public override void Tick()
	{
		base.Tick();
		DrnReportLink.Pump();
		if ( !started ) { started = true; Load(); }
		if ( state == DrnPage.Status.Loading && deadline <= 0 ) Fail( "The server didn't answer." );
		if ( historyLoading && historyUntil <= 0 ) { historyLoading = false; historyError = "The server didn't answer."; StateHasChanged(); }
	}

	private void Load()
	{
		Stop();
		state = DrnPage.Status.Loading;
		stateTitle = "Loading…";
		stateDetail = null;
		deadline = 8f;
#if !SERVER
		if ( DrnReportsPage.ListenHostOnly ) { Fail( DrnReportsPage.ListenHostDetail ); return; }
		DrnReportLink.Send( this, "access", () =>
		{
			if ( !DarkRPNext.Api.ReportActions.TryRequestStaffAccessSnapshot( Access, out accessRequest ) ) Fail( "Not connected to a server." );
		}, dev => Access( true, true, true, true ) );
#else
		Fail( "Not connected to a server." );
#endif
	}

	private void Access( bool read, bool resolve, bool message, bool audit )
	{
		canRead = read;
		canResolve = resolve;
		state = read || DrnRosterModel.ViewerIsStaff ? DrnPage.Status.Ready : DrnPage.Status.Empty;
		stateTitle = "Staff only";
		stateDetail = "You don't have access to player actions.";
		if ( canRead && canResolve ) ReadHistory();
		StateHasChanged();
	}

	private void History( IReadOnlyList<string> reply )
	{
		historyLoading = false;
		historyIds = reply?.Where( id => !string.IsNullOrEmpty( id ) ).ToArray() ?? Array.Empty<string>();
		if ( historyIds.Count == 0 && historyPage > 1 ) { historyPage--; ReadHistory(); return; }
		StateHasChanged();
	}

	private void ReadHistory()
	{
		historyRequest?.Dispose();
		historyRequest = null;
		historyLoading = true;
		historyError = null;
		historyUntil = 10f;
		historyIds = Array.Empty<string>();
#if !SERVER
		var page = historyPage;
		var filter = historyFilter;
		var french = French;
		DrnReportLink.Send( this, "history", () =>
		{
			if ( !DarkRPNext.Api.ReportActions.TryRequestHistoryChoices( page, filter, french, History, out historyRequest ) )
			{
				historyLoading = false;
				historyError = "Couldn't ask the server.";
				StateHasChanged();
			}
		}, dev => History( dev.History( page ) ) );
#else
		historyLoading = false;
		historyError = "Not connected to a server.";
#endif
		StateHasChanged();
	}

	private void SetHistoryFilter( string id )
	{
		if ( id == historyFilter ) return;
		historyFilter = id;
		historyPage = 1;
		ReadHistory();
	}

	private void HistoryPage( int delta )
	{
		var next = Math.Clamp( historyPage + delta, 1, 16 );
		if ( next == historyPage ) return;
		historyPage = next;
		ReadHistory();
	}

	private void Pick( Row row )
	{
		chosen = row.Id;
		StateHasChanged();
	}

	private void Profile( Row row ) => Live( row )?.FriendInfo.OpenInOverlay();

	private void CopyId( Row row )
	{
		if ( Live( row ) is not { } c ) return;
		Clipboard.SetText( c.SteamId.ToString() );
		DarkRPNext.Client.DrnNotify.Show( DarkRPNext.Client.DrnNotifyKind.Success, $"Copied {row.Name}'s Steam ID", key: "copy-id", icon: "content_copy", seconds: 4 );
	}

	private void Report( Row row )
	{
		if ( row.Self || row.Account <= 0 ) return;
		ReportRequested?.Invoke( row.Account, row.Name );
	}

	// Staff sanctions (Staff Admin 318f294): reason and length in its dialog; the host checks rank and capability and audits.
	private static bool CanSanction( DrnSanctionKind kind ) => DrnStaffSanctions.Can( kind );

	private void Sanction( Row row, DrnSanctionKind kind )
	{
		if ( row.Self || !CanSanction( kind ) ) return;
		var target = Live( row ) is { } c ? c.Id.ToString() : row.Account > 0 ? row.Account.ToString( System.Globalization.CultureInfo.InvariantCulture ) : null;
		if ( target is null ) return;
		DrnStaffSanctions.Open( this, target, row.Name, kind, ( ok, message ) =>
		{
			if ( !ok ) return;
			if ( !string.IsNullOrWhiteSpace( message ) ) DarkRPNext.Client.DrnNotify.Show( DarkRPNext.Client.DrnNotifyKind.Info, message.Trim(), icon: "gavel", seconds: 5 );
			if ( kind is DrnSanctionKind.Kick or DrnSanctionKind.Ban ) chosen = Guid.Empty;
			StateHasChanged();
		} );
	}

	private void Fail( string detail )
	{
		Stop();
		state = DrnPage.Status.Error;
		stateTitle = "Player actions unavailable";
		stateDetail = detail;
		StateHasChanged();
	}

	private void Stop()
	{
		DrnReportLink.Forget( this );
		accessRequest?.Dispose();
		historyRequest?.Dispose();
		accessRequest = historyRequest = null;
	}

	public override void OnDeleted()
	{
		Stop();
		base.OnDeleted();
	}

	private static string Short( string id ) => DrnStaffCaseText.Short( id );
}
