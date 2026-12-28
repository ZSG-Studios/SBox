#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Job notices from the host (GameManager.JobNoticeReply, Server APIs ed15d092, U4-03). Demoted, LeftJob and
// AgendaChanged and Alert go to the notification stack ("Title: text").
// Demoted and LeftJob are errors, Alert a warning, AgendaChanged information.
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
		DrnNotify.Show( DrnNotifyKind.Warning, DoorRefusalLine( reason, text.Trim() ), key: "door", icon: icon, seconds: DoorRefusalSeconds );
	}

	private static string DoorRefusalLine( DrnDoorRefusal reason, string text )
	{
		if ( Game.Language?.SelectedCode?.StartsWith( "fr", System.StringComparison.OrdinalIgnoreCase ) != true ) return text;
		if ( text == GameManager.DoorRefusalDefault( reason ) )
			return reason switch
			{
				DrnDoorRefusal.Locked => "Cette porte est verrouillée.",
				DrnDoorRefusal.Lockdown => "Confinement en cours. Accès réservé à la police et au maire.",
				DrnDoorRefusal.Sealed => "Cette porte est condamnée.",
				DrnDoorRefusal.JobOnly => "Accès réservé au personnel.",
				_ => text,
			};

		if ( reason != DrnDoorRefusal.JobOnly ) return text;
		if ( text == "Listed jobs only." ) return "Accès réservé aux métiers indiqués.";
		// Keep configured job labels. Only the host's list separator and suffix are English.
		const string suffix = " only.";
		if ( text.Length <= suffix.Length || !text.EndsWith( suffix, System.StringComparison.Ordinal ) ) return text;
		var jobs = text[..^suffix.Length].Replace( " or ", " ou " );
		return $"Accès réservé ({jobs}).";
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
		var line = JobNoticeLine( n );
		if ( string.IsNullOrWhiteSpace( line ) ) return;
		switch ( n.Kind )
		{
			case DrnJobNoticeKind.Demoted:
				DrnNotify.Show( DrnNotifyKind.Error, line, icon: "gavel", seconds: JobNoticeSeconds );
				break;
			case DrnJobNoticeKind.LeftJob:
				DrnNotify.Show( DrnNotifyKind.Error, line, icon: "work_off", seconds: JobNoticeSeconds );
				break;
			case DrnJobNoticeKind.Alert:
				DrnNotify.Show( DrnNotifyKind.Warning, line, key: "job-alert", icon: "notification_important", seconds: AgendaNoticeSeconds );
				break;
			default:
				DrnNotify.Show( DrnNotifyKind.Info, line, icon: "assignment", seconds: AgendaNoticeSeconds );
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
