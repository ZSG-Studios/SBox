using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// The report form's text rules, kept free of UI so tests can pin them: the reasons, the text sent to the host
/// ("Reason" or "Reason: note", at most 240 characters) and the one status line for each state.
/// </summary>
internal static class DrnReportFormText
{
	internal enum Sending { Idle, Waiting, Sent, Refused, NoReply }

	internal static readonly string[] Reasons =
	[
		"Random killing",
		"Harassment or abuse",
		"Cheating or exploits",
		"Prop or build abuse",
		"Other rule break"
	];

	/// <summary>The host accepts one plain line of up to 240 characters (ReportPanel.ValidReportText).</summary>
	internal const int ReasonLimit = 240;

	/// <summary>Room left for the note after the longest reason and ": ".</summary>
	internal static int NoteLimit => ReasonLimit - Reasons.Max( r => r.Length ) - 2;

	/// <summary>The text sent to the host, or null when no reason is picked.</summary>
	internal static string Compose( int reason, string note )
	{
		if ( reason < 0 || reason >= Reasons.Length ) return null;
		var trimmed = (note ?? "").Trim();
		return trimmed.Length == 0 ? Reasons[reason] : $"{Reasons[reason]}: {trimmed}";
	}

	internal const string InvalidText = "Use one line of plain text, without < or >.";

	/// <summary>The one status line. <paramref name="reply"/> is the host's reply text, when it sent one;
	/// <paramref name="blocked"/> is why reporting is closed right now, or null when it is open.</summary>
	internal static string Status( Sending sending, string reply, bool hasTarget, bool hasReason, string blocked ) => sending switch
	{
		Sending.Waiting => "Sending…",
		Sending.Sent => reply ?? "Report sent. Staff will look at it.",
		Sending.Refused => reply ?? "Not sent.",
		Sending.NoReply => "The server didn't answer. Try again.",
		_ => !hasTarget ? "Pick a player." : !hasReason ? "Pick a reason." : blocked
	};

	internal static bool Warning( Sending sending, bool hasTarget, bool hasReason, string blocked ) =>
		sending is Sending.Refused or Sending.NoReply || (sending == Sending.Idle && hasTarget && hasReason && blocked != null);
}
