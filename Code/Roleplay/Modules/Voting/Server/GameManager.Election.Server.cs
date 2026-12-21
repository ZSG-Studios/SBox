using DarkRPNext;

public sealed partial class GameManager
{
	private readonly ElectionConfig electionConfig = new();
	private readonly List<(long Account, string Name)> candidates = new();
	private double nominationsEnd;
	private long officeHolder;
	private double termEnd;

	[ConCmd( "rp_election_open", ConVarFlags.Server | ConVarFlags.Admin, Help = "Start nominations for the city Mayor." )]
	public static void OpenElection( Connection caller )
	{
		if ( caller?.IsHost != true || !VotingEnabled() || Current is null ) return;
		Current.BeginElection();
	}

	private void BeginElection()
	{
		AdvancePoll();
		if ( poll is not null || electionReserved || officeHolder != 0 )
		{
			Log.Warning( "A ballot, nomination or term is still active." );
			return;
		}
		if ( !electionConfig.TryReload( out var error ) ) { Log.Warning( error ); return; }
		var rules = electionConfig.Current;
		var now = RealTime.NowDouble;
		if ( !rules.Enabled || !double.IsFinite( now ) || now < 0 ) return;
		nominationsEnd = now + rules.NominationSeconds;
		nominationId = Guid.NewGuid();
		electionReserved = true;
		ReceiveNominationWindow( nominationId );
		Notify( $"Mayor nominations open for {rules.NominationSeconds}s. Enter rp_candidate to stand." );
		CivicEvent( "how_to_vote", "Mayor nominations open", $"Stand for Mayor within {rules.NominationSeconds}s with rp_candidate." );
	}

	private Func<bool> CaptureNominationReader( Connection caller, Session admission )
	{
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var settings = RpConfig.Current;
		var rules = electionConfig.Current;
		return () => Scene == scene && caller.Id == recipient && caller.SteamId.Value == account
			&& ReferenceEquals( rules, electionConfig.Current ) && CurrentProposalRequest( caller, admission, settings );
	}

	private void ReplyNomination( Connection caller, Func<bool> currentReader, double now, string message, bool? nominated = null )
	{
		// Capture the roster after the decision. Delivery never repeats the operation.
		var roster = candidates.ToArray();
		var account = caller.SteamId.Value;
		var name = caller.DisplayName;
		var reserved = electionReserved;
		var ballot = poll;
		var closed = ballot?.Closed;
		var end = nominationsEnd;
		var window = nominationId;
		var holder = officeHolder;
		var term = termEnd;
		var deadline = reserved ? (ballot?.ClosesAt ?? end) : holder != 0 ? term : 0;
		bool CurrentPhase()
		{
			var deliveredAt = RealTime.NowDouble;
			return currentReader() && double.IsFinite( deliveredAt ) && deliveredAt >= now
				&& reserved == electionReserved && ReferenceEquals( ballot, poll ) && closed == ballot?.Closed
				&& window == nominationId && end == nominationsEnd && holder == officeHolder && term == termEnd
				&& (now < deadline) == (deliveredAt < deadline)
				&& caller.DisplayName == name && candidates.SequenceEqual( roster )
				&& (!nominated.HasValue || candidates.Any( candidate => candidate.Account == account ) == nominated.Value);
		}
		ReplyIfCurrent( caller, message, CurrentPhase );
	}

