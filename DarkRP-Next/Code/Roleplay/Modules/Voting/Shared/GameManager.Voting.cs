public sealed partial class GameManager
{
	/// <summary>Read the active poll or submit a numbered choice for an exact ballot.</summary>
	[ConCmd( "rp_vote", Help = "View the current poll or use rp_vote <ballot code> <choice number>." )]
	public static void Vote( string code = "", int choice = 0 ) => Current?.RequestVote( code, choice );

	[Rpc.Host]
	private void RequestVote( string code, int choice )
	{
#if SERVER
		HandleVote( Rpc.Caller, code, choice );
#else
		DevVoteRequest( code, choice );
#endif
	}

	// The ballot panel's choice. Separate from rp_vote, whose replies must keep the command a typing player needs next.
	[Rpc.Host]
	private void RequestBallotChoice( string code, int choice )
	{
#if SERVER
		using var screen = ScreenReplies();
		HandleVote( Rpc.Caller, code, choice );
#else
		DevVoteRequest( code, choice );
#endif
	}

	/// <summary>Request a private page of approved advisory proposals without opening a ballot.</summary>
	[ConCmd( "rp_proposals", Help = "Browse approved advisory proposals by page and optional French output. Example: rp_proposals 1 true" )]
	public static void BrowseProposals( int page = 1, bool french = false ) =>
		Current?.RequestProposals( page, french );

	[Rpc.Host]
	private void RequestProposals( int page, bool french )
	{
#if SERVER
		ShowProposals( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Privately review the exact advisory petition before supporting it.</summary>
	public static void ReadPetition( string id, bool french ) => Current?.RequestPetitionRead( id, french );

	/// <summary>Replace any prior support with the petition just reviewed.</summary>
	public static void SupportPetition( string id, bool french ) => Current?.RequestPetitionSupport( id, french );

	/// <summary>Withdraw this session's support even if the petition is retired.</summary>
	public static void WithdrawPetition( bool french ) => Current?.RequestPetitionWithdrawal( french );

	[Rpc.Host]
	private void RequestPetitionRead( string id, bool french )
	{
#if SERVER
		HandlePetition( Rpc.Caller, PetitionAction.Read, id, french );
#endif
	}

	[Rpc.Host]
	private void RequestPetitionSupport( string id, bool french )
	{
#if SERVER
		HandlePetition( Rpc.Caller, PetitionAction.Support, id, french );
#endif
	}

	[Rpc.Host]
	private void RequestPetitionWithdrawal( bool french )
	{
#if SERVER
		HandlePetition( Rpc.Caller, PetitionAction.Withdraw, null, french );
#endif
	}

	/// <summary>Privately check current support without using a pending review.</summary>
	public static void ReadMyPetition( bool french ) => Current?.RequestMyPetition( french );

	[Rpc.Host]
	private void RequestMyPetition( bool french )
	{
#if SERVER
		ShowMyPetition( Rpc.Caller, french );
#endif
	}

	/// <summary>Opt into or cancel one private reminder for the current advisory poll.</summary>
	public static void SetPollReminder( bool enabled, bool french ) => Current?.RequestPollReminder( enabled, french );

	/// <summary>Read this session's reminder status without opening or voting in a poll.</summary>
	public static void ReadPollReminder( bool french ) => Current?.RequestPollReminderStatus( french );

	[Rpc.Host]
	private void RequestPollReminder( bool enabled, bool french )
	{
#if SERVER
		HandlePollReminder( Rpc.Caller, enabled, french );
#endif
	}

	[Rpc.Host]
	private void RequestPollReminderStatus( bool french )
	{
#if SERVER
		HandlePollReminder( Rpc.Caller, null, french );
#endif
	}

	/// <summary>Request aggregate participation for an ongoing advisory poll.</summary>
	public static void ReadPollTurnout( bool french ) => Current?.RequestPollTurnout( french );

	[Rpc.Host]
	private void RequestPollTurnout( bool french )
	{
#if SERVER
		ShowPollTurnout( Rpc.Caller, french );
#endif
	}

	/// <summary>Read a recent public advisory result, newest first, from position one to five.</summary>
	public static void ReadRecentPoll( int index, bool french ) => Current?.RequestRecentPoll( index, french );

	[Rpc.Host]
	private void RequestRecentPoll( int index, bool french )
	{
#if SERVER
		ShowPollResult( Rpc.Caller, index, french );
#endif
	}

#if !SERVER
	partial void DevVoteRequest( string code, int choice );
#endif
}
