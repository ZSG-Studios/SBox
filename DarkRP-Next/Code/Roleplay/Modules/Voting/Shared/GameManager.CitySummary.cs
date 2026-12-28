using System;

/// <summary>Where the city's representative election stands.</summary>
public enum CityElectionPhase
{
	/// <summary>No election and no term, or voting is disabled.</summary>
	None,
	/// <summary>Players can stand for office.</summary>
	Nominations,
	/// <summary>The election ballot is open.</summary>
	Voting,
	/// <summary>A representative holds office.</summary>
	Term,
}

/// <summary>One private snapshot of city government for the M-menu City page.</summary>
public readonly record struct CitySummary(
	bool VotingEnabled, bool LawEnabled,
	string Representative, CityElectionPhase Phase, int PhaseSecondsLeft,
	string PollQuestion, int PollSecondsLeft, int ActiveLaws, Guid NominationId = default );

// Read-only. Standing, voting and laws keep their own host-checked requests. Host: GameManager.CitySummary.Server.cs.
public sealed partial class GameManager
{
#if !SERVER
	private Guid citySummaryRequest;

	/// <summary>
	/// Token and summary. <c>Representative</c> is the office holder's display name while online, else empty.
	/// <c>PhaseSecondsLeft</c> counts down nominations, voting or the term. <c>PollQuestion</c> is the open
	/// advisory poll (not the election), else empty. Capture <c>NominationId</c> from this snapshot
	/// for Stand confirmation. It is empty outside an open nomination window.
	/// </summary>
	internal static event Action<Guid, CitySummary> CitySummaryReply;
#endif

	/// <summary>Ask for the city summary with a fresh nonempty token.</summary>
	internal static void ReadCitySummary( Guid token )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || token == Guid.Empty || token == manager.citySummaryRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.citySummaryRequest = token;
		manager.FetchCitySummary( token );
#endif
	}

	[Rpc.Host]
	private void FetchCitySummary( Guid token )
	{
#if SERVER
		SendCitySummary( Rpc.Caller, token );
#else
		DevCitySummaryRequest( token );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCitySummary( Guid recipient, Guid token, bool voting, bool law, string representative, int phase,
		int phaseSeconds, string pollQuestion, int pollSeconds, int activeLaws, Guid window = default )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || token == Guid.Empty || token != citySummaryRequest
			|| phase is < 0 or > 3 ) return;
		citySummaryRequest = Guid.Empty;
		CitySummaryReply?.Invoke( token, new CitySummary( voting, law,
			representative is { Length: <= 64 } ? representative : "", (CityElectionPhase)phase, Math.Max( 0, phaseSeconds ),
			pollQuestion is { Length: <= 512 } ? pollQuestion : "", Math.Max( 0, pollSeconds ), Math.Max( 0, activeLaws ),
			voting && phase == (int)CityElectionPhase.Nominations && phaseSeconds > 0 ? window : Guid.Empty ) );
#endif
	}

#if !SERVER
	partial void DevCitySummaryRequest( Guid token );
#endif
}