	private void StandForOffice( Connection caller, Guid reviewed )
	{
		if ( !VotingEnabled() || !ProfileReady( caller ) || !Connection.All.Contains( caller ) ) return;
		var session = sessions[caller.Id];
		if ( Time.NowDouble < session.NextRequest ) return;
		session.NextRequest = Time.NowDouble + 0.25;
		var currentReader = CaptureNominationReader( caller, session );
		AdvancePoll();
		if ( !currentReader() ) return;
		var now = RealTime.NowDouble;
		if ( !electionReserved || poll is not null || !(now < nominationsEnd) )
		{
			ReplyNomination( caller, currentReader, now, "Nominations are closed." );
			return;
		}
		if ( reviewed == Guid.Empty || reviewed != nominationId )
		{
			// Late joiners may have missed the announcement. Refresh only, never retry the mutation.
			using ( Rpc.FilterInclude( caller ) ) ReceiveNominationWindow( nominationId );
			ReplyNomination( caller, currentReader, now, "Review the current nominations and stand again." );
			return;
		}
		var account = caller.SteamId.Value;
		var name = caller.DisplayName;
		if ( account <= 0 || !PolicyValidation.Plain( name, 1, 48 )
			|| candidates.Count >= electionConfig.Current.MaxCandidates
			|| candidates.Any( c => c.Account == account || string.Equals( c.Name, name, StringComparison.OrdinalIgnoreCase ) ) )
		{
			ReplyNomination( caller, currentReader, now, "Candidate list full, invalid name or duplicate candidate." );
			return;
		}
		candidates.Add( (account, name) );
		ReplyNomination( caller, currentReader, now, "Nomination accepted. Stay online through the result.", nominated: true );
	}

	private bool BeginElectionRequest( Connection caller, out double now )
	{
		now = RealTime.NowDouble;
		if ( !VotingEnabled() || !ProfileReady( caller ) || !Connection.All.Contains( caller )
			|| !caller.IsActive || !double.IsFinite( now ) || now < 0 ) return false;

		var session = sessions[caller.Id];
		var time = Time.NowDouble;
		if ( !double.IsFinite( time ) || time < session.NextRequest ) return false;
		session.NextRequest = time + 0.25;
		return true;
	}

	private void WithdrawNomination( Connection caller )
	{
		if ( !ProfileReady( caller ) ) return;
		var admission = sessions[caller.Id];
		if ( !BeginElectionRequest( caller, out var now ) ) return;
		var currentReader = CaptureNominationReader( caller, admission );
		if ( !currentReader() ) return;
		if ( !electionReserved || poll is not null || !(now < nominationsEnd) )
		{
			ReplyNomination( caller, currentReader, now, "Nominations are closed." );
			return;
		}

		var index = candidates.FindIndex( candidate => candidate.Account == caller.SteamId.Value );
		if ( index < 0 )
		{
			ReplyNomination( caller, currentReader, now, "You are not nominated.", nominated: false );
			return;
		}

		candidates.RemoveAt( index );
		ReplyNomination( caller, currentReader, now, "Nomination withdrawn.", nominated: false );
	}

	private void ShowElectionStatus( Connection caller )
	{
		if ( !ProfileReady( caller ) ) return;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var admission = sessions[recipient];
		var scene = Scene;
		var settings = RpConfig.Current;
		var rules = electionConfig.Current;
		if ( !BeginElectionRequest( caller, out var now ) ) return;
		settings ??= RpConfig.Current;
		bool CurrentReader() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& Scene == scene && OwnsActiveScene() && ReferenceEquals( settings, RpConfig.Current )
			&& settings.Enabled( "Voting" ) && settings.Enabled( "Characters" ) && ReferenceEquals( rules, electionConfig.Current )
			&& caller.Id == recipient && caller.SteamId.Value == account && caller.IsActive
			&& ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller )
			&& ProfileReady( caller ) && ReferenceEquals( sessions[recipient], admission );
		if ( !CurrentReader() ) return;

