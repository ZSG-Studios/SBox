using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

using Sending = DarkRPNext.Client.DrnReportFormText.Sending;

namespace DarkRPNext.Client;

/// <summary>
/// The report form, shown in the Reports page body: pick a player, pick a reason, add a short note, send.
/// It sends through the existing <c>GameManager.SendReportDraft</c> request and listens for
/// <c>GameManager.ReportDraftResult</c> plus the host's reply text; the host validates the target, the
/// text, the limits and the wait. One status line shows where it stands.
/// </summary>
public partial class DrnReportsPage
{
	internal static string[] Reasons => DrnReportFormText.Reasons;
	private const int ReasonLimit = DrnReportFormText.ReasonLimit;
	private static int NoteLimit => DrnReportFormText.NoteLimit;

	private bool composing;
	private long targetAccount;
	private string targetName;
	private int reasonIndex = -1;
	private string playerQuery = "";
	private TextEntry noteEntry = null;
	private Sending sending;
	private string statusText;
	private Guid request;
	private RealTimeUntil replyDeadline = 0;

	private static bool formRequested;
	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void ForgetScene()
	{
		openForm = mineOpen = null;
		caseViewer = formViewer = null;
	}

	private static DrnReportsPage openForm;

	/// <summary>Opens the M menu on Reports with the form showing (rp_report and every other report opener).</summary>
	internal static bool OpenForm()
	{
		requestedName = null;
		requestedAccount = 0;
		return RequestForm();
	}

	private static bool RequestForm()
	{
		formViewer = Viewer();
		formRequested = true;
		if ( DrnMenu.ShowPage( "reports" ) ) return true;
		formRequested = false;
		formViewer = null;
		return false;
	}

	private static long requestedAccount;
	private static string requestedName;

	/// <summary>Opens the M menu on Reports with the form showing and this player already chosen (the roster's Report player).</summary>
	internal static bool OpenForm( long account, string name )
	{
		requestedAccount = account;
		requestedName = name;
		if ( RequestForm() ) return true;
		requestedAccount = 0;
		requestedName = null;
		return false;
	}

	/// <summary>The host's reply to a report this form is waiting on. True when the form took it.</summary>
	internal static bool TakeReply( string message )
	{
		if ( mineOpen?.legacyOwnReply == true ) { mineOpen.legacyOwnReply = false; return false; }
		var form = openForm;
		if ( form == null || !form.ReportCurrent || !form.composing || string.IsNullOrWhiteSpace( message ) ) return false;
		// Only the one reply that answers this send: while waiting, or the first one right after the result.
		if ( !(form.sending == Sending.Waiting || (form.sending is Sending.Sent or Sending.Refused && form.statusText == null)) ) return false;
		form.statusText = message.Trim();
		if ( form.sending == Sending.Waiting && !message.StartsWith( "Report received", StringComparison.Ordinal )
			&& !message.StartsWith( "Signalement reçu", StringComparison.Ordinal ) )
			form.sending = Sending.Refused;
		form.StateHasChanged();
		return true;
	}

	private IEnumerable<DrnRosterModel.Row> Targets()
	{
		var term = (playerQuery ?? "").Trim();
		return DrnRosterModel.Snapshot()
			.Where( r => !r.Self && r.Account > 0 )
			.Where( r => term.Length == 0 || r.Name.Contains( term, StringComparison.OrdinalIgnoreCase )
				|| r.Account.ToString().EndsWith( term, StringComparison.Ordinal ) )
			.OrderBy( r => r.Name, StringComparer.OrdinalIgnoreCase ).ThenBy( r => r.Account );
	}

	private string ReportText() => DrnReportFormText.Compose( reasonIndex, noteEntry.IsValid() ? noteEntry.Text : null );

	private bool CanSend => composing && sending != Sending.Waiting && targetAccount > 0 && reasonIndex >= 0 && CanReport;

	private string Blocked => CanReport ? null : ReportNote;

	private string FormStatus => DrnReportFormText.Status( sending, statusText, targetAccount > 0, reasonIndex >= 0, Blocked );

	private bool StatusIsWarning => DrnReportFormText.Warning( sending, targetAccount > 0, reasonIndex >= 0, Blocked );

	private void ShowForm()
	{
		composing = true;
		sending = Sending.Idle;
		statusText = null;
		openForm = this;
		StateHasChanged();
	}

	private void HideForm()
	{
		var sent = sending == Sending.Sent;
		StopListening();
		composing = false;
		targetAccount = 0;
		targetName = null;
		reasonIndex = -1;
		playerQuery = "";
		sending = Sending.Idle;
		statusText = null;
		if ( ReferenceEquals( openForm, this ) ) openForm = null;
		// Your counts and room changed after a sent report; read them again.
		if ( sent ) { Read(); return; }
		StateHasChanged();
	}

	private void PickTarget( DrnRosterModel.Row row )
	{
		if ( sending == Sending.Waiting ) return;
		targetAccount = row.Account;
		targetName = row.Name;
		if ( sending != Sending.Idle ) { sending = Sending.Idle; statusText = null; }
		StateHasChanged();
	}

	private void PickReason( int index )
	{
		if ( sending == Sending.Waiting ) return;
		reasonIndex = index;
		if ( sending != Sending.Idle ) { sending = Sending.Idle; statusText = null; }
		StateHasChanged();
	}

	private void Send()
	{
		if ( !CanSend ) return;
		var text = ReportText();
		if ( text == null || !PlainLine( text ) )
		{
			sending = Sending.Refused;
			statusText = DrnReportFormText.InvalidText;
			StateHasChanged();
			return;
		}
#if !SERVER
		StopListening();
		request = Guid.NewGuid();
		sending = Sending.Waiting;
		statusText = null;
		replyDeadline = 10f;
		openForm = this;
		var sent = request;
		var target = targetAccount.ToString();
		var french = DrnMenu.FrenchSelected();
		bool CurrentDraft() => composing && request == sent && sending == Sending.Waiting && replyDeadline > 0;
		QueueReport( "draft", () =>
		{
			if ( !CurrentDraft() ) return;
			GameManager.ReportDraftResult += DraftResult;
			GameManager.SendReportDraft( target, text, french, sent );
		}, dev =>
		{
			if ( !CurrentDraft() ) return;
			var (accepted, message) = dev.Submit( target, text );
			DraftResult( sent, accepted );
			DrnReportLink.Deliver( Guid.Empty, message );
		} );
#endif
		StateHasChanged();
	}

	private void DraftResult( Guid id, bool accepted )
	{
		if ( !ReportCurrent || id == Guid.Empty || id != request ) return;
		StopListening();
		if ( sending == Sending.Waiting )
		{
			sending = accepted ? Sending.Sent : Sending.Refused;
			if ( accepted && noteEntry.IsValid() ) noteEntry.Text = "";
		}
		StateHasChanged();
	}

	private void StopListening()
	{
#if !SERVER
		GameManager.ReportDraftResult -= DraftResult;
#endif
		request = Guid.Empty;
	}

	private void TickForm()
	{
		if ( formRequested )
		{
			formRequested = false;
			var current = formViewer?.Current == true;
			formViewer = null;
			if ( !current )
			{
				requestedAccount = 0;
				requestedName = null;
				return;
			}
			section = "mine";
			ShowForm();
			if ( requestedAccount > 0 )
			{
				targetAccount = requestedAccount;
				targetName = requestedName;
			}
			requestedAccount = 0;
			requestedName = null;
		}
		if ( sending == Sending.Waiting && replyDeadline <= 0 )
		{
			StopListening();
			sending = Sending.NoReply;
			StateHasChanged();
		}
	}
}
