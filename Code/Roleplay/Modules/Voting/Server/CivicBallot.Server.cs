#nullable enable
using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>Host-only vote rejection reasons. Do not broadcast voter eligibility.</summary>
internal enum VoteStatus
{
	StaleBallot,
	InvalidTime,
	Closed,
	Ineligible,
	AlreadyVoted,
	UnknownChoice,
	Accepted
}

/// <summary>One frozen electorate. Choice IDs must have stable value equality for the ballot lifetime.</summary>
internal sealed class CivicBallot<TChoice> where TChoice : notnull
{
	private readonly Dictionary<long, bool> voters;
	private readonly Dictionary<TChoice, int> positions;
	private readonly int[] totals;
	private double lastTime;
	private BallotResult<TChoice>? result;
	internal bool Closed { get; private set; }
	internal int MinimumTurnout { get; }
	internal int WinningQuota { get; }

	internal Guid Id { get; } = Guid.NewGuid();
	internal double ClosesAt { get; }
	internal int EligibleCount { get; }
	internal int Turnout { get; private set; }
	internal IReadOnlyList<TChoice> Choices { get; }
	internal IReadOnlyList<int> Totals { get; }

	private CivicBallot( Dictionary<long, bool> electorate, Dictionary<TChoice, int> slots,
		List<TChoice> choices, double now, double closesAt, int minimumTurnout, int winningQuota )
	{
		voters = electorate;
		EligibleCount = electorate.Count;
		positions = slots;
		Choices = choices.AsReadOnly();
		totals = new int[choices.Count];
		Totals = Array.AsReadOnly( totals );
		lastTime = now;
		ClosesAt = closesAt;
		MinimumTurnout = minimumTurnout;
		WinningQuota = winningQuota;
	}

	internal static CivicBallot<TChoice>? Create( IEnumerable<long> accounts, IEnumerable<TChoice> options,
		double now, double closesAt, int minimumTurnout, int winningQuota )
	{
		if ( accounts is null || options is null || !double.IsFinite( now ) || now < 0
			|| !double.IsFinite( closesAt ) || closesAt <= now ) return null;

		var voters = new Dictionary<long, bool>();
		foreach ( var account in accounts )
		{
			if ( account <= 0 ) return null;
			voters.TryAdd( account, false );
		}
		if ( minimumTurnout < 1 || minimumTurnout > voters.Count
			|| winningQuota < 1 || winningQuota > voters.Count ) return null;

		var slots = new Dictionary<TChoice, int>();
		var choices = new List<TChoice>();
		foreach ( var option in options )
		{
			if ( option is null || option is string text && string.IsNullOrWhiteSpace( text )
				|| !slots.TryAdd( option, choices.Count ) ) return null;
			choices.Add( option );
		}
		return choices.Count < 2 ? null : new( voters, slots, choices, now, closesAt, minimumTurnout, winningQuota );
	}

	internal bool IsOpenAt( double now ) => !Closed && double.IsFinite( now ) && now >= lastTime && now < ClosesAt;

	internal bool CanStillVote( long account, double now ) =>
		IsOpenAt( now ) && voters.TryGetValue( account, out var voted ) && !voted;

	internal VoteStatus Cast( Guid ballotId, long account, TChoice choice, double now )
	{
		if ( ballotId != Id ) return VoteStatus.StaleBallot;
		if ( !Advance( now ) ) return VoteStatus.InvalidTime;
		if ( Closed ) return VoteStatus.Closed;
		if ( !voters.TryGetValue( account, out var voted ) ) return VoteStatus.Ineligible;
		if ( voted ) return VoteStatus.AlreadyVoted;
		if ( choice is null || !positions.TryGetValue( choice, out var slot ) ) return VoteStatus.UnknownChoice;

		// Keep only the participation bit per account, never the account's selection.
		voters[account] = true;
		totals[slot]++;
		Turnout++;
		return VoteStatus.Accepted;
	}

	internal bool Advance( double now )
	{
		if ( !double.IsFinite( now ) || now < lastTime ) return false;
		lastTime = now;
		if ( Closed || now < ClosesAt ) return true;

		var leader = 0;
		var tied = false;
		for ( int i = 1; i < totals.Length; i++ )
		{
			if ( totals[i] == totals[leader] ) tied = true;
			if ( totals[i] <= totals[leader] ) continue;
			leader = i;
			tied = false;
		}

		var outcome = Turnout == 0 ? BallotOutcome.NoVotes
			: Turnout < MinimumTurnout ? BallotOutcome.NoQuorum
			: tied ? BallotOutcome.Tie
			: totals[leader] < WinningQuota ? BallotOutcome.BelowQuota
			: BallotOutcome.Won;

		result = new( Id, outcome, Choices, Totals, EligibleCount, Turnout,
			outcome == BallotOutcome.Won ? leader : null );
		voters.Clear();
		Closed = true;
		return true;
	}

	/// <summary>Returns the final aggregate once. A stale ID never consumes another result.</summary>
	internal BallotResult<TChoice>? TakeResult( Guid ballotId )
	{
		if ( ballotId != Id || !Closed ) return null;
		var completed = result;
		result = null;
		return completed;
	}
}
