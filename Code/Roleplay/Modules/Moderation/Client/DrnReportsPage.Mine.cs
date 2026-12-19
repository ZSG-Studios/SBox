using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Your own reports on the Reports page: Open, Needs details, Resolved and Withdrawn (three a page, as the
/// host sends them) beside the chosen report's progress, with Withdraw and, when staff asked, an answer box.
/// Same host requests as the old desk: own report choices, <c>TryRequestOwnProgress</c>,
/// <c>GameManager.WithdrawOwnReport</c> and <c>GameManager.SendClarificationDraft</c>.
/// </summary>
public partial class DrnReportsPage
{
	internal enum Mine { Open, Details, Resolved, Withdrawn }

	private Mine mineFilter = Mine.Open;
	private int minePage = 1;
	private IReadOnlyList<string> mineIds = Array.Empty<string>();
	private bool mineLoading;
	private RealTimeUntil mineUntil = 0;
	private string mineError;
	private IDisposable mineRequest, mineReplies;
	private Guid detailsRequest = Guid.Empty;

	private string mineSelected;
	private string[] progress;
	private bool progressLoading;
	private RealTimeUntil progressUntil = 0;
	private bool canWithdraw;

	private TextEntry answerEntry = null;
	private string mineStatus;
	private bool mineWarning;
	private Guid mineAction = Guid.Empty;
	private RealTimeUntil mineActionUntil = 0;

	private static DrnReportsPage mineOpen;

	/// <summary>The host's withdraw eligibility for one of your reports (from its progress reply).</summary>
	internal static void ObserveOwn( Guid id, bool withdraw )
	{
		var page = mineOpen;
		if ( page == null || !page.IsValid || page.IsDeleting || page.mineSelected != id.ToString( "N" ) ) return;
		page.canWithdraw = withdraw;
		page.StateHasChanged();
	}

	private void StartMine()
	{
		mineOpen = this;
		mineReplies ??= DrnStaffReplies.Listen( TakeMineReply );
#if !SERVER
		GameManager.OwnReportChoicesReply -= DetailsChoices;
		GameManager.OwnReportChoicesReply += DetailsChoices;
		GameManager.ReportWithdrawalResult -= MineResult;
		GameManager.ReportWithdrawalResult += MineResult;
		GameManager.ClarificationDraftResult -= MineResult;
		GameManager.ClarificationDraftResult += MineResult;
#endif
		ReadMine();
	}

	private void StopMine()
	{
		mineRequest?.Dispose();
		mineReplies?.Dispose();
		mineRequest = mineReplies = null;
#if !SERVER
		GameManager.OwnReportChoicesReply -= DetailsChoices;
		GameManager.ReportWithdrawalResult -= MineResult;
		GameManager.ClarificationDraftResult -= MineResult;
#endif
		if ( ReferenceEquals( mineOpen, this ) ) mineOpen = null;
	}

	private void ReadMine()
	{
		mineRequest?.Dispose();
		mineRequest = null;
		detailsRequest = Guid.Empty;
		mineLoading = true;
		mineError = null;
		mineUntil = 10f;
		mineIds = Array.Empty<string>();
#if !SERVER
		if ( ListenHostOnly ) { mineLoading = false; mineError = ListenHostDetail; StateHasChanged(); return; }
		var french = DrnMenu.FrenchSelected();
		var filter = mineFilter;
		var page = minePage;
		DrnReportLink.Send( this, "mine", () =>
		{
			var sent = true;
			switch ( filter )
			{
				case Mine.Open:
					sent = DarkRPNext.Api.ReportActions.TryRequestOwnReportChoices( page, french, MineList, out mineRequest );
					break;
				case Mine.Resolved:
				case Mine.Withdrawn:
					sent = DarkRPNext.Api.ReportActions.TryRequestOwnRetainedChoices( Math.Min( page, 22 ), filter == Mine.Withdrawn, french, MineList, out mineRequest );
					break;
				default:
					detailsRequest = Guid.NewGuid();
					GameManager.RequestPendingDetailChoices( page, french, detailsRequest );
					break;
			}
			if ( !sent ) { mineLoading = false; mineError = "Couldn't ask the server."; StateHasChanged(); }
		}, dev => MineList( filter switch
		{
			Mine.Open => dev.OwnChoices( page ),
			Mine.Details => dev.OwnDetails( page ),
			_ => dev.OwnRetained( page, filter == Mine.Withdrawn )
		} ) );
#else
		mineLoading = false;
		mineError = "Not connected to a server.";
#endif
		StateHasChanged();
	}

	private void DetailsChoices( Guid request, string first, string second, string third )
	{
		if ( request == Guid.Empty || request != detailsRequest ) return;
		detailsRequest = Guid.Empty;
		MineList( new[] { first, second, third } );
	}

	private void MineList( IReadOnlyList<string> reply )
	{
		mineLoading = false;
		mineIds = reply?.Where( id => !string.IsNullOrEmpty( id ) ).ToArray() ?? Array.Empty<string>();
		if ( mineIds.Count == 0 && minePage > 1 ) { minePage--; ReadMine(); return; }
		StateHasChanged();
	}

	private void SetMineFilter( string id )
	{
		if ( !Enum.TryParse<Mine>( id, out var next ) || next == mineFilter ) return;
		mineFilter = next;
		minePage = 1;
		ClearMine();
		ReadMine();
	}

	private void MinePage( int delta )
	{
		var next = Math.Clamp( minePage + delta, 1, mineFilter is Mine.Resolved or Mine.Withdrawn ? 22 : 342 );
		if ( next == minePage ) return;
		minePage = next;
		ReadMine();
	}

	private void ClearMine()
	{
		mineSelected = null;
		progress = null;
		progressLoading = false;
		canWithdraw = false;
		mineStatus = null;
	}

	private void PickMine( string id )
	{
		if ( id == mineSelected ) return;
		ClearMine();
		mineSelected = id;
		ReadProgress();
	}

	private void ReadProgress()
	{
		if ( mineSelected == null ) return;
		progressLoading = true;
		progressUntil = 10f;
#if !SERVER
		var id = mineSelected;
		var french = DrnMenu.FrenchSelected();
		DrnReportLink.Send( this, "progress", () =>
		{
			if ( !DarkRPNext.Api.ReportActions.TryRequestOwnProgress( id, french ) )
			{
				progressLoading = false;
				SetMineStatus( "Couldn't ask the server.", true );
			}
		}, dev =>
		{
			var (text, withdraw) = dev.OwnProgress( id );
			if ( Guid.TryParseExact( id, "N", out var key ) ) ObserveOwn( key, withdraw );
			DrnReportLink.Deliver( Guid.Empty, text );
		} );
#endif
		StateHasChanged();
	}

	// The progress reply carries no report ID in its text route; it is the next reply while one is pending.
	private bool TakeMineReply( Guid reportId, string message )
	{
		if ( !IsValid || IsDeleting || reportId != Guid.Empty ) return false;
		if ( progressLoading && progressUntil > 0 )
		{
			progressLoading = false;
			progress = message.Split( '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
			StateHasChanged();
			return true;
		}
		if ( mineAction != Guid.Empty && mineActionUntil > 0 )
		{
			SetMineStatus( message.Trim(), false );
			return true;
		}
		return false;
	}

	private void Withdraw()
	{
		if ( mineSelected == null || !canWithdraw || mineAction != Guid.Empty ) return;
		mineAction = Guid.NewGuid();
		mineActionUntil = 10f;
		SetMineStatus( "Withdrawing…", false );
#if !SERVER
		var id = mineSelected;
		var action = mineAction;
		var french = DrnMenu.FrenchSelected();
		DrnReportLink.Send( this, "mine-action", () => GameManager.WithdrawOwnReport( id, french, action ),
			dev => MineResult( action, dev.Withdraw( id ) ) );
#endif
	}

	private void Answer()
	{
		if ( mineSelected == null || mineAction != Guid.Empty || !answerEntry.IsValid() ) return;
		var text = (answerEntry.Text ?? "").Trim();
		if ( text.Length == 0 ) return;
		if ( !PlainLine( text ) )
		{
			SetMineStatus( "Use one line of plain text, without < or >.", true );
			return;
		}
		mineAction = Guid.NewGuid();
		mineActionUntil = 10f;
		SetMineStatus( "Sending…", false );
#if !SERVER
		var id = mineSelected;
		var action = mineAction;
		var french = DrnMenu.FrenchSelected();
		DrnReportLink.Send( this, "mine-action", () => GameManager.SendClarificationDraft( id, text, french, action ),
			dev => MineResult( action, dev.Clarify( id, text ) ) );
#endif
	}

	// The same one-line rule the host applies to report text.
#if !SERVER
	private static bool PlainLine( string text ) => ReportPanel.ValidReportText( text );
#else
	private static bool PlainLine( string text ) => !string.IsNullOrWhiteSpace( text );
#endif

	private void MineResult( Guid request, bool accepted )
	{
		if ( request == Guid.Empty || request != mineAction ) return;
		var withdrawing = mineStatus == "Withdrawing…";
		mineAction = Guid.Empty;
		if ( !accepted ) { SetMineStatus( "Not done. The report may have changed.", true ); return; }
		if ( withdrawing ) { ClearMine(); SetMineStatus( "Withdrawn.", false ); ReadMine(); Read(); return; }
		if ( answerEntry.IsValid() ) answerEntry.Text = "";
		SetMineStatus( "Sent to staff.", false );
		ReadProgress();
	}

	private void TickMine()
	{
		if ( mineLoading && mineUntil <= 0 ) { mineLoading = false; mineError = "No reply from the server."; StateHasChanged(); }
		if ( progressLoading && progressUntil <= 0 ) { progressLoading = false; SetMineStatus( "No reply from the server.", true ); }
		if ( mineAction != Guid.Empty && mineActionUntil <= 0 ) { mineAction = Guid.Empty; SetMineStatus( "No reply from the server. Try again.", true ); }
	}

	private void SetMineStatus( string text, bool warning )
	{
		mineStatus = text;
		mineWarning = warning;
		StateHasChanged();
	}

	private string MineEmpty => mineFilter switch
	{
		Mine.Open => "No open reports",
		Mine.Details => "Nothing to answer",
		Mine.Resolved => "No resolved reports",
		_ => "No withdrawn reports"
	};

	private int MineHash() => HashCode.Combine( HashCode.Combine( mineFilter, minePage, string.Join( ",", mineIds ), mineLoading, mineError ),
		mineSelected, progress?.Length ?? -1, progress?.FirstOrDefault(), progressLoading, canWithdraw, mineStatus, mineWarning );
}
