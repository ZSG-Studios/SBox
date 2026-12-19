#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Job notices from the host (GameManager.JobNoticeReply, Server APIs ed15d092, U4-03). Demoted, LeftJob and
// AgendaChanged go to the notice stack ("Title: text"); an Alert is the timed banner in the top column (DrnJobAlert).
// Demoted and LeftJob are danger notices (red tint), AgendaChanged an accent one (DrnNotices' tints).
internal sealed partial class DrnHudMount
{
	private static bool jobNoticesHeard;
	private static bool doorRefusalsHeard;
	internal const float DoorRefusalSeconds = 3;
	internal const float JobNoticeSeconds = 8, AgendaNoticeSeconds = 12;

	// A door the player can't open (Server APIs 4eabd7f6, P-07): a short warning notice with the host's reason, e.g.
	// "Police only." The host sends at most one every 1.5 s.
	private static void ShowDoorRefusal( DrnDoorRefusal reason, string text )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return;
		var icon = reason switch
		{
			DrnDoorRefusal.JobOnly => "badge",
			DrnDoorRefusal.Lockdown => "campaign",
			_ => "lock",
		};
		Notices.AddNotice( icon, new Color( 1f, 0.85f, 0.2f ), text.Trim(), DoorRefusalSeconds );
	}

	internal static string JobNoticeLine( DrnJobNotice n )
	{
		var title = n.Title?.Trim() ?? "";
		var text = n.Text?.Trim().ReplaceLineEndings( " " ) ?? "";
		if ( title.Length == 0 ) return text;
		return text.Length == 0 ? title : $"{title}: {text}";
	}

	private static void ShowJobNotice( DrnJobNotice n )
	{
		if ( n.Kind == DrnJobNoticeKind.Alert ) { DrnJobAlert.Show( n ); return; }
		var line = JobNoticeLine( n );
		if ( string.IsNullOrWhiteSpace( line ) ) return;
		switch ( n.Kind )
		{
			case DrnJobNoticeKind.Demoted:
				Notices.AddNotice( "gavel", new Color( 1f, 0.2f, 0.2f ), line, JobNoticeSeconds );
				break;
			case DrnJobNoticeKind.LeftJob:
				Notices.AddNotice( "work_off", new Color( 1f, 0.2f, 0.2f ), line, JobNoticeSeconds );
				break;
			default:
				var accent = Color.TryParse( DrnTheme.Current?.Accent, out var c ) ? c : Color.White;
				Notices.AddNotice( "assignment", accent, line, AgendaNoticeSeconds );
				break;
		}
	}

	// Once per load; removing first keeps a hotload from adding the handler twice.
	private static void HearJobNotices()
	{
		if ( jobNoticesHeard ) return;
		jobNoticesHeard = true;
		GameManager.JobNoticeReply -= ShowJobNotice;
		GameManager.JobNoticeReply += ShowJobNotice;
		if ( doorRefusalsHeard ) return;
		doorRefusalsHeard = true;
		GameManager.DoorRefusalReply -= ShowDoorRefusal;
		GameManager.DoorRefusalReply += ShowDoorRefusal;
	}
}
#endif
