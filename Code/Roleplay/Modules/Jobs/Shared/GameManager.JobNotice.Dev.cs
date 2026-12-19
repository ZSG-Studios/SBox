using DarkRPNext;

// Editor dev session for U4-03 job notices (see DrnDevSession): rp_dev_job_notice demoted|left|agenda|alert|city sends
// one sample through the same reply RPC as the host, so the HUD can show each kind. Never compiled with SERVER and
// inert unless DrnDevSession.Active.
public sealed partial class GameManager
{
#if !SERVER
	[ConCmd( "rp_dev_job_notice", Help = "Editor dev session: send a sample job notice (demoted, left, agenda, alert or city)." )]
	public static void DevJobNotice( string kind = "demoted" )
	{
		if ( !DrnDevSession.Active || Current is not { } manager || Connection.Local is not { } local ) return;
		var job = manager.DevSessionFor( local )?.JobId is { Length: > 0 } current && current != "drn.citizen" ? current : "dev.medic";
		(DrnJobNoticeKind Kind, string Title, string Text, string Job) sample = kind switch
		{
			"left" => (DrnJobNoticeKind.LeftJob, "You are now a Citizen", "You no longer work as Medic.", job),
			"agenda" => (DrnJobNoticeKind.AgendaChanged, "New agenda: Medic",
				"Keep the clinic open, answer EMS calls first and never charge a player who is down.", job),
			"alert" => (DrnJobNoticeKind.Alert, "Demotion vote on Sam failed", "Sam stays Medic: the city voted no (2 yes, 5 no).", job),
			"city" => (DrnJobNoticeKind.Alert, "City Hall", "The Mayor declared a curfew from 22:00.", ""),
			_ => (DrnJobNoticeKind.Demoted, "You were demoted to Citizen",
				"The city voted you out of your job as Medic (5 yes, 2 no): left patients waiting.", job),
		};
		using ( Rpc.FilterInclude( Connection.Local ) )
			manager.ReceiveJobNotice( local.Id, (byte)sample.Kind, sample.Title, sample.Text, sample.Job );
	}
#endif
}
