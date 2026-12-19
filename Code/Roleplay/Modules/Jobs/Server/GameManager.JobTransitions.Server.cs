using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private readonly JobSwitchConfig jobSwitches = new();
	private readonly Dictionary<long, double> lastJobAdmission = new();
	private bool switchLoadAttempted;
	private bool publishingJob;

	private bool checkingDemotion;

	// Scene-local, independent of the voluntary switch interval and session lifetime.
	private readonly Dictionary<(long Account, string Job), (double Start, double End)> rejoinDelays = new();
	private (long Account, string Job, double Start, double End)? pendingDemotion;

	private int JobRejoinWait( long account, string destination, double now, bool prune = true )
	{
		var key = (account, destination);
		if ( !rejoinDelays.TryGetValue( key, out var delay ) ) return 0;
		if ( !double.IsFinite( now ) || now < delay.Start ) return -1;
		if ( now < delay.End ) return (int)Math.Ceiling( delay.End - now );
		if ( prune ) rejoinDelays.Remove( key );
		return 0;
	}

	partial void ReadJobRejoinNotice( long account, string destination, ref string notice ) =>
		notice = JobRejoinNotice( account, destination, false );

	private string JobRejoinNotice( long account, string destination, bool french )
	{
		var wait = JobRejoinWait( account, destination, RealTime.NowDouble );
		if ( wait == 0 ) return null;
		if ( wait < 0 ) return french ? "Retour à ce métier indisponible." : "Return to this job unavailable.";
		return french ? $"Attendez encore {wait} s avant de reprendre le métier {destination}."
			: $"Wait {wait}s before returning to {destination}.";
	}

	[ConCmd( "rp_job_check_rejoin", ConVarFlags.Server | ConVarFlags.Admin, Help = "Check one active account's remaining return delay for an exact job ID." )]
	public static void CheckJobRejoinCommand( Connection caller, string account, string expectedJobId ) =>
		OperatorRejoin( caller, account, expectedJobId, false );

	[ConCmd( "rp_job_clear_rejoin", ConVarFlags.Server | ConVarFlags.Admin, Help = "Remove one active return delay without changing jobs or the voluntary switch interval." )]
	public static void ClearJobRejoinCommand( Connection caller, string account, string expectedJobId ) =>
		OperatorRejoin( caller, account, expectedJobId, true );

	private static void OperatorRejoin( Connection caller, string account, string expectedJobId, bool clear )
	{
		if ( Current is not { } manager || !manager.DemotionOperator( caller )
			|| manager.checkingDemotion || manager.pendingDemotion is not null ) return;

		// The restricted role is the one vacated, independent of the player's current job.
		var settings = RpConfig.Current;
		if ( !manager.builtinJobsReady || !manager.builtinJobs.Current.AllowOperatorDemotion
			|| settings?.Enabled( "Jobs" ) != true || !settings.Enabled( "Characters" )
			|| !TryJobAccount( account, out var id ) || !AddonMetadata.ValidId( expectedJobId )
			|| expectedJobId == "drn.citizen" || UniqueJobMember( id ) is not { } owner
			|| !manager.sessions.TryGetValue( owner.Id, out var session ) || !manager.CurrentApplicant( owner, session )
			|| !manager.profiles.CanChangeJob( owner.Id, manager.profiles.Get( owner.Id ) ) )
		{
			Log.Warning( "Job return delay unavailable." );
			return;
		}

		var remaining = manager.JobRejoinWait( id, expectedJobId, RealTime.NowDouble, prune: false );
		if ( remaining < 0 )
		{
			Log.Warning( "Job return delay unavailable." );
			return;
		}
		if ( !clear || remaining == 0 )
		{
			Log.Info( $"Job return delay: {remaining}s." );
			return;
		}

		if ( !manager.rejoinDelays.Remove( (id, expectedJobId) ) ) return;
		manager.Reply( owner, $"Return delay cleared for {expectedJobId}. Other job requirements still apply." );
		Log.Info( "Job return delay cleared." );
	}

	[ConCmd( "rp_job_check_member", ConVarFlags.Server | ConVarFlags.Admin, Help = "Show the current canonical job ID of one active account." )]
	public static void CheckJobMemberCommand( Connection caller, string account )
	{
		if ( Current is not { } manager || !manager.DemotionOperator( caller ) || manager.checkingDemotion ) return;
		var job = TryJobAccount( account, out var id ) ? manager.ReadOperatorJob( caller, id ) : null;
		if ( job is null ) Log.Warning( "Current job unavailable." );
		else Log.Info( $"Current job: {job}" );
	}

	private static bool TryJobAccount( string account, out long id )
	{
		id = 0;
		return account is { Length: >= 1 and <= 19 } && account[0] != '0'
			&& account.All( c => c is >= '0' and <= '9' ) && long.TryParse( account, out id );
	}

	private static Connection UniqueJobMember( long account )
	{
		var matches = Connection.All.Where( peer => peer.IsActive && peer.SteamId.Value == account ).Take( 2 ).ToArray();
		return matches.Length == 1 ? matches[0] : null;
	}

	private string ReadOperatorJob( Connection caller, long account )
	{
		// Read only the applied policy. A lookup must never reload or reconcile jobs.
		var policy = builtinJobs.Current;
		var settings = RpConfig.Current;
		if ( !builtinJobsReady || !policy.AllowOperatorDemotion || settings?.Enabled( "Jobs" ) != true
			|| !settings.Enabled( "Characters" ) || UniqueJobMember( account ) is not { } owner
			|| !sessions.TryGetValue( owner.Id, out var session ) || !CurrentApplicant( owner, session ) ) return null;

		var profile = profiles.Get( owner.Id );
		var approval = session.CustomApproval;
		var catalog = AddonJobCatalog.Current;
		var expected = SessionJobId( profile, session );
		if ( !profiles.CanChangeJob( owner.Id, profile ) || !Rp.Jobs.TryGetCurrent( owner, out var job )
			|| job != expected || !AddonMetadata.ValidId( job ) || !DemotionOperator( caller )
			|| !ReferenceEquals( policy, builtinJobs.Current ) || !ReferenceEquals( settings, RpConfig.Current )
			|| !ReferenceEquals( catalog, AddonJobCatalog.Current ) || !ReferenceEquals( approval, session.CustomApproval )
			|| !ReferenceEquals( owner, UniqueJobMember( account ) ) || !CurrentApplicant( owner, session )
			|| !profiles.CanChangeJob( owner.Id, profile ) || SessionJobId( profile, session ) != job ) return null;
		return job;
	}

	[ConCmd( "rp_job_check_demote", ConVarFlags.Server | ConVarFlags.Admin, Help = "Check whether an active account can leave the exact current job for Citizen." )]
	public static void CheckDemoteCommand( Connection caller, string account, string expectedJobId ) =>
		OperatorDemotion( caller, account, expectedJobId, false );

	[ConCmd( "rp_job_demote", ConVarFlags.Server | ConVarFlags.Admin, Help = "Return an active account to Citizen only if the current job still matches." )]
	public static void DemoteCommand( Connection caller, string account, string expectedJobId ) =>
		OperatorDemotion( caller, account, expectedJobId, true );

	private static void OperatorDemotion( Connection caller, string account, string expectedJobId, bool apply )
	{
		if ( Current is not { } manager || !manager.DemotionOperator( caller ) || manager.checkingDemotion ) return;
		manager.checkingDemotion = true;
		try
		{
			if ( !TryJobAccount( account, out var id )
				|| !AddonMetadata.ValidId( expectedJobId ) || expectedJobId == "drn.citizen"
				|| !manager.TryOperatorDemotion( caller, id, expectedJobId, apply ) )
			{
				Log.Warning( "Job demotion unavailable." );
				return;
			}
			Log.Info( apply ? "Returned to Citizen." : "Eligible for return to Citizen." );
		}
		finally { manager.checkingDemotion = false; }
	}

	private bool DemotionOperator( Connection caller ) =>
		Application.IsDedicatedServer && Networking.IsHost && caller?.IsHost == true && !Game.IsOnMenu
		&& OwnsActiveScene() && !Scene.IsEditor && !admitting && !publishingJob && !settlingSalaries && !drainingSalaries;

	private bool TryOperatorDemotion( Connection caller, long account, string expectedJobId, bool apply )
	{
		var owner = UniqueJobMember( account );
		if ( owner is null || !sessions.TryGetValue( owner.Id, out var session ) || !CurrentApplicant( owner, session ) ) return false;
		var profile = profiles.Get( owner.Id );
		var approval = session.CustomApproval;
		var ticket = session.Route.Ticket;
		var settings = RpConfig.Current;
		var catalog = AddonJobCatalog.Current;
		var player = FindLivePlayer( owner );

		// An addon can already have a Citizen profile, so leaving it may skip Commit entirely.
		bool CurrentTarget() => DemotionOperator( caller ) && CurrentApplicant( owner, session )
			&& owner.SteamId.Value == account && !Connection.All.Any( peer => peer.IsActive
				&& peer.SteamId.Value == account && !ReferenceEquals( peer, owner ) )
			&& profiles.CanChangeJob( owner.Id, profile ) && SessionJobId( profile, session ) == expectedJobId
			&& ReferenceEquals( session.CustomApproval, approval ) && ReferenceEquals( catalog, AddonJobCatalog.Current )
			&& session.Route.Ticket == ticket && !session.Route.Active && ReferenceEquals( settings, RpConfig.Current )
			&& settings?.Enabled( "Jobs" ) == true && settings.Enabled( "Characters" )
			&& player.IsValid() && player.Health > 0 && player.Controller.IsValid()
			&& ReferenceEquals( player, FindLivePlayer( owner ) ) && IsCurrentPlayerData( player.PlayerData, owner );

		if ( !CurrentTarget() ) return false;
		if ( !builtinJobsAttempted && (!LoadBuiltinJobs() || !CurrentTarget()) ) return false;
		var policy = builtinJobs.Current;
		if ( !builtinJobsReady || !policy.AllowOperatorDemotion
			|| !Rp.Jobs.TryGetCurrent( owner, out var current ) || current != expectedJobId
			|| !ReferenceEquals( policy, builtinJobs.Current ) || !CurrentTarget() ) return false;
		var seconds = policy.DemotionRejoinSeconds;
		var start = RealTime.NowDouble;
		var end = start + seconds;
		if ( seconds > 0 && (!double.IsFinite( start ) || start < 0 || !double.IsFinite( end ) || end <= start) ) return false;
		if ( !apply ) return true;

		// Only the matching committed transition can publish this delay, before observers run.
		if ( seconds > 0 ) pendingDemotion = (account, expectedJobId, start, end);
		try { HandleCommand( owner, session.Route, "citizen", ticket, Time.NowDouble ); }
		finally { pendingDemotion = null; }
		if ( !CurrentApplicant( owner, session ) || session.Route.Ticket == ticket
			|| session.CustomJob is not null || profiles.Get( owner.Id )?.Job != JobId.Citizen ) return false;
		ClearJobWatch( session );
		ClearCourierWatch( session );
		var notice = JobRejoinNotice( account, expectedJobId, false );
		Reply( owner, "An operator returned you to Citizen." + (notice is null ? "" : " " + notice) );
		return true;
	}

	partial void ReadDeliverySeconds( ref int seconds ) => seconds = builtinJobs.Current.DeliverySeconds;

	partial void ReadDeliveryGoal( ref int? goal )
	{
		// A Citizen can ask for shift progress before any Courier admission.
		if ( !builtinJobsAttempted ) LoadBuiltinJobs();
		goal = builtinJobsReady ? builtinJobs.Current.DeliveryGoal : null;
	}

	partial void InterruptSalary( long account );

	[ConCmd( "rp_builtin_jobs_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload built-in Courier availability." )]
	public static void ReloadBuiltinJobs( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller?.IsHost != true
			|| Game.IsOnMenu || !Game.ActiveScene.IsValid() || Current is not { } manager
			|| manager.Scene != Game.ActiveScene || manager.publishingJob || manager.admitting ) return;
		if ( !manager.LoadBuiltinJobs() ) return;
		if ( !manager.CourierWatchAvailable() )
			foreach ( var session in manager.sessions.Values ) ClearCourierWatch( session );
		manager.ReconcileCouriers();
		Log.Info( "Built-in job policy loaded." );
	}

	private void ReconcileCouriers()
	{
		if ( !builtinJobsReady || builtinJobs.Current.CourierEnabled || publishingJob ) return;
		foreach ( var pair in sessions.ToArray() )
		{
			var session = pair.Value;
			if ( session.CustomJob is not null || sessions.GetValueOrDefault( pair.Key ) != session
				|| Accounts.Get( pair.Key ) is not { Job: JobId.Courier } profile ) continue;
			// A busy account can retry on the next reconciliation. Route requests already fail closed.
			if ( !Accounts.Commit( pair.Key, profile, profile with { Job = JobId.Citizen } ) ) continue;
			session.Route.Cancel();
			CommittedJobSwitch( profile.Account, Rp.Jobs.GetCanonicalId( JobId.Courier ), Rp.Jobs.GetCanonicalId( JobId.Citizen ) );
			if ( sessions.GetValueOrDefault( pair.Key ) == session )
			{
				Reply( session.Owner, "Courier disabled. You are now a Citizen. Any active route was cancelled." );
				JobNoticeLeft( session.Owner, Rp.Jobs.GetCanonicalId( JobId.Courier ), "" );
			}
		}
	}

	[ConCmd( "rp_job_switch_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload the voluntary job switch interval." )]
	public static void ReloadJobSwitches( Connection caller )
	{
		if ( Application.IsDedicatedServer && Networking.IsHost && caller?.IsHost == true
			&& !Game.IsOnMenu && Game.ActiveScene.IsValid() && Current?.Scene == Game.ActiveScene )
			Current.LoadJobSwitches();
	}

	private void LoadJobSwitches()
	{
		switchLoadAttempted = true;
		if ( !jobSwitches.TryReload( out var error ) ) Log.Warning( error );
		else Log.Info( "Job switch interval loaded." );
	}

	// Count seated profiles, including incumbents above a lowered cap. Availability
	// stays independent so existing Couriers can finish their routes.
	private int CourierOccupancy()
	{
		var occupied = 0;
		foreach ( var pair in sessions )
		{
			if ( pair.Value.CustomJob is null && Accounts.Get( pair.Key )?.Job == JobId.Courier )
				occupied++;
		}
		return occupied;
	}

	private void ShowCourierSeats( Connection actor )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( actor )
			|| Connection.Find( actor.Id ) != actor ) return;
		var session = sessions[actor.Id];
		var profile = Accounts.Get( actor.Id );
		var now = Time.NowDouble;
		if ( now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) ) return;

		var settings = RpConfig.Current;
		var enabled = settings.Enabled( "Jobs" ) && IsBuiltinJobEnabled( JobId.Courier );
		if ( !CurrentApplicant( actor, session ) || !ReferenceEquals( settings, RpConfig.Current )
			|| !ReferenceEquals( profile, Accounts.Get( actor.Id ) ) ) return;
		if ( !enabled )
		{
			Reply( actor, "Courier is disabled." );
			return;
		}

		var capacity = builtinJobs.Current.CourierLimit?.ToString() ?? "unlimited";
		var notice = JobRejoinNotice( profile.Account, "drn.courier", false );
		Reply( actor, $"Courier seats: {CourierOccupancy()}/{capacity}" + (notice is null ? "" : $"\n{notice}") );
	}

	private void ShowMyJobRejoins( Connection caller, int page, bool french, string jobId = null )
	{
		if ( page is < 1 or > 9999 || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || admitting
			|| !ProfileReady( caller ) || Scene.IsEditor ) return;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		bool CurrentReader() => !admitting && CurrentApplicant( caller, session )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) )
			&& ReferenceEquals( caller, UniqueJobMember( profile.Account ) );

		var requestTime = Time.NowDouble;
		if ( !CurrentReader() || !double.IsFinite( requestTime ) || requestTime < session.NextRequest ) return;
		session.NextRequest = requestTime + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() || !RpConfig.Current.Enabled( "Characters" ) ) return;
		if ( !RpConfig.Current.Enabled( "Jobs" ) )
		{
			Reply( caller, french ? "Les métiers sont désactivés." : "Jobs are disabled." );
			return;
		}

		// A reconnect changes the session, not the account's existing deadlines.
		var now = RealTime.NowDouble;
		if ( jobId is not null )
		{
			// A vacated role may have left the catalog. Look up only this account and exact ID.
			var wait = JobRejoinWait( profile.Account, jobId, now, prune: false );
			if ( !double.IsFinite( now ) || now < 0 || wait < 0 )
				Reply( caller, french ? "Délais de retour indisponibles." : "Job return delays unavailable." );
			else if ( wait == 0 )
				Reply( caller, french ? "Aucun délai de retour pour ce métier." : "No active return delay for this job." );
			else
				Reply( caller, french ? $"Délai de retour restant\n{jobId} | {wait} s" : $"Remaining job return delay\n{jobId} | {wait}s" );
			return;
		}

		const int limit = 4;
		if ( !double.IsFinite( now ) || now < 0 || rejoinDelays.Any( pair => pair.Key.Account == profile.Account && now < pair.Value.Start ) )
		{
			Reply( caller, french ? "Délais de retour indisponibles." : "Job return delays unavailable." );
			return;
		}

		var delays = rejoinDelays.Keys.Where( key => key.Account == profile.Account )
			.Select( key => (key.Job, Wait: JobRejoinWait( key.Account, key.Job, now, prune: false )) )
			.Where( row => row.Wait > 0 ).OrderBy( row => row.Wait ).ThenBy( row => row.Job, StringComparer.Ordinal )
			.Skip( (page - 1) * limit ).Take( limit + 1 ).ToArray();

		string message;
		if ( delays.Length == 0 && page > 1 )
			message = french ? "Aucun délai de retour sur cette page." : "No job return delays on this page.";
		else if ( delays.Length == 0 )
			message = french ? "Aucun délai de retour en cours." : "No active job return delays.";
		else
		{
			message = french ? "Délais de retour restants" : "Remaining job return delays";
			foreach ( var row in delays.Take( limit ) )
				message += french ? $"\n{row.Job} | {row.Wait} s" : $"\n{row.Job} | {row.Wait}s";
			if ( delays.Length > limit && page < 9999 )
				message += french ? $"\nPage suivante : rp_job_rejoins {page + 1}" : $"\nNext page: rp_job_rejoins {page + 1}";
		}
		Reply( caller, message );
	}

	private void ShowJobWait( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( caller )
			|| Connection.Find( caller.Id ) != caller || !Connection.All.Contains( caller ) ) return;

		var session = sessions[caller.Id];
		var requestTime = Time.NowDouble;
		if ( !double.IsFinite( requestTime ) || requestTime < session.NextRequest ) return;
		session.NextRequest = requestTime + 0.25;
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) ) return;
		if ( !RpConfig.Current.Enabled( "Jobs" ) )
		{
			Reply( caller, "Jobs are disabled." );
			return;
		}

		var settings = RpConfig.Current;
		var profile = Accounts.Get( caller.Id );
		if ( !switchLoadAttempted ) LoadJobSwitches();
		if ( !ProfileReady( caller ) || sessions[caller.Id] != session || Connection.Find( caller.Id ) != caller
			|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) ) return;

		// Admissions use real time, independently of the shared command throttle.
		var now = RealTime.NowDouble;
		double? elapsed = lastJobAdmission.TryGetValue( profile.Account, out var last ) ? now - last : null;
		int? wait = double.IsFinite( now ) && now >= 0 ? jobSwitches.Current.RemainingSeconds( elapsed ) : null;
		Reply( caller, wait is int seconds
			? $"Job switch cooldown: {seconds}s. Citizen is exempt. Other job requirements still apply."
			: "Job switch cooldown unavailable." );
	}

	partial void CheckJobSwitch( long account, string destination, ref bool denied )
	{
		if ( publishingJob ) { denied = true; return; }
		if ( destination == "drn.citizen" ) return;
		if ( !switchLoadAttempted ) LoadJobSwitches();
		var now = RealTime.NowDouble;
		double? elapsed = lastJobAdmission.TryGetValue( account, out var last ) ? now - last : null;
		denied = !double.IsFinite( now ) || JobRejoinWait( account, destination, now ) != 0
			|| !jobSwitches.Current.CanSwitch( destination, elapsed );
		if ( !denied && destination == "drn.courier" && builtinJobs.Current.CourierLimit is int limit )
			denied = CourierOccupancy() >= limit;
	}

	partial void CommittedJobSwitch( long account, string previous, string destination )
	{
		if ( previous == destination ) return;
		if ( destination == "drn.citizen" && pendingDemotion is { } pending
			&& pending.Account == account && pending.Job == previous )
		{
			pendingDemotion = null;
			foreach ( var stale in rejoinDelays.Where( pair => pair.Value.End <= pending.Start ).ToArray() )
				rejoinDelays.Remove( stale.Key );
			rejoinDelays[(account, previous)] = (pending.Start, pending.End);
		}
		if ( destination == "drn.courier" )
		{
			foreach ( var session in sessions.Values )
				if ( session.Owner.SteamId.Value == account ) ClearCourierWatch( session );
		}
		if ( previous == "drn.courier" )
		{
			// Retire the attempt before observers run. The session keeps its restart delay.
			foreach ( var session in sessions.Values )
			{
				if ( Accounts.Get( session.Owner.Id )?.Account != account ) continue;
				session.Challenge = null;
				session.Run = null;
			}
		}
		InterruptSalary( account );
		if ( destination != "drn.citizen" )
		{
			var now = RealTime.NowDouble;
			// Keep timestamps across reconnects and policy reloads for the maximum configured interval.
			foreach ( var stale in lastJobAdmission.Where( entry => now - entry.Value >= 3600 ).ToArray() )
				lastJobAdmission.Remove( stale.Key );
			lastJobAdmission[account] = now;
		}

		publishingJob = true;
		try
		{
			// Notify the committed admission before an observer can replace it.
			try { InvalidateLocalJob( account, destination ); }
			catch ( Exception ) { Log.Warning( "Private job notice failed after commit." ); }
			JobChangeEvents.Publish( Scene, new JobChanged( account, previous, destination ) );
		}
		finally { publishingJob = false; }
		// Give or take job weapons (job loadouts) once the change is committed.
		RefreshJobLoadout( account );
	}

	partial void SendTitledJobRevision( Connection owner, Session session, string destination, ref bool delivered );
	partial void PublishHudEconomy( Connection owner );

	private void InvalidateLocalJob( long account, string destination )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || !OwnsActiveScene()
			|| Scene.IsEditor || account <= 0 || UniqueJobMember( account ) is not { } owner || owner.Id == Guid.Empty
			|| !sessions.TryGetValue( owner.Id, out var session ) || !CurrentApplicant( owner, session )
			|| profiles.Get( owner.Id ) is not { } profile || profile.Account != account
			|| SessionJobId( profile, session ) != destination ) return;

		var delivered = false;
		try { SendTitledJobRevision( owner, session, destination, ref delivered ); }
		finally
		{
			// A missing pawn or unavailable title must still retire the previous visit.
			if ( !delivered && CurrentApplicant( owner, session ) )
			{
				using ( Rpc.FilterInclude( owner ) )
					ReceiveJobRevision( owner.Id );
			}
			PublishHudEconomy( owner );
		}
	}

	private void ShowCourierTiming( Connection actor, bool french )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || admitting || publishingJob
			|| !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var now = Time.NowDouble;
		if ( !CurrentApplicant( actor, session ) || !double.IsFinite( now ) || now < 0 || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentApplicant( actor, session ) || !RpConfig.Current.Enabled( "Characters" ) ) return;

		var settings = RpConfig.Current;
		var enabled = settings.Enabled( "Jobs" ) && IsBuiltinJobEnabled( JobId.Courier );
		if ( !CurrentApplicant( actor, session ) || !ReferenceEquals( settings, RpConfig.Current ) || admitting || publishingJob ) return;

		var route = session.Route;
		string message;
		if ( !enabled )
			message = french ? "Le métier de livreur est désactivé." : "Courier is disabled.";
		else if ( !settings.Enabled( "Economy" ) )
			message = french ? "Les livraisons sont désactivées." : "Deliveries are disabled.";
		else if ( !route.Active )
		{
			var seconds = builtinJobs.Current.DeliverySeconds;
			message = french ? $"Aucune livraison en cours. Durée minimale après le retrait du colis : {seconds} s."
				: $"No active route. Minimum travel time after pickup: {seconds}s.";
		}
		else
		{
			// A settings reload changes future pickups only. This parcel keeps its own deadline.
			var remaining = route.RemainingSeconds( now );
			if ( remaining > 0 )
				message = french ? $"Colis en cours. Attente minimale restante : {remaining} s."
					: $"Active parcel. Minimum wait remaining: {remaining}s.";
			else
				message = french ? "Durée minimale écoulée. Le paiement dépend encore de la validation de la livraison."
					: "Minimum travel time elapsed. Payment still requires a valid delivery.";
		}

		using ( Rpc.FilterInclude( actor ) )
			ReceiveCourierTiming( actor.Id, message );
	}
}
