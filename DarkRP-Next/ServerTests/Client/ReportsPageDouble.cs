namespace DarkRPNext.Client;

// Stand-in for Scoreboard's DrnReportsPage form entry points (b2f3168). The form itself is a Razor page this suite
// doesn't compile; ReportPanel only hands it new drafts (OpenForm) and offers it host replies first (TakeReply).
public partial class DrnReportsPage
{
	// The real page opens the M menu on Reports for a waiting reply card.
	internal static int RepliesShown;
	internal static bool ShowReply() { RepliesShown++; return true; }
	internal static int FormOpens;
	internal static bool FormTakesReplies;
	internal static readonly System.Collections.Generic.List<string> RepliesOffered = new();

	internal static bool OpenForm()
	{
		FormOpens++;
		return true;
	}

	// cbca188: ReportDesk tells My reports about an own report it saw (id, can withdraw).
	internal static readonly System.Collections.Generic.List<(System.Guid Id, bool Withdraw)> OwnSeen = new();
	internal static void ObserveOwn( System.Guid id, bool withdraw ) => OwnSeen.Add( (id, withdraw) );

	// ReportPanel hands a report-detail link to the Reports page (OpenCase, by 32-hex ID).
	internal static readonly System.Collections.Generic.List<string> CasesOpened = new();
	internal static bool OpenCase( string id ) { CasesOpened.Add( id ); return true; }

	internal static bool TakeReply( string message )
	{
		RepliesOffered.Add( message );
		return FormTakesReplies;
	}
}
