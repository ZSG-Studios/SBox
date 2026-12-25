using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private readonly StaffMessageConfig staffMessages = new();
	private readonly Dictionary<long, double> lastStaffMessage = new();
	private bool staffMessagesLoaded;

	// Keep the applied instance. A parsed empty object and the untouched defaults have different missing-file rules.
	internal static StaffMessagePolicy ActiveStaffMessagePolicy()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu ) return null;
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || scene.IsDestroyed || scene.IsEditor ) return null;
		var manager = Current;
		if ( manager is null || !manager.staffMessagesLoaded || !ReferenceEquals( manager.Scene, scene )
			|| !manager.OwnsActiveScene() ) return null;
		return manager.staffMessages.Current;
	}

	[ConCmd( "rp_staff_messages_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload message limits independently of staff assignments." )]
	public static void ReloadStaffMessages( Connection caller )
	{
		if ( Application.IsDedicatedServer && Networking.IsHost && caller?.IsHost == true
			&& !Game.IsOnMenu && Game.ActiveScene.IsValid() && Current?.Scene == Game.ActiveScene )
			Current.LoadStaffMessages( manual: true );
	}

	private void LoadStaffMessages( bool manual = false )
	{
		staffMessagesLoaded = true;
		if ( !staffMessages.TryReload( out var error ) ) Log.Warning( error );
		else
		{
			InvalidateReviewTokens();
			PruneReviewRequests();
			if ( manual && staffSnapshotAdmissions.Count > 0 )
				CaptureStaffChoiceInvalidation( StaffAccess.Get( Scene ), _ => false )?.Invoke();
			Log.Info( "Staff messaging policy loaded." );
		}
	}

	private bool StaffParticipant( Connection actor ) =>
		ActiveReporter( actor ) && Rp.Server.HasStaffCapability( actor, "drn.staff.message" );

	// Generic refusals and report alerts have independent permissions. Staff text supplies its own final check.
	private bool StaffDelivery( Connection recipient, string text, Func<bool> eligible = null )
	{
		if ( Current != this || recipient is not { IsActive: true }
			|| !sessions.TryGetValue( recipient.Id, out var admission ) ) return false;
		var account = recipient.SteamId.Value;
		using ( Rpc.FilterInclude( recipient ) )
		{
			if ( Current != this || !CurrentReportAuthor( recipient, admission, account )
				|| (eligible is not null && !eligible()) || Current != this
				|| !CurrentReportAuthor( recipient, admission, account ) ) return false;
			ReceiveStaffMessage( recipient.Id, text );
			return true;
		}
	}

	private bool BeginStaffMessageRequest( Connection actor, bool french )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return false;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportRequest( actor ) || !CurrentReportAuthor( actor, session, account ) ) return false;

		if ( !staffMessagesLoaded && StaffParticipant( actor ) ) LoadStaffMessages();
		if ( !CurrentReportAuthor( actor, session, account ) ) return false;
		if ( StaffParticipant( actor ) ) return true;
		StaffDelivery( actor, french ? "Accès à la messagerie du personnel refusé." : "Staff messaging access denied." );
		return false;
	}

	private double? StaffElapsedMilliseconds( long account, double now ) =>
		lastStaffMessage.TryGetValue( account, out var previous ) ? (now - previous) * 1000 : null;

	// Remember only who needs a reload notice. Authorization always comes from the active role policy.
	private readonly Dictionary<Guid, (object Admission, object Revision)> staffSnapshotAdmissions = new();

	// Sample admitted accounts without triggering the lazy report, role or staff message loaders.
	internal string ReadStaffCoverage( Func<long, string, bool> has )
	{
		var revision = reviewPolicyRevision;
		var loaded = staffMessagesLoaded;
		var policy = staffMessages.Current;
		var seen = new HashSet<long>();
		var reviewers = 0;
		var auditors = 0;
		var messengers = 0;
		foreach ( var session in sessions.Values.ToArray() )
		{
			if ( session.Owner is not { IsActive: true } actor || actor.SteamId.Value <= 0
				|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) || !Connection.All.Contains( actor )
				|| !ProfileReady( actor ) || !ReferenceEquals( sessions.GetValueOrDefault( actor.Id ), session ) ) continue;
			var account = actor.SteamId.Value;
			if ( !seen.Add( account ) ) continue;
			if ( has( account, "drn.reports.read" ) && has( account, "drn.reports.resolve" ) ) reviewers++;
			if ( has( account, "drn.audit.read" ) ) auditors++;
			if ( has( account, "drn.staff.message" ) ) messengers++;
		}
		if ( !ReferenceEquals( revision, reviewPolicyRevision ) || loaded != staffMessagesLoaded
			|| !ReferenceEquals( policy, staffMessages.Current ) ) return null;

		static string Count( int value ) => value == 0 ? "0 (gap)" : value.ToString();
		var messaging = !loaded ? "policy not loaded" : !policy.Enabled ? "disabled" : Count( messengers );
		return $"Active staff | Report read + resolve {Count( reviewers )} | Audit {Count( auditors )} | Messaging {messaging}";
	}

	private void ShowMyStaffAccess( Connection actor, bool french, Guid request = default )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) || !CurrentReportAuthor( actor, session, account ) ) return;

		var access = StaffAccess.Get( Scene );
		var roleRevision = access?.AppliedRevision;
		var settings = RpConfig.Current;
		if ( !staffMessagesLoaded && StaffParticipant( actor ) ) LoadStaffMessages();
		if ( !CurrentReportAuthor( actor, session, account ) || !ReferenceEquals( settings, RpConfig.Current ) ) return;

		// Read grants after policy loading. Staff review helpers can retire claims on denial.
		var revision = reviewPolicyRevision;
		var policy = staffMessages.Current;
		var loaded = staffMessagesLoaded;
		(bool Read, bool Resolve, bool Send, bool Audit) Grants() => (
			Rp.Server.HasStaffCapability( actor, "drn.reports.read" ),
			Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" ),
			loaded && policy.Enabled && Rp.Server.HasStaffCapability( actor, "drn.staff.message" ),
			Rp.Server.HasStaffCapability( actor, "drn.audit.read" ) );

		bool CurrentReader() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && loaded == staffMessagesLoaded
			&& ReferenceEquals( policy, staffMessages.Current ) && ReferenceEquals( access, StaffAccess.Get( Scene ) )
			&& ReferenceEquals( roleRevision, access?.AppliedRevision ) && ReferenceEquals( revision, reviewPolicyRevision );

		var (read, resolve, send, audit) = Grants();
		if ( !CurrentReader() ) return;
		bool StillCurrent() => CurrentReader() && Grants() == (read, resolve, send, audit) && CurrentReader();

		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !StillCurrent() ) return;
				staffSnapshotAdmissions[actor.Id] = (session, revision);
				ReceiveStaffAccessSnapshot( actor.Id, request, read, resolve, send, audit );
			}
			return;
		}

		string Answer( bool allowed ) => french ? (allowed ? "oui" : "non") : (allowed ? "yes" : "no");
		var message = french
			? $"Signalements | Lecture : {Answer( read )} | Résolution : {Answer( resolve )} | Prise en charge : {Answer( read && resolve )} | Messages au personnel : {Answer( send )}"
			: $"Reports | Read: {Answer( read )} | Resolve: {Answer( resolve )} | Claim: {Answer( read && resolve )} | Staff messages: {Answer( send )}";
		if ( audit ) message += french ? " | Audit : oui" : " | Audit: yes";
		ReplyIfCurrent( actor, message, StillCurrent );
	}

	private int? StaffWaitMilliseconds( StaffMessagePolicy policy, long account, double now )
	{
		var elapsed = StaffElapsedMilliseconds( account, now );
		if ( !double.IsFinite( now ) || (elapsed is double value && (!double.IsFinite( value ) || value < 0)) ) return null;
		var remaining = elapsed is null ? 0 : policy.MessageCooldownMilliseconds - elapsed.Value;
		// Avoid an extra millisecond from subtraction noise. Never show zero before admission.
		return remaining <= 0 ? 0 : Math.Max( 1, (int)Math.Ceiling( Math.Round( remaining, 6 ) ) );
	}

	private void ShowStaffSendLimits( Connection actor, Guid request, bool french )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginStaffMessageRequest( actor, french ) || !staffMessagesLoaded ) return;

		var policy = staffMessages.Current;
		var settings = RpConfig.Current;
		var revision = reviewPolicyRevision;
		var access = StaffAccess.Get( Scene );
		var roleRevision = access?.AppliedRevision;
		bool CurrentSender() => staffMessagesLoaded && StaffParticipant( actor )
			&& CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, staffMessages.Current )
			&& ReferenceEquals( access, StaffAccess.Get( Scene ) ) && ReferenceEquals( roleRevision, access?.AppliedRevision )
			&& ReferenceEquals( revision, reviewPolicyRevision );

		if ( !CurrentSender() ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentSender() ) return;
			// This snapshot grants no send. Every submission still checks the live policy and account clock.
			var remainingMs = policy.Enabled ? StaffWaitMilliseconds( policy, account, RealTime.NowDouble ) ?? -1 : -1;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveStaffSendLimits( actor.Id, request, policy.MaxMessageLength, remainingMs );
		}
	}

	private void ShowStaffMessageStatus( Connection actor, bool french )
	{
		if ( !BeginStaffMessageRequest( actor, french ) ) return;
		var policy = staffMessages.Current;
		var wait = StaffWaitMilliseconds( policy, actor.SteamId.Value, RealTime.NowDouble ) is int milliseconds
			? $"{milliseconds} ms" : (french ? "indisponible" : "unavailable");
		StaffDelivery( actor, french
			? $"Messagerie du personnel : {(policy.Enabled ? "activée" : "désactivée")} | Maximum : {policy.MaxMessageLength} unités UTF-16 | Délai restant : {wait}"
			: $"Staff messaging: {(policy.Enabled ? "enabled" : "disabled")} | Maximum: {policy.MaxMessageLength} characters | Cooldown remaining: {wait}",
			() => StaffParticipant( actor ) && ReferenceEquals( policy, staffMessages.Current ) );
	}

	// Only incoming offers consult this preference. Inbox access and outgoing requests use CurrentReviewer.
	private sealed record ReviewPause( object Admission, double? StartedAt = null, int DurationSeconds = 0 );
	private readonly Dictionary<Guid, ReviewPause> pausedReviews = new();

	// Null is an indefinite pause. An unavailable clock never opens a timed pause early.
	private int? ReviewPauseRemaining( Connection actor, object admission, double now, bool retireExpired = true )
	{
		if ( !pausedReviews.TryGetValue( actor.Id, out var pause ) || !ReferenceEquals( pause.Admission, admission ) ) return 0;
		if ( pause.StartedAt is not double start ) return null;
		if ( !double.IsFinite( now ) || now < start ) return -1;
		var until = start + pause.DurationSeconds;
		if ( now < until ) return Math.Min( pause.DurationSeconds, (int)Math.Ceiling( until - now ) );
		if ( retireExpired ) pausedReviews.Remove( actor.Id );
		return 0;
	}

	private void SendReviewPause( Connection actor, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) || !CurrentReportAuthor( actor, admission, account ) ) return;

		var settings = RpConfig.Current;
		var access = StaffAccess.Get( Scene );
		var roleRevision = access?.AppliedRevision;
		if ( !staffMessagesLoaded && StaffParticipant( actor ) ) LoadStaffMessages();
		var policy = staffMessages.Current;
		var revision = reviewPolicyRevision;
		bool CurrentReader() => CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, staffMessages.Current )
			&& ReferenceEquals( access, StaffAccess.Get( Scene ) ) && ReferenceEquals( roleRevision, access?.AppliedRevision )
			&& ReferenceEquals( revision, reviewPolicyRevision );

		if ( !CurrentReader() ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			var eligible = staffMessagesLoaded && policy.AllowReviewRequests && CurrentReviewer( actor, admission, account );
			if ( !CurrentReader() ) return;
			var now = RealTime.NowDouble;
			var seconds = -2;
			if ( eligible && double.IsFinite( now ) && now >= 0 )
			{
				seconds = ReviewPauseRemaining( actor, admission, now, retireExpired: false ) switch
				{
					null => -1,
					int remaining when remaining >= 0 => remaining,
					_ => -2
				};
			}
			if ( eligible ) staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveReviewPause( actor.Id, request, seconds );
		}
	}

	private bool AcceptsReviews( Connection actor, object admission ) =>
		ReviewPauseRemaining( actor, admission, RealTime.NowDouble ) == 0;

	private static string ReviewBreakStatus( int seconds, bool french ) => french
		? $"Nouvelles demandes de deuxième avis en pause encore {seconds} s."
		: $"New second-review requests paused for {seconds} s more.";

	private void PauseReviewRequestsForFiveMinutes( Connection actor, bool french ) =>
		ReviewAvailability( actor, null, french, breakSeconds: 300 );

	private void PauseReviewRequestsForFifteenMinutes( Connection actor, bool french ) =>
		ReviewAvailability( actor, null, french, breakSeconds: 900 );

	private void ReviewAvailability( Connection actor, bool? available, bool french, int breakSeconds = 0 )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;

		// An immediate pause must work even if the response is throttled.
		if ( available == false && CurrentReviewer( actor, admission, account ) && Current == this )
			pausedReviews[actor.Id] = new( admission );
		if ( !BeginStaffMessageRequest( actor, french ) ) return;
		var allowed = CurrentReviewer( actor, admission, account );
		if ( !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;
		var settings = RpConfig.Current;
		var access = StaffAccess.Get( Scene );
		var roles = access?.AppliedRevision;
		var policy = staffMessages.Current;
		var revision = reviewPolicyRevision;
		bool CurrentAccess() => CurrentReviewer( actor, admission, account ) == allowed
			&& CurrentReportAuthor( actor, admission, account ) && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( access, StaffAccess.Get( Scene ) ) && ReferenceEquals( roles, access?.AppliedRevision )
			&& ReferenceEquals( policy, staffMessages.Current ) && ReferenceEquals( revision, reviewPolicyRevision );
		if ( !allowed || !policy.AllowReviewRequests )
		{
			var prior = pausedReviews.GetValueOrDefault( actor.Id );
			StaffDelivery( actor, french ? "Demandes de deuxième avis indisponibles." : "Second-review requests unavailable.",
				() => CurrentAccess() && ReferenceEquals( prior, pausedReviews.GetValueOrDefault( actor.Id ) ) );
			return;
		}

		if ( available == true ) pausedReviews.Remove( actor.Id );
		var now = RealTime.NowDouble;
		var remaining = ReviewPauseRemaining( actor, admission, now );
		bool CanStartAt( double time ) => double.IsFinite( time + breakSeconds ) && time + breakSeconds > time;
		var failedStart = breakSeconds > 0 && remaining == 0 && !CanStartAt( now );
		if ( breakSeconds > 0 && remaining == 0 )
		{
			if ( failedStart )
				remaining = -1;
			else
			{
				pausedReviews[actor.Id] = new( admission, now, breakSeconds );
				remaining = breakSeconds;
			}
		}
		var pause = pausedReviews.GetValueOrDefault( actor.Id );
		bool CurrentPause()
		{
			if ( !CurrentAccess()
				|| !ReferenceEquals( pause, pausedReviews.GetValueOrDefault( actor.Id ) ) ) return false;
			var deliveredAt = RealTime.NowDouble;
			var current = ReviewPauseRemaining( actor, admission, deliveredAt, retireExpired: false );
			// A failed timed start leaves no pause to supply the clock error.
			if ( failedStart ) return current == 0 && !CanStartAt( deliveredAt );
			return current == remaining;
		}
		if ( remaining is > 0 )
		{
			StaffDelivery( actor, ReviewBreakStatus( remaining.Value, french ), CurrentPause );
			return;
		}
		if ( remaining == -1 )
		{
			StaffDelivery( actor, french ? "Durée de la pause indisponible." : "Review break time unavailable.", CurrentPause );
			return;
		}
		StaffDelivery( actor, remaining == 0
			? (french ? "Vous acceptez les nouvelles demandes de deuxième avis pour cette session."
				: "Accepting new second-review requests for this session.")
			: (french ? "Nouvelles demandes de deuxième avis en pause pour cette session."
				: "New second-review requests paused for this session."), CurrentPause );
	}

	private bool CurrentReviewer( Connection actor, object admission, long account ) =>
		Current == this && StaffParticipant( actor )
		&& Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
		&& Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" )
		&& CurrentReportAuthor( actor, admission, account );


	// Only a completed private send creates a receipt. Recheck both participants without touching claim clocks.
	private bool ReviewSenderCurrent( SessionReport.ClaimState claim )
	{
		var sender = Connection.Find( claim.SessionId );
		return sender is { IsActive: true } && CurrentReviewer( sender, claim.Admission, sender.SteamId.Value )
			&& claim.IsActiveAt( RealTime.NowDouble );
	}

	private void PruneReviewRequests()
	{
		for ( var page = 1; page <= reports.Count; page++ )
		{
			var report = reports.AtPage( page );
			if ( report.Reviewers is not { Count: > 0 } inbox ) continue;
			if ( !staffMessages.Current.AllowReviewRequests || report.Claim is not { } claim || !ReviewSenderCurrent( claim ) )
			{
				inbox.Clear();
				continue;
			}

			foreach ( var pair in inbox.ToArray() )
			{
				var receipt = pair.Value;
				if ( !ReferenceEquals( receipt.Settings, RpConfig.Current ) || receipt.Length > staffMessages.Current.MaxMessageLength
					|| Connection.Find( pair.Key ) is not { IsActive: true } reviewer
					|| !CurrentReviewer( reviewer, receipt.Admission, receipt.Account ) )
					inbox.Remove( pair.Key );
			}
		}
	}

	private sealed record OutgoingInvitations( Guid ReportId, SessionReport.ClaimState Claim,
		Dictionary<Guid, SessionReport.ReviewReceipt> Receipts );
	private sealed record ReviewCancellation( Guid Token, object Admission, long Account, double IssuedAt,
		List<OutgoingInvitations> Rows );
	private readonly Dictionary<Guid, ReviewCancellation> reviewCancellations = new();

	private void SendReviewCancellation( Connection actor, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var previous = reviewCancellations.GetValueOrDefault( actor.Id );
		if ( !BeginStaffMessageRequest( actor, false ) || !CurrentReportAuthor( actor, admission, account ) ) return;
		var revision = reviewPolicyRevision;
		var policy = staffMessages.Current;
		var settings = RpConfig.Current;
		if ( !policy.AllowReviewRequests || !CurrentReviewer( actor, admission, account ) ) return;

		IEnumerable<OutgoingInvitations> PendingInvitations()
		{
			for ( var page = 1; page <= reports.Count; page++ )
			{
				var report = reports.AtPage( page );
				if ( report?.Claim is not { } claim || claim.SessionId != actor.Id || !ReferenceEquals( claim.Admission, admission )
					|| !claim.IsActiveAt( RealTime.NowDouble ) || report.Reviewers is not { Count: > 0 } inbox ) continue;

				var pending = new Dictionary<Guid, SessionReport.ReviewReceipt>();
				foreach ( var pair in inbox.ToArray() )
				{
					var receipt = pair.Value;
					if ( ReferenceEquals( receipt.Settings, settings ) && receipt.Length <= policy.MaxMessageLength
						&& Connection.Find( pair.Key ) is { IsActive: true } reviewer
						&& CurrentReviewer( reviewer, receipt.Admission, receipt.Account ) )
						pending.Add( pair.Key, receipt );
				}
				if ( pending.Count > 0 ) yield return new( report.Id, claim, pending );
			}
		}

		bool CurrentSender() => CurrentReviewer( actor, admission, account ) && Current == this
			&& ReferenceEquals( revision, reviewPolicyRevision ) && ReferenceEquals( policy, staffMessages.Current )
			&& ReferenceEquals( settings, RpConfig.Current );

		var rows = PendingInvitations().ToList();
		bool StillActive( double at )
		{
			foreach ( var row in rows )
			{
				var report = reports.FindOpen( row.ReportId, out _ );
				if ( !ReferenceEquals( report?.Claim, row.Claim ) || !row.Claim.IsActiveAt( at )
					|| row.Receipts.Any( pair => !ReferenceEquals( report.Reviewers?.GetValueOrDefault( pair.Key ), pair.Value ) ) ) return false;
			}
			return true;
		}

		bool SameInvitations()
		{
			var index = 0;
			foreach ( var current in PendingInvitations() )
			{
				if ( index >= rows.Count ) return false;
				var original = rows[index++];
				if ( original.ReportId != current.ReportId || !ReferenceEquals( original.Claim, current.Claim )
					|| original.Receipts.Count != current.Receipts.Count
					|| current.Receipts.Any( pair => !ReferenceEquals( original.Receipts.GetValueOrDefault( pair.Key ), pair.Value ) ) ) return false;
			}
			return index == rows.Count;
		}

		if ( !CurrentSender() ) return;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now + 10 <= now || !StillActive( now )
			|| !ReferenceEquals( previous, reviewCancellations.GetValueOrDefault( actor.Id ) ) ) return;

		var token = rows.Count == 0 ? Guid.Empty : Guid.NewGuid();
		ReviewCancellation staged = null;
		if ( rows.Count > 0 )
		{
			staged = new( token, admission, account, now, rows );
			reviewCancellations[actor.Id] = staged;
		}
		else reviewCancellations.Remove( actor.Id );

		using ( Rpc.FilterInclude( actor ) )
		{
			var current = CurrentSender() && SameInvitations() && CurrentSender();
			var delivery = RealTime.NowDouble;
			if ( !ReferenceEquals( staged, reviewCancellations.GetValueOrDefault( actor.Id ) ) ) return;
			if ( !current || !double.IsFinite( delivery ) || delivery < now || delivery >= now + 10 || !StillActive( delivery ) )
			{
				if ( staged is not null ) reviewCancellations.Remove( actor.Id );
				return;
			}
			ReceiveReviewCancellation( actor.Id, request, token, rows.Count );
		}
	}

	private bool CurrentReviewResult( Connection actor, object admission, long account, object revision ) =>
		ReferenceEquals( revision, reviewPolicyRevision ) && CurrentReviewer( actor, admission, account )
		&& Current == this && ReferenceEquals( revision, reviewPolicyRevision );

	private void ConfirmReviewBatch( Connection actor, Guid token, bool outgoing, bool french, Guid request )
	{
		if ( request == Guid.Empty || token == Guid.Empty || Current != this || actor is not { IsActive: true }
			|| !ProfileReady( actor ) || !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		if ( outgoing )
		{
			if ( reviewCancellations.TryGetValue( actor.Id, out var review ) && review.Token == token
				&& (!ReferenceEquals( review.Admission, admission ) || review.Account != account) ) return;
		}
		else if ( inboxDismissals.TryGetValue( actor.Id, out var dismissal ) && dismissal.Token == token
			&& (!ReferenceEquals( dismissal.Admission, admission ) || dismissal.Account != account) ) return;

		var changed = outgoing ? CommitReviewCancellation( actor, token, french )
			: CommitReviewDismissal( actor, token, french );
		if ( !CurrentReviewResult( actor, admission, account, revision ) ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentReviewResult( actor, admission, account, revision ) ) return;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveReviewBatchResult( actor.Id, request, changed );
		}
	}

	private void ConfirmReviewCancellation( Connection actor, Guid token, bool french ) =>
		CommitReviewCancellation( actor, token, french );

	private int CommitReviewCancellation( Connection actor, Guid token, bool french )
	{
		if ( token == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor )
			|| !reviewCancellations.TryGetValue( actor.Id, out var review ) || review.Token != token
			|| !ReferenceEquals( review.Admission, sessions[actor.Id] ) || review.Account != actor.SteamId.Value ) return -1;

		reviewCancellations.Remove( actor.Id );
		var revision = reviewPolicyRevision;
		if ( !staffMessages.Current.AllowReviewRequests || !CurrentReviewer( actor, review.Admission, review.Account )
			|| Current != this || !ReferenceEquals( revision, reviewPolicyRevision ) ) return -1;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now < review.IssuedAt || now >= review.IssuedAt + 10 ) return -1;

		// Each resend creates a different receipt. Leave later deliveries and live dispatches alone.
		var cancelled = 0;
		foreach ( var row in review.Rows )
		{
			var report = reports.FindOpen( row.ReportId, out _ );
			if ( !ReferenceEquals( report?.Claim, row.Claim ) || !row.Claim.IsActiveAt( now )
				|| report.Reviewers is not { } inbox ) continue;
			var removed = false;
			foreach ( var pair in row.Receipts )
				if ( ReferenceEquals( pair.Value.Settings, RpConfig.Current )
					&& ReferenceEquals( inbox.GetValueOrDefault( pair.Key ), pair.Value ) )
					removed |= inbox.Remove( pair.Key );
			if ( removed ) cancelled++;
		}
		ReportReply( actor, french ? $"Signalements avec demandes de deuxième avis annulées : {cancelled}."
			: $"Reports with outgoing review requests cancelled: {cancelled}.",
			current: () => Current == this && CurrentReportAuthor( actor, review.Admission, review.Account ) );
		return cancelled;
	}

	private void CancelOwnReviewRequests( Connection actor, string id, bool french ) =>
		CancelOwnReviewRequests( actor, id, french, Guid.Empty );

	private void CancelOwnReviewRequests( Connection actor, string id, bool french, Guid request )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var report = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var claim = report?.Claim;
		var dispatch = report?.ReviewDispatch;
		// Capture only this claimant's deliveries before policy checks can re-enter the host.
		var mine = claim is not null && claim.SessionId == actor.Id && ReferenceEquals( claim.Admission, admission );
		var pending = mine ? report.Reviewers?.ToArray() : null;
		var revision = reviewPolicyRevision;
		var loaded = staffMessagesLoaded;
		void Finish( int stopped )
		{
			if ( request == Guid.Empty || !CurrentReviewResult( actor, admission, account, revision ) ) return;
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentReviewResult( actor, admission, account, revision ) ) return;
				staffSnapshotAdmissions[actor.Id] = (admission, revision);
				ReceiveReviewCancellationResult( actor.Id, request, stopped );
			}
		}

		if ( !BeginStaffMessageRequest( actor, french ) || !CurrentReportAuthor( actor, admission, account ) )
		{
			Finish( -1 );
			return;
		}
		if ( !loaded && pending is null && dispatch is null ) revision = reviewPolicyRevision;
		if ( !mine || !CurrentReviewer( actor, admission, account ) || !staffMessages.Current.AllowReviewRequests
			|| !ReferenceEquals( reports.FindOpen( report.Id, out _ ), report ) || !ReferenceEquals( report.Claim, claim )
			|| !claim.IsActiveAt( RealTime.NowDouble )
			|| (request != Guid.Empty && !ReferenceEquals( revision, reviewPolicyRevision )) )
		{
			if ( Current == this && CurrentReportAuthor( actor, admission, account ) )
				ReportReply( actor, french ? "Annulation indisponible." : "Cancellation unavailable.",
					current: () => Current == this && CurrentReportAuthor( actor, admission, account ) );
			Finish( -1 );
			return;
		}

		var cancelled = dispatch is not null && ReferenceEquals( report.ReviewDispatch, dispatch );
		if ( cancelled ) report.ReviewDispatch = null;
		// Count the stopped dispatch once, never estimate its undelivered recipients.
		var count = cancelled ? 1 : 0;
		if ( pending is not null && report.Reviewers is { } inbox )
		{
			foreach ( var pair in pending )
				if ( ReferenceEquals( inbox.GetValueOrDefault( pair.Key ), pair.Value ) && inbox.Remove( pair.Key ) ) count++;
		}

		ReportReply( actor, count > 0
			? (french ? "Demandes de deuxième avis annulées. Vous gardez le signalement." : "Review requests cancelled. You still hold the claim.")
			: (french ? "Aucune demande de deuxième avis à annuler." : "No outstanding review requests to cancel."),
			current: () => CurrentReviewResult( actor, admission, account, revision )
				&& ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
				&& ReferenceEquals( report.Claim, claim ) && claim.IsActiveAt( RealTime.NowDouble )
				&& (count > 0 || (report.ReviewDispatch is null && report.Reviewers is not { Count: > 0 })) );
		Finish( count );
	}

	private void AcknowledgeOwnReviewRequest( Connection actor, string id, bool french ) =>
		RespondToReviewRequest( actor, id, french, decline: false );

	private void DeclineOwnReviewRequest( Connection actor, string id, bool french ) =>
		RespondToReviewRequest( actor, id, french, decline: true );

	private bool ReviewStillAbsent( Guid reportId, Guid reviewerId ) =>
		reports.FindOpen( reportId, out _ )?.Reviewers?.ContainsKey( reviewerId ) != true;

	private void RespondToReviewRequest( Connection actor, string id, bool french, bool decline )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var report = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var claim = report?.Claim;
		var receipt = report?.Reviewers?.GetValueOrDefault( actor.Id );
		var sender = claim is null ? null : Connection.Find( claim.SessionId );
		var senderAccount = sender?.SteamId.Value ?? 0;
		if ( !BeginStaffMessageRequest( actor, french ) || Current != this || !CurrentReportAuthor( actor, admission, account ) ) return;

		var revision = reviewPolicyRevision;
		var policy = staffMessages.Current;
		bool CurrentRecipient() => CurrentReviewResult( actor, admission, account, revision );
		var available = receipt is not null && claim is not null && sender is { IsActive: true }
			&& senderAccount != account && policy.AllowReviewRequests && receipt.Length <= policy.MaxMessageLength
			&& ReferenceEquals( receipt.Admission, admission ) && receipt.Account == account
			&& CurrentReviewer( actor, admission, account ) && CurrentReviewer( sender, claim.Admission, senderAccount )
			&& CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( policy, staffMessages.Current ) && ReferenceEquals( receipt.Settings, RpConfig.Current )
			&& ReferenceEquals( reports.FindOpen( report.Id, out _ ), report ) && ReferenceEquals( report.Claim, claim )
			&& claim.IsActiveAt( RealTime.NowDouble ) && ReferenceEquals( report.Reviewers?.GetValueOrDefault( actor.Id ), receipt );

		bool CurrentClaimant() => CurrentReviewer( sender, claim.Admission, senderAccount )
			&& CurrentRecipient() && ReferenceEquals( policy, staffMessages.Current )
			&& ReferenceEquals( receipt.Settings, RpConfig.Current ) && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
			&& ReferenceEquals( report.ClaimAt( RealTime.NowDouble ), claim );
		bool CurrentAcknowledgment() => CurrentClaimant() && receipt.Acknowledged
			&& ReferenceEquals( report.Reviewers?.GetValueOrDefault( actor.Id ), receipt );

		if ( available && decline )
		{
			// Retire only this receipt before delivery. A reentrant resend owns its new receipt.
			available = report.Reviewers.Remove( actor.Id );
			if ( available )
				StaffDelivery( sender, receipt.RequestFrench
					? "Un membre du personnel ne peut pas donner de deuxième avis."
					: "A reviewer is unable to help with your second-review request.", CurrentClaimant );
		}
		else if ( available && !receipt.Acknowledged )
		{
			// Mark before delivery, preserving the exact receipt for dismissal or cancellation.
			receipt.Acknowledged = true;
			StaffDelivery( sender, receipt.RequestFrench
				? "Un membre du personnel a vu votre demande de deuxième avis."
				: "A reviewer has seen your second-review request.", CurrentAcknowledgment );
		}
		if ( Current != this || !CurrentReportAuthor( actor, admission, account ) ) return;
		if ( available && decline )
		{
			ReportReply( actor, french ? "Demande déclinée et retirée de votre boîte."
				: "Review request declined and removed from your inbox.",
				current: () => CurrentRecipient() && ReviewStillAbsent( report.Id, actor.Id ) );
			return;
		}
		ReportReply( actor, available
			? (french ? "Réception confirmée. La demande reste dans votre boîte." : "Acknowledged. The request remains in your inbox.")
			: (french ? "Demande indisponible." : "Review request unavailable."),
			current: () => available ? CurrentAcknowledgment() : CurrentRecipient() );
	}

	private void DismissOwnReviewRequest( Connection actor, string id, bool french )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var report = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var claim = report?.Claim;
		var receipt = report?.Reviewers?.GetValueOrDefault( actor.Id );
		if ( !BeginStaffMessageRequest( actor, french ) || !CurrentReportAuthor( actor, admission, account ) ) return;

		// An intervening resend creates a new receipt, even for the same claim and reviewer.
		var policy = staffMessages.Current;
		var removed = receipt is not null && claim is not null && policy.AllowReviewRequests
			&& ReferenceEquals( receipt.Admission, admission ) && receipt.Account == account
			&& receipt.Length <= policy.MaxMessageLength && ReviewSenderCurrent( claim )
			&& CurrentReviewer( actor, admission, account ) && ReferenceEquals( policy, staffMessages.Current )
			&& ReferenceEquals( receipt.Settings, RpConfig.Current ) && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
			&& ReferenceEquals( report.Claim, claim ) && claim.IsActiveAt( RealTime.NowDouble )
			&& report.Reviewers is { } inbox && ReferenceEquals( inbox.GetValueOrDefault( actor.Id ), receipt )
			&& inbox.Remove( actor.Id );

		if ( Current != this || !CurrentReportAuthor( actor, admission, account ) ) return;
		ReportReply( actor, removed
			? (french ? "Demande retirée de votre boîte de réception uniquement." : "Request dismissed from your inbox only.")
			: (french ? "Demande indisponible." : "Review request unavailable."),
			current: () => Current == this && CurrentReportAuthor( actor, admission, account )
				&& (!removed || ReviewStillAbsent( report.Id, actor.Id )) );
	}

	private sealed record InboxDismissal( Guid Token, object Admission, long Account, double IssuedAt,
		Dictionary<Guid, SessionReport.ReviewReceipt> Receipts );
	private readonly Dictionary<Guid, InboxDismissal> inboxDismissals = new();

	// A successful reload also retires reviews already in flight across an authority check.
	private object reviewPolicyRevision = new();

	private void InvalidateReviewTokens()
	{
		reviewPolicyRevision = new object();
		claimReleases.Clear();
		inboxDismissals.Clear();
		reviewCancellations.Clear();
	}

	private void AbandonReviewPreview( Connection actor, Guid token, bool outgoing )
	{
		if ( token == Guid.Empty || Current != this || !Application.IsDedicatedServer || !Networking.IsHost
			|| actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) || !Connection.All.Contains( actor ) ) return;

		// Backing out needs no new grants or request window. Only retire the exact preview shown.
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( outgoing )
		{
			if ( reviewCancellations.TryGetValue( actor.Id, out var review ) && review.Token == token
				&& ReferenceEquals( review.Admission, admission ) && review.Account == account )
				reviewCancellations.Remove( actor.Id );
		}
		else if ( inboxDismissals.TryGetValue( actor.Id, out var dismissal ) && dismissal.Token == token
			&& ReferenceEquals( dismissal.Admission, admission ) && dismissal.Account == account )
			inboxDismissals.Remove( actor.Id );
	}

	private void SendReviewDismissal( Connection actor, Guid request )
	{
		if ( request != Guid.Empty ) ShowMyReviewRequests( actor, 1, false, request, dismissal: true );
	}

	private void ConfirmReviewDismissal( Connection actor, Guid token, bool french ) =>
		CommitReviewDismissal( actor, token, french );

	private int CommitReviewDismissal( Connection actor, Guid token, bool french )
	{
		if ( Current != this || token == Guid.Empty || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor )
			|| !inboxDismissals.TryGetValue( actor.Id, out var review ) || review.Token != token
			|| !ReferenceEquals( review.Admission, sessions[actor.Id] ) || review.Account != actor.SteamId.Value ) return -1;

		// Only the exact one-use token can confirm immediately after the throttled review.
		inboxDismissals.Remove( actor.Id );
		var revision = reviewPolicyRevision;
		bool InWindow( double now ) => ReferenceEquals( revision, reviewPolicyRevision )
			&& now >= review.IssuedAt && now < review.IssuedAt + 10;
		var policy = staffMessages.Current;
		var settings = RpConfig.Current;
		if ( !InWindow( RealTime.NowDouble ) || !policy.AllowReviewRequests
			|| !CurrentReviewer( actor, review.Admission, review.Account ) ) return -1;

		var pending = new List<(SessionReport Report, SessionReport.ClaimState Claim, SessionReport.ReviewReceipt Receipt)>();
		foreach ( var pair in review.Receipts )
		{
			var report = reports.FindOpen( pair.Key, out _ );
			if ( report?.Claim is not { } claim || !ReferenceEquals( report.Reviewers?.GetValueOrDefault( actor.Id ), pair.Value )
				|| !ReferenceEquals( pair.Value.Settings, settings ) || pair.Value.Length > policy.MaxMessageLength
				|| !ReviewSenderCurrent( claim ) ) continue;
			pending.Add( (report, claim, pair.Value) );
		}

		if ( !CurrentReviewer( actor, review.Admission, review.Account ) || Current != this
			|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, staffMessages.Current ) ) return -1;
		var now = RealTime.NowDouble;
		if ( !InWindow( now ) ) return -1;
		var removed = 0;
		foreach ( var row in pending )
		{
			if ( ReferenceEquals( reports.FindOpen( row.Report.Id, out _ ), row.Report )
				&& ReferenceEquals( row.Report.Claim, row.Claim ) && row.Claim.IsActiveAt( now )
				&& row.Report.Reviewers is { } inbox && ReferenceEquals( inbox.GetValueOrDefault( actor.Id ), row.Receipt )
				&& inbox.Remove( actor.Id ) ) removed++;
		}
		ReportReply( actor, french ? $"Demandes retirées de votre boîte uniquement : {removed}."
			: $"Requests dismissed from your inbox only: {removed}.",
			current: () => Current == this && CurrentReportAuthor( actor, review.Admission, review.Account ) );
		return removed;
	}

	private void ShowMyReviewRequests( Connection actor, int page, bool french, Guid request = default, bool dismissal = false )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var previous = dismissal ? inboxDismissals.GetValueOrDefault( actor.Id ) : null;
		if ( !BeginStaffMessageRequest( actor, french ) || !CurrentReportAuthor( actor, admission, account ) ) return;
		var revision = reviewPolicyRevision;
		var policy = staffMessages.Current;
		var settings = RpConfig.Current;
		if ( !policy.AllowReviewRequests || !CurrentReviewer( actor, admission, account ) )
		{
			bool SameContext() => Current == this && CurrentReportAuthor( actor, admission, account )
				&& ReferenceEquals( revision, reviewPolicyRevision ) && ReferenceEquals( policy, staffMessages.Current )
				&& ReferenceEquals( settings, RpConfig.Current );
			if ( SameContext() )
				ReportReply( actor, french ? "Demandes de deuxième avis indisponibles." : "Review requests unavailable.",
					current: () => SameContext() && (!policy.AllowReviewRequests || !CurrentReviewer( actor, admission, account ))
						&& SameContext() );
			return;
		}

		const int size = 3;
		var rows = new List<(SessionReport Report, SessionReport.ClaimState Claim, SessionReport.ReviewReceipt Receipt)>( size );
		var count = 0;
		SessionReport.ReviewReceipt Received( SessionReport report ) =>
			report.Reviewers is { } inbox && inbox.TryGetValue( actor.Id, out var receipt )
			&& ReferenceEquals( receipt.Admission, admission ) && receipt.Account == account
			&& ReferenceEquals( receipt.Settings, settings ) && receipt.Length <= policy.MaxMessageLength ? receipt : null;

		IEnumerable<(SessionReport Report, SessionReport.ClaimState Claim, SessionReport.ReviewReceipt Receipt)> PendingReviews()
		{
			for ( var index = 1; index <= reports.Count; index++ )
			{
				var report = reports.AtPage( index );
				if ( Received( report ) is not { } receipt || report.Claim is not { } claim || !ReviewSenderCurrent( claim )
					|| !ReferenceEquals( report.Claim, claim ) ) continue;
				yield return (report, claim, receipt);
			}
		}

		foreach ( var row in PendingReviews() )
		{
			if ( dismissal || count / size + 1 == page ) rows.Add( row );
			count++;
		}

		bool CurrentRows()
		{
			if ( !CurrentReviewer( actor, admission, account ) || !ReferenceEquals( settings, RpConfig.Current )
				|| !ReferenceEquals( policy, staffMessages.Current ) ) return false;
			foreach ( var row in rows )
				if ( !ReferenceEquals( reports.FindOpen( row.Report.Id, out _ ), row.Report )
					|| !ReferenceEquals( row.Report.Claim, row.Claim ) || !row.Claim.IsActiveAt( RealTime.NowDouble )
					|| !ReferenceEquals( Received( row.Report ), row.Receipt ) ) return false;
			return true;
		}
		if ( !CurrentRows() ) return;

		var pages = (count + size - 1) / size;
		bool CurrentSelection()
		{
			if ( !ReferenceEquals( revision, reviewPolicyRevision ) || !CurrentRows() ) return false;
			var total = 0;
			var slot = 0;
			foreach ( var row in PendingReviews() )
			{
				var rowPage = total / size + 1;
				total++;
				if ( !dismissal && rowPage != page ) continue;
				// A resend can have identical values but belongs to a different invitation.
				if ( slot >= rows.Count || !ReferenceEquals( rows[slot].Report, row.Report )
					|| !ReferenceEquals( rows[slot].Claim, row.Claim ) || !ReferenceEquals( rows[slot].Receipt, row.Receipt ) ) return false;
				slot++;
			}
			return slot == rows.Count && (request != Guid.Empty || rows.Count == 0 || (total + size - 1) / size == pages)
				&& CurrentRows() && Current == this && ReferenceEquals( revision, reviewPolicyRevision );
		}

		if ( dismissal )
		{
			var now = RealTime.NowDouble;
			if ( Current != this || !ReferenceEquals( revision, reviewPolicyRevision )
				|| !double.IsFinite( now ) || now + 10 <= now
				|| !ReferenceEquals( previous, inboxDismissals.GetValueOrDefault( actor.Id ) ) ) return;

			var token = rows.Count == 0 ? Guid.Empty : Guid.NewGuid();
			InboxDismissal staged = null;
			if ( rows.Count > 0 )
			{
				staged = new( token, admission, account, now, rows.ToDictionary( row => row.Report.Id, row => row.Receipt ) );
				inboxDismissals[actor.Id] = staged;
			}
			else inboxDismissals.Remove( actor.Id );

			using ( Rpc.FilterInclude( actor ) )
			{
				var current = CurrentSelection();
				var delivery = RealTime.NowDouble;
				// A nested request owns its own token, even for the same reviewer and receipts.
				if ( !ReferenceEquals( staged, inboxDismissals.GetValueOrDefault( actor.Id ) ) ) return;
				if ( !current || !double.IsFinite( delivery ) || delivery < now || delivery >= now + 10 )
				{
					if ( staged is not null ) inboxDismissals.Remove( actor.Id );
					return;
				}
				ReceiveReviewDismissal( actor.Id, request, token, rows.Count );
			}
			return;
		}

		if ( request != Guid.Empty )
		{
			string Id( int slot ) => slot < rows.Count ? rows[slot].Report.Id.ToString( "N" ) : "";
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentSelection() ) return;
				ReceiveReviewRequestChoices( actor.Id, request, Id( 0 ), Id( 1 ), Id( 2 ) );
			}
			return;
		}

		if ( rows.Count == 0 )
		{
			ReportReply( actor, french ? "Aucune demande de deuxième avis sur cette page." : "No review requests on this page.",
				current: CurrentSelection );
			return;
		}

		var heading = french ? $"Deuxièmes avis demandés {page}/{pages} | Aucune attribution"
			: $"Second review requests {page}/{pages} | No assignment";
		ReportReply( actor, heading + "\n" + string.Join( "\n", rows.Select( row => row.Report.Id.ToString( "N" ) ) ),
			current: CurrentSelection );
	}
	private void AskForReportAssistance( Connection actor, string id, bool french ) =>
		HandleReportAssistance( actor, id, french, statusOnly: false );

	private void HandleReportAssistance( Connection actor, string id, bool french, bool statusOnly, Guid? request = null )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var report = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var claim = report?.Claim;
		var typedSend = request.HasValue && !statusOnly;
		var loaded = staffMessagesLoaded;
		var priorRevision = reviewPolicyRevision;
		var owned = typedSend && claim is not null && claim.SessionId == actor.Id && ReferenceEquals( claim.Admission, admission )
			&& claim.IsActiveAt( RealTime.NowDouble );
		var admitted = BeginStaffMessageRequest( actor, french );
		if ( Current != this || !CurrentReportAuthor( actor, admission, account ) || (!admitted && !typedSend)
			|| (typedSend && loaded && !ReferenceEquals( priorRevision, reviewPolicyRevision )) ) return;
		var policy = staffMessages.Current;
		var settings = RpConfig.Current;
		var revision = reviewPolicyRevision;
		var access = request.HasValue ? StaffAccess.Get( Scene ) : null;
		var roleRevision = access?.AppliedRevision;
		bool SameRevision() => ReferenceEquals( revision, reviewPolicyRevision )
			&& ReferenceEquals( access, StaffAccess.Get( Scene ) ) && ReferenceEquals( roleRevision, access?.AppliedRevision );
		bool SameClaim() => report is not null && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
			&& ReferenceEquals( report.Claim, claim ) && claim is not null && claim.IsActiveAt( RealTime.NowDouble );
		object dispatch = null;
		void FinishDispatch( int invitations )
		{
			if ( !typedSend || request is not Guid nonce ) return;
			var expectedDispatch = report?.ReviewDispatch;
			bool CurrentReceipt() => CurrentAssistanceReader() && (!owned || SameClaim())
				&& ReferenceEquals( report?.ReviewDispatch, expectedDispatch )
				&& (invitations < 0 || (owned && ReferenceEquals( expectedDispatch, dispatch )));
			if ( !CurrentReceipt() ) return;
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentReceipt() ) return;
				if ( dispatch is not null && ReferenceEquals( report.ReviewDispatch, dispatch ) ) report.ReviewDispatch = null;
				staffSnapshotAdmissions[actor.Id] = (admission, revision);
				ReceiveReviewDispatch( actor.Id, nonce, invitations );
			}
		}
		if ( !admitted )
		{
			FinishDispatch( -1 );
			return;
		}
		bool CurrentAssistanceReader() => CurrentReviewer( actor, admission, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, staffMessages.Current )
			&& SameRevision();

		void SendReadiness( bool available, int waitMs )
		{
			if ( request is not Guid nonce || !CurrentAssistanceReader() ) return;
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentAssistanceReader() ) return;
				if ( waitMs >= 0 )
				{
					if ( !CanRequest() || EligibleReviewers().Any() != available || !CanRequest()
						|| !SameRevision() || Current != this ) return;
					if ( StaffWaitMilliseconds( policy, account, RealTime.NowDouble ) is not int remaining ) return;
					waitMs = remaining;
					staffSnapshotAdmissions[actor.Id] = (admission, revision);
				}
				ReceiveReviewReadiness( actor.Id, nonce, available, waitMs );
			}
		}
		bool WillAccept( Connection peer, object session ) => request.HasValue
			? ReviewPauseRemaining( peer, session, RealTime.NowDouble, retireExpired: false ) == 0
			: AcceptsReviews( peer, session );
		bool CanRequest() => claim is not null && claim.SessionId == actor.Id && ReferenceEquals( claim.Admission, admission )
			&& CurrentReviewer( actor, admission, account ) && ReferenceEquals( settings, RpConfig.Current )
			&& staffMessagesLoaded && ReferenceEquals( policy, staffMessages.Current ) && policy.AllowReviewRequests
			&& (!typedSend || SameRevision()) && SameClaim();

		void Unavailable()
		{
			if ( typedSend ) FinishDispatch( -1 );
			else if ( request.HasValue ) SendReadiness( false, -1 );
			else if ( Current == this && CurrentReportAuthor( actor, admission, account ) )
				StaffDelivery( actor, french ? "Demande de renfort indisponible." : "Review request unavailable." );
		}
		if ( !CanRequest() || (typedSend && (!owned || report.ReviewDispatch is not null)) )
		{
			Unavailable();
			return;
		}

		var text = french ? $"Deuxième avis demandé pour le signalement {report.Id:N}"
			: $"Second review requested for report {report.Id:N}";
		bool WithinLimits( double now ) => double.IsFinite( now ) && policy.CanSend( text, StaffElapsedMilliseconds( account, now ) );
		if ( statusOnly ? !policy.CanSend( text, null ) : !WithinLimits( RealTime.NowDouble ) )
		{
			Unavailable();
			return;
		}

		IEnumerable<(Connection Owner, object Admission, long Account)> EligibleReviewers()
		{
			foreach ( var peer in Connection.All.ToArray() )
			{
				if ( peer is not { IsActive: true } || peer.Id == actor.Id || peer.SteamId.Value == account
					|| !sessions.TryGetValue( peer.Id, out var session ) ) continue;
				var recipientAccount = peer.SteamId.Value;
				if ( CurrentReviewer( peer, session, recipientAccount ) && WillAccept( peer, session ) )
					yield return (peer, session, recipientAccount);
			}
		}
		var reviewers = EligibleReviewers().ToList();

		if ( statusOnly )
		{
			reviewers.RemoveAll( peer => !CurrentReviewer( peer.Owner, peer.Admission, peer.Account ) );
			if ( !CanRequest() )
			{
				SendReadiness( false, -1 );
				return;
			}
			var available = reviewers.Any( peer => peer.Owner.IsActive
				&& ReferenceEquals( sessions.GetValueOrDefault( peer.Owner.Id ), peer.Admission )
				&& (!request.HasValue || CurrentReportAuthor( peer.Owner, peer.Admission, peer.Account ))
				&& WillAccept( peer.Owner, peer.Admission ) );
			var sampled = RealTime.NowDouble;
			if ( StaffWaitMilliseconds( policy, account, sampled ) is not int wait || (wait == 0 && !WithinLimits( sampled )) )
			{
				Unavailable();
				return;
			}
			if ( request.HasValue )
			{
				SendReadiness( available, wait );
				return;
			}
			StaffDelivery( actor, french
				? $"Demande de deuxième avis | Autre membre disponible : {(available ? "oui" : "non")} | Délai restant : {wait} ms"
				: $"Second review | Another reviewer available: {(available ? "yes" : "no")} | Cooldown remaining: {wait} ms", CanRequest );
			return;
		}

		int invitations = 0;
		try
		{
			foreach ( var peer in reviewers.Distinct() )
			{
				if ( !CurrentReviewer( peer.Owner, peer.Admission, peer.Account ) ) continue;
				if ( !CanRequest() ) return;
				if ( !CurrentReportAuthor( peer.Owner, peer.Admission, peer.Account )
					|| !AcceptsReviews( peer.Owner, peer.Admission ) ) continue;
				if ( dispatch is null )
				{
					var now = RealTime.NowDouble;
					if ( !WithinLimits( now ) || (typedSend && report.ReviewDispatch is not null) )
					{
						FinishDispatch( -1 );
						return;
					}
					RecordStaffSend( account, now );
					report.ReviewDispatch = dispatch = new object();
				}
				if ( !ReferenceEquals( report.ReviewDispatch, dispatch ) ) return;
				if ( !StaffDelivery( peer.Owner, text, () =>
					CurrentReviewer( peer.Owner, peer.Admission, peer.Account ) && CanRequest()
					&& ReferenceEquals( report.ReviewDispatch, dispatch )
					&& ReviewPauseRemaining( peer.Owner, peer.Admission, RealTime.NowDouble, retireExpired: false ) == 0 ) ) continue;
				if ( CurrentReviewer( peer.Owner, peer.Admission, peer.Account ) && CanRequest()
					&& CurrentReportAuthor( peer.Owner, peer.Admission, peer.Account )
					&& ReferenceEquals( report.ReviewDispatch, dispatch ) )
				{
					var receipt = new SessionReport.ReviewReceipt( peer.Admission, peer.Account, settings, text.Length ) { RequestFrench = french };
					report.RememberReview( claim, peer.Owner.Id, receipt );
					if ( typedSend && ReferenceEquals( report.Reviewers?.GetValueOrDefault( peer.Owner.Id ), receipt ) ) invitations++;
				}
			}
			if ( typedSend && CanRequest() ) FinishDispatch( invitations );
		}
		finally
		{
			if ( dispatch is not null && ReferenceEquals( report.ReviewDispatch, dispatch ) ) report.ReviewDispatch = null;
		}
		if ( !typedSend && dispatch is null && CanRequest() )
			StaffDelivery( actor, french ? "Aucun autre membre disponible pour cet examen." : "No other reviewer available." );
	}

	private void RecordStaffSend( long account, double now )
	{
		// Retain accepted timestamps across reconnects and changes to the configured interval.
		foreach ( var stale in lastStaffMessage.Where( item => now - item.Value >= 60 ).ToArray() )
			lastStaffMessage.Remove( stale.Key );
		lastStaffMessage[account] = now;
	}

	private void SendStaffDraft( Connection actor, string text, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;

		object revision = null;
		void RegisterDraft()
		{
			// A sender need not have opened the staff queue or checked limits first.
			revision = reviewPolicyRevision;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
		}
		var accepted = TrySendStaffMessage( actor, text, french, RegisterDraft );
		if ( !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;
		if ( revision is not null && !ReferenceEquals( revision, reviewPolicyRevision ) ) return;
		using ( Rpc.FilterInclude( actor ) )
			ReceiveStaffDraftResult( actor.Id, request, accepted );
	}

	private void SendStaffMessage( Connection actor, string text, bool french = false ) =>
		TrySendStaffMessage( actor, text, french );

	partial void LogStaffMessage( Connection sender, string text );
	private bool TrySendStaffMessage( Connection actor, string text, bool french, Action registerDraft = null )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return false;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginStaffMessageRequest( actor, french ) || !CurrentReportAuthor( actor, session, account )
			|| Current != this ) return false;
		registerDraft?.Invoke();
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) ) return false;
		var elapsed = StaffElapsedMilliseconds( account, now );
		var policy = staffMessages.Current;
		if ( !policy.CanSend( text, elapsed ) )
		{
			var feedback = french
				? $"Utilisez de 1 à {policy.MaxMessageLength} unités UTF-16 de texte brut et attendez {policy.MessageCooldownMilliseconds} ms entre deux messages."
				: $"Use 1–{policy.MaxMessageLength} plain characters and wait {policy.MessageCooldownMilliseconds} ms between messages.";
			if ( !policy.Enabled )
				feedback = french ? "La messagerie du personnel est désactivée." : "Staff messaging is disabled.";
			StaffDelivery( actor, feedback, () => StaffParticipant( actor ) && ReferenceEquals( policy, staffMessages.Current ) );
			return false;
		}

		RecordStaffSend( account, now );
		var message = $"Staff · {account}\n{text}";
		var delivered = false;
		foreach ( var recipient in Connection.All.Distinct().ToArray() )
		{
			if ( !CurrentReportAuthor( actor, session, account ) || !StaffParticipant( actor ) ) break;
			if ( recipient is not { IsActive: true } || !sessions.TryGetValue( recipient.Id, out var target ) ) continue;
			var targetAccount = recipient.SteamId.Value;
			if ( !StaffParticipant( recipient ) || !CurrentReportAuthor( recipient, target, targetAccount ) ) continue;
			if ( Current != this || !ReferenceEquals( policy, staffMessages.Current )
				|| !CurrentReportAuthor( actor, session, account ) ) break;
			if ( StaffDelivery( recipient, message, () => StaffParticipant( actor ) && StaffParticipant( recipient )
				&& CurrentReportAuthor( actor, session, account ) && CurrentReportAuthor( recipient, target, targetAccount )
				&& ReferenceEquals( policy, staffMessages.Current ) ) ) delivered = true;
		}
		if ( delivered ) LogStaffMessage( actor, text );
		return delivered;
	}
}

namespace DarkRPNext
{
	public static partial class RpConfig
	{
		static partial void ReadActiveStaffMessagePolicy( ref StaffMessagePolicy active ) =>
			active = GameManager.ActiveStaffMessagePolicy();
	}
}
