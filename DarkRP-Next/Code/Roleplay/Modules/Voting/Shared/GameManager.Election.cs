using System;

public sealed partial class GameManager
{
	// Public window identity, never a grant of eligibility. Only the host opens nominations.
	private Guid nominationId;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveNominationWindow( Guid id )
	{
#if !SERVER
		if ( ReferenceEquals( Current, this ) && id != Guid.Empty ) nominationId = id;
#endif
	}

	/// <summary>Stand under your current public display name during nominations.</summary>
	[ConCmd( "rp_candidate", Help = "Nominate yourself for Mayor." )]
	public static void StandForElection()
	{
		var manager = Current;
		if ( manager != null ) manager.RequestNomination( manager.nominationId );
	}

	/// <summary>Submit the window captured when opening a nomination confirmation.</summary>
	internal static void StandForReviewedElection( Guid reviewed ) => Current?.RequestNomination( reviewed );

	[Rpc.Host]
	private void RequestNomination( Guid reviewed )
	{
#if SERVER
		StandForOffice( Rpc.Caller, reviewed );
#endif
	}
}
