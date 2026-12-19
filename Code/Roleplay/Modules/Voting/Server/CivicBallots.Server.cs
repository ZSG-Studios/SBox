#nullable enable
using System;
using System.Collections.Generic;

namespace DarkRPNext;

internal enum BallotOutcome { NoVotes, NoQuorum, Tie, BelowQuota, Won }

/// <summary>Only Won has a winner. The index addresses both lists in the original choice order.</summary>
internal sealed record BallotResult<TChoice>( Guid Id, BallotOutcome Outcome,
	IReadOnlyList<TChoice> Choices, IReadOnlyList<int> Totals, int EligibleCount, int Turnout,
	int? WinnerIndex ) where TChoice : notnull;

/// <summary>
/// One host-owned collection per voting scope. Supply absolute seconds from one trusted clock.
/// The caller holds each ballot until it has consumed its result. Closed ballots leave the collection.
/// </summary>
internal sealed class CivicBallots<TChoice> where TChoice : notnull
{
	private readonly Dictionary<Guid, CivicBallot<TChoice>> active = new();
	private readonly int maxActive;
	private double lastTime;
	private bool opening;

	internal CivicBallots( int maxActive )
	{
		if ( maxActive < 0 ) throw new ArgumentOutOfRangeException( nameof( maxActive ) );
		this.maxActive = maxActive;
	}

	/// <summary>Open a ballot with a frozen voter list and absolute, exclusive deadline.</summary>
	internal CivicBallot<TChoice>? Open( IEnumerable<long> accounts, IEnumerable<TChoice> options,
		double now, double closesAt, int minimumTurnout = 1, int winningQuota = 1 )
	{
		if ( !Advance( now ) || active.Count >= maxActive ) return null;
		// Input enumerators may call back into the collection while snapshots are built.
		opening = true;
		try
		{
			var ballot = CivicBallot<TChoice>.Create( accounts, options, now, closesAt, minimumTurnout, winningQuota );
			if ( ballot is null || !active.TryAdd( ballot.Id, ballot ) ) return null;
			return ballot;
		}
		finally { opening = false; }
	}

	/// <summary>Use the account resolved by the server from the currently authenticated participant.</summary>
	internal VoteStatus Cast( Guid ballotId, long account, TChoice choice, double now )
	{
		active.TryGetValue( ballotId, out var ballot );
		if ( !Advance( now ) ) return VoteStatus.InvalidTime;
		return ballot?.Cast( ballotId, account, choice, now ) ?? VoteStatus.StaleBallot;
	}

	/// <summary>Call from the host tick even when no votes arrive. Expired slots are immediately reusable.</summary>
	internal bool Advance( double now )
	{
		if ( opening || !double.IsFinite( now ) || now < lastTime ) return false;
		lastTime = now;
		List<Guid>? expired = null;
		foreach ( var ballot in active.Values )
		{
			if ( now < ballot.ClosesAt ) continue;
			ballot.Advance( now );
			(expired ??= new()).Add( ballot.Id );
		}
		if ( expired is not null )
			foreach ( var id in expired ) active.Remove( id );
		return true;
	}
}
