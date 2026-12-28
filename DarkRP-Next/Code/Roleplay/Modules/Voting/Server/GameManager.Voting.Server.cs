using DarkRPNext;

public sealed partial class GameManager
{
	private CivicBallots<int> polls = new( 1 );
	private CivicBallot<int> poll;
	private sealed record BallotText( string Question, IReadOnlyList<string> Labels );
	private BallotText proposal;
	private sealed record PollSummary( string Text, string French, double ClosedAt, RpSettings Settings );
	private readonly List<PollSummary> recentPolls = new( 5 );
	private double lastResultSample;
	private bool electionReserved = false;
	partial void AdvanceElection();
	partial void CompleteElection( BallotResult<int> result );

	private static bool VotingEnabled() => Application.IsDedicatedServer && Networking.IsHost
		&& RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" ) && RpConfig.Current.Enabled( "Voting" );

	[ConCmd( "rp_poll_open", ConVarFlags.Server | ConVarFlags.Admin, Help = "Open one approved advisory poll by exact proposal ID." )]
	public static void OpenPoll( Connection caller, string id )
	{
		if ( caller?.IsHost != true || !VotingEnabled() ) return;
		if ( Current?.StartPoll( id ) is { } error ) Log.Warning( error );
	}

	/// <summary>Open an approved advisory poll. Null when it opened, else the reason (admins and the Mayor).</summary>
	private string StartPoll( string id )
	{
		AdvancePoll();
		if ( poll is not null || electionReserved ) return "A poll is already open.";
		var approvals = new ProposalApprovals();
		if ( !CivicProposalCatalog.TryDiscover( out var items, out var error )
			|| !approvals.TryReload( items.Select( item => (item.Id, item.Question, item.Labels) ), out error ) )
			return $"Poll unavailable. {error}";
		var item = items.FirstOrDefault( candidate => candidate.Id == id );
		if ( item is null || !approvals.IsAllowed( id, item.Question, item.Labels ) )
			return "Proposal is missing or its exact wording has not been approved.";

		var accounts = Connection.All.Where( ProfileReady ).Select( c => c.SteamId.Value ).Distinct().ToArray();
		if ( accounts.Length == 0 ) return "No eligible voters.";
		var settings = RpConfig.Current;
		var minimum = (accounts.Length * settings.VoteQuorumPercent + 99) / 100;
		var now = RealTime.NowDouble;
		poll = polls.Open( accounts, Enumerable.Range( 1, item.Labels.Count ), now, now + settings.VoteDurationSeconds, minimum );
		if ( poll is null ) return "Could not open poll.";
		proposal = new( item.Question, item.Labels );
		CityNotice( ScreenSafe( $"Poll open for {settings.VoteDurationSeconds}s. Vote from the City page. {proposal.Question}" ) );
		return null;
	}

	private void AdvancePoll()
	{
		AdvancePollState();
		AdvanceReminders();
	}

	private void AdvancePollState()
	{
		AdvanceElection();
		ExpirePollResults();
		if ( poll is null ) return;
		if ( !VotingEnabled() )
		{
			poll = null;
			proposal = null;
			polls = new( 1 );
			return;
		}
		if ( !polls.Advance( RealTime.NowDouble ) || !poll.Closed ) return;
		var result = poll.TakeResult( poll.Id );
		var question = proposal;
		poll = null;
		proposal = null;
		if ( result is null ) return;
		if ( electionReserved ) { CompleteElection( result ); return; }
		var outcome = result.WinnerIndex is int index ? question.Labels[index] : result.Outcome switch
		{
			BallotOutcome.NoQuorum => "Quorum not reached",
			BallotOutcome.Tie => "Tie",
			_ => "No winner"
		};
		var text = $"Poll closed ({result.Turnout}/{result.EligibleCount}). {question.Question} — {outcome}";
		var settings = RpConfig.Current;
		var closedAt = RealTime.NowDouble;
		if ( settings.VoteResultSeconds > 0 && double.IsFinite( closedAt ) )
		{
			var limit = ReminderPolicy().RecentResultsLimit;
			var frenchOutcome = result.WinnerIndex.HasValue ? outcome : result.Outcome switch
			{
				BallotOutcome.NoQuorum => "Quorum non atteint",
				BallotOutcome.Tie => "Égalité",
				_ => "Aucun gagnant"
			};
			var french = $"Sondage terminé ({result.Turnout}/{result.EligibleCount}). {question.Question} — {frenchOutcome}";
			if ( recentPolls.Count >= limit ) recentPolls.RemoveRange( limit - 1, recentPolls.Count - limit + 1 );
			recentPolls.Insert( 0, new PollSummary( text, french, closedAt, settings ) );
			lastResultSample = closedAt;
		}
		CityNotice( text );
	}

