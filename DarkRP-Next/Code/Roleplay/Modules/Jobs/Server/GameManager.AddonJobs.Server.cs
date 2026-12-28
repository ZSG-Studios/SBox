using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private bool admitting;
	private bool cityDutyAdmission;
	private double nextJobCheck;

	// Optional roles are session labels over Citizen. They never inherit Courier payouts.
	private void ReconcileJobs()
	{
		if ( admitting || sessions.Count == 0 ) return;
		var now = RealTime.NowDouble;
		if ( !ObserveWatchTime( now ) )
		{
			nextJobCheck = 0;
			return;
		}
		// A watch query may have observed a clock reset before this tick.
		if ( now < nextJobCheck && nextJobCheck <= now + 1 ) return;
		nextJobCheck = now + 1;
		ReconcileCouriers();
		var roster = sessions.ToArray();
		foreach ( var pair in roster )
		{
			var session = pair.Value;
			if ( session.CustomJob is not { } id || session.ActiveCustomJob == id ) continue;
			if ( !sessions.TryGetValue( pair.Key, out var current ) || session != current ) continue;
			session.ClearCustomJob();
			session.Route.Cancel();
			if ( Accounts.Get( pair.Key ) is { } profile )
				CommittedJobSwitch( profile.Account, id, "drn.citizen" );
		}
		foreach ( var pair in roster )
		{
			CheckJobWatch( pair.Value, now );
			CheckCourierWatch( pair.Value, now );
		}
	}

	private static bool HoldsJob( Session session, string id ) =>
		session.CustomJob == id && session.ActiveCustomJob == id;

	private int Occupancy( string id )
	{
		var count = 0;
		foreach ( var session in sessions.Values )
			if ( HoldsJob( session, id ) ) count++;
		return count;
	}

	private void ShowAddonJobPage( Connection actor, int page, bool french )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest || !CurrentApplicant( actor, session ) ) return;
		session.NextRequest = now + 0.25;
		var profile = Accounts.Get( actor.Id );
		bool CurrentReader() => !admitting && CurrentApplicant( actor, session ) && actor.SteamId.Value == account
			&& ReferenceEquals( profile, Accounts.Get( actor.Id ) );
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() || !RpConfig.Current.Enabled( "Characters" ) ) return;

		var settings = RpConfig.Current;
		var enabled = settings.Enabled( "Jobs" );
		var startup = JobCatalogStartup.For( Scene );
		var catalog = AddonJobCatalog.Current;
		bool CurrentSource() => CurrentReader() && ReferenceEquals( settings, RpConfig.Current )
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Jobs" ) == enabled
			&& ReferenceEquals( startup, JobCatalogStartup.For( Scene ) ) && ReferenceEquals( catalog, AddonJobCatalog.Current );
		var listing = enabled ? JobPage( page, french ) : (french ? "Les métiers sont désactivés." : "Jobs are disabled.");
		ReplyIfCurrent( actor, listing, () => CurrentSource()
			&& (!enabled || (JobPage( page, french ) == listing && CurrentSource())) );
	}

	private string JobPage( int page, bool french )
	{
		const int size = 4;
		if ( page < 1 || page > int.MaxValue / size ) return french ? "Page invalide. Utilisez rp_job 1." : "Use rp_job 1 to browse.";
		var skip = (page - 1) * size;
		var rows = new (AddonJob Job, int Limit, int Occupied)[size];
		var count = 0;
		var more = false;
		foreach ( var item in AddonJobCatalog.Current )
		{
			if ( !Rp.Server.TryGetApprovedJob( Scene, item.Id, out var job, out var limit ) ) continue;
			if ( skip-- > 0 ) continue;
			if ( count == size )
			{
				more = true;
				break;
			}
			rows[count++] = (job, limit, 0);
		}
		if ( count == 0 ) return french ? "Aucun métier optionnel sur cette page." : "No optional jobs on this page.";

		// Each session can hold only one visible seat. Recheck its approval on every request.
		foreach ( var session in sessions.Values )
		{
			if ( session.CustomJob is null ) continue;
			for ( var i = 0; i < count; i++ )
			{
				if ( !HoldsJob( session, rows[i].Job.Id ) ) continue;
				rows[i].Occupied++;
				break;
			}
		}

		var lines = new string[more ? count + 1 : count];
		for ( var i = 0; i < count; i++ )
		{
			var (job, limit, occupied) = rows[i];
			lines[i] = $"{job.DisplayName} ({occupied}/{limit}) — rp_job {job.Id}";
		}
		if ( more ) lines[count] = french ? $"Page suivante : rp_job {page + 1}" : $"Next page: rp_job {page + 1}";
		return string.Join( "\n", lines );
	}

	private bool CurrentApplicant( Connection actor, object admission ) =>
		Current == this && ProfileReady( actor ) && actor.IsActive && ReferenceEquals( Connection.Find( actor.Id ), actor )
		&& Connection.All.Contains( actor ) && ReferenceEquals( sessions[actor.Id], admission );

	partial void LogJobRefused( Connection actor, string jobId, string reason );
	private void HandleAddonJob( Connection actor, string id, bool applicationOnly = false, bool french = false )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( actor )
			|| Connection.Find( actor.Id ) != actor || (!applicationOnly && (id is null || id.Length > 65)) ) return;
		var page = 1;
		if ( !applicationOnly && (id.Length == 0 || int.TryParse( id, out page )) )
		{
			ShowAddonJobPage( actor, page, french );
			return;
		}
		var session = sessions[actor.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest || !CurrentApplicant( actor, session ) ) return;
		session.NextRequest = now + 0.25;
		var profile = Accounts.Get( actor.Id );
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) || !CurrentApplicant( actor, session )
			|| !ReferenceEquals( profile, Accounts.Get( actor.Id ) ) ) return;
		if ( !RpConfig.Current.Enabled( "Jobs" ) )
		{
			Reply( actor, french ? "Les métiers sont désactivés." : "Jobs are disabled." );
			return;
		}
		admitting = true;
		try
		{
			var result = ApplyJob( actor, session, id, french );
			if ( result is not null && session.ActiveCustomJob != id ) LogJobRefused( actor, id, result );
			if ( result is not null && CurrentApplicant( actor, session ) ) Reply( actor, result );
		}
		finally { admitting = false; }
	}

	// The session keeps only approval identity, never the pawn or profile from the application.
	private Func<string, bool> CaptureJobApproval( string id, object approval ) =>
		jobId => jobId == id && ReferenceEquals( approval, JobCatalogStartup.ApprovalIdentity( Scene, jobId ) );

	private string ApplyJob( Connection actor, Session session, string id, bool french )
	{
		var denied = french ? "Métier indisponible. Utilisez rp_job pour consulter les places disponibles."
			: "Job unavailable. Use rp_job to check openings.";
		if ( !AddonMetadata.ValidId( id ) || id is "drn.citizen" or "drn.courier"
			|| !Rp.Server.TryGetApprovedJob( Scene, id, out var job, out var limit ) ) return denied;
		// City jobs (CityJobs) are reached only through business duty, never from the Jobs page or rp job.
		if ( CityJobs.Is( id ) && !cityDutyAdmission ) return denied;
		// Withdrawal ends the old seat even if an identical ID returns in this update.
		// Let reconciliation finish the transition to Citizen before a new admission.
		if ( session.CustomJob is not null && session.ActiveCustomJob is null ) return denied;
		if ( session.ActiveCustomJob == id ) return french ? "Vous exercez déjà ce métier." : "Already employed here.";
		var approval = JobCatalogStartup.ApprovalIdentity( Scene, id );
		if ( approval is null ) return denied;
		var currentApproval = CaptureJobApproval( id, approval );
		if ( CityJobs.Is( id ) )
		{
			var inner = currentApproval;
			var holder = actor.SteamId.Value;
			currentApproval = jobId => inner( jobId ) && OnDutyAsJob( holder, jobId );
		}
		var profile = Accounts.Get( actor.Id );
		var player = FindLivePlayer( actor );
		if ( !player.IsValid() || !(player.Health > 0) || !IsCurrentPlayerData( player.PlayerData, actor ) )
			return french ? "Vous devez être en vie pour postuler." : "Spawn before applying.";

		if ( JobRejoinNotice( profile.Account, id, french ) is { } notice ) return notice;

		// Check both the admission rule callbacks and the first job-switch policy load.
		var settings = RpConfig.Current;
		var catalog = AddonJobCatalog.Current;
		var previous = SessionJobId( profile, session );
		bool StillEligible() => CurrentApplicant( actor, session ) && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( catalog, AddonJobCatalog.Current ) && ReferenceEquals( profile, Accounts.Get( actor.Id ) )
			&& SessionJobId( profile, session ) == previous && (session.CustomJob is null || session.ActiveCustomJob == previous)
			&& player.IsValid() && player.Health > 0 && FindLivePlayer( actor ) == player
			&& IsCurrentPlayerData( player.PlayerData, actor ) && currentApproval( id ) && Occupancy( id ) < limit;

		if ( !Rp.Server.CanEnterJob( Scene, actor, id, Occupancy( id ), out _ ) || !StillEligible() ) return denied;
		var blocked = false;
		CheckJobSwitch( profile.Account, id, ref blocked );
		if ( blocked ) return french ? "Changement de métier indisponible. Réessayez plus tard."
			: "Job change unavailable. Try again later.";
		if ( !StillEligible() ) return denied;
		if ( profile.Job != JobId.Citizen && !Accounts.Commit( actor.Id, profile, profile with { Job = JobId.Citizen } ) )
			return denied;
		session.Route.Cancel();
		session.CustomApproval = currentApproval;
		if ( session.WatchedJob == id ) ClearJobWatch( session );
		session.CustomJob = id;
		CommittedJobSwitch( profile.Account, previous, id );
		if ( !CurrentApplicant( actor, session ) || session.ActiveCustomJob != id || !currentApproval( id ) ) return null;
		return french ? $"Vous exercez maintenant le métier {job.DisplayName}. Utilisez rp citizen pour le quitter."
			: $"Joined {job.DisplayName}. Use rp citizen to leave.";
	}
}
