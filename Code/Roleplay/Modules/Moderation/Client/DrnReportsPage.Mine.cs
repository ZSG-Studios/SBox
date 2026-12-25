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
	private IDisposable mineRequest;
	private Guid detailsRequest = Guid.Empty;

	// Reason, player and age per row id, as the host last described them.
	private readonly Dictionary<string, (string Reason, string Player, RealTimeSince Filed)> titles = new();
	private Guid titlesRequest;

	private string mineSelected;
	private string[] progress;
	private bool progressLoading;
	private RealTimeUntil progressUntil = 0;
	private bool canWithdraw;

	private TextEntry answerEntry = null;
	private string mineStatus;
	private bool mineWarning;
	private Guid mineAction = Guid.Empty;
	private bool withdrawing;
	private Guid progressRequest;
#if !SERVER
	private int progressRetries;
#endif
	private RealTimeUntil mineActionUntil = 0;

	private static DrnReportsPage mineOpen;
	private bool legacyOwnReply;

	// The receiver marks legacy progress even without a receipt ID. ReportPanel displays it outside the draft.
	internal static void ObserveOwn( Guid id, bool withdraw )
	{
		if ( mineOpen?.ReportCurrent == true ) mineOpen.legacyOwnReply = true;
	}

	private void StartMine()
	{
		mineOpen = this;
#if !SERVER
		GameManager.OwnReportProgressReply -= ProgressResult;
		GameManager.OwnReportChoicesReply -= DetailsChoices;
		GameManager.OwnReportProgressReply += ProgressResult;
		GameManager.OwnReportTitlesReply -= TitlesResult;
		GameManager.OwnReportTitlesReply += TitlesResult;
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
		mineRequest = null;
#if !SERVER
		GameManager.OwnReportProgressReply -= ProgressResult;
		GameManager.OwnReportChoicesReply -= DetailsChoices;
		GameManager.OwnReportTitlesReply -= TitlesResult;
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
		var viewer = reportViewer;
		var read = Guid.NewGuid();
		detailsRequest = read;
		bool CurrentList() => ReportCurrent && ReferenceEquals( viewer, reportViewer ) &&
			mineLoading && mineUntil > 0 && detailsRequest == read;
		void ReceiveList( IReadOnlyList<string> rows )
		{
			if ( CurrentList() ) MineList( rows );
		}
		QueueReport( "mine", () =>
		{
			if ( !CurrentList() ) return;
			var sent = true;
			switch ( filter )
			{
				case Mine.Open:
					sent = DarkRPNext.Api.ReportActions.TryRequestOwnReportChoices( page, french, ReceiveList, out mineRequest );
					break;
				case Mine.Resolved:
				case Mine.Withdrawn:
					sent = DarkRPNext.Api.ReportActions.TryRequestOwnRetainedChoices( Math.Min( page, 22 ), filter == Mine.Withdrawn, french, ReceiveList, out mineRequest );
					break;
				default:
					GameManager.RequestPendingDetailChoices( page, french, detailsRequest );
					break;
			}
			if ( !sent ) { mineLoading = false; mineError = "Couldn't ask the server."; StateHasChanged(); }
		}, dev => ReceiveList( filter switch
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
		if ( !ReportCurrent || !mineLoading || mineFilter != Mine.Details || request == Guid.Empty || request != detailsRequest ) return;
		detailsRequest = Guid.Empty;
		MineList( new[] { first, second, third } );
	}

	private void MineList( IReadOnlyList<string> reply )
	{
		detailsRequest = Guid.Empty;
		mineLoading = false;
		mineIds = reply?.Where( id => !string.IsNullOrEmpty( id ) ).ToArray() ?? Array.Empty<string>();
		if ( mineIds.Count == 0 && minePage > 1 ) { minePage--; ReadMine(); return; }
		ReadTitles();
		StateHasChanged();
	}

	// Closed rows keep no reason on the host, so only the open lists ask. No reply leaves the short id showing.
	private void ReadTitles()
	{
		titlesRequest = Guid.Empty;
#if !SERVER
		if ( mineFilter is not (Mine.Open or Mine.Details) || mineIds.Count == 0 ) return;
		var ids = string.Join( ",", mineIds );
		var token = titlesRequest = Guid.NewGuid();
		QueueReport( "mine-titles", () => { if ( titlesRequest == token ) GameManager.ReadOwnReportTitles( ids, token ); },
			dev => { if ( titlesRequest == token ) TitlesResult( token, dev.OwnTitles( ids ) ); } );
#endif
	}

	private void TitlesResult( Guid request, string rows )
	{
		if ( !ReportCurrent || request == Guid.Empty || request != titlesRequest ) return;
		titlesRequest = Guid.Empty;
		foreach ( var row in (rows ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var fields = row.Split( '\t' );
			if ( fields.Length != 4 || !long.TryParse( fields[1], out var seconds ) || fields[2].Length == 0 ) continue;
			titles[fields[0]] = (fields[2], fields[3].Length > 0 ? fields[3] : "Player who left", seconds);
		}
		StateHasChanged();
	}

	private static string ShortId( string id ) => $"#{(id ?? "")[..Math.Min( 8, (id ?? "").Length )]}";

	private string RowTitle( string id ) => id != null && titles.TryGetValue( id, out var t ) ? t.Reason : ShortId( id );

	private string RowDetail( string id ) => id != null && titles.TryGetValue( id, out var t )
		? $"{t.Player} · {Age( t.Filed )} · {ShortId( id )}" : null;

	private static string Age( float seconds ) => seconds < 60 ? "just now"
		: seconds < 3600 ? $"{(int)(seconds / 60)} min ago"
		: $"{(int)(seconds / 3600)} h ago";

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
		ClearMine();
		minePage = next;
		ReadMine();
	}

	private void ClearMine()
	{
		mineAction = Guid.Empty;
		progressRequest = Guid.Empty;
		legacyOwnReply = false;
		if ( answerEntry.IsValid() ) answerEntry.Text = "";
		mineSelected = null;
		progress = null;
		progressLoading = false;
		canWithdraw = false;
		mineStatus = null;
	}

	private void PickMine( string id )
	{
		if ( !ReportCurrent || mineLoading || !mineIds.Contains( id ) || id == mineSelected ) return;
		ClearMine();
		mineSelected = id;
		ReadProgress();
	}

	private void ReadProgress()
	{
		if ( mineSelected == null || !ReportCurrent ) return;
		canWithdraw = false;
		progress = null;
		progressLoading = true;
		progressUntil = 10f;
#if !SERVER
		progressRetries = 0;
#endif
		RequestProgress();
		StateHasChanged();
	}

	private bool CurrentProgress( Guid token, string id ) => token != Guid.Empty && token == progressRequest &&
		ReportCurrent && progressLoading && progressUntil > 0 && mineSelected == id;

	private void RequestProgress()
	{
#if !SERVER
		var id = mineSelected;
		var token = progressRequest = Guid.NewGuid();
		var french = DrnMenu.FrenchSelected();
		QueueReport( "own-progress", () =>
		{
			if ( !CurrentProgress( token, id ) ) return;
			if ( !DarkRPNext.Api.ReportActions.TryRequestOwnProgress( id, french, token ) && CurrentProgress( token, id ) )
			{
				progressRequest = Guid.Empty;
				progressLoading = false;
				SetMineStatus( "Couldn't ask the server.", true );
			}
		}, dev =>
		{
			if ( !CurrentProgress( token, id ) || !Guid.TryParseExact( id, "N", out var key ) ) return;
			var (text, withdraw) = dev.OwnProgress( id );
			ProgressResult( token, key, text, withdraw );
		} );
#endif
	}

	private void ProgressResult( Guid token, Guid id, string message, bool withdraw )
	{
		if ( id == Guid.Empty || !CurrentProgress( token, id.ToString( "N" ) ) || string.IsNullOrWhiteSpace( message ) ) return;
		progressRequest = Guid.Empty;
#if !SERVER
		if ( message.Trim() == DrnReportLink.BusyReply )
		{
			if ( ++progressRetries <= 3 ) { RequestProgress(); return; }
			progressLoading = false;
			SetMineStatus( message, true );
			return;
		}
#endif
		progressLoading = false;
		canWithdraw = withdraw;
		progress = message.Split( '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		StateHasChanged();
	}

	private bool CurrentMine( string shown ) => ReportCurrent && !composing && section == "mine" &&
		shown != null && shown == mineSelected && mineIds.Contains( shown );

	private bool CurrentAction( string id, Guid action ) =>
		ReportCurrent && mineSelected == id && mineAction == action && mineActionUntil > 0;

	private void Withdraw( string shown )
	{
		if ( !CurrentMine( shown ) || !canWithdraw || mineAction != Guid.Empty ) return;
		mineAction = Guid.NewGuid();
		mineActionUntil = 10f;
		withdrawing = true;
		SetMineStatus( "Withdrawing…", false );
#if !SERVER
		var id = mineSelected;
		var action = mineAction;
		var french = DrnMenu.FrenchSelected();
		QueueReport( "mine-action", () => { if ( CurrentAction( id, action ) ) GameManager.WithdrawOwnReport( id, french, action ); },
			dev => { if ( CurrentAction( id, action ) ) MineResult( action, dev.Withdraw( id ) ); } );
#endif
	}

	private void Answer( string shown )
	{
		if ( !CurrentMine( shown ) || mineFilter != Mine.Details || mineAction != Guid.Empty || !answerEntry.IsValid() ) return;
		var text = (answerEntry.Text ?? "").Trim();
		if ( text.Length == 0 ) return;
		if ( !PlainLine( text ) )
		{
			SetMineStatus( "Use one line of plain text, without < or >.", true );
			return;
		}
		mineAction = Guid.NewGuid();
		mineActionUntil = 10f;
		withdrawing = false;
		SetMineStatus( "Sending…", false );
#if !SERVER
		var id = mineSelected;
		var action = mineAction;
		var french = DrnMenu.FrenchSelected();
		QueueReport( "mine-action", () => { if ( CurrentAction( id, action ) ) GameManager.SendClarificationDraft( id, text, french, action ); },
			dev => { if ( CurrentAction( id, action ) ) MineResult( action, dev.Clarify( id, text ) ); } );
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
		if ( !ReportCurrent || request == Guid.Empty || request != mineAction ) return;
		mineAction = Guid.Empty;
		if ( !accepted ) { ActionDone( DrnNotifyKind.Warning, "Not done. The report may have changed." ); return; }
		if ( withdrawing ) { ClearMine(); ActionDone( DrnNotifyKind.Success, "Withdrawn." ); ReadMine(); Read(); return; }
		if ( answerEntry.IsValid() ) answerEntry.Text = "";
		ActionDone( DrnNotifyKind.Success, "Sent to staff." );
		ReadProgress();
	}

	private void TickMine()
	{
		if ( mineLoading && mineUntil <= 0 ) { mineLoading = false; mineError = "The server didn't answer."; StateHasChanged(); }
		if ( progressLoading && progressUntil <= 0 ) { progressRequest = Guid.Empty; progressLoading = false; SetMineStatus( "The server didn't answer.", true ); }
		if ( mineAction != Guid.Empty && mineActionUntil <= 0 ) { mineAction = Guid.Empty; ActionDone( DrnNotifyKind.Error, "The server didn't answer. Try again." ); }
	}

	private void SetMineStatus( string text, bool warning )
	{
		mineStatus = text;
		mineWarning = warning;
		StateHasChanged();
	}

	// A withdraw or answer has its result: clear the pending line and notify.
	private void ActionDone( DrnNotifyKind kind, string text )
	{
		SetMineStatus( null, false );
		DrnNotify.Show( kind, text, key: "reports" );
	}

	private string MineEmpty => mineFilter switch
	{
		Mine.Open => "No open reports",
		Mine.Details => "Nothing to answer",
		Mine.Resolved => "No resolved reports",
		_ => "No withdrawn reports"
	};

	private int MineHash() => HashCode.Combine( HashCode.Combine( mineFilter, minePage, string.Join( ",", mineIds ), mineLoading, mineError ),
		mineSelected, progress?.Length ?? -1, progress?.FirstOrDefault(), progressLoading, canWithdraw, HashCode.Combine( mineStatus, mineWarning, titles.Count, RowDetail( mineIds.FirstOrDefault() ) ) );
}