		// Only the regular election lifecycle advances a phase or publishes results.
		var reserved = electionReserved;
		var nominees = candidates.ToArray();
		var nominationDeadline = nominationsEnd;
		var ballot = reserved ? poll : null;
		var closed = ballot?.Closed;
		var turnout = ballot?.Turnout;
		var tally = ballot?.Totals.ToArray();
		var holder = officeHolder;
		var termDeadline = termEnd;
		var deadline = reserved ? (ballot?.ClosesAt ?? nominationDeadline) : holder != 0 ? termDeadline : 0;
		double Remaining( double sample ) => Math.Ceiling( Math.Max( 0, deadline - sample ) );
		var seconds = Remaining( now );
		string message;
		if ( ballot is not null )
			message = closed == false && seconds > 0 ? $"Election voting open for {seconds}s." : "Election voting closed.";
		else if ( reserved && seconds > 0 )
		{
			var nominated = nominees.Any( candidate => candidate.Account == account );
			var status = nominated ? "You are nominated." : "You are not nominated.";
			message = $"Nominations open for {seconds}s. Candidates: {nominees.Length}. {status}";
		}
		else if ( reserved )
			message = "Nominations are closed.";
		else if ( holder != 0 && seconds > 0 )
			message = $"Mayor term active for {seconds}s.";
		else
			message = "No active election or term.";

		bool CurrentStatus()
		{
			if ( !CurrentReader() || reserved != electionReserved || nominationDeadline != nominationsEnd
				|| !candidates.SequenceEqual( nominees ) || holder != officeHolder || termDeadline != termEnd
				|| (reserved && !ReferenceEquals( ballot, poll )) ) return false;
			if ( ballot != null && (closed != ballot.Closed || turnout != ballot.Turnout
				|| !ballot.Totals.SequenceEqual( tally )) ) return false;
			var deliveredAt = RealTime.NowDouble;
			return double.IsFinite( deliveredAt ) && deliveredAt >= now && Remaining( deliveredAt ) == seconds;
		}
		ReplyIfCurrent( caller, message, CurrentStatus );
	}

	partial void AdvanceElection()
	{
		if ( !electionReserved && officeHolder == 0 ) return;
		if ( !VotingEnabled() )
		{
			officeHolder = 0;
			electionReserved = false;
			candidates.Clear();
			return;
		}
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) ) return;
		if ( officeHolder != 0 )
		{
			if ( now < termEnd && Connection.All.Any( c => c.SteamId.Value == officeHolder && ProfileReady( c ) ) ) return;
			officeHolder = 0;
			Notify( "The Mayor's term has ended." );
			CivicEvent( "how_to_vote", "Mayor's term ended", "The city has no Mayor. The default budget applies until the next election." );
			return;
		}
		if ( poll is not null || now < nominationsEnd ) return;
		var accounts = Connection.All.Where( ProfileReady ).Select( c => c.SteamId.Value ).Distinct().ToArray();
		candidates.RemoveAll( c => !accounts.Contains( c.Account ) );
		var settings = RpConfig.Current;
		if ( electionConfig.Current.CanOpenBallot( settings, accounts.Length, candidates.Count ) )
			poll = polls.Open( accounts, Enumerable.Range( 1, candidates.Count ), now, now + settings.VoteDurationSeconds,
				(accounts.Length * settings.VoteQuorumPercent + 99) / 100 );
		if ( poll is null )
		{
			electionReserved = false;
			candidates.Clear();
			Notify( "Election cancelled. No eligible ballot could open." );
			return;
		}
		proposal = new( "Choose the city Mayor", candidates.Select( c => c.Name ).ToArray() );
		Notify( $"Election open for {settings.VoteDurationSeconds}s. Enter rp_ballot or rp_vote." );
		CivicEvent( "how_to_vote", "Mayor election open", $"Vote within {settings.VoteDurationSeconds}s: rp_ballot." );
	}

	partial void CompleteElection( BallotResult<int> result )
	{
		electionReserved = false;
		var winner = result.WinnerIndex is int index ? candidates[index] : default;
		candidates.Clear();
		if ( winner.Account <= 0 || !Connection.All.Any( c => c.SteamId.Value == winner.Account && ProfileReady( c ) ) )
		{
			Notify( "Election closed without an eligible winner." );
			return;
		}
		officeHolder = winner.Account;
		termEnd = RealTime.NowDouble + electionConfig.Current.TermSeconds;
		Notify( $"{winner.Name} was elected Mayor for {electionConfig.Current.TermSeconds}s." );
		CivicEvent( "how_to_vote", "New Mayor", $"{winner.Name} was elected Mayor." );
	}
}