	private void ExpirePollResults()
	{
		if ( recentPolls.Count == 0 ) return;
		var now = RealTime.NowDouble;
		var settings = RpConfig.Current;
		// Never extend a result after a clock rollback or a disable/re-enable between ticks.
		if ( !ReferenceEquals( recentPolls[0].Settings, settings ) || !VotingEnabled()
			|| !double.IsFinite( now ) || now < lastResultSample )
		{
			recentPolls.Clear();
			return;
		}

		lastResultSample = now;
		while ( recentPolls.Count > 0 && now - recentPolls[^1].ClosedAt >= settings.VoteResultSeconds )
			recentPolls.RemoveAt( recentPolls.Count - 1 );
	}

	private void ShowPollResult( Connection caller, int index = 1, bool french = false )
	{
		if ( !CurrentProposalCaller( caller ) ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var admission = sessions[recipient];
		bool SameAdmission() => Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
			&& sessions.TryGetValue( recipient, out var current ) && ReferenceEquals( current, admission );
		ExpirePollResults();
		if ( !SameAdmission() || !BeginProposalRequest( caller, out var session ) || !VotingEnabled() ) return;
		var settings = RpConfig.Current;
		bool CurrentReader() => SameAdmission() && CurrentProposalRequest( caller, session, settings );
		if ( !CurrentReader() ) return;
		if ( index is < 1 or > 5 || index > recentPolls.Count )
		{
			// New results enter at the front even when the history is already full.
			var count = recentPolls.Count;
			var newest = count == 0 ? null : recentPolls[0];
			ReplyIfCurrent( caller, french ? "Aucun résultat de sondage récent." : "No recent poll result.",
				() => CurrentReader() && recentPolls.Count == count && (count == 0 || ReferenceEquals( newest, recentPolls[0] )) );
			return;
		}
		var summary = recentPolls[index - 1];
		bool CurrentResult()
		{
			if ( !CurrentReader() || index > recentPolls.Count || !ReferenceEquals( recentPolls[index - 1], summary )
				|| !ReferenceEquals( summary.Settings, settings ) ) return false;
			var now = RealTime.NowDouble;
			return double.IsFinite( now ) && now >= lastResultSample && now >= summary.ClosedAt
				&& now - summary.ClosedAt < settings.VoteResultSeconds;
		}
		ReplyIfCurrent( caller, french ? summary.French : summary.Text, CurrentResult );
	}

	// Activity log (Docs/Logging.md); compiles away where not implemented.
	partial void LogBallot( Connection caller, string question, IReadOnlyList<string> labels, int choice, bool counted );
	private void HandleVote( Connection caller, string code, int choice )
	{
		if ( !ProfileReady( caller ) || !Connection.All.Contains( caller ) || !VotingEnabled() ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var settings = RpConfig.Current;
		AdvancePollState();
		bool CurrentViewer() => Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
			&& CurrentProposalRequest( caller, session, settings );
		var ballot = poll;
		var question = proposal;
		if ( ballot is null )
		{
			if ( CurrentViewer() )
				ReplyIfCurrent( caller, "No active poll.", () => CurrentViewer() && poll is null && proposal is null );
			return;
		}
		bool CurrentBallot() => CurrentViewer() && ReferenceEquals( ballot, poll )
			&& question is not null && ReferenceEquals( question, proposal ) && ballot.IsOpenAt( RealTime.NowDouble );
		if ( string.IsNullOrEmpty( code ) )
		{
			if ( !CurrentBallot() ) return;
			var labels = question.Labels.ToArray();
			var choices = string.Join( " | ", labels.Select( (text, i) => $"{i + 1}. {text}" ) );
			ReplyIfCurrent( caller, $"{question.Question} {choices} | rp_vote {ballot.Id:N} <number>",
				() => CurrentBallot() && question.Labels.SequenceEqual( labels ) );
			return;
		}
		if ( code.Length != 32 || !Guid.TryParseExact( code, "N", out var ballotId ) )
		{
			if ( CurrentBallot() ) ReplyIfCurrent( caller, "Use rp_vote for the current ballot code.", CurrentBallot );
			return;
		}
		var status = polls.Cast( ballotId, caller.SteamId.Value, choice, RealTime.NowDouble );
		LogBallot( caller, question?.Question, question?.Labels, choice, status == VoteStatus.Accepted );
		if ( status == VoteStatus.Accepted ) CancelReminder( session );
		ReplyIfCurrent( caller, status switch
		{
			VoteStatus.Accepted => "Vote recorded.",
			VoteStatus.AlreadyVoted => "You have already voted.",
			VoteStatus.Ineligible => "Only players present when voting opened may vote.",
			VoteStatus.UnknownChoice => "Select a listed choice number.",
			_ => "That ballot is no longer available."
		}, CurrentBallot );
	}

	private enum PetitionAction { Read, Support, Withdraw }
	private sealed partial class Session
	{
		internal PetitionSnapshot PendingPetitionRead;
		internal long PollReminderRevision;
	}

	private bool reviewingProposals;
	private long proposalReviewRevision;

	private bool CurrentProposalCaller( Connection caller ) =>
		Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu && ProfileReady( caller )
		&& caller.IsActive && Connection.All.Contains( caller ) && ReferenceEquals( Connection.Find( caller.Id ), caller );

	private bool BeginProposalRequest( Connection caller, out Session session )
	{
		session = null;
		if ( !CurrentProposalCaller( caller ) ) return false;
		session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return false;
		session.NextRequest = now + 0.25;
		return true;
	}

	private bool CurrentProposalRequest( Connection caller, Session session, RpSettings settings ) =>
		CurrentProposalCaller( caller ) && sessions[caller.Id] == session && ReferenceEquals( settings, RpConfig.Current )
		&& settings.Enabled( "Characters" ) && settings.Enabled( "Voting" );

	private void ShowProposals( Connection caller, int page, bool french )
	{
		if ( !BeginProposalRequest( caller, out var session ) ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var settings = RpConfig.Current;
		if ( !VotingEnabled() ) return;
		settings ??= RpConfig.Current;
		var enabled = settings.ShowProposalDirectory;
		bool CurrentDirectory() => Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
			&& CurrentProposalRequest( caller, session, settings ) && settings.ShowProposalDirectory == enabled;
		if ( !CurrentDirectory() ) return;
		var message = enabled ? ReadProposalPage( page, french )
			: (french ? "Répertoire des propositions désactivé." : "Proposal directory disabled.");
		if ( CurrentDirectory() ) ReplyIfCurrent( caller, message, CurrentDirectory );
	}

	private bool TryReviewProposals( out IReadOnlyList<CivicProposal> items, out ProposalApprovals approvals )
	{
		items = null;
		approvals = new ProposalApprovals();
		if ( reviewingProposals ) return false;
		reviewingProposals = true;
		proposalReviewRevision++;
		try
		{
			if ( !CivicProposalCatalog.TryDiscover( out items, out _ ) ) return false;
			var valid = approvals.TryReload( items.Select( item => (item.Id, item.Question, item.Labels) ), out _ );
			RetireStalePetitions( items, valid ? approvals : null );
			return valid;
		}
		catch ( Exception )
		{
			return false;
		}
		finally
		{
			reviewingProposals = false;
		}
	}

	// A rejected allowlist cannot authorize anything. Still retire observed changes in mounted wording.
	private void RetireStalePetitions( IReadOnlyList<CivicProposal> items, ProposalApprovals approvals )
	{
		bool Stale( PetitionSnapshot saved )
		{
			if ( saved is null ) return false;
			if ( !ReferenceEquals( saved.Settings, RpConfig.Current ) ) return true;
			if ( approvals is not null ) return !approvals.IsAllowed( saved.Id, saved.Question, saved.Labels );
			var mounted = items.FirstOrDefault( item => item.Id == saved.Id );
			return mounted is null || mounted.Question != saved.Question || !mounted.Labels.SequenceEqual( saved.Labels );
		}

		foreach ( var session in sessions.Values )
		{
			if ( Stale( session.PendingPetitionRead ) ) session.PendingPetitionRead = null;
			if ( Stale( session.PetitionRead ) ) session.PetitionRead = null;
			if ( Stale( session.PetitionSigned ) ) session.PetitionSigned = null;
		}
	}

	private string ReadProposalPage( int page, bool french )
	{
		const int size = 2;
		if ( page is < 1 or > 9999 ) return french ? "Page invalide." : "Invalid page.";
		if ( !TryReviewProposals( out var items, out var approvals ) )
			return french ? "Propositions indisponibles." : "Proposals unavailable.";

		// Discovery supplies ordinal IDs. Filter the complete review before selecting the page.
		var skip = (page - 1) * size;
		var lines = new List<string>( size + 2 );
		foreach ( var item in items )
		{
			if ( !approvals.IsAllowed( item.Id, item.Question, item.Labels ) ) continue;
			if ( skip-- > 0 ) continue;
			if ( lines.Count == size )
			{
				if ( page < 9999 )
					lines.Add( french ? $"Page suivante : rp_proposals {page + 1} true" : $"Next page: rp_proposals {page + 1}" );
				break;
			}
			lines.Add( $"{item.Id} — {item.Question}\n{string.Join( " | ", item.Labels )}" );
		}
		if ( lines.Count == 0 ) return french ? "Aucune proposition sur cette page." : "No proposals on this page.";
		var heading = french ? $"Propositions consultatives — page {page}" : $"Advisory proposals — page {page}";
		return heading + "\n" + string.Join( "\n", lines );
	}

	partial void LogPetition( Connection caller, string id, bool supported );
	private void HandlePetition( Connection caller, PetitionAction action, string id, bool french )
	{
		if ( reviewingProposals || !BeginProposalRequest( caller, out var session ) ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;

		// An admitted attempt consumes the review, never the existing signature.
		var review = session.PetitionRead;
		session.PendingPetitionRead = null;
		session.PetitionRead = null;
		if ( action == PetitionAction.Withdraw )
		{
			if ( session.PetitionSigned is not null ) LogPetition( caller, id, false );
			session.PetitionSigned = null;
			ReplyIfCurrent( caller, french ? "Aucun soutien actif." : "No active petition support.", () =>
				Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
				&& CurrentProposalCaller( caller ) && ReferenceEquals( sessions[recipient], session )
				&& session.PetitionSigned is null );
			return;
		}

		if ( !VotingEnabled() ) return;
		var settings = RpConfig.Current;
		bool CurrentReader() => Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
			&& CurrentProposalRequest( caller, session, settings );
		void Refuse( string reason, Func<bool> stillRefused = null ) =>
			ReplyIfCurrent( caller, reason, () => CurrentReader() && (stillRefused is null || stillRefused()) );
		if ( !CurrentProposalRequest( caller, session, settings ) ) return;
		if ( settings.ProposalSupportTarget == 0 )
		{
			Refuse( french ? "Pétitions désactivées." : "Petitions disabled.", () => settings.ProposalSupportTarget == 0 );
			return;
		}

		var unavailable = french ? "Pétition indisponible." : "Petition unavailable.";
		if ( !AddonMetadata.ValidId( id ) )
		{
			Refuse( unavailable );
			return;
		}

		var valid = TryReviewProposals( out var items, out var approvals );
		if ( !CurrentProposalRequest( caller, session, settings ) ) return;
		var revision = proposalReviewRevision;
		var target = settings.ProposalSupportTarget;
		var item = valid ? items.FirstOrDefault( candidate => candidate.Id == id ) : null;
		if ( item is null || !approvals.IsAllowed( id, item.Question, item.Labels ) )
		{
			var labels = item?.Labels.ToArray();
			bool StillUnavailable()
			{
				if ( revision != proposalReviewRevision || settings.ProposalSupportTarget != target ) return false;
				// A failed discovery has no trusted catalog to search. Never retry it during delivery.
				if ( !valid ) return true;
				var found = items.FirstOrDefault( candidate => candidate.Id == id );
				return ReferenceEquals( found, item ) && (found is null || (found.Labels.SequenceEqual( labels )
					&& !approvals.IsAllowed( id, found.Question, found.Labels )));
			}
			Refuse( unavailable, StillUnavailable );
			return;
		}

		bool CurrentPetition() => CurrentReader() && settings.ProposalSupportTarget == target
			&& revision == proposalReviewRevision && session.PetitionRead is null && session.PendingPetitionRead is null
			&& item.Id == id && approvals.IsAllowed( id, item.Question, item.Labels );
		if ( action != PetitionAction.Read )
		{
			if ( review?.Id != id || !ReferenceEquals( review.Settings, settings )
				|| !approvals.IsAllowed( id, review.Question, review.Labels ) )
			{
				var prior = session.PetitionSigned;
				ReplyIfCurrent( caller, french ? "Relisez cette pétition avant de la soutenir." : "Read this petition again before supporting it.",
					() => CurrentPetition() && ReferenceEquals( prior, session.PetitionSigned ) );
				return;
			}
			session.PetitionSigned = review;
			LogPetition( caller, id, true );
		}

		var count = PetitionCount( id );
		var status = french ? $"Soutiens : {count}/{settings.ProposalSupportTarget}" : $"Support: {count}/{settings.ProposalSupportTarget}";
		if ( session.PetitionSigned?.Id == id ) status += french ? " — Vous soutenez cette pétition." : " — You support this petition.";
		var message = $"{id} — {item.Question}\n{string.Join( " | ", item.Labels )}\n{status}";
		if ( action != PetitionAction.Read )
		{
			ReplyIfCurrent( caller, message, () => CurrentPetition() && ReferenceEquals( review, session.PetitionSigned )
				&& approvals.IsAllowed( id, review.Question, review.Labels ) && PetitionCount( id ) == count );
			return;
		}

		// A reentrant sign attempt must never consume a review still awaiting private delivery.
		if ( !CurrentReader() || session.PetitionRead is not null || session.PendingPetitionRead is not null ) return;
		var pending = new PetitionSnapshot( id, item.Question, item.Labels.ToArray(), settings );
		var signed = session.PetitionSigned;
		var ticket = session.Route.Ticket;
		bool CurrentReview() => CurrentReader() && session.Route.Ticket == ticket
			&& ReferenceEquals( pending, session.PendingPetitionRead ) && session.PetitionRead is null
			&& ReferenceEquals( signed, session.PetitionSigned ) && PetitionCount( id ) == count
			&& pending.Labels.SequenceEqual( item.Labels );
		session.PendingPetitionRead = pending;
		try
		{
			var accepted = false;
			ReplyIfCurrent( caller, message, () => accepted = CurrentReview() );
			if ( accepted && CurrentReview() ) session.PetitionRead = pending;
		}
		finally
		{
			if ( ReferenceEquals( session.PendingPetitionRead, pending ) ) session.PendingPetitionRead = null;
		}
	}

	private int PetitionCount( string id ) =>
		sessions.Values.Count( peer => peer.PetitionSigned?.Id == id && CurrentProposalCaller( peer.Owner ) );

	private void ShowMyPetition( Connection caller, bool french )
	{
		if ( reviewingProposals || !BeginProposalRequest( caller, out var session ) ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var signed = session.PetitionSigned;
		var settings = RpConfig.Current;
		if ( !VotingEnabled() ) return;
		settings ??= RpConfig.Current;
		var target = settings.ProposalSupportTarget;
		bool CurrentReader() => Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
			&& CurrentProposalRequest( caller, session, settings ) && settings.ProposalSupportTarget == target;
		if ( !CurrentReader() || !ReferenceEquals( signed, session.PetitionSigned ) ) return;

		var valid = signed is not null && target > 0 && ReferenceEquals( signed.Settings, settings )
			&& TryReviewProposals( out _, out var approvals ) && approvals.IsAllowed( signed.Id, signed.Question, signed.Labels );
		if ( !CurrentReader() ) return;
		if ( !valid || !ReferenceEquals( signed, session.PetitionSigned ) )
		{
			// Review can retire an obsolete signature. Never clear a replacement.
			if ( session.PetitionSigned is not null )
			{
				if ( !ReferenceEquals( signed, session.PetitionSigned ) ) return;
				session.PetitionSigned = null;
			}
			ReplyIfCurrent( caller, french ? "Aucun soutien actif." : "No active petition support.",
				() => CurrentReader() && session.PetitionSigned is null );
			return;
		}

		var count = PetitionCount( signed.Id );
		var labels = signed.Labels.ToArray();
		ReplyIfCurrent( caller, french ? $"{signed.Id} — Soutiens : {count}/{target}"
			: $"{signed.Id} — Support: {count}/{target}",
			() => CurrentReader() && ReferenceEquals( signed, session.PetitionSigned )
				&& signed.Labels.SequenceEqual( labels ) && PetitionCount( signed.Id ) == count );
	}

	private BallotReminderConfig reminderPolicy;
	private bool remindersPending;

	private BallotReminderConfig ReminderPolicy()
	{
		if ( reminderPolicy is null )
		{
			reminderPolicy = new BallotReminderConfig();
			if ( !reminderPolicy.TryReload( out var error ) ) Log.Warning( error );
		}
		return reminderPolicy;
	}

	private static void CancelReminder( Session session )
	{
		session.ReminderPoll = Guid.Empty;
		session.ReminderSettings = null;
		session.PollReminderFrench = false;
	}

	private bool CanRemind( Session session, CivicBallot<int> ballot, RpSettings settings, double now ) =>
		ballot is not null && poll == ballot && !electionReserved && CurrentProposalRequest( session.Owner, session, settings )
		&& ballot.CanStillVote( session.Owner.SteamId.Value, now );

	private void HandlePollReminder( Connection caller, bool? enabled, bool french )
	{
		if ( !BeginProposalRequest( caller, out var session ) ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		if ( enabled == false )
		{
			if ( session.ReminderSettings is not null ) CancelReminder( session );
			var retainedPoll = session.ReminderPoll;
			ReplyIfCurrent( caller, french ? "Rappel désactivé." : "Poll reminder off.", () =>
				Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
				&& CurrentProposalCaller( caller ) && ReferenceEquals( sessions[recipient], session )
				&& session.ReminderSettings is null && session.ReminderPoll == retainedPoll );
			return;
		}
		if ( !VotingEnabled() ) return;
		var settings = RpConfig.Current;
		var ballot = poll;
		var policy = ReminderPolicy();
		var lead = policy.SecondsBeforeClose;
		if ( !CurrentProposalRequest( caller, session, settings ) || poll != ballot ) return;
		if ( session.ReminderSettings is not null && (session.ReminderPoll != ballot?.Id
			|| !ReferenceEquals( session.ReminderSettings, settings )) ) CancelReminder( session );

		var now = RealTime.NowDouble;
		var available = lead != 0 && CanRemind( session, ballot, settings, now );
		void ReplyReminder( string message )
		{
			// A replacement can reuse the same ballot, settings and language.
			var revision = session.PollReminderRevision;
			var reserved = electionReserved;
			var closed = ballot?.Closed;
			var open = ballot?.IsOpenAt( now );
			var reminder = session.ReminderPoll;
			var subscription = session.ReminderSettings;
			var language = session.PollReminderFrench;
			bool CurrentStatus()
			{
				if ( Scene != scene || caller.Id != recipient || caller.SteamId.Value != account
					|| !CurrentProposalRequest( caller, session, settings ) || !ReferenceEquals( poll, ballot )
					|| reserved != electionReserved || !ReferenceEquals( policy, reminderPolicy ) || policy.SecondsBeforeClose != lead
					|| session.ReminderPoll != reminder || !ReferenceEquals( subscription, session.ReminderSettings )
					|| session.PollReminderFrench != language || session.PollReminderRevision != revision ) return false;
				var deliveredAt = RealTime.NowDouble;
				return closed == ballot?.Closed && open == ballot?.IsOpenAt( deliveredAt )
					&& available == (lead != 0 && CanRemind( session, ballot, settings, deliveredAt ));
			}
			ReplyIfCurrent( caller, message, CurrentStatus );
		}

		if ( !available )
		{
			if ( session.ReminderSettings is not null ) CancelReminder( session );
			ReplyReminder( french ? "Rappel indisponible." : "Poll reminder unavailable." );
			return;
		}

		// A delivered reminder retains only the ballot ID to prevent a second alert on re-subscription.
		if ( session.ReminderPoll == ballot.Id && session.ReminderSettings is null )
		{
			ReplyReminder( french ? "Rappel déjà envoyé." : "Poll reminder already sent." );
			return;
		}
		if ( enabled == true )
		{
			session.ReminderPoll = ballot.Id;
			session.PollReminderFrench = french;
			session.ReminderSettings = settings;
			session.PollReminderRevision++;
			remindersPending = true;
		}
		ReplyReminder( session.ReminderSettings is null
			? (french ? "Rappel désactivé." : "Poll reminder off.")
			: (french ? $"Rappel activé pour les {lead} dernières secondes." : $"Poll reminder on for the final {lead} seconds.") );
	}

	private void AdvanceReminders()
	{
		if ( !remindersPending ) return;
		remindersPending = false;
		var scene = Scene;
		var ballot = poll;
		var settings = RpConfig.Current;
		var policy = reminderPolicy;
		var lead = policy?.SecondsBeforeClose ?? 0;
		var now = RealTime.NowDouble;
		List<(Session Viewer, Guid Recipient, long Account)> due = null;
		foreach ( var session in sessions.Values )
		{
			if ( session.ReminderSettings is null ) continue;
			if ( session.ReminderPoll != ballot?.Id || !ReferenceEquals( session.ReminderSettings, settings )
				|| !CanRemind( session, ballot, settings, now ) )
			{
				CancelReminder( session );
				continue;
			}
			if ( ballot.ClosesAt - now > lead ) remindersPending = true;
			else (due ??= new()).Add( (session, session.Owner.Id, session.Owner.SteamId.Value) );
		}

		if ( due is null ) return;
		foreach ( var (session, recipient, account) in due )
		{
			if ( session.ReminderPoll != ballot.Id || !ReferenceEquals( session.ReminderSettings, settings ) ) continue;
			bool SameViewer() => Scene == scene && session.Owner.Id == recipient && session.Owner.SteamId.Value == account;
			if ( !SameViewer() || !CanRemind( session, ballot, settings, RealTime.NowDouble ) )
			{
				CancelReminder( session );
				continue;
			}
			if ( !ReferenceEquals( policy, reminderPolicy ) || policy?.SecondsBeforeClose != lead )
			{
				// An earlier recipient changed the window. Re-evaluate remaining subscriptions next tick.
				remindersPending = true;
				continue;
			}
			var french = session.PollReminderFrench;
			// Consume before entering the recipient filter. A nested tick must not resend.
			session.ReminderSettings = null;
			session.PollReminderFrench = false;
			bool CurrentReminder()
			{
				var deliveredAt = RealTime.NowDouble;
				return SameViewer() && ReferenceEquals( poll, ballot )
					&& session.ReminderPoll == ballot.Id && session.ReminderSettings is null && !session.PollReminderFrench
					&& ReferenceEquals( policy, reminderPolicy ) && policy?.SecondsBeforeClose == lead
					&& deliveredAt >= now && ballot.ClosesAt - deliveredAt <= lead
					&& CanRemind( session, ballot, settings, deliveredAt );
			}
			try
			{
				ReplyIfCurrent( session.Owner, french ? "Rappel : le sondage consultatif se termine bientôt. Votez depuis la page Ville."
					: "Reminder: the advisory poll closes soon. Vote from the City page.", CurrentReminder );
			}
			catch ( Exception )
			{
				Log.Warning( "Poll reminder delivery failed." );
			}
		}
	}

	private void ShowPollTurnout( Connection caller, bool french )
	{
		if ( !BeginProposalRequest( caller, out var session ) ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var ballot = poll;
		var text = proposal;
		var turnout = ballot?.Turnout;
		var reserved = electionReserved;
		var closed = ballot?.Closed;
		var open = ballot?.IsOpenAt( RealTime.NowDouble );
		var settings = RpConfig.Current;
		if ( !VotingEnabled() ) return;
		settings ??= RpConfig.Current;
		var policy = ReminderPolicy();
		var show = policy.ShowTurnout;
		bool CurrentTurnout() => Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
			&& CurrentProposalRequest( caller, session, settings ) && ReferenceEquals( ballot, poll )
			&& ReferenceEquals( text, proposal ) && turnout == ballot?.Turnout
			&& ReferenceEquals( policy, reminderPolicy ) && policy.ShowTurnout == show
			&& reserved == electionReserved && closed == ballot?.Closed && open == ballot?.IsOpenAt( RealTime.NowDouble );
		if ( !CurrentTurnout() ) return;
		if ( !show || reserved || ballot is null || open != true )
		{
			ReplyIfCurrent( caller, french ? "Participation indisponible." : "Poll turnout unavailable.", CurrentTurnout );
			return;
		}

		ReplyIfCurrent( caller, french
			? $"Participation : {turnout}/{ballot.EligibleCount} — minimum requis : {ballot.MinimumTurnout}."
			: $"Turnout: {turnout}/{ballot.EligibleCount} — minimum required: {ballot.MinimumTurnout}.", CurrentTurnout );
	}
}
