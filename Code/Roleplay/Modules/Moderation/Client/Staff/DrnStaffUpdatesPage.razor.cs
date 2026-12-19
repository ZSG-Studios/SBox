using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Staff · Private updates. Staff alerts on or off, the private updates this session received (the same ones the
/// inbox badge counts), and a short message to staff. Same host requests as the old desk and composer:
/// <c>TrySetStaffQueueAlerts</c>, <c>TrySetClaimAnswerAlerts</c>, <c>GameManager.SendStaffDraft</c>.
/// </summary>
public partial class DrnStaffUpdatesPage
{
	private const int MessageLimit = 512;

	private enum Sending { Idle, Waiting, Sent, Refused, NoReply }

	private DrnPage.Status state = DrnPage.Status.Loading;
	private string stateTitle = "Loading…", stateDetail;
	private bool started, canRead = false, canMessage = false;
	private RealTimeUntil deadline;
	private IDisposable accessRequest, alertRequest;

	// 0 unavailable, 1 off, 2 or 3 on (English or French).
	private int queueAlerts = 0, answerAlerts = 0;
	private RealTimeUntil reread;
	private bool rereadPending;

	private TextEntry draft = null;
	private Sending sending;
	private string statusText;
	private Guid request;
	private RealTimeUntil replyDeadline = 0;

	private static bool French => DrnMenu.FrenchSelected();

	internal sealed record Update( int Sequence, string From, string Text );

	private IReadOnlyList<Update> Updates()
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() ) return Array.Empty<Update>();
		var inbox = scene.GetAllComponents<StaffInbox>().FirstOrDefault( i => i.IsCurrent() );
		if ( inbox == null ) return Array.Empty<Update>();
		var now = RealTime.NowDouble;
		return inbox.Entries.Where( e => e.Expires > now ).Select( e => Split( e ) ).ToArray();
	}

	// Attributed text is "Staff · {SteamID64}\n{text}"; everything else is one line from the host.
	private static Update Split( StaffInbox.UpdateText entry )
	{
		var text = entry.Text ?? "";
		const string prefix = "Staff · ";
		if ( text.StartsWith( prefix, StringComparison.Ordinal ) && text.IndexOf( '\n' ) is var cut and > 0 )
		{
			var from = long.TryParse( text[prefix.Length..cut], out var account ) ? DrnStaffQueuePage.PlayerName( account ) : "Staff";
			return new Update( entry.Sequence, from, text[(cut + 1)..] );
		}
		return new Update( entry.Sequence, "Server", text );
	}

	private int UpdatesHash()
	{
		var scene = Game.ActiveScene;
		var inbox = scene.IsValid() ? scene.GetAllComponents<StaffInbox>().FirstOrDefault( i => i.IsCurrent() ) : null;
		var live = inbox?.Entries.Count( e => e.Expires > RealTime.NowDouble ) ?? 0;
		return HashCode.Combine( inbox?.Revision ?? -1, live );
	}

	public override void Tick()
	{
		base.Tick();
		DrnReportLink.Pump();
		if ( !started ) { started = true; Load(); }
		if ( state == DrnPage.Status.Loading && deadline <= 0 ) Fail( "No reply from the server." );
		if ( rereadPending && reread <= 0 ) { rereadPending = false; ReadAlerts(); }
		if ( sending == Sending.Waiting && replyDeadline <= 0 )
		{
			StopListening();
			sending = Sending.NoReply;
			StateHasChanged();
		}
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
		canMessage = message;
		if ( !read && !message )
		{
			state = DrnPage.Status.Empty;
			stateTitle = "Staff only";
			stateDetail = "You don't have access to staff updates.";
		}
		else
		{
			state = DrnPage.Status.Ready;
			ReadAlerts();
		}
		StateHasChanged();
	}

#if !SERVER
	// Dev session: the alert switches it reads back (1 off, 2 on).
	private static int devQueueAlerts = 2, devAnswerAlerts = 2;
