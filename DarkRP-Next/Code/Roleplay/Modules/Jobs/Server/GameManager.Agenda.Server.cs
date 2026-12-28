using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private readonly JobAgendaApprovals agendaApprovals = new();
	private bool agendaLoadAttempted;

	[ConCmd( "rp_agendas_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Review job agenda approvals against currently mounted instructions." )]
	public static void ReloadJobAgendas( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller?.IsHost != true
			|| Game.IsOnMenu || !Game.ActiveScene.IsValid() || Current?.Scene != Game.ActiveScene ) return;
		if ( Current.TryDiscoverAgendas( out var agendas ) ) Current.LoadJobAgendas( agendas );
		else Log.Warning( "Job agenda discovery unavailable. Check approved jobs and mounted agendas." );
	}

	private bool TryDiscoverAgendas( out IReadOnlyList<JobAgenda> agendas ) =>
		JobAgendaCatalog.TryDiscover( JobCatalogStartup.For( Scene )?.ActiveJobIds(), out agendas, out _ );

	private void LoadJobAgendas( IReadOnlyList<JobAgenda> agendas )
	{
		agendaLoadAttempted = true;
		if ( !agendaApprovals.TryReload( agendas.Select( item => (item.JobId, item.Instructions) ), out var error ) )
			Log.Warning( error );
		else
		{
			Log.Info( "Job agenda approvals loaded." );
			JobAgendasApproved( agendas );
		}
	}

	// U4-03 job notice (Server APIs implements it with JobNoticeAgendasLoaded). Compiles away until then.
	partial void JobAgendasApproved( IReadOnlyList<JobAgenda> agendas );

	private void ShowJobAgenda( Connection caller, bool french )
	{
		if ( Current != this || !Rp.Jobs.TryGetCurrent( caller, out var id ) ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;

		// Resource discovery and the first policy read can outlive the original role.
		var catalog = JobCatalogStartup.For( Scene );
		bool StillCurrent() => Current == this && ReferenceEquals( catalog, JobCatalogStartup.For( Scene ) )
			&& sessions.TryGetValue( caller.Id, out var current ) && ReferenceEquals( session, current )
			&& Rp.Jobs.TryGetCurrent( caller, out var jobId ) && jobId == id;

		var discovered = TryDiscoverAgendas( out var agendas );
		if ( !StillCurrent() ) return;
		if ( !discovered )
		{
			Reply( caller, french ? "Consignes indisponibles." : "Job agendas unavailable." );
			return;
		}
		if ( !agendaLoadAttempted )
		{
			LoadJobAgendas( agendas );
			if ( !StillCurrent() ) return;
		}
		var entry = agendas.FirstOrDefault( item => item.JobId == id );
		var text = entry is null ? null : agendaApprovals.GetApprovedText( id, entry.Instructions, french );
		if ( text is null )
		{
			Reply( caller, french ? "Aucune consigne approuvée pour votre métier actuel."
				: "No approved agenda for your current job." );
			return;
		}
		Reply( caller, french ? $"Consignes ({id}) — {text}" : $"Agenda ({id}): {text}" );
	}
}
