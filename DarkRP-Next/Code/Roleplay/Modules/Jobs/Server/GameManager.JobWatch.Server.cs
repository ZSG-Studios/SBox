using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private double lastWatchTime;

	private static void ClearJobWatch( Session session )
	{
		session.WatchedJob = null;
		session.WatchedApproval = null;
		session.WatchDeadline = 0;
	}

	private bool CurrentWatcher( Connection owner, Session session ) =>
		Application.IsDedicatedServer && Networking.IsHost && ProfileReady( owner ) && owner.IsActive
		&& ReferenceEquals( Connection.Find( owner.Id ), owner ) && sessions[owner.Id] == session;

	// A clock discontinuity must not prolong existing deadlines, even between roster sweeps.
	private bool ObserveWatchTime( double now )
	{
		if ( double.IsFinite( now ) && now >= lastWatchTime )
		{
			lastWatchTime = now;
			return true;
		}

		foreach ( var session in sessions.Values )
		{
			ClearJobWatch( session );
			ClearCourierWatch( session );
		}
		lastWatchTime = 0;
		return false;
	}

	private static void ClearCourierWatch( Session session )
	{
		session.CourierWatchUntil = 0;
		session.CourierWatchIdentity = null;
		session.CourierWatchFrench = false;
	}

	private bool CourierWatchAvailable() => builtinJobsReady && builtinJobs.Current.CourierEnabled
		&& builtinJobs.Current.CourierLimit.HasValue && builtinJobs.Current.CourierWatchSeconds > 0
		&& RpConfig.Current.Enabled( "Jobs" ) && RpConfig.Current.Enabled( "Characters" );

	private bool CanWatchCourier( Session session ) => !Game.IsOnMenu && CurrentWatcher( session.Owner, session )
		&& CourierWatchAvailable() && Accounts.Get( session.Owner.Id )?.Job == JobId.Citizen;

	partial void CourierWatchCommand( Connection owner, string action, bool french, ref string message )
	{
		if ( owner is null || !sessions.TryGetValue( owner.Id, out var session ) || !CurrentWatcher( owner, session ) ) return;
		if ( action == "courierunwatch" )
		{
			ClearCourierWatch( session );
			message = french ? "Alerte de livraison désactivée." : "Courier alert off.";
			return;
		}

		if ( admitting || publishingJob || action is not ("courierwatch" or "courierwatchstatus") ) return;
		if ( !builtinJobsAttempted ) LoadBuiltinJobs();
		var now = RealTime.NowDouble;
		if ( !CanWatchCourier( session ) )
		{
			ClearCourierWatch( session );
			return;
		}
		if ( !ObserveWatchTime( now ) )
		{
			if ( action == "courierwatchstatus" ) message = null;
			return;
		}

		if ( !(session.CourierWatchUntil > now) ) ClearCourierWatch( session );
		if ( action == "courierwatchstatus" )
		{
			message = null;
			var profile = Accounts.Get( owner.Id );
			if ( profile is null || !ReferenceEquals( session.Owner, owner ) ) return;
			var job = SessionJobId( profile, session );
			var approval = session.CustomApproval;
			var settings = RpConfig.Current;
			var policy = builtinJobs.Current;
			var identity = session.CourierWatchIdentity;
			var deadline = session.CourierWatchUntil;
			bool CurrentStatus() => Current == this && !admitting && !publishingJob && CurrentWatcher( owner, session )
				&& ReferenceEquals( profile, Accounts.Get( owner.Id ) ) && SessionJobId( profile, session ) == job
				&& ReferenceEquals( approval, session.CustomApproval ) && ReferenceEquals( settings, RpConfig.Current )
				&& ReferenceEquals( policy, builtinJobs.Current )
				&& CanWatchCourier( session ) && ReferenceEquals( identity, session.CourierWatchIdentity )
				&& session.CourierWatchUntil == deadline;
			string RenderStatus()
			{
				var sample = RealTime.NowDouble;
				if ( !double.IsFinite( sample ) || sample < now || sample < lastWatchTime || !double.IsFinite( deadline ) ) return null;
				var left = Math.Ceiling( deadline - sample );
				return left <= 0 ? (french ? "Aucune alerte de livraison." : "No Courier alert set.")
					: french ? $"Alerte de livraison : {left} s restantes." : $"Courier alert: {left}s remaining.";
			}
			ReplyDeferredIfCurrent( owner, RenderStatus, CurrentStatus );
			return;
		}

		if ( CourierOccupancy() < builtinJobs.Current.CourierLimit.Value )
		{
			message = french ? "Une place de livreur est déjà libre." : "Courier already has an opening.";
			return;
		}
		var seconds = builtinJobs.Current.CourierWatchSeconds;
		if ( !(now + seconds > now) ) return;
		session.CourierWatchUntil = now + seconds;
		session.CourierWatchIdentity = new object();
		session.CourierWatchFrench = french;
		message = french ? $"Alerte de livraison pendant {seconds} s. Aucune place réservée."
			: $"Watching Courier for {seconds}s. No seat reserved.";
	}

	private void CheckCourierWatch( Session session, double now )
	{
		if ( session.CourierWatchUntil == 0 ) return;
		if ( !(now < session.CourierWatchUntil) || !CanWatchCourier( session ) )
		{
			ClearCourierWatch( session );
			return;
		}
		if ( CourierOccupancy() >= builtinJobs.Current.CourierLimit.Value ) return;
		var french = session.CourierWatchFrench;
		ClearCourierWatch( session );
		Reply( session.Owner, french ? "Une place de livreur est libre. Aucune place réservée."
			: "Opening for Courier. No seat reserved." );
	}

	private sealed record JobWatchApproval( object Identity, bool French );

	private void HandleJobWatch( Connection owner, string action, string id, bool french ) =>
		HandleLocalizedWatch( owner, action, id, french, null );

	private void HandleLocalizedWatch( Connection owner, string action, string id, bool french, int? seconds )
	{
		if ( owner is null || admitting || publishingJob || !sessions.TryGetValue( owner.Id, out var session )
			|| !CurrentWatcher( owner, session ) || !CurrentApplicant( owner, session ) ) return;
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentApplicant( owner, session ) || !RpConfig.Current.Enabled( "Characters" ) ) return;

		var settings = RpConfig.Current;
		var message = french ? "Alertes de métier indisponibles." : "Job alerts unavailable.";
		if ( action == "stop" ) SetJobWatch( owner, null, null, ref message, french );
		else if ( !settings.Enabled( "Jobs" ) ) message = french ? "Les métiers sont désactivés." : "Jobs are disabled.";
		else if ( action == "status" )
		{
			ReplyJobWatchStatus( owner, session, french );
			return;
		}
		else if ( (action is "options" or "start") && AddonMetadata.ValidId( id ) )
		{
			if ( action == "options" ) DescribeWatchOptions( owner, id, french, ref message );
			else if ( seconds is < 1 or > 3600 )
				message = french ? "Choisissez une durée de 1 à 3 600 secondes." : "Choose a duration from 1 to 3600 seconds.";
			else SetJobWatch( owner, id, seconds, ref message, french );
		}

		if ( CurrentApplicant( owner, session ) && ReferenceEquals( settings, RpConfig.Current ) ) Reply( owner, message );
	}

	private static string NoJobWatch( bool french ) => french ? "Aucune alerte de métier." : "No job alert set.";

	partial void JobWatchCommand( Connection owner, string id, ref string message ) =>
		SetJobWatch( owner, id, null, ref message );

	partial void TimedJobWatch( Connection owner, string id, int seconds, ref string message )
	{
		// Only the legacy cancel command may clear a watch by passing a null job.
		if ( string.IsNullOrEmpty( id ) || seconds <= 0 ) return;
		SetJobWatch( owner, id, seconds, ref message );
	}

	private void SetJobWatch( Connection owner, string id, int? requestedSeconds, ref string message, bool french = false )
	{
		if ( owner is null || !sessions.TryGetValue( owner.Id, out var session ) || !CurrentWatcher( owner, session ) ) return;
		if ( id is null )
		{
			message = session.WatchedJob is null ? NoJobWatch( french )
				: (french ? "Alerte de métier annulée." : "Job alert cancelled.");
			ClearJobWatch( session );
			return;
		}

		var settings = RpConfig.Current;
		if ( admitting || id.Length > 65 || !settings.Enabled( "Jobs" )
			|| JobCatalogStartup.ApprovalIdentity( Scene, id ) is not { } expected ) return;
		if ( !switchLoadAttempted ) LoadJobSwitches();
		var policy = jobSwitches.Current;
		if ( !policy.IsWatchAllowed( id ) ) return;
		if ( requestedSeconds is int custom && custom > policy.MaxWatchSeconds ) return;
		var seconds = requestedSeconds ?? policy.WatchSeconds;
		var now = RealTime.NowDouble;
		if ( !CurrentWatcher( owner, session ) || !ReferenceEquals( settings, RpConfig.Current ) || seconds <= 0 || !ObserveWatchTime( now )
			|| !(now + seconds > now) || !Rp.Server.TryGetApprovedJob( Scene, id, out var job, out var limit )
			|| !ReferenceEquals( expected, JobCatalogStartup.ApprovalIdentity( Scene, id ) ) ) return;

		if ( HoldsJob( session, id ) )
		{
			message = french ? "Vous exercez déjà ce métier." : "Already employed here.";
			return;
		}
		if ( Occupancy( id ) < limit )
		{
			message = french ? "Une place est déjà libre pour ce métier." : "This job already has an opening.";
			return;
		}

		session.WatchedJob = id;
		session.WatchedApproval = new JobWatchApproval( expected, french );
		session.WatchDeadline = now + seconds;
		message = french ? $"Alerte pour {job.DisplayName} pendant {seconds} s. Aucune place réservée."
			: $"Watching {job.DisplayName} for {seconds}s. No seat reserved.";
	}

	private bool CurrentJobWatch( Session session, double now, out AddonJob job, out int limit )
	{
		job = default;
		limit = 0;
		if ( session.WatchedJob is not { } id ) return false;
		if ( CurrentWatcher( session.Owner, session ) && jobSwitches.Current.IsWatchAllowed( id )
			&& now < session.WatchDeadline && session.WatchedApproval is JobWatchApproval watch
			&& ReferenceEquals( watch.Identity, JobCatalogStartup.ApprovalIdentity( Scene, id ) )
			&& Rp.Server.TryGetApprovedJob( Scene, id, out job, out limit ) && !HoldsJob( session, id ) ) return true;

		ClearJobWatch( session );
		return false;
	}

	partial void ReadWatchOptions( Connection owner, string id, ref string message ) =>
		DescribeWatchOptions( owner, id, false, ref message );

	private void DescribeWatchOptions( Connection owner, string id, bool french, ref string message )
	{
		if ( admitting || owner is null || id is not { Length: > 0 and <= 65 }
			|| !sessions.TryGetValue( owner.Id, out var session ) || !CurrentWatcher( owner, session )
			|| JobCatalogStartup.ApprovalIdentity( Scene, id ) is not { } approval ) return;

		// Loading the switch policy can retire the requester or replace the approval.
		if ( !switchLoadAttempted ) LoadJobSwitches();
		if ( !CurrentWatcher( owner, session ) || admitting
			|| !ReferenceEquals( approval, JobCatalogStartup.ApprovalIdentity( Scene, id ) ) ) return;

		var policy = jobSwitches.Current;
		if ( !policy.IsWatchAllowed( id ) )
		{
			message = french ? $"Alertes désactivées pour {id}." : $"Job alerts disabled for {id}.";
			return;
		}

		if ( french )
		{
			var duration = policy.MaxWatchSeconds > 0 ? $"maximum {policy.MaxWatchSeconds} s" : "durée personnalisée désactivée";
			message = $"Alertes pour {id} : {policy.WatchSeconds} s par défaut, {duration}.";
			return;
		}
		var custom = policy.MaxWatchSeconds > 0 ? $"maximum {policy.MaxWatchSeconds}s" : "custom duration disabled";
		message = $"Job alerts for {id}: default {policy.WatchSeconds}s, {custom}.";
	}

	partial void ReadJobWatch( Connection owner, ref string message ) =>
		DescribeJobWatch( owner, false, ref message );

	private void DescribeJobWatch( Connection owner, bool french, ref string message )
	{
		if ( owner is null || !sessions.TryGetValue( owner.Id, out var session ) || !CurrentWatcher( owner, session ) ) return;

		var now = RealTime.NowDouble;
		if ( !ObserveWatchTime( now ) || !CurrentJobWatch( session, now, out var job, out _ ) )
		{
			message = NoJobWatch( french );
			return;
		}

		message = JobWatchCountdown( job.Id, session.WatchDeadline, now, french );
	}

	private static string JobWatchCountdown( string id, double deadline, double now, bool french )
	{
		var remaining = (int)Math.Ceiling( deadline - now );
		return french ? $"Alerte pour {id}. Il reste {remaining} s." : $"Watching {id}. {remaining}s remaining.";
	}

	private void ReplyJobWatchStatus( Connection owner, Session session, bool french )
	{
		var settings = RpConfig.Current;
		var policy = jobSwitches.Current;
		var now = RealTime.NowDouble;
		// Run the normal expiry check once. Delivery only observes the resulting watch.
		if ( !ObserveWatchTime( now ) ) return;
		var active = CurrentJobWatch( session, now, out var job, out _ );
		var id = session.WatchedJob;
		var approval = session.WatchedApproval;
		var deadline = session.WatchDeadline;
		bool SameWatch() => !admitting && !publishingJob && CurrentApplicant( owner, session )
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, jobSwitches.Current )
			&& session.WatchedJob == id && ReferenceEquals( session.WatchedApproval, approval )
			&& session.WatchDeadline == deadline;

		string RenderStatus()
		{
			if ( active && (job.Id != id || approval is not JobWatchApproval watch || !policy.IsWatchAllowed( id )
				|| !ReferenceEquals( watch.Identity, JobCatalogStartup.ApprovalIdentity( Scene, id ) )
				|| HoldsJob( session, id ) || !SameWatch() ) ) return null;
			var sample = RealTime.NowDouble;
			if ( !double.IsFinite( sample ) || sample < now || sample < lastWatchTime ) return null;
			return active && sample < deadline ? JobWatchCountdown( id, deadline, sample, french ) : NoJobWatch( french );
		}
		ReplyDeferredIfCurrent( owner, RenderStatus, SameWatch );
	}

	private void CheckJobWatch( Session session, double now )
	{
		if ( !CurrentJobWatch( session, now, out var job, out var limit ) || Occupancy( job.Id ) >= limit ) return;

		// A private reply can re-enter the manager. Retire before sending the one-shot notice.
		var french = session.WatchedApproval is JobWatchApproval { French: true };
		ClearJobWatch( session );
		Reply( session.Owner, french ? $"Une place est libre pour {job.DisplayName} ({job.Id}). Aucune place réservée."
			: $"Opening for {job.DisplayName} ({job.Id}). No seat reserved." );
	}
}
