using DarkRPNext.Client;
using Sending = DarkRPNext.Client.DrnReportFormText.Sending;

// Scoreboard 9472bf5: the Reports page form's text rules (DrnReportFormText, compiled unchanged).
static class ReportFormTextChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var reasons = DrnReportFormText.Reasons;
		check( reasons.SequenceEqual( ["Random killing", "Harassment or abuse", "Cheating or exploits", "Prop or build abuse", "Other rule break"] ),
			"report form offers the five reasons in order" );
		check( DrnReportFormText.ReasonLimit == 240 && DrnReportFormText.NoteLimit == 240 - "Cheating or exploits".Length - 2,
			"report text limit is 240 and the note leaves room for the longest reason and \": \"" );

		check( DrnReportFormText.Compose( -1, "x" ) == null && DrnReportFormText.Compose( reasons.Length, "x" ) == null,
			"no reason picked means nothing to send" );
		check( DrnReportFormText.Compose( 0, null ) == "Random killing" && DrnReportFormText.Compose( 4, "   " ) == "Other rule break",
			"a blank note sends the reason alone" );
		check( DrnReportFormText.Compose( 1, "  kept yelling at me  " ) == "Harassment or abuse: kept yelling at me",
			"a note is trimmed and follows the reason after \": \"" );

		// Every reason with a full-length note fits the host's limit and passes ReportPanel's own check (real file).
		var full = new string( 'a', DrnReportFormText.NoteLimit );
		check( Enumerable.Range( 0, reasons.Length ).All( i => DrnReportFormText.Compose( i, full ).Length <= 240
				&& ReportPanel.ValidReportText( DrnReportFormText.Compose( i, full ) ) )
			&& DrnReportFormText.Compose( 2, full ).Length == 240,
			"the longest reason with a full note is exactly 240 characters, and every full report passes ReportPanel.ValidReportText" );
		check( !ReportPanel.ValidReportText( DrnReportFormText.Compose( 0, "<b>" ) ) && DrnReportFormText.InvalidText == "Use one line of plain text, without < or >.",
			"markup in a note is refused, with the plain-text hint" );

		string Status( Sending s, string reply = null, bool target = true, bool reason = true, string blocked = null ) =>
			DrnReportFormText.Status( s, reply, target, reason, blocked );
		check( Status( Sending.Idle, target: false, reason: false ) == "Pick a player." && Status( Sending.Idle, reason: false ) == "Pick a reason."
			&& Status( Sending.Idle ) == null && Status( Sending.Idle, blocked: "Wait 20 s." ) == "Wait 20 s.",
			"idle status asks for a player, then a reason, then shows only why reporting is closed (nothing when open)" );
		check( Status( Sending.Waiting, "ignored" ) == "Sending…" && Status( Sending.NoReply, "ignored" ) == "No reply from the server. Try again.",
			"waiting and no-reply lines ignore any reply text" );
		check( Status( Sending.Sent ) == "Report sent. Staff will look at it." && Status( Sending.Sent, "Report received. ID 1" ) == "Report received. ID 1"
			&& Status( Sending.Refused ) == "Not sent." && Status( Sending.Refused, "Too many reports." ) == "Too many reports.",
			"sent and refused show the host's reply when it sent one, otherwise a plain line" );

		bool Warn( Sending s, bool target = true, bool reason = true, string blocked = null ) => DrnReportFormText.Warning( s, target, reason, blocked );
		check( Warn( Sending.Refused ) && Warn( Sending.NoReply ) && Warn( Sending.Idle, blocked: "Wait." )
			&& !Warn( Sending.Idle ) && !Warn( Sending.Idle, target: false, blocked: "Wait." ) && !Warn( Sending.Idle, reason: false, blocked: "Wait." )
			&& !Warn( Sending.Waiting, blocked: "Wait." ) && !Warn( Sending.Sent ),
			"the status warns only for a refusal, no reply, or a complete pick that reporting blocks" );
	}
}
