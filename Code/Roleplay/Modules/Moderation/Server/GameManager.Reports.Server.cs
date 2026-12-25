using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private readonly SessionReports reports = new();
	private bool reportPolicyAttempted;

	// One scene's explicit report actions only. Never retain a report or connection here.
	private enum ReportChange { Claimed, Released, Resolved, Withdrawn }
	private enum ReportOutcome { Unspecified, Handled, Duplicate, NoAction }
	private readonly record struct ReportHistoryEntry( ReportChange Action, Guid ReportId, double? At, string AuthorTag, ReportOutcome Outcome )
	{
		// Record equality must distinguish repeated actions even when their timestamps match.
		private object Identity { get; } = new();
	}
	private const int ReportHistoryLimit = 64;
	private readonly List<ReportHistoryEntry> reportHistory = new( ReportHistoryLimit );
	private double lastReportActionTime;

	// Scope each match to one case in this scene without keeping an account number in history.
	private readonly Guid reportSceneSalt = Guid.NewGuid();

	private string ResolutionTag( Guid id, long account ) =>
		Convert.ToBase64String( System.Security.Cryptography.SHA256.HashData(
			System.Text.Encoding.UTF8.GetBytes( $"{reportSceneSalt:N}/{id:N}/{account:X16}" ) ) );

	private void RecordReportAction( ReportChange action, Guid reportId, string authorTag = null, ReportOutcome outcome = ReportOutcome.Unspecified )
	{
		var now = RealTime.NowDouble;
		double? at = null;
		if ( double.IsFinite( now ) && now >= lastReportActionTime )
		{
			lastReportActionTime = now;
			at = now;
		}
		// A bad clock cannot undo a successful action or fabricate a timestamp.
		if ( reportHistory.Count == ReportHistoryLimit ) reportHistory.RemoveAt( 0 );
		reportHistory.Add( new( action, reportId, at, authorTag, outcome ) );
	}

	/// <summary>Reload submission limits for this dedicated scene without changing staff access.</summary>
	[ConCmd( "rp_reports_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload the dedicated report admission policy." )]
	public static void ReloadReportPolicy( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller?.IsHost != true
			|| Game.IsOnMenu || !Game.ActiveScene.IsValid() || Game.ActiveScene.IsDestroyed ) return;
		var manager = Current;
		if ( manager != null && manager.Scene == Game.ActiveScene ) manager.LoadReportPolicy();
	}

	private sealed record DetailSnapshot( Connection Owner, object Admission, long Account );
	private readonly Dictionary<Guid, DetailSnapshot> detailSnapshots = new();

	private void RetireDetailSnapshots()
	{
		foreach ( var pair in detailSnapshots.ToArray() )
		{
			// An earlier recipient may have reloaded policy or requested a fresh page.
			var snapshot = pair.Value;
			if ( !ReferenceEquals( detailSnapshots.GetValueOrDefault( pair.Key ), snapshot ) ) continue;
			detailSnapshots.Remove( pair.Key );
			if ( Current != this || snapshot.Owner.Id != pair.Key
				|| !CurrentReportAuthor( snapshot.Owner, snapshot.Admission, snapshot.Account ) || Current != this
				|| detailSnapshots.ContainsKey( pair.Key ) ) continue;
			try
			{
				using ( Rpc.FilterInclude( snapshot.Owner ) )
					ReceivePendingDetailsInvalidated( pair.Key );
			}
			catch ( Exception ) { Log.Warning( "Private report choice invalidation failed." ); }
		}
	}

	private void LoadReportPolicy()
	{
		// A bad file must not cause repeated disk reads or warnings on player requests.
		var firstAttempt = !reportPolicyAttempted;
		reportPolicyAttempted = true;
		if ( reports.TryReload( out var error ) )
		{
			claimReleases.Clear();
			if ( !reports.AllowStaffQueueAlerts ) queueAlerts.Clear();
			if ( !reports.AllowStaffQueueAlerts || !reports.CanRequestDetails ) answerAlerts.Clear();
			RetireDetailSnapshots();
			Log.Info( "Report admission policy loaded." );
		}
		else if ( firstAttempt ) Log.Warning( $"{error} Report submissions remain enabled with default limits." );
		else Log.Warning( $"{error} Report admission policy unchanged." );
	}

	private bool ActiveReporter( Connection actor ) =>
		Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& Scene.IsValid() && !Scene.IsDestroyed && Scene == Game.ActiveScene
		&& actor != null && actor.SteamId.Value > 0 && Connection.Find( actor.Id ) == actor
		&& Connection.All.Contains( actor ) && ProfileReady( actor )
		&& RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" ) && RpConfig.Current.Enabled( "Moderation" );

	partial void ReadMyReports( Connection owner, bool french, ref string message )
	{
		if ( !ActiveReporter( owner ) || !owner.IsActive ) return;
		var session = sessions[owner.Id];
		var account = owner.SteamId.Value;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !ActiveReporter( owner ) || !owner.IsActive || sessions[owner.Id] != session
			|| owner.SteamId.Value != account
			|| !reports.TryReadOwn( account, RealTime.NowDouble, out var count, out var limit, out var wait ) ) return;

		message = french ? $"Mes signalements ouverts : {count}/{limit}" : $"My open reports: {count}/{limit}";
		if ( wait > 0 ) message += french ? $" Délai restant : {wait} s." : $" Wait remaining: {wait}s.";
	}

	private static bool TryParseReportAccount( string text, out long account )
	{
		account = 0;
		return text is { Length: > 0 and <= 19 } && text[0] != '0'
			&& text.All( c => c >= '0' && c <= '9' ) && long.TryParse( text, out account );
	}

	private void ShowMyReportsForPlayer( Connection actor, string account, bool french, Guid request = default )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var reporter = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		var settings = RpConfig.Current;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		var policy = reports.CurrentPolicy;
		var visible = reports.ShowMyReports;
		bool CurrentLookup() => CurrentReportAuthor( actor, admission, reporter ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& visible == reports.ShowMyReports;
		if ( !CurrentLookup() ) return;
		if ( !visible )
		{
			if ( request != Guid.Empty ) return;
			ReportReply( actor, french ? "Signalements indisponibles." : "Reports unavailable.", current: CurrentLookup );
			return;
		}
		if ( !TryParseReportAccount( account, out var target ) || target == reporter )
		{
			if ( request != Guid.Empty ) return;
			ReportReply( actor, french ? "Indiquez le SteamID64 exact d’un autre joueur." : "Enter another player's exact SteamID64.",
				current: CurrentLookup );
			return;
		}

		// Open cases retain submission order, including ties in submission time.
		(int Count, Guid Latest) TargetSummary()
		{
			var matches = 0;
			var last = Guid.Empty;
			for ( var page = 1; page <= reports.Count; page++ )
			{
				var report = reports.AtPage( page );
				if ( report.Reporter != reporter || report.Target != target ) continue;
				matches++;
				last = report.Id;
			}
			return (matches, last);
		}

		var (count, latest) = TargetSummary();
		bool CurrentSummary() => CurrentLookup() && TargetSummary() == (count, latest);
		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentSummary() ) return;
				ReceiveOwnTargetSummary( actor.Id, request, count, count == 0 ? "" : latest.ToString( "N" ) );
			}
			return;
		}
		var message = french ? $"Mes signalements ouverts pour ce joueur : {count}" : $"My open reports for this player: {count}";
		if ( count > 0 ) message += french ? $" | Dernière référence : {latest:N}" : $" | Latest receipt: {latest:N}";
		ReportReply( actor, message, current: CurrentSummary );
	}

	private void SendReporterOptions( Connection actor, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) || !CurrentReportAuthor( actor, admission, account ) ) return;
		var settings = RpConfig.Current;
		if ( !reportPolicyAttempted ) LoadReportPolicy();

		// Personal lookup may remain available when new submissions are disabled.
		var policy = reports.CurrentPolicy;
		bool CurrentOptions() => CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy );
		if ( !CurrentOptions() ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentOptions() ) return;
			ReceiveReporterOptions( actor.Id, request, policy.Enabled, policy.ShowMyReports,
				policy.AllowHelpUpdates, policy.AllowClarifications, policy.AllowWithdrawal );
		}
	}

	private void ShowMyReportCapacity( Connection actor, bool french, Guid request = default )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, admission, account ) ) return;
		var originalSettings = request == Guid.Empty ? RpConfig.Current : null;
		var originalPolicy = request == Guid.Empty ? reports.CurrentPolicy : null;
		var available = reports.TryReadOwnCapacity( account, RealTime.NowDouble, out var slots, out var wait, out var enabled );
		bool CurrentCapacity()
		{
			if ( !CurrentReportAuthor( actor, admission, account ) || Current != this
				|| !ReferenceEquals( originalSettings, RpConfig.Current ) || !ReferenceEquals( originalPolicy, reports.CurrentPolicy ) ) return false;
			var readable = reports.TryReadOwnCapacity( account, RealTime.NowDouble, out var room, out var delay, out var active );
			return readable == available && (!readable || (room == slots && delay == wait && active == enabled));
		}
		void ReplyCapacity( string text ) => ReportReply( actor, text, current: CurrentCapacity );

		if ( !available )
		{
			if ( request == Guid.Empty ) ReplyCapacity( french ? "Signalements indisponibles." : "Reports unavailable." );
			return;
		}
		if ( request != Guid.Empty )
		{
			var settings = RpConfig.Current;
			var policy = reports.CurrentPolicy;
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentReportAuthor( actor, admission, account ) || Current != this
					|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, reports.CurrentPolicy )
					|| !reports.TryReadOwnCapacity( account, RealTime.NowDouble, out slots, out wait, out enabled ) ) return;
				ReceiveOwnReportRoom( actor.Id, request, enabled, slots, wait ?? -1 );
			}
			return;
		}
		if ( !enabled )
		{
			ReplyCapacity( french ? "Nouveaux signalements désactivés." : "New reports are disabled." );
			return;
		}

		var message = french ? $"Places personnelles restantes : {slots}" : $"Personal report slots remaining: {slots}";
		if ( wait is int seconds )
			message += french ? $" | Délai restant : {seconds} s" : $" | Submission cooldown: {seconds}s";
		message += french ? " | Aucune place réservée." : " | No place reserved.";
		if ( CurrentReportAuthor( actor, admission, account ) && reports.ShowMyReports )
			ReplyCapacity( message );
	}

	private void SendOwnReportCounts( Connection actor, Guid request )
	{
		if ( request != Guid.Empty && Current == this ) ShowMyReportSummary( actor, false, request );
	}

	private void ShowMyReportSummary( Connection actor, bool french, Guid request = default )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		var settings = RpConfig.Current;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		var policy = reports.CurrentPolicy;
		var visible = reports.ShowMyReports;
		var revision = reviewPolicyRevision;
		bool CurrentReader() => CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& ReferenceEquals( revision, reviewPolicyRevision ) && reports.ShowMyReports == visible;
		if ( !CurrentReader() ) return;
		if ( !visible )
		{
			if ( request != Guid.Empty ) return;
			ReportReply( actor, french ? "Signalements indisponibles." : "Reports unavailable.", current: CurrentReader );
			return;
		}

		(int Waiting, int Claimed, int Pending) OwnCounts( double now,
			List<(SessionReport Report, SessionReport.ClaimState Claim, bool Taken)> observed = null )
		{
			var waiting = 0;
			var claimed = 0;
			var pending = 0;
			for ( var page = 1; page <= reports.Count; page++ )
			{
				var report = reports.AtPage( page );
				if ( report.Reporter != account ) continue;
				var claim = report.Claim;
				var taken = HelpTaken( claim, now );
				observed?.Add( (report, claim, taken) );
				if ( !taken )
					waiting++;
				else if ( report.DetailsPending )
					pending++;
				else
					claimed++;
			}
			return (waiting, claimed, pending);
		}

		var sampled = RealTime.NowDouble;
		var original = request == Guid.Empty ? null : new List<(SessionReport Report, SessionReport.ClaimState Claim, bool Taken)>();
		var totals = OwnCounts( sampled, original );
		if ( !CurrentReader() ) return;
		if ( original != null )
		{
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentReader() ) return;
				var now = RealTime.NowDouble;
				if ( !double.IsFinite( sampled ) || !double.IsFinite( now ) || now < sampled ) return;
				var current = new List<(SessionReport Report, SessionReport.ClaimState Claim, bool Taken)>( original.Count );
				OwnCounts( now, current );
				if ( !original.SequenceEqual( current ) || !CurrentReader() ) return;
				// Reviewer checks can outlast a claim. Verify the caller's rows without advancing claim clocks.
				var delivery = RealTime.NowDouble;
				if ( !double.IsFinite( delivery ) || delivery < now ) return;
				var index = 0;
				for ( var page = 1; page <= reports.Count; page++ )
				{
					var report = reports.AtPage( page );
					if ( report.Reporter != account ) continue;
					if ( index >= original.Count ) return;
					var row = original[index++];
					if ( !ReferenceEquals( report, row.Report ) || !ReferenceEquals( report.Claim, row.Claim )
						|| (row.Taken && !row.Claim.IsActiveAt( delivery )) ) return;
				}
				if ( index != original.Count ) return;
				ReceiveOwnReportCounts( actor.Id, request, totals.Waiting, totals.Claimed + totals.Pending );
			}
			return;
		}
		var message = french
			? $"Mes signalements ouverts | En attente : {totals.Waiting} | Pris en charge : {totals.Claimed} | En attente de ma réponse : {totals.Pending}"
			: $"My open reports | Waiting: {totals.Waiting} | Claimed: {totals.Claimed} | Awaiting my clarification: {totals.Pending}";
		if ( totals.Pending > 0 )
		{
			var totalClaimed = totals.Claimed + totals.Pending;
			message += french ? $" | Total pris en charge, y compris ceux en attente de ma réponse : {totalClaimed}"
				: $" | Total claimed, including those awaiting my clarification: {totalClaimed}";
		}
		ReportReply( actor, message, current: () => CurrentReader() && OwnCounts( RealTime.NowDouble ) == totals && CurrentReader() );
	}

	private bool CurrentReportAuthor( Connection actor, object admission, long account ) =>
		ActiveReporter( actor ) && actor.IsActive && actor.SteamId.Value == account
		&& ReferenceEquals( Connection.Find( actor.Id ), actor )
		&& ReferenceEquals( sessions.GetValueOrDefault( actor.Id ), admission );

	private sealed record QueueAlert
	{
		public QueueAlert( Connection owner, object admission, long account, RpSettings settings, bool french )
		{
			Owner = owner;
			Admission = admission;
			Account = account;
			Settings = settings;
			French = french;
		}

		public Connection Owner { get; init; }
		public object Admission { get; init; }
		public long Account { get; init; }
		public RpSettings Settings { get; init; }
		public bool French { get; set; }
		internal double? LastSent { get; set; }
	}

	private readonly Dictionary<Guid, QueueAlert> queueAlerts = new();

	private readonly Dictionary<Guid, QueueAlert> answerAlerts = new();

	private void StopStaffAlerts( Connection actor, bool french ) =>
		WithdrawStaffNotifications( actor, french, pauseReviews: false );

	private void PauseStaffNotifications( Connection actor, bool french ) =>
		WithdrawStaffNotifications( actor, french, pauseReviews: true );

	private void WithdrawStaffNotifications( Connection actor, bool french, bool pauseReviews )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Current != this
			|| actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) || !Connection.All.Contains( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;

		// Check the same grants as an individual pause, even when the reply is throttled.
		var eligible = pauseReviews && CurrentReviewer( actor, session, account );
		if ( pauseReviews && (!CurrentReportAuthor( actor, session, account ) || Current != this) ) return;

		void Withdraw( Dictionary<Guid, QueueAlert> alerts )
		{
			if ( alerts.TryGetValue( actor.Id, out var alert ) && ReferenceEquals( alert.Owner, actor )
				&& ReferenceEquals( alert.Admission, session ) && alert.Account == account )
				alerts.Remove( actor.Id );
		}

		// Both withdrawals take effect even when permissions changed or the receipt is throttled.
		Withdraw( queueAlerts );
		Withdraw( answerAlerts );
		if ( eligible ) pausedReviews[actor.Id] = new( session );
		if ( !BeginReportRequest( actor ) || !CurrentReportAuthor( actor, session, account ) || Current != this ) return;
		bool BothOff() => Current == this && CurrentReportAuthor( actor, session, account )
			&& !queueAlerts.ContainsKey( actor.Id ) && !answerAlerts.ContainsKey( actor.Id );
		if ( pauseReviews )
		{
			var paused = !AcceptsReviews( actor, session );
			ReportReply( actor, paused
				? (french ? "Alertes de file et de réponse désactivées. Nouvelles demandes de deuxième avis en pause pour cette session."
					: "Queue and answer alerts off. New second-review requests paused for this session.")
				: (french ? "Alertes de file et de réponse désactivées. Pause des demandes de deuxième avis indisponible."
					: "Queue and answer alerts off. Pausing second-review requests is unavailable."),
				current: () => BothOff() && paused == (ReviewPauseRemaining( actor, session, RealTime.NowDouble, retireExpired: false ) != 0) );
			return;
		}
		ReportReply( actor, french ? "Alertes de file et de réponse désactivées." : "Queue and answer alerts off.", current: BothOff );
	}

	private void ChangeClaimAnswerAlerts( Connection actor, bool enabled, bool french )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) || Current != this
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !enabled ) answerAlerts.Remove( actor.Id );
		if ( !BeginReportRequest( actor ) ) return;
		if ( enabled && !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, session, account ) || Current != this ) return;
		bool StillOff() => Current == this && CurrentReportAuthor( actor, session, account )
			&& !answerAlerts.ContainsKey( actor.Id );
		if ( !enabled )
		{
			ReportReply( actor, french ? "Alertes de réponse désactivées." : "Answer alerts off.", current: StillOff );
			return;
		}

		var policy = reports.CurrentPolicy;
		var revision = reviewPolicyRevision;
		var alert = new QueueAlert( actor, session, account, RpConfig.Current, french );
		if ( !CanReceiveQueueAlert( alert, answers: true ) )
		{
			if ( Current == this && CurrentReportAuthor( actor, session, account ) )
			{
				answerAlerts.Remove( actor.Id );
				ReportReply( actor, french ? "Alertes de réponse indisponibles." : "Answer alerts unavailable.",
					current: () => !CanReceiveQueueAlert( alert, answers: true ) && StillOff() && ReferenceEquals( alert.Settings, RpConfig.Current )
						&& ReferenceEquals( policy, reports.CurrentPolicy ) && ReferenceEquals( revision, reviewPolicyRevision ) );
			}
			return;
		}
		answerAlerts[actor.Id] = alert;
		ReportReply( actor, french ? "Alertes de réponse activées pour cette session." : "Answer alerts on for this session.",
			current: () => CanReceiveQueueAlert( alert, answers: true ) && ReferenceEquals( policy, reports.CurrentPolicy )
				&& ReferenceEquals( revision, reviewPolicyRevision ) && alert.French == french
				&& ReferenceEquals( answerAlerts.GetValueOrDefault( actor.Id ), alert ) );
	}

	private bool CurrentAnswerAlert( Guid sessionId, QueueAlert alert )
	{
		if ( !ReferenceEquals( answerAlerts.GetValueOrDefault( sessionId ), alert ) ) return false;
		var allowed = CanReceiveQueueAlert( alert, answers: true );
		if ( !ReferenceEquals( answerAlerts.GetValueOrDefault( sessionId ), alert ) ) return false;
		if ( !allowed ) answerAlerts.Remove( sessionId );
		return allowed;
	}

	private void NotifyClaimAnswer( SessionReport report, SessionReport.ClaimState claim, QueueAlert alert )
	{
		if ( !ReferenceEquals( report.Claim, claim ) || !claim.RequestedDetails || report.Clarification is null
			|| !ReferenceEquals( claim.Admission, alert.Admission ) || !CurrentAnswerAlert( claim.SessionId, alert )
			|| !ReferenceEquals( reports.FindOpen( report.Id, out _ ), report ) || !ReferenceEquals( report.ClaimAt( RealTime.NowDouble ), claim ) ) return;
		StaffDelivery( alert.Owner, alert.French
			? "Une réponse à votre demande de précision est disponible." : "A requested clarification is ready for review." );
	}

	private void ShowClaimAnswerAlerts( Connection actor, bool french ) =>
		ShowReportAlertStatus( actor, french, answers: true );

	private void ShowStaffQueueAlerts( Connection actor, bool french ) =>
		ShowReportAlertStatus( actor, french, answers: false );

	private (bool Enabled, QueueAlert Alert) ReadStaffAlert( Connection actor, object session, long account, bool answers, bool allowed )
	{
		var enabled = reports.AllowStaffQueueAlerts && (!answers || reports.CanRequestDetails);
		var subscriptions = answers ? answerAlerts : queueAlerts;
		subscriptions.TryGetValue( actor.Id, out var alert );
		if ( alert is not null && (!allowed || !enabled
			|| !ReferenceEquals( alert.Owner, actor ) || !ReferenceEquals( alert.Admission, session )
			|| alert.Account != account || !ReferenceEquals( alert.Settings, RpConfig.Current )) )
		{
			// Forget invalid enrollment even if an old settings instance is later restored.
			subscriptions.Remove( actor.Id );
			alert = null;
		}
		return (enabled, alert);
	}

	private void ChangeStaffAlertLanguage( Connection actor, bool french )
	{
		if ( actor is not { IsActive: true } || Current != this || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var priorQueue = queueAlerts.GetValueOrDefault( actor.Id );
		var priorAnswers = answerAlerts.GetValueOrDefault( actor.Id );
		if ( !BeginReportRequest( actor ) || !CurrentReportAuthor( actor, session, account ) || Current != this ) return;
		var settings = RpConfig.Current;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, session, account ) || Current != this ) return;

		var read = Rp.Server.HasStaffCapability( actor, "drn.reports.read" );
		var resolve = read && Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" );
		if ( !CurrentReportAuthor( actor, session, account ) || Current != this
			|| !ReferenceEquals( settings, RpConfig.Current ) ) return;

		var queue = ReadStaffAlert( actor, session, account, false, read ).Alert;
		var answers = ReadStaffAlert( actor, session, account, true, resolve ).Alert;
		var policy = reports.CurrentPolicy;
		var revision = reviewPolicyRevision;
		var access = StaffAccess.Get( Scene );
		var grants = access?.AppliedRevision;
		bool CurrentAudience() => Current == this && CurrentReportAuthor( actor, session, account )
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& ReferenceEquals( revision, reviewPolicyRevision ) && ReferenceEquals( access, StaffAccess.Get( Scene ) )
			&& ReferenceEquals( grants, access?.AppliedRevision );
		bool CurrentLanguage() => CurrentAudience() && read == Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
			&& (answers is null || Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" ))
			&& CurrentAudience()
			&& ReferenceEquals( queue, queueAlerts.GetValueOrDefault( actor.Id ) )
			&& ReferenceEquals( answers, answerAlerts.GetValueOrDefault( actor.Id ) )
			&& (queue is null || (reports.AllowStaffQueueAlerts && queue.French == french))
			&& (answers is null || (reports.AllowStaffQueueAlerts && reports.CanRequestDetails && answers.French == french));
		if ( !read )
		{
			ReportReply( actor, french ? "Accès aux signalements refusé." : "Report access denied.", current: CurrentLanguage );
			return;
		}

		// Never retarget an enrollment replaced during validation or restart its delivery clock.
		if ( (queue is not null && !ReferenceEquals( queue, priorQueue ))
			|| (answers is not null && !ReferenceEquals( answers, priorAnswers )) ) return;
		if ( queue is not null ) queue.French = french;
		if ( answers is not null ) answers.French = french;

		var message = (queue is not null, answers is not null) switch
		{
			(true, true) => french ? "Alertes de file et de réponse en français." : "Queue and answer alerts in English.",
			(true, false) => french ? "Alertes de file en français." : "Queue alerts in English.",
			(false, true) => french ? "Alertes de réponse en français." : "Answer alerts in English.",
			_ => french ? "Aucune alerte de file ou de réponse active." : "No active queue or answer alerts."
		};
		ReportReply( actor, message, current: CurrentLanguage );
	}

	private void SendStaffAlertSnapshot( Connection actor, Guid request )
	{
		if ( request != Guid.Empty ) ShowStaffNotificationStatus( actor, false, request );
	}

	private void ShowStaffNotificationStatus( Connection actor, bool french, Guid request = default )
	{
		if ( actor is not { IsActive: true } || Current != this || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		bool CurrentOwner() => Current == this && CurrentReportAuthor( actor, session, account );
		if ( !BeginReportLookup( actor ) || !CurrentOwner() ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentOwner() ) return;
		var settings = RpConfig.Current;
		if ( !staffMessagesLoaded && CurrentReviewer( actor, session, account ) ) LoadStaffMessages();
		if ( !CurrentOwner() || !ReferenceEquals( settings, RpConfig.Current ) ) return;

		var policy = staffMessages.Current;
		var reportPolicy = reports.CurrentPolicy;
		var revision = reviewPolicyRevision;
		var access = StaffAccess.Get( Scene );
		var roleRevision = access?.AppliedRevision;
		var loaded = staffMessagesLoaded;
		bool CanReview() => loaded && policy.AllowReviewRequests && CurrentReviewer( actor, session, account );
		var reviewer = CanReview();
		var read = Rp.Server.HasStaffCapability( actor, "drn.reports.read" );
		var resolve = read && Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" );
		bool SameContext() => CurrentOwner() && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( reportPolicy, reports.CurrentPolicy ) && ReferenceEquals( policy, staffMessages.Current )
			&& loaded == staffMessagesLoaded && ReferenceEquals( revision, reviewPolicyRevision )
			&& ReferenceEquals( access, StaffAccess.Get( Scene ) ) && ReferenceEquals( roleRevision, access?.AppliedRevision );
		if ( !SameContext() ) return;

		var queue = ReadStaffAlert( actor, session, account, false, read );
		var answers = ReadStaffAlert( actor, session, account, true, resolve );
		var queueFrench = queue.Alert?.French;
		var answerFrench = answers.Alert?.French;
		int? Pause()
		{
			if ( !resolve || !reviewer ) return null;
			var now = RealTime.NowDouble;
			if ( request != Guid.Empty && (!double.IsFinite( now ) || now < 0) ) return -1;
			return ReviewPauseRemaining( actor, session, now, retireExpired: false );
		}
		var pause = Pause();

		// ReadStaffAlert can retire subscriptions. Only compare captured state during delivery.
		bool CurrentStatus() => SameContext() && reviewer == CanReview()
			&& read == Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
			&& resolve == (read && Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" ))
			&& SameContext() && queue.Enabled == reports.AllowStaffQueueAlerts
			&& answers.Enabled == (reports.AllowStaffQueueAlerts && reports.CanRequestDetails)
			&& ReferenceEquals( queue.Alert, queueAlerts.GetValueOrDefault( actor.Id ) ) && queueFrench == queue.Alert?.French
			&& ReferenceEquals( answers.Alert, answerAlerts.GetValueOrDefault( actor.Id ) ) && answerFrench == answers.Alert?.French
			&& pause == Pause();

		if ( request != Guid.Empty )
		{
			if ( !read ) return;
			static int Code( bool enabled, bool? language ) => !enabled ? 0 : language switch
			{
				null => 1,
				false => 2,
				true => 3
			};
			var seconds = !resolve || !reviewer ? -2 : pause switch
			{
				null => -1,
				int remaining when remaining >= 0 => remaining,
				_ => -2
			};
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentStatus() ) return;
				staffSnapshotAdmissions[actor.Id] = (session, revision);
				ReceiveStaffAlertSnapshot( actor.Id, request, Code( queue.Enabled, queueFrench ),
					Code( resolve && answers.Enabled, answerFrench ), seconds );
			}
			return;
		}

		if ( !read )
		{
			ReportReply( actor, french ? "Accès aux signalements refusé." : "Report access denied.", current: CurrentStatus );
			return;
		}

		var unavailable = french ? "indisponible" : "unavailable";
		string State( (bool Enabled, QueueAlert Alert) stream )
		{
			if ( !stream.Enabled ) return unavailable;
			if ( stream.Alert is null ) return french ? "désactivées" : "off";
			return french ? (stream.Alert.French ? "en français" : "en anglais")
				: (stream.Alert.French ? "on in French" : "on in English");
		}

		var invitations = unavailable;
		if ( resolve && reviewer )
		{
			invitations = pause switch
			{
				null => french ? "en pause" : "paused",
				0 => french ? "acceptées" : "accepting",
				int seconds when seconds > 0 => french ? $"en pause encore {seconds} s" : $"paused for {seconds} s more",
				_ => unavailable
			};
		}
		var replies = resolve ? State( answers ) : unavailable;
		ReportReply( actor, french
			? $"Alertes de file : {State( queue )} | Alertes de réponse : {replies} | Demandes de deuxième avis : {invitations}"
			: $"Queue alerts: {State( queue )} | Answer alerts: {replies} | Second-review requests: {invitations}",
			current: CurrentStatus );
	}

	private void ShowReportAlertStatus( Connection actor, bool french, bool answers )
	{
		if ( actor is not { IsActive: true } || Current != this || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, session, account ) || Current != this ) return;

		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		var access = StaffAccess.Get( Scene );
		var roleRevision = access?.AppliedRevision;
		bool SameReader() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& ReferenceEquals( access, StaffAccess.Get( Scene ) ) && ReferenceEquals( roleRevision, access?.AppliedRevision );
		bool Allowed() => Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
			&& (!answers || Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" ));
		var allowed = Allowed();
		if ( !SameReader() ) return;
		var (enabled, alert) = ReadStaffAlert( actor, session, account, answers, allowed );
		var deliveryFrench = alert?.French;
		bool CurrentStatus() => SameReader() && allowed == Allowed() && SameReader()
			&& enabled == (reports.AllowStaffQueueAlerts && (!answers || reports.CanRequestDetails))
			&& ReferenceEquals( alert, (answers ? answerAlerts : queueAlerts).GetValueOrDefault( actor.Id ) )
			&& deliveryFrench == alert?.French;
		void ReplyStatus( string message ) => ReportReply( actor, message, current: CurrentStatus );

		if ( !allowed )
			ReplyStatus( french ? "Accès aux signalements refusé." : "Report access denied." );
		else if ( answers )
		{
			if ( !enabled )
				ReplyStatus( french ? "Alertes de réponse désactivées par le serveur." : "Answer alerts disabled by the server." );
			else if ( alert is null )
				ReplyStatus( french ? "Alertes de réponse désactivées pour cette session." : "Answer alerts off for this session." );
			else
				ReplyStatus( french
					? (alert.French ? "Alertes de réponse activées en français." : "Alertes de réponse activées en anglais.")
					: (alert.French ? "Answer alerts on in French." : "Answer alerts on in English.") );
		}
		else if ( !enabled )
			ReplyStatus( french ? "Alertes de file désactivées par le serveur." : "Queue alerts disabled by the server." );
		else if ( alert is null )
			ReplyStatus( french ? "Alertes de file désactivées pour cette session." : "Queue alerts off for this session." );
		else
			ReplyStatus( french
				? (alert.French ? "Alertes de file activées en français." : "Alertes de file activées en anglais.")
				: (alert.French ? "Queue alerts on in French." : "Queue alerts on in English.") );
	}

	private void ChangeStaffQueueAlerts( Connection actor, bool enabled, bool french )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) || Current != this
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !enabled ) queueAlerts.Remove( actor.Id );
		if ( !BeginReportRequest( actor ) ) return;
		if ( enabled && !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, session, account ) ) return;
		if ( !enabled )
		{
			ReportReply( actor, french ? "Alertes de file désactivées." : "Queue alerts off.",
				current: () => Current == this && CurrentReportAuthor( actor, session, account ) && !queueAlerts.ContainsKey( actor.Id ) );
			return;
		}

		var alert = new QueueAlert( actor, session, account, RpConfig.Current, french );
		var policy = reports.CurrentPolicy;
		var revision = reviewPolicyRevision;
		bool CurrentDecision( bool allowed ) => CanReceiveQueueAlert( alert ) == allowed
			&& Current == this && CurrentReportAuthor( actor, session, account )
			&& ReferenceEquals( alert.Settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& ReferenceEquals( revision, reviewPolicyRevision );
		if ( !CanReceiveQueueAlert( alert ) )
		{
			if ( CurrentReportAuthor( actor, session, account ) )
			{
				queueAlerts.Remove( actor.Id );
				ReportReply( actor, french ? "Alertes de file indisponibles." : "Queue alerts unavailable.",
					current: () => CurrentDecision( false ) && !queueAlerts.ContainsKey( actor.Id ) );
			}
			return;
		}
		if ( queueAlerts.TryGetValue( actor.Id, out var previous ) && ReferenceEquals( previous.Admission, session ) )
			alert.LastSent = previous.LastSent;
		queueAlerts[actor.Id] = alert;
		ReportReply( actor, french ? "Alertes de file activées pour cette session." : "Queue alerts on for this session.",
			current: () => CurrentDecision( true ) && alert.French == french
				&& ReferenceEquals( queueAlerts.GetValueOrDefault( actor.Id ), alert ) );
	}

	private bool CanReceiveQueueAlert( QueueAlert alert, bool answers = false ) =>
		Current == this && reports.AllowStaffQueueAlerts && ReferenceEquals( alert.Settings, RpConfig.Current )
		&& CurrentReportAuthor( alert.Owner, alert.Admission, alert.Account )
		&& Rp.Server.HasStaffCapability( alert.Owner, "drn.reports.read" )
		&& (!answers || (reports.CanRequestDetails && Rp.Server.HasStaffCapability( alert.Owner, "drn.reports.resolve" )))
		&& Current == this && reports.AllowStaffQueueAlerts && ReferenceEquals( alert.Settings, RpConfig.Current )
		&& CurrentReportAuthor( alert.Owner, alert.Admission, alert.Account );

	// A missing report means prune only, including immediately after a staff reload.
	private void RefreshQueueAlerts( Guid reportId = default )
	{
		if ( queueAlerts.Count == 0 ) return;
		foreach ( var pair in queueAlerts.ToArray() )
		{
			var alert = pair.Value;
			var allowed = CanReceiveQueueAlert( alert );
			if ( !ReferenceEquals( queueAlerts.GetValueOrDefault( pair.Key ), alert ) ) continue;
			if ( !allowed )
			{
				queueAlerts.Remove( pair.Key );
				continue;
			}
			if ( reportId == Guid.Empty || reports.FindOpen( reportId, out _ ) is not { Claim: null } ) continue;
			var now = RealTime.NowDouble;
			if ( !double.IsFinite( now ) || (alert.LastSent is double last && now - last < 5) ) continue;
			alert.LastSent = now;
			StaffDelivery( alert.Owner, alert.French
				? "Un nouveau signalement attend une prise en charge." : "A new report is waiting for review." );
		}
	}

	private sealed record ResolutionAlert( Connection Owner, object Admission, long Account, bool French );
	private readonly Dictionary<Guid, ResolutionAlert> resolutionAlerts = new();

	private void ShowReportResolutionAlerts( Connection actor, bool french ) =>
		ReadResolutionPreferenceCore( actor, french, Guid.Empty );

	private void SendResolutionPreference( Connection actor, Guid request )
	{
		if ( request != Guid.Empty ) ReadResolutionPreferenceCore( actor, false, request );
	}

	private void SendResolutionStatus( Connection actor, Guid request )
	{
		if ( request != Guid.Empty ) ReadResolutionPreferenceCore( actor, false, request, detailed: true );
	}

	private void ReadResolutionPreferenceCore( Connection actor, bool french, Guid request, bool detailed = false )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		var settings = RpConfig.Current;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		var policy = reports.CurrentPolicy;
		bool CurrentReader() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy );
		if ( !CurrentReader() ) return;

		var enrolled = resolutionAlerts.TryGetValue( actor.Id, out var alert ) && ReferenceEquals( alert.Owner, actor )
			&& ReferenceEquals( alert.Admission, session ) && alert.Account == account;
		var visible = policy.ShowMyReports;
		var deliveryFrench = alert?.French;
		bool CurrentStatus() => CurrentReader() && visible == policy.ShowMyReports
			&& ReferenceEquals( alert, resolutionAlerts.GetValueOrDefault( actor.Id ) )
			&& deliveryFrench == alert?.French;
		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( actor ) )
			{
				// An opt-out followed by a new opt-in can leave the same flag on a different enrollment.
				if ( !CurrentStatus() ) return;
				var active = visible && enrolled;
				if ( detailed ) ReceiveResolutionStatus( actor.Id, request, visible, active, active && deliveryFrench == true );
				else ReceiveResolutionPreference( actor.Id, request, active );
			}
			return;
		}

		void ReplyStatus( string message ) => ReportReply( actor, message, current: CurrentStatus );

		if ( !visible )
			ReplyStatus( french ? "Avis de résolution désactivés par le serveur." : "Resolution alerts disabled by the server." );
		else if ( !enrolled )
			ReplyStatus( french ? "Avis de résolution désactivés pour cette session." : "Resolution alerts off for this session." );
		else
			ReplyStatus( french
				? (alert.French ? "Avis de résolution activés en français." : "Avis de résolution activés en anglais.")
				: (alert.French ? "Resolution alerts on in French." : "Resolution alerts on in English.") );
	}

	private void ChangeReportResolutionAlerts( Connection actor, bool enabled, bool french )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) || !Connection.All.Contains( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;

		// Withdrawal remains effective even if moderation was disabled or the reply is throttled.
		if ( !enabled ) resolutionAlerts.Remove( actor.Id );
		if ( !BeginReportRequest( actor ) ) return;
		if ( enabled && !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, session, account ) ) return;
		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		var visible = reports.ShowMyReports;
		bool CurrentEnrollment( ResolutionAlert expected ) => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& visible == reports.ShowMyReports && ReferenceEquals( expected, resolutionAlerts.GetValueOrDefault( actor.Id ) );
		if ( enabled && !visible )
		{
			var prior = resolutionAlerts.GetValueOrDefault( actor.Id );
			ReportReply( actor, french ? "Avis de résolution indisponibles." : "Resolution alerts unavailable.",
				current: () => CurrentEnrollment( prior ) );
			return;
		}
		var enrollment = enabled ? new ResolutionAlert( actor, session, account, french ) : null;
		if ( enabled ) resolutionAlerts[actor.Id] = enrollment;
		ReportReply( actor, enabled
			? (french ? "Avis de résolution activés pour cette session." : "Resolution alerts on for this session.")
			: (french ? "Avis de résolution désactivés." : "Resolution alerts off."),
			current: () => CurrentEnrollment( enrollment ) );
	}

	private ResolutionAlert CurrentResolutionAlert( long account )
	{
		if ( !reports.ShowMyReports || resolutionAlerts.Count == 0 ) return null;
		ResolutionAlert match = null;
		foreach ( var owner in Connection.All )
		{
			if ( !owner.IsActive || owner.SteamId.Value != account ) continue;
			if ( match is not null || !resolutionAlerts.TryGetValue( owner.Id, out var alert )
				|| !ReferenceEquals( owner, alert.Owner ) || alert.Account != account
				|| !CurrentReportAuthor( owner, alert.Admission, account ) ) return null;
			match = alert;
		}
		return match;
	}

	private void SendClarificationDraft( Connection actor, string id, string text, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var reporter = actor.SteamId.Value;
		var accepted = TrySubmitReportClarification( actor, id, text, french );
		if ( !CurrentReportAuthor( actor, admission, reporter ) || Current != this ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentReportAuthor( actor, admission, reporter ) || Current != this ) return;
			ReceiveClarificationDraftResult( actor.Id, request, accepted );
		}
	}

	private void SubmitReportClarification( Connection actor, string id, string text, bool french ) =>
		TrySubmitReportClarification( actor, id, text, french );

	private bool TrySubmitReportClarification( Connection actor, string id, string text, bool french )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return false;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportRequest( actor ) ) return false;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, session, account ) ) return false;

		if ( !reports.CanRequestDetails )
		{
			ReportReply( actor, french ? "Ajout de précisions indisponible." : "Report clarifications unavailable." );
			return false;
		}

		// Capture before accepting the one-time answer. Author feedback can change the claim or subscription.
		var report = answerAlerts.Count > 0 ? reports.FindOwnOpen( account, id ) : null;
		var claim = report?.ClaimAt( RealTime.NowDouble );
		var alert = claim?.RequestedDetails == true ? answerAlerts.GetValueOrDefault( claim.SessionId ) : null;
		var added = reports.TryAddClarification( account, id, text );
		ReportReply( actor, added
			? (french ? "Précision ajoutée à votre signalement." : "Clarification added to your report.")
			: (french ? "Impossible d’ajouter cette précision." : "Could not add clarification.") );
		if ( added && alert is not null ) NotifyClaimAnswer( report, claim, alert );
		return added;
	}

	private void ShowLatestOwnReport( Connection actor, bool french ) =>
		ShowOwnReportReceipts( actor, null, french );

	private void ShowOwnOpenReports( Connection actor, int page, bool french ) =>
		ShowOwnReportReceipts( actor, page, french );

	private void ShowOwnClosedReports( Connection actor, int page, bool french ) =>
		ShowOwnRetainedReports( actor, page, french, withdrawn: false );

	private void ShowOwnWithdrawnReports( Connection actor, int page, bool french ) =>
		ShowOwnRetainedReports( actor, page, french, withdrawn: true );

	private void ShowOwnRetainedReports( Connection actor, int page, bool french, bool withdrawn, Guid? request = null )
	{
		const int size = 3;
		if ( request.HasValue && (request == Guid.Empty || page is < 1 or > 22) ) return;
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		var visible = reports.ShowMyReports;
		bool CurrentOwner() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& visible == reports.ShowMyReports;
		if ( !CurrentOwner() ) return;
		if ( !visible )
		{
			ReportReply( actor, french ? "Signalements indisponibles." : "Reports unavailable.", current: CurrentOwner );
			return;
		}

		var action = withdrawn ? ReportChange.Withdrawn : ReportChange.Resolved;
		var retained = reportHistory.AsEnumerable().Reverse()
			.Where( entry => entry.Action == action && entry.AuthorTag != null
				&& entry.AuthorTag == ResolutionTag( entry.ReportId, account ) );
		var receipts = retained.ToArray();
		var pages = (receipts.Length + size - 1) / size;
		var invalid = page < 1 || page > Math.Max( 1, pages );
		bool CurrentPage()
		{
			if ( !CurrentOwner() ) return false;
			var latest = retained.ToArray();
			if ( (latest.Length + size - 1) / size != pages ) return false;
			if ( invalid ) return true;
			var offset = (page - 1) * size;
			return receipts.Skip( offset ).Take( size ).SequenceEqual( latest.Skip( offset ).Take( size ) );
		}
		if ( invalid )
		{
			ReportReply( actor, french ? "Page invalide." : "Invalid page.", current: CurrentPage );
			return;
		}
		if ( request is Guid nonce )
		{
			if ( Current != this || !CurrentReportAuthor( actor, session, account ) || !reports.ShowMyReports ) return;
			var start = (page - 1) * size;
			string Receipt( int slot ) => start + slot < receipts.Length ? receipts[start + slot].ReportId.ToString( "N" ) : "";
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentReportAuthor( actor, session, account ) || Current != this || !reports.ShowMyReports
					|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, reports.CurrentPolicy )
					|| !receipts.Skip( start ).Take( size ).SequenceEqual( retained.Skip( start ).Take( size ) ) ) return;
				ReceiveOwnReportChoices( actor.Id, nonce, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ) );
			}
			return;
		}
		if ( pages == 0 )
		{
			if ( withdrawn )
				ReportReply( actor, french ? "Aucune référence conservée pour vos signalements retirés."
					: "No retained receipts for your withdrawn reports.", current: CurrentPage );
			else
				ReportReply( actor, french ? "Aucune référence conservée pour vos signalements résolus."
					: "No retained receipts for your resolved reports.", current: CurrentPage );
			return;
		}

		var heading = withdrawn
			? (french ? $"Mes signalements retirés {page}/{pages}" : $"My withdrawn reports {page}/{pages}")
			: (french ? $"Mes signalements résolus {page}/{pages}" : $"My resolved reports {page}/{pages}");
		var rows = receipts.Skip( (page - 1) * size ).Take( size )
			.Select( entry => entry.ReportId.ToString( "N" ) + (withdrawn ? "" : OutcomeSuffix( entry.Outcome, french )) );
		ReportReply( actor, heading + "\n" + string.Join( "\n", rows ), current: CurrentPage );
	}

	private void SendOwnClaimStateChoices( Connection actor, int page, bool claimed, bool french, Guid request )
	{
		const int size = 3;
		if ( Current != this || request == Guid.Empty || page < 1 || page > int.MaxValue / size
			|| actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		var revision = reviewPolicyRevision;
		bool CurrentReader() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& ReferenceEquals( revision, reviewPolicyRevision );
		if ( !CurrentReader() ) return;
		if ( !reports.ShowMyReports )
		{
			ReportReply( actor, french ? "Signalements indisponibles." : "Reports unavailable.",
				current: () => CurrentReader() && !reports.ShowMyReports );
			return;
		}

		List<(SessionReport Report, SessionReport.ClaimState Claim)> PageAt( double now,
			List<(int Index, SessionReport Report, SessionReport.ClaimState Claim, bool Active)> observed = null )
		{
			var rows = new List<(SessionReport, SessionReport.ClaimState)>( size );
			var skip = (page - 1) * size;
			for ( var index = 1; index <= reports.Count && rows.Count < size; index++ )
			{
				var report = reports.AtPage( index );
				if ( report.Reporter != account ) continue;
				var claim = report.Claim;
				observed?.Add( (index, report, claim, claim?.IsActiveAt( now ) == true) );
				if ( HelpTaken( claim, now ) != claimed ) continue;
				if ( skip > 0 )
				{
					skip--;
					continue;
				}
				rows.Add( (report, claim) );
			}
			return rows;
		}

		var sampled = RealTime.NowDouble;
		if ( !double.IsFinite( sampled ) ) return;
		var rows = PageAt( sampled );
		if ( !CurrentReader() || !reports.ShowMyReports ) return;
		string Receipt( int slot ) => slot < rows.Count ? rows[slot].Report.Id.ToString( "N" ) : "";
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentReader() || !reports.ShowMyReports ) return;
			var now = RealTime.NowDouble;
			var count = reports.Count;
			var observed = new List<(int Index, SessionReport Report, SessionReport.ClaimState Claim, bool Active)>();
			if ( !double.IsFinite( now ) || now < sampled || !rows.SequenceEqual( PageAt( now, observed ) )
				|| !CurrentReader() || !reports.ShowMyReports || reports.Count != count ) return;
			// A claim can expire during reviewer checks, shifting even a previously empty waiting page.
			var delivery = RealTime.NowDouble;
			if ( !double.IsFinite( delivery ) || delivery < now ) return;
			foreach ( var row in observed )
				if ( !ReferenceEquals( reports.AtPage( row.Index ), row.Report ) || row.Report.Reporter != account
					|| !ReferenceEquals( row.Report.Claim, row.Claim )
					|| (row.Claim?.IsActiveAt( delivery ) == true) != row.Active ) return;
			ReceiveOwnReportChoices( actor.Id, request, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ) );
		}
	}

	private void ShowOwnReportReceipts( Connection actor, int? page, bool french, Guid request = default, bool helpOnly = false )
	{
		if ( helpOnly && (request == Guid.Empty || Current != this) ) return;
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, session, account ) ) return;
		var originalSettings = RpConfig.Current;
		var originalPolicy = reports.CurrentPolicy;
		bool CurrentReader() => Current == this && CurrentReportAuthor( actor, session, account )
			&& ReferenceEquals( originalSettings, RpConfig.Current ) && ReferenceEquals( originalPolicy, reports.CurrentPolicy );
		if ( !reports.TryOwnOpenPage( account, page, out var rows, helpOnly ) )
		{
			ReportReply( actor, french ? "Signalements indisponibles." : "Reports unavailable.",
				current: () => CurrentReader() && !reports.TryOwnOpenPage( account, page, out _, helpOnly ) );
			return;
		}

		bool StillOpen() => CurrentReportAuthor( actor, session, account )
			&& reports.TryOwnOpenPage( account, page, out var current, helpOnly ) && rows.SequenceEqual( current );

		if ( request != Guid.Empty )
		{
			var settings = RpConfig.Current;
			var policy = reports.CurrentPolicy;
			if ( !StillOpen() || Current != this ) return;
			string Receipt( int slot ) => slot < rows.Length ? rows[slot].Id.ToString( "N" ) : "";
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !StillOpen() || Current != this || !ReferenceEquals( settings, RpConfig.Current )
					|| !ReferenceEquals( policy, reports.CurrentPolicy ) ) return;
				if ( helpOnly ) detailSnapshots[actor.Id] = new( actor, session, account );
				ReceiveOwnReportChoices( actor.Id, request, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ) );
			}
			return;
		}

		var claims = rows.Select( LiveReportReview ).ToArray();
		var acknowledged = claims.Select( claim => claim?.Acknowledged == true ).ToArray();
		bool CurrentPage()
		{
			if ( !CurrentReader() || !StillOpen() ) return false;
			foreach ( var claim in claims )
				if ( claim is not null && !HasLiveClaimOwner( claim ) ) return false;

			// Recheck the ordered selection after grant checks without advancing claim clocks.
			if ( !CurrentReader() || !StillOpen() ) return false;
			var now = RealTime.NowDouble;
			for ( var i = 0; i < rows.Length; i++ )
			{
				var claim = claims[i];
				if ( !ReferenceEquals( rows[i].Claim, claim ) ) return false;
				if ( claim is not null && (!claim.IsActiveAt( now ) || claim.Acknowledged != acknowledged[i]) ) return false;
			}
			return true;
		}

		// Permission checks may retire claims. Recheck the reporter and the exact open page.
		if ( !StillOpen() ) return;
		if ( rows.Length == 0 )
		{
			if ( page.HasValue )
				ReportReply( actor, french ? "Aucun signalement ouvert sur cette page." : "No open reports on this page.", current: CurrentPage );
			else
				ReportReply( actor, french ? "Vous n’avez aucun signalement ouvert." : "You have no open reports.", current: CurrentPage );
			return;
		}

		var lines = new string[rows.Length];
		for ( var i = 0; i < rows.Length; i++ )
		{
			if ( !ReferenceEquals( rows[i].ClaimAt( RealTime.NowDouble ), claims[i] ) ) return;
			var status = claims[i] is null ? (french ? "Ouvert" : "Open")
				: acknowledged[i] ? (french ? "Réception confirmée" : "Acknowledged")
				: (french ? "En cours d’examen" : "Under review");
			lines[i] = $"{rows[i].Id:N} | {status}";
		}
		if ( !page.HasValue )
			lines[0] = (french ? "Votre dernier signalement ouvert | ID " : "Your latest open report | ID ") + lines[0];
		ReportReply( actor, string.Join( "\n", lines ), current: CurrentPage );
	}

	private SessionReport.ClaimState LiveReportReview( SessionReport report )
	{
		if ( report?.Claim is not { } claim || CurrentReportClaim( report ) is null ) return null;
		return ReferenceEquals( report.Claim, claim ) ? claim : null;
	}

	private void ShowPendingReportDetails( Connection actor, int page, bool french, Guid request = default )
	{
		const int size = 3;
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, session, account ) ) return;
		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		var revision = reviewPolicyRevision;
		var visible = reports.ShowMyReports;
		bool CurrentReader() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& visible == reports.ShowMyReports && ReferenceEquals( revision, reviewPolicyRevision );
		if ( !visible || page < 1 || page > int.MaxValue / size )
		{
			ReportReply( actor, french ? "Signalements indisponibles." : "Reports unavailable.", current: CurrentReader );
			return;
		}

		bool CanAnswer() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( policy, reports.CurrentPolicy ) && reports.CanRequestDetails
			&& ReferenceEquals( revision, reviewPolicyRevision );

		List<(SessionReport Report, SessionReport.ClaimState Claim)> PageAt( double now, out int total, bool maintain = false )
		{
			var result = new List<(SessionReport Report, SessionReport.ClaimState Claim)>( size );
			total = 0;
			for ( var index = 1; index <= reports.Count; index++ )
			{
				var report = reports.AtPage( index );
				if ( report.Reporter != account || !report.DetailsPending ) continue;
				var claim = report.Claim;
				// Only the text directory retains its original claim maintenance.
				if ( maintain ? LiveReportReview( report ) is null : !HelpTaken( claim, now ) ) continue;
				if ( !ReferenceEquals( report.Claim, claim ) || !report.DetailsPending
					|| !ReferenceEquals( reports.AtPage( index ), report ) ) continue;
				if ( total / size + 1 == page ) result.Add( (report, claim) );
				total++;
				if ( request != Guid.Empty && result.Count == size ) break;
			}
			return result;
		}

		if ( request != Guid.Empty && !CanAnswer() ) return;
		var rows = PageAt( RealTime.NowDouble, out var count, maintain: request == Guid.Empty );
		if ( request != Guid.Empty )
		{
			if ( !CanAnswer() ) return;
			string Receipt( int slot ) => slot < rows.Count ? rows[slot].Report.Id.ToString( "N" ) : "";
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CanAnswer() || !rows.SequenceEqual( PageAt( RealTime.NowDouble, out _ ) ) || !CanAnswer() ) return;
				var delivery = RealTime.NowDouble;
				foreach ( var row in rows )
					if ( row.Report.Reporter != account || !ReferenceEquals( reports.FindOpen( row.Report.Id, out _ ), row.Report )
						|| !ReferenceEquals( row.Report.Claim, row.Claim ) || !row.Report.DetailsPending
						|| !row.Claim.IsActiveAt( delivery ) ) return;

				detailSnapshots[actor.Id] = new( actor, session, account );
				ReceiveOwnReportChoices( actor.Id, request, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ) );
			}
			return;
		}

		var pages = (count + size - 1) / size;
		bool CurrentPage()
		{
			if ( !CurrentReader() ) return false;
			var latest = PageAt( RealTime.NowDouble, out var total );
			if ( !CurrentReader() || pages != (total + size - 1) / size || !rows.SequenceEqual( latest ) ) return false;
			var now = RealTime.NowDouble;
			return rows.All( row => row.Report.Reporter == account && row.Report.DetailsPending
				&& ReferenceEquals( reports.FindOpen( row.Report.Id, out _ ), row.Report )
				&& ReferenceEquals( row.Report.Claim, row.Claim ) && row.Claim.IsActiveAt( now ) );
		}

		if ( !CurrentReader() ) return;
		if ( rows.Count == 0 )
		{
			ReportReply( actor, french ? "Aucune demande de précision sur cette page." : "No pending clarification requests on this page.",
				current: CurrentPage );
			return;
		}
		var heading = french ? $"Demandes de précision {page}/{pages}" : $"Pending clarification requests {page}/{pages}";
		ReportReply( actor, heading + "\n" + string.Join( "\n", rows.Select( row => row.Report.Id.ToString( "N" ) ) ), current: CurrentPage );
	}

	private void ChangeReportHelpNeeded( Connection actor, string id, bool needed, bool french ) =>
		ChangeReportHelpNeeded( actor, id, needed, french, Guid.Empty );

	private void ChangeReportHelpNeeded( Connection actor, string id, bool needed, bool french, Guid request )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var original = request != Guid.Empty && id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key )
			&& key != Guid.Empty ? reports.FindOpen( key, out _ ) : null;

		void Finish( bool didChange )
		{
			if ( request == Guid.Empty || !CurrentReportAuthor( actor, session, account ) || Current != this ) return;
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentReportAuthor( actor, session, account ) || Current != this ) return;
				var accepted = didChange && reports.AllowHelpUpdates && original is not null && original.HelpNeeded == needed
					&& ReferenceEquals( reports.FindOwnOpen( account, id ), original );
				ReceiveReportHelpResult( actor.Id, request, accepted );
			}
		}

		if ( !BeginReportRequest( actor ) )
		{
			Finish( false );
			return;
		}
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		var report = reports.FindOwnOpen( account, id );
		if ( Current != this || !CurrentReportAuthor( actor, session, account ) ) return;
		if ( !reports.AllowHelpUpdates || report is null || !ReferenceEquals( reports.FindOwnOpen( account, id ), report )
			|| (request != Guid.Empty && !ReferenceEquals( original, report )) )
		{
			ReportReply( actor, french ? "Mise à jour indisponible." : "Help update unavailable." );
			Finish( false );
			return;
		}

		var changed = report.HelpNeeded != needed;
		if ( changed ) report.HelpNeeded = needed;
		ReportReply( actor, needed
			? (french ? "Vous demandez toujours de l’aide. Le signalement reste ouvert." : "You still need help. Your report remains open.")
			: (french ? "Vous ne demandez plus d’aide. Le signalement reste ouvert." : "You no longer need help. Your report remains open.") );
		Finish( changed );
	}

	private static string WithdrawalMessage( Guid id, bool french ) =>
		french ? $"Votre signalement a été retiré. ID {id:N}" : $"Your report was withdrawn. ID {id:N}";

	private void WithdrawPersonalReport( Connection actor, string id, bool french ) =>
		TryWithdrawPersonalReport( actor, id, french, legacy: true );

	private void ConfirmPersonalWithdrawal( Connection actor, string id, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var accepted = TryWithdrawPersonalReport( actor, id, french, legacy: false );
		if ( !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;
			ReceiveReportWithdrawalResult( actor.Id, request, accepted );
		}
	}

	private bool TryWithdrawPersonalReport( Connection actor, string id, bool french, bool legacy )
	{
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return false;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportRequest( actor ) ) return false;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( Current != this || !CurrentReportAuthor( actor, session, account ) ) return false;

		var report = reports.FindOwnOpen( account, id );
		if ( reports.AllowWithdrawal && report is not null ) CurrentReportClaim( report );
		if ( Current != this || !CurrentReportAuthor( actor, session, account ) ) return false;
		if ( !reports.TryWithdraw( account, id, report ) )
		{
			// Only legacy replies drive ObserveOwnReport. The desk handles the correlated result itself.
			var known = report is not null && ReferenceEquals( reports.FindOwnOpen( account, id ), report )
				? report.Id : OwnClosure( account, id ).ReportId;
			var message = reports.AllowWithdrawal
				? (french ? "Retrait du signalement indisponible." : "Report withdrawal unavailable.")
				: (french ? "Le retrait des signalements est désactivé." : "Report withdrawal is disabled.");
			ReportReply( actor, message, ownId: legacy ? known : Guid.Empty );
			return false;
		}

		RecordReportAction( ReportChange.Withdrawn, report.Id, ResolutionTag( report.Id, account ) );
		ReportReply( actor, WithdrawalMessage( report.Id, french ), ownId: legacy ? report.Id : Guid.Empty );
		return true;
	}

	private ReportHistoryEntry OwnClosure( long account, string id )
	{
		if ( !reports.ShowMyReports || id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key )
			|| key == Guid.Empty ) return default;
		var tag = ResolutionTag( key, account );
		return reportHistory.LastOrDefault( entry => entry.Action is (ReportChange.Resolved or ReportChange.Withdrawn)
			&& entry.ReportId == key && entry.AuthorTag == tag );
	}

	private void SendOwnGuidance( Connection actor, string id, Guid request )
	{
		if ( request == Guid.Empty || id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key )
			|| key == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) ) return;
		var settings = RpConfig.Current;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		var policy = reports.CurrentPolicy;
		var report = reports.FindOwnOpen( account, id );
		var guidance = report?.GuidanceTopic;

		bool CurrentReader() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy );

		if ( !CurrentReader() ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentReader() || !ReferenceEquals( reports.FindOwnOpen( account, id ), report )
				|| report?.GuidanceTopic != guidance ) return;

			// An unavailable reference and an open report without advice give the same result.
			var topic = policy.AllowStaffGuidance && guidance is "inventory" or "garage" or "appearance" or "jobs"
				? guidance : "";
			// Empty advice must not reveal report ownership through a later invalidation.
			if ( topic.Length > 0 ) detailSnapshots[actor.Id] = new( actor, session, account );
			ReceiveOwnGuidance( actor.Id, request, topic );
		}
	}

	private void ShowOwnReportProgress( Connection actor, string id, bool french, Guid request = default )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var requested = Guid.Empty;
		if ( request != Guid.Empty && (!Guid.TryParseExact( id, "N", out requested ) || requested == Guid.Empty) ) return;

		void Deliver( string text, Guid ownId, bool withdraw, Func<bool> current )
		{
			if ( request == Guid.Empty )
			{
				ReportReply( actor, text, ownId: ownId, canWithdraw: withdraw, current: current, ownProgress: true );
				return;
			}
			// Even an unavailable result identifies the requested receipt, never an unrelated text reply.
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( Current != this || !CurrentReportAuthor( actor, session, account ) || !current() ) return;
				ReceiveOwnReportProgress( actor.Id, request, requested, text, withdraw );
			}
		}
		void Busy() => Deliver( ReportBusyReply, Guid.Empty, false,
			() => Current == this && CurrentReportAuthor( actor, session, account ) );
		if ( !BeginReportLookup( actor, Busy ) ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();

		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		var visible = reports.ShowMyReports;
		bool CurrentReader() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& reports.ShowMyReports == visible;
		if ( !CurrentReader() ) return;

		// Only an open row owned by this account can reveal a live claim.
		// Only an independently tagged history entry can establish closure after the open row disappears.
		var report = reports.FindOwnOpen( account, id );
		var review = LiveReportReview( report );
		if ( !CurrentReader() ) return;

		var message = french ? "Statut du signalement indisponible." : "Report status unavailable.";
		if ( report is not null && ReferenceEquals( reports.FindOwnOpen( account, id ), report )
			&& ReferenceEquals( report.ClaimAt( RealTime.NowDouble ), review ) )
		{
			var pending = report.DetailsPending;
			var acknowledged = review?.Acknowledged;
			var help = report.HelpNeeded;
			var guidance = report.GuidanceTopic;
			var canWithdraw = reports.CanWithdraw( account, id, report );
			if ( review is not null && pending )
				message = french ? "Une précision est demandée pour votre signalement." : "A clarification has been requested for your report.";
			else if ( acknowledged == true )
				message = french ? "La réception de votre signalement a été confirmée." : "Your report has been acknowledged.";
			else if ( review is not null )
				message = french ? "Votre signalement est en cours d’examen." : "Your report is being reviewed.";
			else
				message = french ? "Votre signalement est ouvert." : "Your report is open.";
			if ( reports.AllowHelpUpdates && !help )
				message += french ? "\nVous avez indiqué ne plus avoir besoin d’aide." : "\nYou indicated you no longer need help.";
			if ( reports.AllowStaffGuidance && ReportGuideDirection( guidance, french ) is { } direction )
				message += "\n" + direction;
			bool CurrentProgress() => CurrentReader() && (review is null || HasLiveClaimOwner( review ))
				&& CurrentReader() && ReferenceEquals( reports.FindOwnOpen( account, id ), report )
				&& ReferenceEquals( report.Claim, review ) && (review is null || review.IsActiveAt( RealTime.NowDouble ))
				&& report.DetailsPending == pending && review?.Acknowledged == acknowledged
				&& report.HelpNeeded == help && report.GuidanceTopic == guidance
				&& reports.CanWithdraw( account, id, report ) == canWithdraw;
			Deliver( message, report.Id, canWithdraw, CurrentProgress );
			return;
		}
		if ( report is not null ) return;
		var receipt = OwnClosure( account, id );
		if ( receipt.ReportId != Guid.Empty )
			message = receipt.Action == ReportChange.Withdrawn ? WithdrawalMessage( receipt.ReportId, french )
				: ResolutionMessage( receipt.ReportId, receipt.Outcome, french );
		Deliver( message, receipt.ReportId, false,
			() => CurrentReader() && reports.FindOwnOpen( account, id ) is null && OwnClosure( account, id ) == receipt );
	}

	private static Connection UniqueReportTarget( long account )
	{
		Connection match = null;
		foreach ( var peer in Connection.All )
		{
			if ( !peer.IsActive || peer.SteamId.Value != account ) continue;
			if ( match is not null ) return null;
			match = peer;
		}
		return match;
	}

	private bool BeginReportRequest( Connection actor )
	{
		if ( !ActiveReporter( actor ) ) return false;
		var session = sessions[actor.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) ) return false;
		if ( now < session.NextRequest )
		{
			ReportBusy( actor, session.NextRequest );
			return false;
		}
		session.NextRequest = now + 0.25;
		return true;
	}

	/// <summary>Pace for read-only lookups (lists, details, status): Server's read budget (TakeReadBudget, R-45) instead of the 0.25 s action pace.
	/// Over budget: one "busy" reply per quarter second, like actions.</summary>
	private bool BeginReportLookup( Connection actor, Action busy = null )
	{
		if ( !ActiveReporter( actor ) ) return false;
		if ( TakeReadBudget( actor ) ) return true;
		var now = Time.NowDouble;
		if ( double.IsFinite( now ) ) ReportBusy( actor, Math.Floor( now * 4 ) / 4, busy );
		return false;
	}

	// A request inside the pace gets one "busy" reply per pace window instead of silence, so a client can retry
	// instead of waiting for a reply that never comes. Further requests in the same window stay silent.
	private readonly Dictionary<Guid, double> reportBusyReplied = new();

	internal const string ReportBusyReply = "Busy. Wait a moment and send again.";

	partial void LogReportBusy( Connection actor );
	private void ReportBusy( Connection actor, double window, Action busy = null )
	{
		if ( reportBusyReplied.TryGetValue( actor.Id, out var replied ) && replied == window ) return;
		reportBusyReplied[actor.Id] = window;
		LogReportBusy( actor );
		if ( reportBusyReplied.Count > 512 )
			foreach ( var stale in reportBusyReplied.Keys.Where( id => Connection.Find( id ) is null ).ToArray() )
				reportBusyReplied.Remove( stale );
		if ( busy != null ) busy();
		else ReportReply( actor, ReportBusyReply );
	}

	private void ReportReply( Connection actor, string message, Guid reportId = default, Guid ownId = default,
		bool canWithdraw = false, Func<bool> current = null, bool ownProgress = false )
	{
		if ( !ActiveReporter( actor ) ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( current is not null && !current() ) return;
			ReceiveReportReply( actor.Id, message, reportId, ownId, canWithdraw, ownProgress );
		}
	}

	private string ExistingReportRefusal( long reporter, long target, bool french )
	{
		var refusal = french ? "Vous avez déjà un signalement ouvert pour ce joueur."
			: "You already have an open report for this player.";
		if ( !reports.ShowMyReports ) return refusal;

		// Multiple open reports may predate the policy. Never pick an arbitrary receipt.
		var existing = Guid.Empty;
		for ( var page = 1; page <= reports.Count; page++ )
		{
			var report = reports.AtPage( page );
			if ( report.Reporter != reporter || report.Target != target ) continue;
			if ( existing != Guid.Empty ) return refusal;
			existing = report.Id;
		}
		if ( existing == Guid.Empty ) return refusal;
		return refusal + (french ? $" Référence existante : {existing:N}" : $" Existing receipt: {existing:N}");
	}

	private void SendReportDraft( Connection actor, string target, string reason, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var reporter = actor.SteamId.Value;
		// Let submission capture both participants before any policy load.
		var accepted = TrySubmitReport( actor, target, reason, french );
		if ( !CurrentReportAuthor( actor, admission, reporter ) || Current != this ) return;
		using ( Rpc.FilterInclude( actor ) )
			ReceiveReportDraftResult( actor.Id, request, accepted );
	}

	private void SubmitReport( Connection actor, string target, string reason, bool french = false ) =>
		TrySubmitReport( actor, target, reason, french );

	partial void LogReportFiled( Connection actor, long target, string reason, Guid id, string result );
	private bool TrySubmitReport( Connection actor, string target, string reason, bool french )
	{
		if ( actor is not { IsActive: true } || !ProfileReady( actor ) ) return false;
		var admission = sessions[actor.Id];
		if ( Time.NowDouble < admission.NextRequest )
		{
			if ( ActiveReporter( actor ) ) ReportBusy( actor, admission.NextRequest );
			return false;
		}
		var reporter = actor.SteamId.Value;

		// Capture both admissions before settings or report policy loading can replace either player.
		var other = TryParseReportAccount( target, out var account ) && account != reporter
			? UniqueReportTarget( account ) : null;
		var targetAdmission = other is not null && ProfileReady( other ) ? sessions[other.Id] : null;
		if ( !BeginReportRequest( actor ) || !CurrentReportAuthor( actor, admission, reporter ) ) return false;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !CurrentReportAuthor( actor, admission, reporter ) ) return false;

		long Participant( Guid session )
		{
			if ( session == actor.Id ) return CurrentReportAuthor( actor, admission, reporter ) ? reporter : 0;
			if ( targetAdmission is null || session != other.Id || !CurrentReportAuthor( other, targetAdmission, account )
				|| !ReferenceEquals( other, UniqueReportTarget( account ) )
				|| !CurrentReportAuthor( actor, admission, reporter ) ) return 0;
			return account;
		}

		var result = reports.Submit( actor.Id, other?.Id ?? Guid.Empty, reason, RealTime.NowDouble,
			Participant, out var id, out var interval );
		if ( !CurrentReportAuthor( actor, admission, reporter ) ) return false;
		LogReportFiled( actor, other is null ? 0 : account, reason, id, result.ToString() );
		ReportReply( actor, result switch
		{
			ReportStatus.Accepted => french ? $"Signalement reçu. ID {id:N}" : $"Report received. ID {id:N}",
			ReportStatus.Cooldown when interval == 1 => french
				? "Attendez 1 seconde entre deux signalements." : "Wait 1 second between reports.",
			ReportStatus.Cooldown => french
				? $"Attendez {interval} secondes entre deux signalements." : $"Wait {interval} seconds between reports.",
			ReportStatus.Disabled => french ? "Les nouveaux signalements sont désactivés." : "New reports are disabled.",
			ReportStatus.AlreadyOpen => ExistingReportRefusal( reporter, account, french ),
			ReportStatus.Full => french
				? "Limite de signalements atteinte. Réessayez plus tard." : "Report limit reached. Try again later.",
			_ => french
				? "Vérifiez le SteamID64 de l’autre joueur connecté et saisissez de 1 à 240 caractères en texte brut."
				: "Check the other player's active SteamID64 and enter 1–240 plain text characters."
		} );
		if ( result == ReportStatus.Accepted ) RefreshQueueAlerts( id );
		return result == ReportStatus.Accepted;
	}

	private bool BeginReportRead( Connection actor, bool french = false, bool requireResolve = false, bool pruneOnDenial = true,
		bool silent = false, Action<string> denied = null, bool lookup = false )
	{
		if ( actor is null || !actor.IsActive || !ProfileReady( actor ) ) return false;
		var session = sessions[actor.Id];
		if ( !(lookup ? BeginReportLookup( actor ) : BeginReportRequest( actor )) ) return false;
		return ValidateReportReader( actor, session, french, requireResolve, pruneOnDenial, silent, denied );
	}

	private bool ValidateReportReader( Connection actor, object session, bool french, bool requireResolve, bool pruneOnDenial = true,
		bool silent = false, Action<string> denied = null )
	{
		var allowed = Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
			&& (!requireResolve || Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" ));
		if ( !ActiveReporter( actor ) || !actor.IsActive || !ReferenceEquals( Connection.Find( actor.Id ), actor )
			|| !ReferenceEquals( sessions.GetValueOrDefault( actor.Id ), session ) ) return false;
		if ( !allowed )
		{
			if ( pruneOnDenial ) ClearAdmissionClaims( actor.Id, session, manual: false );
			if ( !silent )
			{
				var message = french ? "Accès aux signalements refusé." : "Report access denied.";
				if ( denied is null ) ReportReply( actor, message );
				else denied( message );
			}
			return false;
		}
		return true;
	}

	private void ReadReportTrailPage( Connection actor, string id, int page, bool french )
	{
		if ( !BeginReportRead( actor, french, lookup: true, requireResolve: true, pruneOnDenial: false ) ) return;
		if ( id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty )
		{
			ReportReply( actor, french ? "Référence de signalement invalide." : "Invalid report ID." );
			return;
		}

		// Keep append order even when two actions share a timestamp or the clock was unavailable.
		var trail = reportHistory.Where( entry => entry.ReportId == key ).ToArray();
		ReplyWithReportHistory( actor, page, french, trail, true );
	}

	private void ShowStaffAudit( Connection actor, bool french, Guid request = default, bool outcomesOnly = false )
	{
		if ( outcomesOnly && request == Guid.Empty ) return;
		if ( Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) || !CurrentReportAuthor( actor, session, account ) ) return;

		// Aggregate access is independent of case review and never prunes claims.
		var settings = RpConfig.Current;
		var access = StaffAccess.Get( Scene );
		var revision = access?.AppliedRevision;
		var snapshotRevision = reviewPolicyRevision;
		bool SameReader() => CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( access, StaffAccess.Get( Scene ) )
			&& ReferenceEquals( revision, access?.AppliedRevision ) && ReferenceEquals( snapshotRevision, reviewPolicyRevision );
		var allowed = Rp.Server.HasStaffCapability( actor, "drn.audit.read" );
		if ( !SameReader() || (!allowed && request != Guid.Empty) ) return;

		// Entry identity detects eviction even when the same action and totals replace it.
		var history = reportHistory.ToArray();
		bool CurrentAudit() => SameReader() && allowed == Rp.Server.HasStaffCapability( actor, "drn.audit.read" )
			&& SameReader() && history.SequenceEqual( reportHistory );
		if ( !allowed )
		{
			ReportReply( actor, french ? "Accès à l’audit refusé." : "Audit access denied.", current: CurrentAudit );
			return;
		}

		var claims = 0;
		var releases = 0;
		var resolutions = 0;
		var withdrawn = 0;
		var handled = 0;
		var duplicates = 0;
		var noAction = 0;
		var unspecified = 0;
		foreach ( var entry in history )
		{
			switch ( entry.Action )
			{
				case ReportChange.Claimed: claims++; break;
				case ReportChange.Released: releases++; break;
				case ReportChange.Withdrawn: withdrawn++; break;
				case ReportChange.Resolved:
					resolutions++;
					// Keep legacy resolutions separate from explicit outcomes.
					switch ( entry.Outcome )
					{
						case ReportOutcome.Handled: handled++; break;
						case ReportOutcome.Duplicate: duplicates++; break;
						case ReportOutcome.NoAction: noAction++; break;
						case ReportOutcome.Unspecified: unspecified++; break;
					}
					break;
			}
		}

		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentAudit() ) return;
				staffSnapshotAdmissions[actor.Id] = (session, snapshotRevision);
				if ( outcomesOnly ) ReceiveResolutionCounts( actor.Id, request, handled, duplicates, noAction, unspecified );
				else ReceiveStaffAuditCounts( actor.Id, request, claims, releases, resolutions, withdrawn );
			}
			return;
		}

		var withdrawals = withdrawn == 0 ? "" : french ? $" | Retraits : {withdrawn}" : $" | Withdrawals: {withdrawn}";
		var categories = "";
		if ( handled + duplicates + noAction > 0 )
			categories = french
				? $"\nTraités : {handled} | Doublons : {duplicates} | Sans suite : {noAction}"
				: $"\nHandled: {handled} | Duplicates: {duplicates} | No action: {noAction}";
		ReportReply( actor, french
			? $"Audit des signalements | Prises en charge : {claims} | Prises en charge annulées : {releases} | Résolutions : {resolutions}{withdrawals}{categories}\n{ReportHistoryLimit} dernières actions de cette scène uniquement. Aucun historique sauvegardé."
			: $"Report audit | Claims: {claims} | Releases: {releases} | Resolutions: {resolutions}{withdrawals}{categories}\nLast {ReportHistoryLimit} actions in this scene only. History is not saved.",
			current: CurrentAudit );
	}

	private void ReadReportHistoryPage( Connection actor, int page, bool french )
	{
		if ( !BeginReportRead( actor, french, lookup: true, requireResolve: true ) ) return;
		ReplyWithReportHistory( actor, page, french, reportHistory, false );
	}

	private const int ReportHistoryPageSize = 4;

	// A null outcome matches every resolution, including older entries without a category.
	private static (ReportChange? Action, ReportOutcome? Outcome) ReportHistoryScope( string filter ) => filter switch
	{
		"claimed" => (ReportChange.Claimed, null),
		"released" => (ReportChange.Released, null),
		"resolved" => (ReportChange.Resolved, null),
		"withdrawn" => (ReportChange.Withdrawn, null),
		"handled" => (ReportChange.Resolved, ReportOutcome.Handled),
		"duplicate" => (ReportChange.Resolved, ReportOutcome.Duplicate),
		"no_action" => (ReportChange.Resolved, ReportOutcome.NoAction),
		"unspecified" => (ReportChange.Resolved, ReportOutcome.Unspecified),
		_ => (null, null)
	};

	private IReadOnlyList<ReportHistoryEntry> ScopedReportHistory( ReportChange? action, ReportOutcome? outcome ) =>
		action is null ? reportHistory : reportHistory.Where( entry => entry.Action == action.Value
			&& (outcome is null || entry.Outcome == outcome.Value) ).ToArray();

	private static ReportHistoryEntry[] HistoryPage( IReadOnlyList<ReportHistoryEntry> entries, int page ) =>
		entries.Reverse().Skip( (page - 1) * ReportHistoryPageSize ).Take( ReportHistoryPageSize ).ToArray();

	private Func<bool> HistoryDeliveryGuard( Connection actor, object admission, long account, int page,
		ReportChange? action, ReportOutcome? outcome, ReportHistoryEntry[] rows, int? pages = null )
	{
		var settings = RpConfig.Current;
		var access = StaffAccess.Get( Scene );
		var revision = access?.AppliedRevision;
		var generation = reviewPolicyRevision;
		return () =>
		{
			if ( !CurrentClaimReviewer( actor, admission, account, generation )
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( access, StaffAccess.Get( Scene ) )
				|| !ReferenceEquals( revision, access?.AppliedRevision ) ) return false;
			var current = ScopedReportHistory( action, outcome );
			return (!pages.HasValue || pages.Value == (current.Count + ReportHistoryPageSize - 1) / ReportHistoryPageSize)
				&& rows.SequenceEqual( HistoryPage( current, page ) );
		};
	}

	private void SendHistoryChoices( Connection actor, int page, string filter, bool french, Guid request )
	{
		var (action, outcome) = ReportHistoryScope( filter );
		if ( Current != this || request == Guid.Empty || page is < 1 or > 16 || (action is null && filter != "all")
			|| !BeginReportRead( actor, french, lookup: true, requireResolve: true, pruneOnDenial: false ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !ValidateReportReader( actor, admission, french, requireResolve: true, pruneOnDenial: false )
			|| Current != this ) return;

		// Page actions before removing repeated cases. Never pull a fifth action into this page.
		var rows = HistoryPage( ScopedReportHistory( action, outcome ), page );
		var current = HistoryDeliveryGuard( actor, admission, account, page, action, outcome, rows );
		var ids = new List<Guid>( ReportHistoryPageSize );
		foreach ( var row in rows )
			if ( !ids.Contains( row.ReportId ) ) ids.Add( row.ReportId );
		string Receipt( int slot ) => slot < ids.Count ? ids[slot].ToString( "N" ) : "";
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !current() ) return;
			ReceiveHistoryChoices( actor.Id, request, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ), Receipt( 3 ) );
		}
	}

	private void ReadFilteredReportHistoryPage( Connection actor, int page, string filter, bool french )
	{
		if ( !BeginReportRead( actor, french, lookup: true, requireResolve: true, pruneOnDenial: false ) ) return;
		var (action, outcome) = ReportHistoryScope( filter );
		if ( action is null || page is < 1 or > 16 )
		{
			ReportReply( actor, french ? "Filtre ou page invalide." : "Invalid history filter or page." );
			return;
		}

		var entries = ScopedReportHistory( action, outcome );
		ReplyWithReportHistory( actor, page, french, entries, false, action, outcome );
	}

	private static string ReportActionLabel( ReportChange action, bool french ) => action switch
	{
		ReportChange.Claimed => french ? "Prise en charge" : "Claimed",
		ReportChange.Released => french ? "Prise en charge annulée" : "Released",
		ReportChange.Withdrawn => french ? "Retiré par l’auteur" : "Withdrawn by author",
		_ => french ? "Résolution" : "Resolved"
	};

	private void ReplyWithReportHistory( Connection actor, int page, bool french, IReadOnlyList<ReportHistoryEntry> entries, bool exact, ReportChange? filter = null, ReportOutcome? outcome = null )
	{
		const int size = ReportHistoryPageSize;
		var scope = filter is ReportChange action ? $" — {ReportActionLabel( action, french )}" : "";
		if ( outcome == ReportOutcome.Unspecified ) scope += french ? " | Résultat non précisé" : " | Unspecified";
		else if ( outcome is ReportOutcome category ) scope += OutcomeSuffix( category, french );
		var pages = (entries.Count + size - 1) / size;
		var current = filter.HasValue
			? HistoryDeliveryGuard( actor, sessions[actor.Id], actor.SteamId.Value, page, filter, outcome, HistoryPage( entries, page ), pages )
			: null;
		if ( page < 1 || page > pages )
		{
			ReportReply( actor, (french ? "Aucune action sur cette page." : "No report actions on this page.") + scope, current: current );
			return;
		}

		var now = RealTime.NowDouble;
		var rows = new List<string>( size + 1 )
		{
			exact
				? (french ? $"Historique du signalement {page}/{pages}" : $"Report trail {page}/{pages}")
				: (french ? $"Historique des signalements {page}/{pages}" : $"Report history {page}/{pages}") + scope
		};
		var markLatest = exact && page == 1;
		var first = entries.Count - 1 - (page - 1) * size;
		for ( var i = first; i >= 0 && i > first - size; i-- )
		{
			var entry = entries[i];
			var label = ReportActionLabel( entry.Action, french );
			if ( exact && entry.Action == ReportChange.Resolved ) label += OutcomeSuffix( entry.Outcome, french );
			if ( markLatest && entry.Action is (ReportChange.Claimed or ReportChange.Released) )
			{
				label += french ? " (dernier changement de prise en charge conservé)" : " (latest retained claim change)";
				markLatest = false;
			}
			var age = french ? "Délai inconnu" : "Age unavailable";
			if ( entry.At is double at && double.IsFinite( now ) && now >= lastReportActionTime && now - at <= int.MaxValue )
			{
				var seconds = (int)Math.Floor( now - at );
				age = french ? $"il y a {seconds} s" : $"{seconds}s ago";
			}
			rows.Add( $"{label} | {entry.ReportId:N} | {age}" );
		}
		ReportReply( actor, string.Join( "\n", rows ), current: current );
	}

	private void SendQueueSnapshot( Connection actor, Guid request, bool french )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportRead( actor, french, lookup: true, pruneOnDenial: false ) || !CurrentReportAuthor( actor, admission, account ) ) return;
		var settings = RpConfig.Current;
		var access = StaffAccess.Get( Scene );
		var revision = access?.AppliedRevision;
		var generation = reviewPolicyRevision;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		var policy = reports.CurrentPolicy;

		var recipient = actor.Id;
		var open = reports.Count;
		var rows = new List<(SessionReport Report, SessionReport.ClaimState Claim, bool Help)>( open );
		for ( var page = 1; page <= open; page++ )
		{
			var report = reports.AtPage( page );
			rows.Add( (report, report.Claim, report.HelpNeeded) );
		}

		bool SameQueue()
		{
			if ( !Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
				|| !CurrentReportAuthor( actor, admission, account ) || Current != this || actor.Id != recipient
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, reports.CurrentPolicy )
				|| !ReferenceEquals( access, StaffAccess.Get( Scene ) ) || !ReferenceEquals( revision, access?.AppliedRevision )
				|| !ReferenceEquals( generation, reviewPolicyRevision ) || reports.Count != open ) return false;
			for ( var i = 0; i < open; i++ )
			{
				var row = rows[i];
				if ( !ReferenceEquals( reports.AtPage( i + 1 ), row.Report ) || !ReferenceEquals( row.Report.Claim, row.Claim )
					|| row.Report.HelpNeeded != row.Help ) return false;
			}
			return true;
		}

		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !SameQueue() ) return;
			// Use one delivery instant for all expiries and the oldest age, without retiring claims.
			var now = RealTime.NowDouble;
			var oldest = reports.OldestAgeSeconds( now ) ?? -1;
			var unclaimed = 0;
			var unclaimedHelp = 0;
			foreach ( var row in rows )
			{
				if ( HelpTaken( row.Claim, now ) ) continue;
				unclaimed++;
				if ( policy.AllowHelpUpdates && row.Help ) unclaimedHelp++;
			}

			if ( !SameQueue() ) return;
			staffSnapshotAdmissions[recipient] = (admission, generation);
			ReceiveQueueSnapshot( recipient, request, open, unclaimed, unclaimedHelp, oldest );
		}
	}

	private Func<bool> CaptureReportReader( Connection actor )
	{
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		var revision = reviewPolicyRevision;
		var access = StaffAccess.Get( Scene );
		var grants = access?.AppliedRevision;
		// Delivery must not prune claims or send a second reply if access has changed.
		return () => Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
			&& CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& ReferenceEquals( revision, reviewPolicyRevision ) && ReferenceEquals( access, StaffAccess.Get( Scene ) )
			&& ReferenceEquals( grants, access?.AppliedRevision );
	}

	private void ReadReportSummary( Connection actor, bool french )
	{
		if ( Current != this || !BeginReportRead( actor, french, lookup: true, pruneOnDenial: false ) ) return;
		var currentReader = CaptureReportReader( actor );
		var count = reports.Count;
		var oldest = reports.AtPage( 1 );
		var age = count > 0 ? reports.OldestAgeSeconds( RealTime.NowDouble ) : null;
		var message = french ? $"Signalements ouverts : {count}" : $"Open reports: {count}";
		if ( count > 0 )
		{
			if ( age.HasValue )
				message += french ? $" | Le plus ancien date de {age.Value} s." : $" | Oldest: {age.Value}s";
			else
				message += french ? " | Ancienneté indisponible." : " | Age unavailable.";
		}
		ReportReply( actor, message, current: () => currentReader() && reports.Count == count
			&& ReferenceEquals( oldest, reports.AtPage( 1 ) )
			&& (count == 0 || reports.OldestAgeSeconds( RealTime.NowDouble ) == age) );
	}

	private void ReadReportPage( Connection actor, int page, bool french = false )
	{
		if ( Current != this || !BeginReportRead( actor, french, lookup: true, pruneOnDenial: false ) ) return;
		var report = reports.AtPage( page );
		if ( report is null )
		{
			var currentReader = CaptureReportReader( actor );
			ReportReply( actor, french ? "Aucun signalement ouvert sur cette page." : "No open report on that page.",
				current: () => currentReader() && reports.AtPage( page ) is null );
			return;
		}
		ReplyWithReport( actor, report, page, french: french );
	}

	private bool BeginHelpRead( Connection actor, bool french, out object admission, bool silent = false )
	{
		admission = null;
		if ( Current != this || !BeginReportRead( actor, french, lookup: true, pruneOnDenial: false, silent: silent ) ) return false;
		admission = sessions[actor.Id];
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !ValidateReportReader( actor, admission, french, false, pruneOnDenial: false, silent: silent ) || Current != this ) return false;
		if ( reports.AllowHelpUpdates ) return true;
		if ( !silent ) ReportReply( actor, french ? "Liste des demandes d’aide indisponible." : "Help queue unavailable." );
		return false;
	}

	// Observe availability without retiring a claim or advancing its clock.
	private bool HelpTaken( SessionReport.ClaimState claim, double now ) =>
		claim is not null && claim.IsActiveAt( now ) && HasLiveClaimOwner( claim );

	private void SendOldestHelpChoice( Connection actor, bool french, Guid request )
	{
		if ( request != Guid.Empty ) ShowOldestHelpReport( actor, french, request );
	}

	private void ShowOldestHelpReport( Connection actor, bool french, Guid request = default )
	{
		if ( !BeginHelpRead( actor, french, out _, silent: request != Guid.Empty ) ) return;
		ShowOldestAvailableReport( actor, french, request, helpOnly: true );
	}

	private void ShowOldestAvailableReport( Connection actor, bool french, Guid request, bool helpOnly )
	{
		var currentReader = CaptureReportReader( actor );
		bool CanRead() => currentReader() && (!helpOnly || reports.AllowHelpUpdates);
		(SessionReport Report, int Page, SessionReport.ClaimState Claim) Oldest( double now,
			List<(SessionReport Report, SessionReport.ClaimState Claim)> skipped = null )
		{
			for ( var page = 1; page <= reports.Count; page++ )
			{
				var report = reports.AtPage( page );
				if ( helpOnly && !report.HelpNeeded ) continue;
				var claim = report.Claim;
				if ( !HelpTaken( claim, now ) ) return (report, page, claim);
				skipped?.Add( (report, claim) );
			}
			return default;
		}

		var sampled = RealTime.NowDouble;
		var selected = Oldest( sampled );
		if ( !CanRead() ) return;
		var count = reports.Count;
		bool CurrentChoice()
		{
			if ( !CanRead() ) return false;
			var now = RealTime.NowDouble;
			if ( !double.IsFinite( now ) || !double.IsFinite( sampled ) || now < sampled ) return false;
			var skipped = new List<(SessionReport Report, SessionReport.ClaimState Claim)>();
			if ( Oldest( now, skipped ) != selected || !CanRead() ) return false;
			if ( request == Guid.Empty && selected.Report != null && count != reports.Count ) return false;

			// An earlier claim may expire during grant checks, even when there was no winner.
			var delivery = RealTime.NowDouble;
			if ( !double.IsFinite( delivery ) || delivery < now ) return false;
			var index = 0;
			for ( var page = 1; page <= reports.Count; page++ )
			{
				var report = reports.AtPage( page );
				if ( helpOnly && !report.HelpNeeded ) continue;
				if ( index == skipped.Count )
					return page == selected.Page && ReferenceEquals( report, selected.Report )
						&& ReferenceEquals( report.Claim, selected.Claim );
				var row = skipped[index++];
				if ( !ReferenceEquals( report, row.Report ) || !ReferenceEquals( report.Claim, row.Claim )
					|| !row.Claim.IsActiveAt( delivery ) ) return false;
			}
			return selected.Report is null && index == skipped.Count;
		}

		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentChoice() ) return;
				ReceiveOldestHelpChoice( actor.Id, request, selected.Report?.Id.ToString( "N" ) ?? "" );
			}
			return;
		}
		if ( selected.Report is null )
		{
			var empty = helpOnly
				? (french ? "Aucune demande d’aide disponible." : "No unclaimed requests for help.")
				: (french ? "Aucun signalement en attente de prise en charge." : "No unclaimed open reports.");
			ReportReply( actor, empty, current: CurrentChoice );
		}
		else
			SendReportReview( actor, selected.Report, selected.Page, null, french, false, 0, null, null, current: CurrentChoice );
	}

	private void SendHelpQueueChoices( Connection actor, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			ShowHelpQueue( actor, page, french, request );
	}

	private void ShowHelpQueue( Connection actor, int page, bool french, Guid request = default )
	{
		const int size = 3;
		if ( !BeginHelpRead( actor, french, out _, silent: request != Guid.Empty ) ) return;
		var currentReader = CaptureReportReader( actor );
		bool CanRead() => currentReader() && reports.AllowHelpUpdates;
		var now = RealTime.NowDouble;
		var rows = new List<(SessionReport Report, SessionReport.ClaimState Claim, bool Taken, string Text)>( size );
		var count = 0;
		for ( var index = 1; index <= reports.Count; index++ )
		{
			var report = reports.AtPage( index );
			if ( !report.HelpNeeded ) continue;
			if ( count / size + 1 == page )
			{
				var claim = report.Claim;
				var taken = HelpTaken( claim, now );
				if ( !ReferenceEquals( reports.AtPage( index ), report ) || !report.HelpNeeded || !ReferenceEquals( report.Claim, claim ) ) return;
				var label = taken ? (french ? "Prise en charge" : "Taken") : (french ? "Disponible" : "Available");
				rows.Add( (report, claim, taken, $"{report.Id:N} | {label}") );
			}
			count++;
		}
		if ( !CanRead() ) return;
		bool CurrentPage()
		{
			if ( !CanRead() ) return false;
			var sampled = RealTime.NowDouble;
			foreach ( var row in rows )
				if ( HelpTaken( row.Claim, sampled ) != row.Taken ) return false;
			if ( !CanRead() ) return false;

			// Check the filtered order after reviewer callbacks, even for an originally empty page.
			var delivery = RealTime.NowDouble;
			var total = 0;
			var slot = 0;
			for ( var index = 1; index <= reports.Count; index++ )
			{
				var report = reports.AtPage( index );
				if ( !report.HelpNeeded ) continue;
				if ( total / size + 1 == page )
				{
					if ( slot >= rows.Count ) return false;
					var row = rows[slot++];
					if ( !ReferenceEquals( row.Report, report ) || !ReferenceEquals( row.Claim, report.Claim )
						|| (row.Taken && !row.Claim.IsActiveAt( delivery )) ) return false;
				}
				total++;
			}
			return total == count && slot == rows.Count;
		}
		if ( request != Guid.Empty )
		{
			string Receipt( int slot ) => slot < rows.Count ? rows[slot].Report.Id.ToString( "N" ) : "";
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentPage() ) return;
				ReceiveHelpQueueChoices( actor.Id, request, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ) );
			}
			return;
		}
		void ReplyPage( string text ) => ReportReply( actor, text, current: CurrentPage );

		if ( rows.Count == 0 )
		{
			if ( count == 0 && page == 1 )
				ReplyPage( french ? "Aucune demande d’aide en cours." : "No open reports still need help." );
			else
				ReplyPage( french ? "Aucune demande d’aide sur cette page." : "No requests for help on this page." );
			return;
		}

		var pages = (count + size - 1) / size;
		var heading = french ? $"Aide toujours demandée {page}/{pages}" : $"Still needs help {page}/{pages}";
		ReplyPage( heading + "\n" + string.Join( "\n", rows.Select( row => row.Text ) ) );
	}

	private void SendMyClaimChoices( Connection actor, int page, bool helpOnly, bool french, Guid request, bool? answered = null ) =>
		SendClaimChoicePage( actor, page, helpOnly, french, request, answered, unacknowledgedOnly: false );

	private void SendUnacknowledgedClaims( Connection actor, int page, Guid request ) =>
		SendClaimChoicePage( actor, page, false, false, request, null, unacknowledgedOnly: true );

	private void SendDueClaimChoices( Connection actor, int page, bool french, Guid request ) =>
		SendClaimChoicePage( actor, page, false, french, request, null, unacknowledgedOnly: false, dueOnly: true );

	private void SendClaimChoicePage( Connection actor, int page, bool helpOnly, bool french, Guid request, bool? answered, bool unacknowledgedOnly, bool dueOnly = false )
	{
		const int size = 3;
		if ( Current != this || request == Guid.Empty || page < 1 || page > int.MaxValue / size
			|| !BeginReportRead( actor, french, lookup: true, requireResolve: true, pruneOnDenial: false ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		var settings = RpConfig.Current;
		if ( helpOnly && !reportPolicyAttempted ) LoadReportPolicy();

		bool CanRead() => ValidateReportReader( actor, admission, french, requireResolve: true, pruneOnDenial: false )
			&& Current == this && (!helpOnly || reports.AllowHelpUpdates);
		if ( !CanRead() ) return;

		List<(Guid Id, SessionReport.ClaimState Claim, double Deadline)> CurrentRows( double now )
		{
			var rows = new List<(Guid Id, SessionReport.ClaimState Claim, double Deadline)>( size );

			var skip = (page - 1) * size;
			for ( var index = 1; index <= reports.Count && (dueOnly || rows.Count < size); index++ )
			{
				var report = reports.AtPage( index );
				if ( (helpOnly && !report.HelpNeeded) || report.Claim is not { } claim
					|| claim.SessionId != actor.Id || !ReferenceEquals( claim.Admission, admission ) ) continue;
				if ( dueOnly )
				{
					if ( claim.ActiveDeadline( now ) is double end && end - now <= SessionReports.DueClaimSeconds )
						rows.Add( (report.Id, claim, end) );
					continue;
				}
				if ( !claim.IsActiveAt( now ) || (unacknowledgedOnly && claim.Acknowledged) ) continue;
				if ( answered is bool filter && !MatchesClaimFollowup( report, filter ) ) continue;
				if ( skip > 0 )
				{
					skip--;
					continue;
				}
				rows.Add( (report.Id, claim, 0) );
			}
			// Stable ordering preserves submission order for ties. Keep the whole due set for delivery checks.
			return dueOnly ? rows.OrderBy( row => row.Deadline ).ToList() : rows;
		}

		// Compare claim identities too. A release and reclaim can leave the same IDs on screen.
		var sampled = RealTime.NowDouble;
		var rows = CurrentRows( sampled );
		if ( !CanRead() ) return;
		var offset = dueOnly ? (page - 1) * size : 0;
		string Receipt( int slot ) => offset + slot < rows.Count ? rows[offset + slot].Id.ToString( "N" ) : "";
		using ( Rpc.FilterInclude( actor ) )
		{
			// A delivery-time denial must not prune claims or send a nested denial message.
			if ( !Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
				|| !Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" )
				|| !CurrentReportAuthor( actor, admission, account ) || Current != this
				|| !ReferenceEquals( revision, reviewPolicyRevision ) || !ReferenceEquals( settings, RpConfig.Current )
				|| (helpOnly && !reports.AllowHelpUpdates) ) return;
			var now = RealTime.NowDouble;
			if ( !double.IsFinite( now ) || !double.IsFinite( sampled ) || now < sampled
				|| !rows.SequenceEqual( CurrentRows( now ) ) ) return;

			if ( unacknowledgedOnly )
			{
				staffSnapshotAdmissions[actor.Id] = (admission, revision);
				ReceiveUnacknowledgedClaims( actor.Id, request, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ) );
			}
			else ReceiveMyClaimChoices( actor.Id, request, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ) );
		}
	}

	private void SendUnclaimedChoices( Connection actor, int page, bool helpOnly, bool french, Guid request,
		bool waitingOnly = false, int minutes = 5 )
	{
		const int size = 3;
		if ( Current != this || request == Guid.Empty || page < 1 || page > int.MaxValue / size
			|| minutes is < 1 or > 60 ) return;
		object admission;
		if ( helpOnly )
		{
			if ( !BeginHelpRead( actor, french, out admission ) ) return;
		}
		else
		{
			if ( !BeginReportRead( actor, french, lookup: true, pruneOnDenial: false ) ) return;
			admission = sessions[actor.Id];
		}

		// Observe live claims without pruning the queue or advancing claim clocks.
		var minimumWait = minutes * 60;
		bool WaitedLongEnough( SessionReport report, double now ) =>
			!waitingOnly || (reports.AgeSeconds( report, now ) is int age && age >= minimumWait);

		List<(int Index, SessionReport Report, SessionReport.ClaimState Claim)> PageAt( double now )
		{
			var skip = (page - 1) * size;
			var result = new List<(int Index, SessionReport Report, SessionReport.ClaimState Claim)>( size );
			for ( var index = 1; index <= reports.Count && result.Count < size; index++ )
			{
				var report = reports.AtPage( index );
				if ( helpOnly && !report.HelpNeeded ) continue;
				if ( !WaitedLongEnough( report, now ) ) continue;
				var claim = report.Claim;
				if ( HelpTaken( claim, now ) ) continue;
				if ( skip > 0 )
				{
					skip--;
					continue;
				}
				result.Add( (index, report, claim) );
			}
			return result;
		}

		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		bool CurrentReader() => CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( revision, reviewPolicyRevision ) && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( policy, reports.CurrentPolicy ) && (!helpOnly || reports.AllowHelpUpdates);

		var sampled = RealTime.NowDouble;
		var rows = PageAt( sampled );
		if ( !ValidateReportReader( actor, admission, french, false, pruneOnDenial: false ) || !CurrentReader() ) return;
		string Receipt( int slot ) => slot < rows.Count ? rows[slot].Report.Id.ToString( "N" ) : "";
		using ( Rpc.FilterInclude( actor ) )
		{
			// Changes on earlier pages can shift the original selection, including an empty page.
			if ( !Rp.Server.HasStaffCapability( actor, "drn.reports.read" ) || !CurrentReader() ) return;
			var now = RealTime.NowDouble;
			if ( !double.IsFinite( sampled ) || !double.IsFinite( now ) || now < sampled
				|| !rows.SequenceEqual( PageAt( now ) ) || !CurrentReader() ) return;
			var delivery = RealTime.NowDouble;
			if ( !double.IsFinite( delivery ) || delivery < now ) return;
			foreach ( var row in rows )
				if ( !ReferenceEquals( reports.AtPage( row.Index ), row.Report )
					|| !ReferenceEquals( row.Report.Claim, row.Claim ) || (helpOnly && !row.Report.HelpNeeded)
					|| !WaitedLongEnough( row.Report, delivery ) ) return;
			ReceiveUnclaimedChoices( actor.Id, request, Receipt( 0 ), Receipt( 1 ), Receipt( 2 ) );
		}
	}

	private void ShowUnclaimedReports( Connection actor, int page, bool french )
	{
		const int size = 3;
		if ( !BeginReportRead( actor, french, lookup: true ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var settings = RpConfig.Current;
		var revision = reviewPolicyRevision;
		var policy = reports.CurrentPolicy;
		PruneReportClaims();
		if ( !ValidateReportReader( actor, session, french, false ) ) return;

		// Keep submission order and count the entire queue even for empty pages.
		List<string> PageAt( double now, bool maintain, out int total )
		{
			var result = new List<string>( size );
			total = 0;
			for ( var index = 1; index <= reports.Count; index++ )
			{
				var report = reports.AtPage( index );
				if ( maintain ? report.ClaimAt( now ) is not null : HelpTaken( report.Claim, now ) ) continue;
				if ( total / size + 1 == page ) result.Add( report.Id.ToString( "N" ) );
				total++;
			}
			return result;
		}

		var sampled = RealTime.NowDouble;
		var rows = PageAt( sampled, true, out var count );
		bool CurrentReader() => Current == this && Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
			&& CurrentReportAuthor( actor, session, account ) && Current == this
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, reports.CurrentPolicy )
			&& ReferenceEquals( revision, reviewPolicyRevision );
		bool CurrentPage()
		{
			if ( !CurrentReader() ) return false;
			var now = RealTime.NowDouble;
			if ( !double.IsFinite( sampled ) || !double.IsFinite( now ) || now < sampled ) return false;
			var latest = PageAt( now, false, out var total );
			return CurrentReader() && count == total && rows.SequenceEqual( latest );
		}

		if ( rows.Count == 0 )
		{
			if ( count == 0 && page == 1 )
				ReportReply( actor, french ? "Aucun signalement en attente de prise en charge." : "No unclaimed open reports.", current: CurrentPage );
			else
				ReportReply( actor, french ? "Aucun signalement à prendre en charge sur cette page." : "No unclaimed reports on this page.", current: CurrentPage );
			return;
		}

		var pages = (count + size - 1) / size;
		var heading = french ? $"Signalements à prendre en charge {page}/{pages}" : $"Unclaimed reports {page}/{pages}";
		var hint = french ? "Après examen, utilisez rp_report_claim avec l’ID exact." : "After review, use rp_report_claim with the exact ID.";
		ReportReply( actor, heading + "\n" + string.Join( "\n", rows ) + "\n" + hint, current: CurrentPage );
	}

	private static string ClaimLimitMessage( (int Count, int Limit) refusal, bool french ) => french
		? $"Limite de prise en charge atteinte lors de la demande : {refusal.Count}/{refusal.Limit}."
		: $"Claim limit reached at request time: {refusal.Count}/{refusal.Limit}.";

	private readonly record struct OldestResult( Guid Id, (int Count, int Limit)? Refusal, bool HelpOnly );

	// Never evict an accepted nonce during its admission, even after release or resolution.
	private const int OldestReceiptLimit = 4096;
	private readonly Dictionary<Guid, (object Admission, Dictionary<Guid, OldestResult> Results)> oldestReceipts = new();

	private void ShowNextExpiringClaim( Connection actor, bool french, Guid request = default )
	{
		if ( Current != this || !BeginReportRead( actor, french, lookup: true, requireResolve: true, pruneOnDenial: false ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var settings = RpConfig.Current;
		var revision = reviewPolicyRevision;
		var policy = reports.CurrentPolicy;
		var now = RealTime.NowDouble;
		(SessionReport Report, SessionReport.ClaimState Claim, int Page) NextClaim( double sample )
		{
			var earliest = double.PositiveInfinity;
			var position = 0;
			SessionReport candidate = null;
			SessionReport.ClaimState claimState = null;
			for ( var index = 1; index <= reports.Count; index++ )
			{
				var report = reports.AtPage( index );
				// Strict comparison keeps submission order for equal deadlines.
				if ( report.Claim is not { } claim || claim.SessionId != actor.Id || !ReferenceEquals( claim.Admission, session )
					|| claim.ActiveDeadline( sample ) is not double end || end >= earliest ) continue;
				earliest = end;
				position = index;
				candidate = report;
				claimState = claim;
			}
			return (candidate, claimState, position);
		}

		var (selected, expected, page) = NextClaim( now );
		if ( !ValidateReportReader( actor, session, french, requireResolve: true, pruneOnDenial: false ) || Current != this ) return;
		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
					|| !Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" )
					|| !CurrentReportAuthor( actor, session, account ) || Current != this
					|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( revision, reviewPolicyRevision ) ) return;
				var sample = RealTime.NowDouble;
				if ( !double.IsFinite( now ) || !double.IsFinite( sample ) || sample < now ) return;
				var current = NextClaim( sample );
				if ( !ReferenceEquals( current.Report, selected ) || !ReferenceEquals( current.Claim, expected ) ) return;
				ReceiveMyClaimChoices( actor.Id, request, selected?.Id.ToString( "N" ) ?? "", "", "" );
			}
			return;
		}
		bool SameSelection( double baseline, out double sample )
		{
			sample = default;
			if ( !CurrentClaimReviewer( actor, session, account, revision )
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, reports.CurrentPolicy ) ) return false;
			sample = RealTime.NowDouble;
			if ( !double.IsFinite( baseline ) || !double.IsFinite( sample ) || sample < baseline ) return false;
			var winner = NextClaim( sample );
			return ReferenceEquals( winner.Report, selected ) && ReferenceEquals( winner.Claim, expected ) && winner.Page == page;
		}
		if ( selected is null )
		{
			ReportReply( actor, french ? "Aucune prise en charge en cours avec expiration." : "No active claims with an expiry.",
				current: () => SameSelection( now, out _ ) );
			return;
		}
		if ( !ReferenceEquals( reports.AtPage( page ), selected ) || !ReferenceEquals( selected.Claim, expected ) ) return;
		var checkedAt = RealTime.NowDouble;
		if ( checkedAt < now || expected.ActiveDeadline( checkedAt ) is not double deadline ) return;
		var remaining = (int)Math.Ceiling( deadline - checkedAt );
		var total = reports.Count;
		var details = (selected.HelpNeeded, selected.DetailsPending, selected.DetailsRequested, selected.Clarification,
			selected.GuidanceTopic, expected.SentGuidance, expected.RenewalUsed);
		bool CurrentSelection() => SameSelection( checkedAt, out var sample ) && reports.Count == total
			&& expected.ActiveDeadline( sample ) == deadline && Math.Ceiling( deadline - sample ) == remaining
			&& details == (selected.HelpNeeded, selected.DetailsPending, selected.DetailsRequested, selected.Clarification,
				selected.GuidanceTopic, expected.SentGuidance, expected.RenewalUsed);
		SendReportReview( actor, selected, page, null, french, true, 0, session, remaining, current: CurrentSelection );
	}

	private void SendClaimWindow( Connection actor, string id, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) || !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;

		var settings = RpConfig.Current;
		var report = reports.FindOpen( key, out _ );
		var claim = report?.Claim;
		var sampled = RealTime.NowDouble;
		var revision = reviewPolicyRevision;
		using ( Rpc.FilterInclude( actor ) )
		{
			var allowed = Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
				&& Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" );
			if ( !CurrentReportAuthor( actor, admission, account ) || Current != this
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( revision, reviewPolicyRevision ) ) return;

			// ClaimAt advances the claim clock. Only sample the captured claim at delivery.
			var now = RealTime.NowDouble;
			var seconds = 0;
			if ( allowed && claim is not null && claim.SessionId == actor.Id && ReferenceEquals( claim.Admission, admission )
				&& ReferenceEquals( reports.FindOpen( key, out _ ), report ) && ReferenceEquals( report.Claim, claim )
				&& double.IsFinite( sampled ) && double.IsFinite( now ) && now >= sampled && claim.IsActiveAt( now ) )
				seconds = claim.ActiveDeadline( now ) is double end ? (int)Math.Ceiling( end - now ) : -1;
			ReceiveClaimWindow( actor.Id, request, seconds );
		}
	}

	private bool CurrentClaimReviewer( Connection actor, object admission, long account, object revision ) =>
		Current == this && ReferenceEquals( revision, reviewPolicyRevision )
		&& Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
		&& Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" )
		&& CurrentReportAuthor( actor, admission, account ) && Current == this
		&& ReferenceEquals( revision, reviewPolicyRevision );

	private void ShowMyClaimCapacity( Connection actor, bool french, Guid request = default )
	{
		if ( Current != this || !BeginReportRead( actor, french, lookup: true, requireResolve: true ) ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !ValidateReportReader( actor, session, french, requireResolve: true ) || Current != this ) return;

		if ( request != Guid.Empty )
		{
			var settings = RpConfig.Current;
			var policy = reports.CurrentPolicy;
			var revision = reviewPolicyRevision;
			var sampled = RealTime.NowDouble;
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !CurrentClaimReviewer( actor, session, account, revision )
					|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, reports.CurrentPolicy ) ) return;
				var delivery = RealTime.NowDouble;
				if ( !double.IsFinite( sampled ) || !double.IsFinite( delivery ) || delivery < sampled ) return;
				// ReadClaimCapacity also prunes expired claims. Sample it only once, at delivery.
				var room = reports.ReadClaimCapacity( actor.Id, session, delivery );
				staffSnapshotAdmissions[actor.Id] = (session, revision);
				ReceiveClaimRoom( actor.Id, request, room.Count, room.Limit, room.Lifetime, room.Soonest ?? -1 );
			}
			return;
		}
		var originalSettings = RpConfig.Current;
		var originalPolicy = reports.CurrentPolicy;
		var originalRevision = reviewPolicyRevision;
		var baseline = RealTime.NowDouble;
		var capacity = reports.ReadClaimCapacityWithDueCount( actor.Id, session, baseline, out var due );
		bool CurrentCapacity()
		{
			if ( !CurrentClaimReviewer( actor, session, account, originalRevision )
				|| !ReferenceEquals( originalSettings, RpConfig.Current ) || !ReferenceEquals( originalPolicy, reports.CurrentPolicy ) ) return false;
			var now = RealTime.NowDouble;
			if ( !double.IsFinite( baseline ) || !double.IsFinite( now ) || now < baseline ) return false;

			// ReadClaimCapacity prunes expired claims. Only inspect deadlines during delivery.
			var count = 0;
			var currentDue = 0;
			int? soonest = null;
			for ( var index = 1; index <= reports.Count; index++ )
			{
				if ( reports.AtPage( index ).Claim is not { } claim || claim.SessionId != actor.Id
					|| !ReferenceEquals( claim.Admission, session ) || !claim.IsActiveAt( now ) ) continue;
				count++;
				if ( claim.ActiveDeadline( now ) is not double end ) continue;
				var secondsLeft = (int)Math.Ceiling( end - now );
				if ( secondsLeft <= SessionReports.DueClaimSeconds ) currentDue++;
				if ( soonest is null || secondsLeft < soonest.Value ) soonest = secondsLeft;
			}
			return currentDue == due
				&& capacity == (count, originalPolicy.MaxClaimsPerStaff, originalPolicy.ClaimLifetimeSeconds, soonest);
		}
		var slots = capacity.Limit == 0 ? (french ? "illimitées" : "unlimited")
			: Math.Max( 0, capacity.Limit - capacity.Count ).ToString();
		var lifetime = capacity.Lifetime == 0 ? (french ? "sans expiration" : "no expiry") : $"{capacity.Lifetime} s";
		var message = french
			? $"Mes prises en charge : {capacity.Count} | Places libres : {slots} | Durée des nouvelles prises en charge : {lifetime}"
			: $"My active claims: {capacity.Count} | Free slots: {slots} | New claim lifetime: {lifetime}";
		if ( capacity.Soonest is int seconds )
			message += french ? $" | Prochaine expiration dans {seconds} s" : $" | Next expiry in {seconds} s";
		if ( due > 0 )
			message += french ? $" | Expirations dans les {SessionReports.DueClaimSeconds} s : {due}"
				: $" | Due within {SessionReports.DueClaimSeconds} s: {due}";
		ReportReply( actor, message, current: CurrentCapacity );
	}

	private void TakeOldestReport( Connection actor, string nonce, bool french ) =>
		TakeOldestAvailableReport( actor, nonce, french, helpOnly: false );

	private void TakeOldestAvailableReport( Connection actor, string nonce, bool french, bool helpOnly )
	{
		if ( !BeginReportRead( actor, french, requireResolve: true ) || Current != this ) return;
		if ( nonce is not { Length: 32 } || !Guid.TryParseExact( nonce, "N", out var request ) || request == Guid.Empty )
		{
			ReportReply( actor, french ? "Référence de demande invalide." : "Invalid request reference." );
			return;
		}

		var session = sessions[actor.Id];
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		PruneReportClaims();
		if ( !ValidateReportReader( actor, session, french, requireResolve: true ) || Current != this ) return;

		if ( helpOnly && !reports.AllowHelpUpdates )
		{
			ReportReply( actor, french ? "Liste des demandes d’aide indisponible." : "Help queue unavailable." );
			return;
		}

		if ( !oldestReceipts.TryGetValue( actor.Id, out var receipts ) || !ReferenceEquals( receipts.Admission, session ) )
			oldestReceipts[actor.Id] = receipts = (session, new Dictionary<Guid, OldestResult>());

		if ( receipts.Results.TryGetValue( request, out var result ) )
		{
			if ( result.HelpOnly != helpOnly )
			{
				ReportReply( actor, french ? "Référence déjà utilisée pour une autre demande."
					: "Request reference already used for a different action." );
				return;
			}
		}
		else
		{
			if ( receipts.Results.Count >= OldestReceiptLimit )
			{
				ReportReply( actor, french ? "Limite de session atteinte. Utilisez l’ID exact du signalement."
					: "Session limit reached. Claim by exact report ID." );
				return;
			}

			result = new( Guid.Empty, null, helpOnly );
			// No callbacks between submission-order selection and recording the result.
			for ( var page = 1; page <= reports.Count; page++ )
			{
				var report = reports.AtPage( page );
				if ( helpOnly && !report.HelpNeeded ) continue;
				if ( report.ClaimAt( RealTime.NowDouble ) is not null ) continue;
				if ( reports.TryStartClaim( report, actor.Id, session, RealTime.NowDouble, out var refusal ) )
					result = new( report.Id, null, helpOnly );
				else if ( refusal.HasValue )
					result = new( Guid.Empty, refusal, helpOnly );
				else
				{
					ReportReply( actor, french ? "Prise en charge indisponible." : "Claim unavailable." );
					return;
				}
				break;
			}
			receipts.Results.Add( request, result );
			if ( result.Id != Guid.Empty ) RecordReportAction( ReportChange.Claimed, result.Id );
			if ( result.Id != Guid.Empty ) LogReportAction( actor, "claimed", result.Id );
		}

		if ( result.Refusal is { } denied )
		{
			ReportReply( actor, ClaimLimitMessage( denied, french ) );
			return;
		}
		var id = result.Id;
		if ( id == Guid.Empty && helpOnly )
			ReportReply( actor, french ? "Aucune demande d’aide disponible lors de cette demande."
				: "No unclaimed requests for help at the time of this request." );
		else if ( id == Guid.Empty )
			ReportReply( actor, french ? "Aucun signalement à prendre en charge lors de cette demande."
				: "No unclaimed open reports at the time of this request." );
		else if ( ReferenceEquals( reports.FindOpen( id, out _ )?.ClaimAt( RealTime.NowDouble )?.Admission, session ) )
			ReportReply( actor, french ? $"Signalement pris en charge : {id:N}" : $"Report claimed: {id:N}", id );
		else
			ReportReply( actor, french ? $"Demande déjà traitée pour le signalement {id:N}."
				: $"Request already processed for report {id:N}." );
	}

	private void ShowOldestOpenReport( Connection actor, bool french )
	{
		if ( Current != this || !BeginReportRead( actor, french, lookup: true, pruneOnDenial: false ) ) return;
		ShowOldestAvailableReport( actor, french, Guid.Empty, helpOnly: false );
	}

	private bool OwnsLiveClaim( SessionReport report, Guid actorId, object session ) =>
		report.Claim?.SessionId == actorId && ReferenceEquals( LiveReportReview( report )?.Admission, session );

	// A new claim must not inherit an earlier claimant's request or a voluntary clarification.
	private static bool HasClaimAnswer( SessionReport report ) =>
		report.Claim?.RequestedDetails == true && report.Clarification is not null;

	private static bool MatchesClaimFollowup( SessionReport report, bool answered ) =>
		answered ? HasClaimAnswer( report ) : report.DetailsPending;

	private void ReadAwaitingClaimsPage( Connection actor, int page, bool french ) =>
		ReadClaimRequestsPage( actor, page, french, awaiting: true );

	private void ReadAnsweredClaimsPage( Connection actor, int page, bool french ) =>
		ReadClaimRequestsPage( actor, page, french, awaiting: false );

	private void ReadClaimRequestsPage( Connection actor, int page, bool french, bool awaiting )
	{
		const int size = 3;
		if ( !BeginReportRead( actor, french, lookup: true, requireResolve: true ) ) return;
		var session = sessions[actor.Id];
		bool Matches( SessionReport report ) => MatchesClaimFollowup( report, !awaiting );
		var rows = new List<(SessionReport Report, SessionReport.ClaimState Claim)>( size );
		var count = 0;
		for ( var index = 1; index <= reports.Count; index++ )
		{
			var report = reports.AtPage( index );
			if ( !OwnsLiveClaim( report, actor.Id, session ) || !Matches( report ) ) continue;
			if ( count / size + 1 == page ) rows.Add( (report, report.Claim) );
			count++;
		}

		if ( !ValidateReportReader( actor, session, french, requireResolve: true ) ) return;
		if ( rows.Count == 0 )
		{
			ReportReply( actor, awaiting
				? (french ? "Aucune demande de précision en attente sur cette page." : "No pending clarification requests on this page.")
				: (french ? "Aucune réponse à vos demandes de précision sur cette page." : "No answers to your clarification requests on this page.") );
			return;
		}

		// A release and reclaim by the same session still ends the original request.
		foreach ( var row in rows )
			if ( !ReferenceEquals( reports.FindOpen( row.Report.Id, out _ ), row.Report )
				|| !ReferenceEquals( row.Report.ClaimAt( RealTime.NowDouble ), row.Claim ) || !Matches( row.Report ) ) return;

		var pages = (count + size - 1) / size;
		var heading = awaiting
			? (french ? $"Mes demandes de précision en attente {page}/{pages}" : $"My pending clarification requests {page}/{pages}")
			: (french ? $"Réponses à mes demandes de précision {page}/{pages}" : $"My answered clarification requests {page}/{pages}");
		ReportReply( actor, heading + "\n" + string.Join( "\n", rows.Select( row => row.Report.Id.ToString( "N" ) ) ) );
	}

	private void ReadMyHelpClaimsPage( Connection actor, int page, bool french )
	{
		if ( Current != this || !BeginReportRead( actor, french, lookup: true, requireResolve: true ) ) return;
		var session = sessions[actor.Id];
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( Current != this || !ValidateReportReader( actor, session, french, requireResolve: true ) ) return;
		if ( !reports.AllowHelpUpdates )
		{
			ReportReply( actor, french ? "Liste des demandes d’aide indisponible." : "Help queue unavailable." );
			return;
		}

		SessionReport selected = null;
		SessionReport.ClaimState claim = null;
		var matches = 0;
		for ( var index = 1; index <= reports.Count; index++ )
		{
			var report = reports.AtPage( index );
			if ( !report.HelpNeeded || !OwnsLiveClaim( report, actor.Id, session ) ) continue;
			if ( ++matches != page ) continue;
			selected = report;
			claim = report.Claim;
		}

		if ( !ValidateReportReader( actor, session, french, requireResolve: true ) || Current != this || !reports.AllowHelpUpdates ) return;
		if ( selected is null )
		{
			ReportReply( actor, french ? "Aucune de vos demandes sur cette page ne nécessite encore d’aide."
				: "No claims of yours still need help on this page." );
			return;
		}

		// Even the same reviewer can release and reclaim a case during a permission refresh.
		if ( claim is null || !selected.HelpNeeded || !ReferenceEquals( reports.FindOpen( selected.Id, out _ ), selected )
			|| !ReferenceEquals( selected.ClaimAt( RealTime.NowDouble ), claim ) ) return;
		SendReportReview( actor, selected, page, matches, french, true, 0, session, claim.RemainingSeconds, helpOnly: true );
	}

	private void ReadClaimedReportPage( Connection actor, int page, bool french = false )
	{
		if ( !BeginReportRead( actor, french, lookup: true ) ) return;
		var session = sessions[actor.Id];
		SessionReport selected = null;
		var matches = 0;
		var answered = 0;
		for ( var index = 1; index <= reports.Count; index++ )
		{
			var report = reports.AtPage( index );
			if ( !OwnsLiveClaim( report, actor.Id, session ) ) continue;
			if ( HasClaimAnswer( report ) ) answered++;
			if ( ++matches == page ) selected = report;
		}

		if ( selected is null )
		{
			ReportReply( actor, french ? "Vous ne traitez aucun signalement sur cette page." : "No report claimed by you on that page." );
			return;
		}
		if ( !ValidateReportReader( actor, session, french, requireResolve: true ) ) return;
		ReplyWithReport( actor, selected, page, matches, french, answered: answered );
	}

	private void ReadExactReport( Connection actor, string id, bool french = false )
	{
		if ( !BeginReportRead( actor, french, lookup: true ) ) return;
		if ( id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty
			|| reports.FindOpen( key, out var page ) is not { } report )
		{
			ReportReply( actor, french ? "Aucun signalement ouvert correspondant." : "No matching open report." );
			return;
		}
		ReplyWithReport( actor, report, page, french: french, exact: true );
	}

	private sealed record ClaimReleaseReview( Guid Token, object Admission, long Account, double IssuedAt,
		Dictionary<Guid, SessionReport.ClaimState> Claims, bool HelpOnly, bool? FollowupAnswered );
	private readonly Dictionary<Guid, ClaimReleaseReview> claimReleases = new();

	private static bool NeedsClaimHelp( SessionReport report ) => report.HelpNeeded && !HasClaimAnswer( report );

	private bool MatchesReleaseScope( SessionReport report, bool helpOnly, bool? followupAnswered ) =>
		(!helpOnly || (reports.AllowHelpUpdates && NeedsClaimHelp( report )))
		&& (followupAnswered is null || MatchesClaimFollowup( report, followupAnswered.Value ));

	private void SendClaimRelease( Connection actor, Guid request, bool helpOnly = false, bool answeredOnly = false,
		bool awaitingOnly = false )
	{
		if ( (answeredOnly && awaitingOnly) || (helpOnly && (answeredOnly || awaitingOnly)) ) return;
		// Null leaves the ordinary and help-only scopes independent of follow-up status.
		bool? followupAnswered = answeredOnly || awaitingOnly ? answeredOnly : null;
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportRead( actor, false, requireResolve: true, pruneOnDenial: false )
			|| !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;

		if ( helpOnly )
		{
			if ( !reportPolicyAttempted ) LoadReportPolicy();
			if ( !reports.AllowHelpUpdates || !ValidateReportReader( actor, admission, false, requireResolve: true, pruneOnDenial: false )
				|| !CurrentReportAuthor( actor, admission, account ) || Current != this ) return;
		}

		var revision = reviewPolicyRevision;
		var policy = reports.CurrentPolicy;
		var settings = RpConfig.Current;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now + 10 <= now ) return;

		bool Eligible( SessionReport report, double at ) =>
			MatchesReleaseScope( report, helpOnly, followupAnswered ) && report.Claim is { } claim
			&& claim.SessionId == actor.Id && ReferenceEquals( claim.Admission, admission ) && claim.IsActiveAt( at );

		var claims = new Dictionary<Guid, SessionReport.ClaimState>();
		for ( var page = 1; page <= reports.Count; page++ )
		{
			var report = reports.AtPage( page );
			if ( Eligible( report, now ) ) claims.Add( report.Id, report.Claim );
		}

		claimReleases.Remove( actor.Id );
		var token = claims.Count == 0 ? Guid.Empty : Guid.NewGuid();
		ClaimReleaseReview staged = null;
		if ( claims.Count > 0 )
		{
			staged = new( token, admission, account, now, claims, helpOnly, followupAnswered );
			claimReleases[actor.Id] = staged;
		}
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentClaimReviewer( actor, admission, account, revision )
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, reports.CurrentPolicy )
				|| !ReferenceEquals( staged, claimReleases.GetValueOrDefault( actor.Id ) ) ) return;
			var delivery = RealTime.NowDouble;
			if ( !double.IsFinite( delivery ) || delivery < now || delivery >= now + 10 ) return;
			var count = 0;
			for ( var page = 1; page <= reports.Count; page++ )
			{
				var report = reports.AtPage( page );
				if ( !Eligible( report, delivery ) ) continue;
				if ( !ReferenceEquals( claims.GetValueOrDefault( report.Id ), report.Claim ) ) return;
				count++;
			}
			if ( count != claims.Count ) return;
			ReceiveClaimRelease( actor.Id, request, token, claims.Count );
		}
	}

	private ClaimReleaseReview CurrentClaimRelease( Connection actor, Guid token )
	{
		if ( token == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) || !Connection.All.Contains( actor )
			|| !claimReleases.TryGetValue( actor.Id, out var review ) || review.Token != token
			|| !ReferenceEquals( review.Admission, sessions[actor.Id] ) || review.Account != actor.SteamId.Value ) return null;
		return review;
	}

	private void AbandonClaimRelease( Connection actor, Guid token )
	{
		if ( CurrentClaimRelease( actor, token ) is not null ) claimReleases.Remove( actor.Id );
	}

	private void ConfirmClaimRelease( Connection actor, Guid token, bool french ) =>
		CommitClaimRelease( actor, token, french );

	private void ConfirmClaimRelease( Connection actor, Guid token, bool french, Guid request )
	{
		if ( request == Guid.Empty || token == Guid.Empty || Current != this || actor is not { IsActive: true }
			|| !ProfileReady( actor ) || !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		if ( claimReleases.TryGetValue( actor.Id, out var pending ) && pending.Token == token
			&& (!ReferenceEquals( pending.Admission, admission ) || pending.Account != account) ) return;

		var released = CommitClaimRelease( actor, token, french );
		if ( Current != this || !ReferenceEquals( revision, reviewPolicyRevision )
			|| !CurrentReportAuthor( actor, admission, account ) ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentClaimReviewer( actor, admission, account, revision ) ) return;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveClaimReleaseResult( actor.Id, request, released );
		}
	}

	private int CommitClaimRelease( Connection actor, Guid token, bool french )
	{
		var review = CurrentClaimRelease( actor, token );
		if ( review is null ) return -1;
		var allowed = ValidateReportReader( actor, review.Admission, french, requireResolve: true, pruneOnDenial: false );
		// A reload, abandon or newer review during validation must not consume a different token.
		if ( !ReferenceEquals( review, CurrentClaimRelease( actor, token ) ) ) return -1;
		claimReleases.Remove( actor.Id );
		var now = RealTime.NowDouble;
		if ( !allowed || !double.IsFinite( now ) || now < review.IssuedAt || now >= review.IssuedAt + 10 ) return -1;
		var released = ClearAdmissionClaims( actor.Id, review.Admission, manual: true, reviewed: review );
		ReportReply( actor, french ? $"Prises en charge annulées : {released}" : $"Claims released: {released}" );
		return released;
	}

	private void ReleaseOwnReportClaims( Connection actor, bool french )
	{
		if ( !BeginReportRead( actor, french, requireResolve: true ) ) return;
		var released = ClearAdmissionClaims( actor.Id, sessions[actor.Id], manual: true );
		ReportReply( actor, french ? $"Prises en charge annulées : {released}" : $"Claims released: {released}" );
	}

	private int ClearAdmissionClaims( Guid sessionId, object admission, bool manual,
		ClaimReleaseReview reviewed = null )
	{
		var released = 0;
		for ( var page = 1; page <= reports.Count; page++ )
		{
			var report = reports.AtPage( page );
			if ( report.Claim is not { } claim || claim.SessionId != sessionId
				|| !ReferenceEquals( claim.Admission, admission )
				|| (reviewed is not null && !ReferenceEquals( reviewed.Claims.GetValueOrDefault( report.Id ), claim ))
				|| (reviewed is not null && !MatchesReleaseScope( report, reviewed.HelpOnly, reviewed.FollowupAnswered ))
				|| report.ClaimAt( RealTime.NowDouble ) is null ) continue;

			// Dropping this claim also retires its acknowledgment. The report stays open.
			report.Claim = null;
			if ( manual ) RecordReportAction( ReportChange.Released, report.Id );
			released++;
		}
		return released;
	}

	partial void ReleaseReportClaims( Guid session )
	{
		detailSnapshots.Remove( session );
		staffSnapshotAdmissions.Remove( session );
		claimReleases.Remove( session );
		reviewCancellations.Remove( session );
		inboxDismissals.Remove( session );
		pausedReviews.Remove( session );
		answerAlerts.Remove( session );
		queueAlerts.Remove( session );
		oldestReceipts.Remove( session );
		resolutionAlerts.Remove( session );
		for ( var page = 1; page <= reports.Count; page++ )
		{
			var report = reports.AtPage( page );
			report.Reviewers?.Remove( session );
			if ( report.Claim?.SessionId == session ) report.Claim = null;
		}
	}

	internal Action CaptureStaffChoiceInvalidation( StaffAccess access, Func<long, bool> wasReader )
	{
		bool CurrentScene() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& OwnsActiveScene() && !Scene.IsEditor && ReferenceEquals( StaffAccess.Get( Scene ), access );
		if ( !CurrentScene() ) return null;

		bool Connected( Connection actor, object admission, long account ) =>
			actor is { IsActive: true } && account > 0 && actor.SteamId.Value == account
			&& ReferenceEquals( Connection.Find( actor.Id ), actor ) && Connection.All.Contains( actor )
			&& ProfileReady( actor ) && ReferenceEquals( sessions.GetValueOrDefault( actor.Id ), admission );

		var audience = sessions.Values
			.Where( session => session.Owner is { IsActive: true } )
			.Select( session => (Actor: session.Owner, Admission: session, Account: session.Owner.SteamId.Value) )
			.Where( row => Connected( row.Actor, row.Admission, row.Account ) )
			.Select( row => (row.Actor, row.Admission, row.Account, WasReader: wasReader( row.Account )) )
			.ToArray();
		return () =>
		{
			foreach ( var row in audience )
			{
				if ( !CurrentScene() ) return;
				if ( !Connected( row.Actor, row.Admission, row.Account ) ) continue;
				// A previous recipient can trigger another reload or refresh this player's snapshot.
				if ( staffSnapshotAdmissions.TryGetValue( row.Actor.Id, out var snapshot ) )
				{
					if ( !ReferenceEquals( snapshot.Admission, row.Admission )
						|| ReferenceEquals( snapshot.Revision, reviewPolicyRevision ) ) continue;
					staffSnapshotAdmissions.Remove( row.Actor.Id );
				}
				else if ( !row.WasReader ) continue;
				try
				{
					using ( Rpc.FilterInclude( row.Actor ) )
						ReceiveStaffChoicesInvalidated( row.Actor.Id );
				}
				catch ( Exception ) { Log.Warning( "Private staff choice invalidation failed." ); }
			}
		};
	}

	internal void PruneReportClaims( bool staffReloaded = false )
	{
		if ( Current != this || Scene != Game.ActiveScene ) return;
		if ( staffReloaded ) InvalidateReviewTokens();
		PruneReviewRequests();
		RefreshQueueAlerts();
		foreach ( var pair in answerAlerts.ToArray() ) CurrentAnswerAlert( pair.Key, pair.Value );
		for ( var page = 1; page <= reports.Count; page++ )
			CurrentReportClaim( reports.AtPage( page ) );
	}

	private bool HasLiveClaimOwner( SessionReport.ClaimState claim )
	{
		var owner = Connection.Find( claim.SessionId );
		return owner is { IsActive: true } && ActiveReporter( owner )
			&& ReferenceEquals( sessions.GetValueOrDefault( claim.SessionId ), claim.Admission )
			&& Rp.Server.HasStaffCapability( owner, "drn.reports.read" )
			&& Rp.Server.HasStaffCapability( owner, "drn.reports.resolve" );
	}

	private object CurrentReportClaim( SessionReport report )
	{
		if ( report.ClaimAt( RealTime.NowDouble ) is not { } claim ) return null;
		if ( HasLiveClaimOwner( claim ) )
			return ReferenceEquals( report.ClaimAt( RealTime.NowDouble ), claim ) ? claim.Admission : null;

		if ( ReferenceEquals( report.Claim, claim ) ) report.Claim = null;
		return null;
	}

	private static string ReportGuideDirection( string topic, bool french ) => topic switch
	{
		"inventory" => french ? "Consultez la rubrique Inventaire du guide de la ville." : "See Inventory in the city guide.",
		"garage" => french ? "Dans le guide de la ville, ouvrez Boutique puis le garage." : "In the city guide, go to Shop and choose Open garage.",
		"appearance" => french ? "Dans le guide de la ville, ouvrez Métiers puis Modifier l’apparence." : "In the city guide, go to Jobs and choose Change appearance.",
		"jobs" => french ? "Consultez la rubrique Métiers du guide de la ville." : "See Jobs in the city guide.",
		_ => null
	};

	private void SendClaimGuidance( Connection actor, string id, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var report = reports.FindOpen( key, out _ );
		var claim = report?.Claim;
		var sampled = RealTime.NowDouble;
		var revision = reviewPolicyRevision;
		var policy = reports.CurrentPolicy;
		if ( !BeginReportLookup( actor ) || !policy.AllowStaffGuidance || claim is null || claim.SessionId != actor.Id
			|| !ReferenceEquals( claim.Admission, admission ) || !double.IsFinite( sampled ) || !claim.IsActiveAt( sampled ) ) return;

		var settings = RpConfig.Current;
		bool StillClaimant()
		{
			if ( !Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
				|| !Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" )
				|| !CurrentReportAuthor( actor, admission, account ) || Current != this
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( revision, reviewPolicyRevision )
				|| !ReferenceEquals( policy, reports.CurrentPolicy ) || !ReferenceEquals( reports.FindOpen( key, out _ ), report )
				|| !ReferenceEquals( report.Claim, claim ) ) return false;

			// Sample without advancing the claim clock, including across recipient selection.
			var now = RealTime.NowDouble;
			if ( !double.IsFinite( now ) || now < sampled || !claim.IsActiveAt( now ) ) return false;
			sampled = now;
			return true;
		}

		if ( !StillClaimant() ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !StillClaimant() ) return;
			var topic = claim.SentGuidance && report.GuidanceTopic is "inventory" or "garage" or "appearance" or "jobs"
				? report.GuidanceTopic : "";
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveClaimGuidance( actor.Id, request, topic );
		}
	}

	private void GiveReportGuidance( Connection actor, string id, string topic, bool french ) =>
		TryGiveReportGuidance( actor, id, topic, french, null );

	private void ConfirmReportGuidance( Connection actor, string id, string topic, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		var report = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var original = report?.Claim;
		bool CurrentReader() => Current == this && ReferenceEquals( revision, reviewPolicyRevision )
			&& CurrentReportAuthor( actor, admission, account );
		bool SameClaim() => CurrentReader() && original is not null && original.SessionId == actor.Id
			&& ReferenceEquals( original.Admission, admission ) && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
			&& ReferenceEquals( report.Claim, original ) && original.IsActiveAt( RealTime.NowDouble );

		var recorded = TryGiveReportGuidance( actor, id, topic, french, SameClaim );
		if ( !CurrentReader() ) return;
		var policy = reports.CurrentPolicy;
		var settings = RpConfig.Current;
		var decidedClaim = report?.Claim;
		var decidedTopic = report?.GuidanceTopic;
		var owned = SameClaim();
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentClaimReviewer( actor, admission, account, revision )
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, reports.CurrentPolicy )
				|| !ReferenceEquals( decidedClaim, report?.Claim ) || decidedTopic != report?.GuidanceTopic
				|| (report is not null && !ReferenceEquals( reports.FindOpen( report.Id, out _ ), report ))
				|| (owned && !SameClaim()) ) return;
			if ( recorded && (!owned || !original.SentGuidance || decidedTopic != topic) ) return;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveReportGuidanceResult( actor.Id, request, recorded );
		}
	}

	private bool TryGiveReportGuidance( Connection actor, string id, string topic, bool french, Func<bool> currentClaim )
	{
		if ( !BeginReportRead( actor, french, requireResolve: true ) || Current != this ) return false;
		var session = sessions[actor.Id];
		var unavailable = french ? "Conseil indisponible." : "Guidance unavailable.";
		if ( ReportGuideDirection( topic, french ) is not { } direction || id is not { Length: 32 }
			|| !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty
			|| reports.FindOpen( key, out _ ) is not { } report || report.GuidanceTopic is not null
			|| report.ClaimAt( RealTime.NowDouble ) is not { } claim || claim.SessionId != actor.Id || !ReferenceEquals( claim.Admission, session ) )
		{
			if ( currentClaim is null || currentClaim() ) ReportReply( actor, unavailable );
			return false;
		}

		var authors = Connection.All.Where( c => c.IsActive && c.SteamId.Value == report.Reporter ).Take( 2 ).ToArray();
		if ( authors.Length != 1 || !sessions.TryGetValue( authors[0].Id, out var admission ) )
		{
			if ( currentClaim is null || currentClaim() ) ReportReply( actor, unavailable );
			return false;
		}
		var author = authors[0];
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( Current != this || !ValidateReportReader( actor, session, french, requireResolve: true ) ) return false;
		if ( !reports.AllowStaffGuidance || !CurrentReportAuthor( author, admission, report.Reporter )
			|| Connection.All.Any( c => c.IsActive && c.SteamId.Value == report.Reporter && !ReferenceEquals( c, author ) )
			|| !ReferenceEquals( reports.FindOwnOpen( report.Reporter, id ), report )
			|| !ReferenceEquals( report.ClaimAt( RealTime.NowDouble ), claim ) || (currentClaim is not null && !currentClaim())
			|| !report.TryGiveGuidance( claim, topic ) )
		{
			if ( currentClaim is null || currentClaim() ) ReportReply( actor, unavailable );
			return false;
		}

		// Record before dispatch so a reentrant request cannot send a second direction.
		using ( Rpc.FilterInclude( author ) )
			ReceiveReportGuidance( author.Id, direction );
		if ( Current == this && ReferenceEquals( sessions.GetValueOrDefault( actor.Id ), session )
			&& ReferenceEquals( report.Claim, claim ) && ReferenceEquals( reports.FindOpen( key, out _ ), report )
			&& ValidateReportReader( actor, session, french, requireResolve: true )
			&& (currentClaim is null || currentClaim()) )
			ReportReply( actor, french ? "Conseil envoyé." : "Guidance sent." );
		return true;
	}

	private void AskForReportDetails( Connection actor, string id, bool french ) =>
		TryAskForReportDetails( actor, id, french, null );

	private void ConfirmReportDetails( Connection actor, string id, bool french, Guid request, Action<Guid, string> deliver = null )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		var report = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var original = report?.Claim;
		bool CurrentReviewer() => CurrentClaimReviewer( actor, admission, account, revision );
		bool SameClaim() => original is not null && original.SessionId == actor.Id
			&& ReferenceEquals( original.Admission, admission ) && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
			&& ReferenceEquals( report.Claim, original ) && original.IsActiveAt( RealTime.NowDouble );

		// Only the reviewer receives request-scoped feedback. The author's prompt is independent.
		void Feedback( string text, bool denied )
		{
			if ( !CurrentReportAuthor( actor, admission, account ) ) return;
			using ( Rpc.FilterInclude( actor ) )
			{
				if ( !denied && (!CurrentReviewer() || !SameClaim()) ) return;
				if ( Current != this || !ReferenceEquals( revision, reviewPolicyRevision )
					|| !CurrentReportAuthor( actor, admission, account ) ) return;
				if ( deliver is null ) ReceiveReportReply( actor.Id, text );
				else deliver( actor.Id, text );
			}
		}

		var accepted = TryAskForReportDetails( actor, id, french, () => CurrentReviewer() && SameClaim(),
			text => Feedback( text, false ), text => Feedback( text, true ) );
		if ( !CurrentReviewer() ) return;
		var settings = RpConfig.Current;
		var policy = reports.CurrentPolicy;
		var decidedClaim = report?.Claim;
		var owned = SameClaim();
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentReviewer() || !ReferenceEquals( settings, RpConfig.Current )
				|| !ReferenceEquals( policy, reports.CurrentPolicy ) || !ReferenceEquals( decidedClaim, report?.Claim )
				|| (report is not null && !ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )) ) return;
			if ( owned && !SameClaim() ) return;
			accepted = accepted && owned && original.RequestedDetails;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveReportDetailsResult( actor.Id, request, accepted );
		}
	}

	private bool TryAskForReportDetails( Connection actor, string id, bool french, Func<bool> currentClaim,
		Action<string> feedback = null, Action<string> denied = null )
	{
		if ( !BeginReportRead( actor, french, requireResolve: true, denied: denied ) ) return false;
		var session = sessions[actor.Id];
		feedback ??= text => ReportReply( actor, text );
		var unavailable = french ? "Demande de précision indisponible." : "Clarification request unavailable.";
		if ( (reportPolicyAttempted && !reports.CanRequestDetails) || id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty
			|| reports.FindOpen( key, out _ ) is not { } report || report.ClaimAt( RealTime.NowDouble ) is not { } claim
			|| claim.SessionId != actor.Id || !ReferenceEquals( claim.Admission, session )
			|| report.DetailsRequested || report.Clarification is not null )
		{
			if ( currentClaim is null || currentClaim() ) feedback( unavailable );
			return false;
		}

		var authors = Connection.All.Where( c => c.IsActive && c.SteamId.Value == report.Reporter ).Take( 2 ).ToArray();
		if ( authors.Length != 1 || !sessions.TryGetValue( authors[0].Id, out var admission )
			|| !CurrentReportAuthor( authors[0], admission, report.Reporter ) )
		{
			if ( currentClaim is null || currentClaim() ) feedback( unavailable );
			return false;
		}
		var author = authors[0];

		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !ValidateReportReader( actor, session, french, requireResolve: true, denied: denied ) ) return false;
		if ( !reports.CanRequestDetails || !ReferenceEquals( reports.FindOwnOpen( report.Reporter, id ), report )
			|| !ReferenceEquals( CurrentReportClaim( report ), session )
			|| (currentClaim is not null && !currentClaim())
			|| !CurrentReportAuthor( author, admission, report.Reporter )
			|| Connection.All.Any( c => c.IsActive && c.SteamId.Value == report.Reporter && !ReferenceEquals( c, author ) )
			|| !ReferenceEquals( report.ClaimAt( RealTime.NowDouble ), claim ) || !reports.CanRequestDetails || !report.TryRequestDetails( claim ) )
		{
			if ( currentClaim is null || currentClaim() ) feedback( unavailable );
			return false;
		}

		ReportReply( author, french
			? $"Pouvez-vous ajouter une précision à votre signalement ? ID {key:N}"
			: $"Could you add a clarification to your report? ID {key:N}" );
		if ( currentClaim is not null && !currentClaim() ) return false;
		if ( !ReferenceEquals( author, actor ) && ReferenceEquals( sessions.GetValueOrDefault( actor.Id ), session )
			&& actor.IsActive && ReferenceEquals( Connection.Find( actor.Id ), actor ) )
			feedback( french ? "Précision demandée." : "Clarification requested." );
		return true;
	}

	private void RenewClaimedReport( Connection actor, string id, bool french ) =>
		TryRenewClaimedReport( actor, id, french );

	private bool TryRenewClaimedReport( Connection actor, string id, bool french, Func<bool> currentClaim = null )
	{
		if ( Current != this || !BeginReportRead( actor, french, requireResolve: true ) ) return false;
		var admission = sessions[actor.Id];
		var unavailable = french ? "Renouvellement indisponible." : "Claim renewal unavailable.";
		if ( id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty
			|| reports.FindOpen( key, out _ ) is not { } report || report.Claim is not { } claim
			|| claim.SessionId != actor.Id || !ReferenceEquals( claim.Admission, admission ) )
		{
			ReportReply( actor, unavailable );
			return false;
		}

		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !ValidateReportReader( actor, admission, french, requireResolve: true ) || Current != this ) return false;
		if ( currentClaim is not null && !currentClaim() ) return false;
		var now = RealTime.NowDouble;
		if ( !reports.AllowClaimRenewal || !ReferenceEquals( reports.FindOpen( key, out _ ), report )
			|| !ReferenceEquals( report.Claim, claim ) || !ReferenceEquals( report.ClaimAt( now ), claim )
			|| claim.RemainingSeconds is not int remaining )
		{
			ReportReply( actor, unavailable );
			return false;
		}
		if ( claim.RenewalUsed )
		{
			ReportReply( actor, french ? $"Renouvellement déjà utilisé. Il reste {remaining} s."
				: $"Renewal already used. Claim remaining: {remaining}s." );
			return false;
		}
		if ( !claim.TryRenew( now ) )
		{
			ReportReply( actor, unavailable );
			return false;
		}
		ReportReply( actor, french ? $"Prise en charge renouvelée une fois. Il reste {claim.RemainingSeconds} s."
			: $"One-time renewal used. Claim remaining: {claim.RemainingSeconds}s." );
		return true;
	}

	private void AcknowledgeClaimedReport( Connection actor, string id, bool french ) =>
		TryAcknowledgeClaimedReport( actor, id, french, null );

	private void ConfirmReportAcknowledgment( Connection actor, string id, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		var report = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var original = report?.Claim;
		bool CurrentReader() => Current == this && CurrentReportAuthor( actor, admission, account )
			&& ReferenceEquals( revision, reviewPolicyRevision );
		bool SameClaim() => CurrentReader() && original is not null && original.SessionId == actor.Id
			&& ReferenceEquals( original.Admission, admission ) && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
			&& ReferenceEquals( report.Claim, original ) && original.IsActiveAt( RealTime.NowDouble );

		var recorded = TryAcknowledgeClaimedReport( actor, id, french, SameClaim );
		if ( !CurrentReader() ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
				|| !Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" ) || !CurrentReader() ) return;
			if ( recorded && (!SameClaim() || !original.Acknowledged || !reports.ShowMyReports) ) return;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveReportAcknowledgmentResult( actor.Id, request, recorded );
		}
	}

	private bool TryAcknowledgeClaimedReport( Connection actor, string id, bool french, Func<bool> currentClaim )
	{
		if ( !BeginReportRead( actor, french, requireResolve: true ) ) return false;
		var session = sessions[actor.Id];
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !ValidateReportReader( actor, session, french, requireResolve: true ) ) return false;

		if ( !reports.ShowMyReports || id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key )
			|| key == Guid.Empty || reports.FindOpen( key, out _ ) is not { } report
			|| report.ClaimAt( RealTime.NowDouble ) is not { } claim || claim.SessionId != actor.Id
			|| !ReferenceEquals( CurrentReportClaim( report ), session )
			|| !ReferenceEquals( report.Claim, claim ) || (currentClaim is not null && !currentClaim()) )
		{
			if ( currentClaim is null || currentClaim() ) ReportReply( actor, french ? "Accusé de réception indisponible." : "Acknowledgment unavailable." );
			return false;
		}

		var recorded = claim.TryAcknowledge();
		ReportReply( actor, recorded
			? (french ? "Réception du signalement confirmée." : "Report acknowledged.")
			: (french ? "Réception du signalement déjà confirmée." : "Report already acknowledged.") );
		return recorded;
	}

	private void ChangeReportClaim( Connection actor, string id, bool release, bool french = false ) =>
		TryChangeReportClaim( actor, id, release, french );

	private void ConfirmReportClaimChange( Connection actor, string id, bool release, bool french, Guid request ) =>
		ConfirmReportClaimAction( actor, id, french, request, release, renew: false );

	private void ConfirmReportClaimAction( Connection actor, string id, bool french, Guid request, bool release, bool renew )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		bool CurrentReviewer() => Current == this && ReferenceEquals( revision, reviewPolicyRevision )
			&& Rp.Server.HasStaffCapability( actor, "drn.reports.read" )
			&& Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" )
			&& CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( revision, reviewPolicyRevision );

		// Capture the claim before the first settings or permission callback, even for a same-owner reclaim.
		var report = renew && id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var original = report?.Claim;
		bool SameClaim() => original is not null && original.SessionId == actor.Id
			&& ReferenceEquals( original.Admission, admission ) && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
			&& ReferenceEquals( report.Claim, original );

		var accepted = renew
			? TryRenewClaimedReport( actor, id, french, () => CurrentReviewer() && SameClaim() )
			: TryChangeReportClaim( actor, id, release, french, CurrentReviewer );
		if ( !CurrentReviewer() ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			if ( !CurrentReviewer() ) return;
			if ( renew && accepted )
				accepted = SameClaim() && original.RenewalUsed && original.ActiveDeadline( RealTime.NowDouble ).HasValue;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveReportClaimResult( actor.Id, request, accepted );
		}
	}

	partial void LogReportAction( Connection actor, string action, Guid id );
	private bool TryChangeReportClaim( Connection actor, string id, bool release, bool french, Func<bool> currentReviewer = null )
	{
		if ( !BeginReportRead( actor, french, requireResolve: true ) ) return false;
		if ( id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty
			|| reports.FindOpen( key, out _ ) is not { } report )
		{
			ReportReply( actor, french ? "Aucun signalement ouvert correspondant." : "No matching open report." );
			return false;
		}

		var session = sessions[actor.Id];
		if ( !release && !reportPolicyAttempted )
		{
			LoadReportPolicy();
			if ( !ValidateReportReader( actor, session, french, requireResolve: true ) || !ReferenceEquals( reports.FindOpen( key, out _ ), report ) ) return false;
		}
		var owner = CurrentReportClaim( report );
		if ( currentReviewer is not null )
		{
			var claim = report.Claim;
			if ( !currentReviewer() || !ReferenceEquals( reports.FindOpen( key, out _ ), report )
				|| !ReferenceEquals( report.ClaimAt( RealTime.NowDouble ), claim )
				|| !ReferenceEquals( claim?.Admission, owner ) ) return false;
		}
		if ( owner is not null && !ReferenceEquals( owner, session ) )
		{
			ReportReply( actor, french ? "Signalement déjà pris en charge." : "Report already claimed." );
			return false;
		}
		if ( release )
		{
			report.Claim = null;
			if ( owner is not null ) RecordReportAction( ReportChange.Released, report.Id );
			ReportReply( actor, owner is null
				? (french ? "Ce signalement n’est pas pris en charge." : "Report not claimed.")
				: (french ? "Vous ne prenez plus en charge ce signalement." : "Report claim released.") );
			return owner is not null;
		}

		if ( owner is null )
		{
			if ( !reports.TryStartClaim( report, actor.Id, session, RealTime.NowDouble, out var refusal ) )
			{
				ReportReply( actor, refusal is { } denied ? ClaimLimitMessage( denied, french )
					: (french ? "Prise en charge indisponible." : "Claim unavailable.") );
				return false;
			}
			RecordReportAction( ReportChange.Claimed, report.Id );
			LogReportAction( actor, "claimed", report.Id );
		}
		ReportReply( actor, owner is null
			? (french ? "Vous avez pris en charge ce signalement." : "Report claimed.")
			: (french ? "Vous prenez déjà en charge ce signalement." : "Already claimed by you.") );
		return owner is null;
	}

	private void ReplyWithReport( Connection actor, SessionReport report, int page, int? claimedTotal = null, bool french = false, bool exact = false, int answered = 0 )
	{
		var owner = CurrentReportClaim( report );
		if ( claimedTotal.HasValue && (owner is null || !ReferenceEquals( owner, sessions.GetValueOrDefault( actor.Id ) )) ) return;
		SendReportReview( actor, report, page, claimedTotal, french, exact, answered, owner, report.Claim?.RemainingSeconds );
	}

	private void SendReportReview( Connection actor, SessionReport report, int page, int? claimedTotal, bool french,
		bool exact, int answered, object owner, int? remainingSeconds, bool helpOnly = false, Func<bool> current = null )
	{
		if ( !sessions.TryGetValue( actor.Id, out var admission ) ) return;
		var mine = ReferenceEquals( owner, admission );
		if ( current is null )
		{
			// Ordinary page and exact reads also cross the private filter. Observe without pruning.
			var reader = CaptureReportReader( actor );
			var claim = report.Claim;
			current = () => (!mine || Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" ))
				&& reader() && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
				&& ReferenceEquals( report.Claim, claim ) && (!helpOnly || report.HelpNeeded)
				&& (owner is null || (claim is not null && ReferenceEquals( claim.Admission, owner )
					&& claim.IsActiveAt( RealTime.NowDouble )));
		}
		var status = owner is null ? "" : mine
			? (french ? " | Pris en charge par vous" : " | Claimed by you")
			: (french ? " | Déjà pris en charge" : " | Already claimed");
		var heading = claimedTotal.HasValue
			? (french ? $"Mes signalements en cours {page} sur {claimedTotal.Value}" : $"My claimed report {page} of {claimedTotal.Value}")
			: (french ? $"Signalement ouvert {page} sur {reports.Count}{status}" : $"Open report {page} of {reports.Count}{status}");
		if ( helpOnly && claimedTotal is int total )
			heading = french ? $"Mes signalements nécessitant encore de l’aide {page}/{total}"
				: $"My claims still needing help {page}/{total}";
		if ( claimedTotal.HasValue && answered > 0 )
			heading += french ? $" | Demandes avec réponse : {answered}" : $" | Answered requests: {answered}";
		var details = french
			? $"De {report.Reporter}  •  À propos de {report.Target}\nMotif : {report.Reason}"
			: $"From {report.Reporter}  •  About {report.Target}\nReason: {report.Reason}";
		if ( exact && reports.AllowHelpUpdates && !report.HelpNeeded && ReferenceEquals( reports.FindOpen( report.Id, out _ ), report ) )
			details += french ? "\nLa personne ayant fait ce signalement ne demande plus d’aide." : "\nThe reporter no longer needs help.";
		if ( exact && report.DetailsPending )
			details += french ? "\nEn attente d’une précision." : "\nClarification pending.";
		else if ( exact && report.DetailsRequested && report.Clarification is not null )
			details += french ? "\nRéponse reçue à la demande de précision." : "\nClarification request answered.";
		if ( exact && report.Clarification is string clarification )
			details += french ? $"\nPrécision : {clarification}" : $"\nClarification: {clarification}";
		if ( exact && mine && remainingSeconds is int remaining )
			details += french ? $"\nPrise en charge : {remaining} s restantes" : $"\nClaim remaining: {remaining}s";
		if ( exact && mine && remainingSeconds.HasValue && reports.AllowClaimRenewal && report.Claim is { } activeClaim )
			details += activeClaim.RenewalUsed
				? (french ? " | Renouvellement utilisé" : " | Renewal used")
				: (french ? " | Renouvellement disponible" : " | Renewal available");
		if ( exact && mine && reports.AllowStaffGuidance && report.Claim is { SentGuidance: true } sender
			&& sender.SessionId == actor.Id && ReferenceEquals( sender.Admission, owner )
			&& ReferenceEquals( reports.FindOpen( report.Id, out _ ), report )
			&& ReportGuideDirection( report.GuidanceTopic, french ) is { } direction )
			details += french ? $"\nConseil envoyé : {direction}" : $"\nGuidance sent: {direction}";
		ReportReply( actor, $"{heading}\nID {report.Id:N}\n{details}", report.Id, current: current );
	}

	private static string ResolutionMessage( Guid key, ReportOutcome outcome, bool french ) =>
		(french ? $"Votre signalement a été résolu. ID {key:N}" : $"Your report has been resolved. ID {key:N}")
		+ OutcomeSuffix( outcome, french );

	private static string OutcomeSuffix( ReportOutcome outcome, bool french ) => outcome switch
	{
		ReportOutcome.Handled => french ? " | Traité" : " | Handled",
		ReportOutcome.Duplicate => french ? " | Doublon" : " | Duplicate",
		ReportOutcome.NoAction => french ? " | Sans suite" : " | No action",
		_ => ""
	};

	private void ConfirmReportResolution( Connection actor, string id, string outcome, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || actor is not { IsActive: true } || !ProfileReady( actor )
			|| !ReferenceEquals( Connection.Find( actor.Id ), actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		var revision = reviewPolicyRevision;
		var generic = outcome == "generic";
		var original = id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			? reports.FindOpen( key, out _ ) : null;
		var claim = original?.Claim;

		bool CurrentReviewer() => Current == this && ReferenceEquals( revision, reviewPolicyRevision )
			&& Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" )
			&& (generic || Rp.Server.HasStaffCapability( actor, "drn.reports.read" ))
			&& CurrentReportAuthor( actor, admission, account ) && Current == this
			&& ReferenceEquals( revision, reviewPolicyRevision );

		bool CurrentDecision() => CurrentReviewer() && original is not null
			&& ReferenceEquals( reports.FindOpen( original.Id, out _ ), original )
			&& (generic || (claim is not null && claim.SessionId == actor.Id && ReferenceEquals( claim.Admission, admission )
				&& ReferenceEquals( original.ClaimAt( RealTime.NowDouble ), claim )));

		// Only the explicit generic choice uses the independent resolve-only policy.
		var accepted = generic ? TryCloseReport( actor, id, french, CurrentDecision )
			: TryCloseReportWithOutcome( actor, id, outcome, french, CurrentDecision );
		if ( !CurrentReviewer() ) return;
		using ( Rpc.FilterInclude( actor ) )
		{
			// The report may already be closed. Only the reviewer's authority and admission must still match.
			if ( !CurrentReviewer() ) return;
			staffSnapshotAdmissions[actor.Id] = (admission, revision);
			ReceiveReportResolutionResult( actor.Id, request, accepted );
		}
	}

	private void CloseReportWithOutcome( Connection actor, string id, string outcome, bool french ) =>
		TryCloseReportWithOutcome( actor, id, outcome, french, null );

	private bool TryCloseReportWithOutcome( Connection actor, string id, string outcome, bool french, Func<bool> currentDecision )
	{
		if ( !BeginReportRead( actor, french, requireResolve: true ) ) return false;
		var category = outcome switch
		{
			"handled" => ReportOutcome.Handled,
			"duplicate" => ReportOutcome.Duplicate,
			"no_action" => ReportOutcome.NoAction,
			_ => ReportOutcome.Unspecified
		};
		if ( category == ReportOutcome.Unspecified )
		{
			ReportReply( actor, french ? "Résultat invalide." : "Invalid report outcome." );
			return false;
		}
		return CloseOpenReport( actor, id, french, category, currentDecision );
	}

	private void CloseReport( Connection actor, string id, bool french = false ) =>
		TryCloseReport( actor, id, french, null );

	private bool TryCloseReport( Connection actor, string id, bool french, Func<bool> currentDecision )
	{
		if ( !BeginReportRequest( actor ) ) return false;
		if ( !Rp.Server.HasStaffCapability( actor, "drn.reports.resolve" ) )
		{
			ReportReply( actor, french ? "Accès aux signalements refusé." : "Report access denied." );
			return false;
		}

		return CloseOpenReport( actor, id, french, ReportOutcome.Unspecified, currentDecision );
	}

	private bool CloseOpenReport( Connection actor, string id, bool french, ReportOutcome outcome, Func<bool> currentDecision )
	{
		if ( id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty
			&& reports.FindOpen( key, out _ ) is { } report )
		{
			if ( !sessions.TryGetValue( actor.Id, out var session ) ) return false;
			var claim = report.ClaimAt( RealTime.NowDouble );
			var alert = CurrentResolutionAlert( report.Reporter );
			if ( outcome != ReportOutcome.Unspecified )
			{
				if ( !ValidateReportReader( actor, session, french, requireResolve: true ) ) return false;
				if ( claim is null || !ReferenceEquals( report.Claim, claim ) || !OwnsLiveClaim( report, actor.Id, session ) )
				{
					ReportReply( actor, french ? "Vous devez prendre en charge ce signalement." : "You must claim this report first." );
					return false;
				}
			}

			if ( currentDecision is not null && !currentDecision() ) return false;
			if ( reports.Resolve( key ) )
			{
				RecordReportAction( ReportChange.Resolved, key, ResolutionTag( key, report.Reporter ), outcome );
				LogReportAction( actor, $"resolved {outcome}", key );
				ReportReply( actor, french ? "Signalement résolu." : "Report resolved." );
				if ( alert is not null && ReferenceEquals( alert, CurrentResolutionAlert( report.Reporter ) ) )
					ReportReply( alert.Owner, ResolutionMessage( key, outcome, alert.French ) );
				return true;
			}
		}
		ReportReply( actor, french ? "Aucun signalement ouvert correspondant." : "No matching open report." );
		return false;
	}
}
