using DarkRPNext;

static class BallotChecks
{
	internal static void Run( Action<bool, string> check )
	{
		long[] accounts = [11, 11, 22, 33];
		string[] options = ["A", "B", "C"];
		var owner = new CivicBallots<string>( 1 );
		check( owner.Open( accounts, options, 10, 20, 4 ) == null, "turnout uses distinct accounts" );
		check( owner.Open( accounts, options, 10, 20, 1, 4 ) == null, "impossible quota" );
		check( owner.Open( accounts, ["A", "A"], 10, 20 ) == null, "duplicate choices" );
		check( owner.Open( [], options, 10, 20 ) == null, "empty electorate" );
		check( owner.Open( accounts, options, 10, 10 ) == null, "immediate close" );
		var poll = owner.Open( accounts, options, 10, 20 )!;
		accounts[0] = accounts[1] = 44;
		options[0] = "D";
		check( poll.EligibleCount == 3 && poll.Choices.SequenceEqual( ["A", "B", "C"] ), "frozen choices" );
		check( owner.Cast( poll.Id, 44, "A", 15 ) == VoteStatus.Ineligible, "late account" );
		foreach ( var now in new[] { 14d, double.NaN, double.PositiveInfinity } )
			check( owner.Cast( poll.Id, 11, "A", now ) == VoteStatus.InvalidTime, "invalid clock " + now );
		check( owner.Cast( Guid.Empty, 11, "A", 15 ) == VoteStatus.StaleBallot, "unknown ballot" );
		check( owner.Cast( poll.Id, 11, "D", 15 ) == VoteStatus.UnknownChoice, "new source choice rejected" );
		check( owner.Cast( poll.Id, 11, "A", 15 ) == VoteStatus.Accepted, "original account still eligible" );
		check( owner.Cast( poll.Id, 11, "B", 16 ) == VoteStatus.AlreadyVoted &&
			poll.Totals.SequenceEqual( [1, 0, 0] ), "reconnect cannot change vote" );
		check( owner.Open( accounts, options, 19, 30 ) == null && poll.TakeResult( poll.Id ) == null, "occupied slot" );
		check( owner.Cast( poll.Id, 22, "A", 19.999 ) == VoteStatus.Accepted, "before deadline" );
		check( owner.Cast( poll.Id, 33, "C", 20 ) == VoteStatus.Closed, "exclusive deadline" );
		var next = owner.Open( accounts, options, 20, 30 )!;
		check( next.Id != poll.Id && poll.TakeResult( next.Id ) == null, "reuse slot before collection" );
		check( owner.Cast( poll.Id, 33, "C", 20 ) == VoteStatus.StaleBallot && next.Turnout == 0, "retired ballot" );
		var result = poll.TakeResult( poll.Id );
		check( result?.Id == poll.Id && result.Turnout == 2 && result.Totals.SequenceEqual( [2, 0, 0] )
			&& result.WinnerIndex == 0 && poll.TakeResult( poll.Id ) == null, "collect exactly once" );
		check( new CivicBallots<string>( 1 ).Cast( next.Id, 22, "C", 21 ) == VoteStatus.StaleBallot, "fresh owner" );

		void Resolve( int turnout, int quota, string votes, BallotOutcome outcome, int? winner = null )
		{
			var scope = new CivicBallots<string>( 1 );
			var ballot = scope.Open( [11, 22, 33], ["A", "B", "C"], 10, 20, turnout, quota )!;
			for ( int i = 0; i < votes.Length; i++ )
				check( scope.Cast( ballot.Id, 11 * (i + 1), votes[i].ToString(), 11 ) == VoteStatus.Accepted, "count " + votes );
			scope.Advance( 20 );
			var final = ballot.TakeResult( ballot.Id );
			check( final?.Outcome == outcome && final.WinnerIndex == winner && final.Turnout == votes.Length, outcome.ToString() );
		}
		Resolve( 1, 1, "", BallotOutcome.NoVotes );
		Resolve( 3, 1, "AB", BallotOutcome.NoQuorum );
		Resolve( 1, 2, "AB", BallotOutcome.Tie );
		Resolve( 1, 2, "CAC", BallotOutcome.Won, 2 );
		Resolve( 1, 3, "AAB", BallotOutcome.BelowQuota );
	}
}