#endif

	private void ReadAlerts()
	{
#if !SERVER
		alertRequest?.Dispose();
		DrnReportLink.Send( this, "alerts", () =>
		{
			DarkRPNext.Api.ReportActions.TryRequestStaffAlertSnapshot( snapshot => Alerts( snapshot.Queue, snapshot.Answers ), out alertRequest );
		}, dev => Alerts( devQueueAlerts, devAnswerAlerts ) );
#endif
	}

	private void Alerts( int queue, int answers )
	{
		queueAlerts = queue;
		answerAlerts = answers;
		StateHasChanged();
	}

	private void ToggleQueueAlerts()
	{
		if ( queueAlerts == 0 ) return;
#if !SERVER
		var on = queueAlerts == 1;
		var french = French;
		DrnReportLink.Send( this, "queue-alerts", () => DarkRPNext.Api.ReportActions.TrySetStaffQueueAlerts( on, french ),
			dev => devQueueAlerts = on ? 2 : 1 );
#endif
		queueAlerts = queueAlerts == 1 ? 2 : 1;
		reread = 1f;
		rereadPending = true;
		StateHasChanged();
	}

	private void ToggleAnswerAlerts()
	{
		if ( answerAlerts == 0 ) return;
#if !SERVER
		var on = answerAlerts == 1;
		var french = French;
		DrnReportLink.Send( this, "answer-alerts", () => DarkRPNext.Api.ReportActions.TrySetClaimAnswerAlerts( on, french ),
			dev => devAnswerAlerts = on ? 2 : 1 );
#endif
		answerAlerts = answerAlerts == 1 ? 2 : 1;
		reread = 1f;
		rereadPending = true;
		StateHasChanged();
	}

	private void Send()
	{
		if ( !canMessage || sending == Sending.Waiting || !draft.IsValid() ) return;
		var text = (draft.Text ?? "").Trim();
		if ( text.Length == 0 ) return;
		if ( text.Length > MessageLimit || !StaffText.Plain( text ) )
		{
			sending = Sending.Refused;
			statusText = "Use plain text, without < or >.";
			StateHasChanged();
			return;
		}
#if !SERVER
		StopListening();
		request = Guid.NewGuid();
		sending = Sending.Waiting;
		statusText = null;
		replyDeadline = 10f;
		var sent = request;
		var french = French;
		DrnReportLink.Send( this, "draft", () =>
		{
			GameManager.StaffDraftResult += DraftResult;
			GameManager.SendStaffDraft( text, french, sent );
		}, dev => DraftResult( sent, true ) );
#endif
		StateHasChanged();
	}

	private void DraftResult( Guid id, bool accepted )
	{
		if ( id == Guid.Empty || id != request ) return;
		StopListening();
		sending = accepted ? Sending.Sent : Sending.Refused;
		statusText = accepted ? "Sent to staff." : "Not sent. You may be sending too often.";
		if ( accepted && draft.IsValid() ) draft.Text = "";
		StateHasChanged();
	}

	private void StopListening()
	{
#if !SERVER
		GameManager.StaffDraftResult -= DraftResult;
#endif
		request = Guid.Empty;
	}

	private string Status => sending switch
	{
		Sending.Waiting => "Sending…",
		Sending.NoReply => "No reply from the server. Try again.",
		_ => statusText ?? ""
	};

	private void Fail( string detail )
	{
		Stop();
		state = DrnPage.Status.Error;
		stateTitle = "Updates unavailable";
		stateDetail = detail;
		StateHasChanged();
	}

	private void Stop()
	{
		DrnReportLink.Forget( this );
		accessRequest?.Dispose();
		alertRequest?.Dispose();
		accessRequest = alertRequest = null;
		StopListening();
	}

	public override void OnDeleted()
	{
		Stop();
		base.OnDeleted();
	}
}
