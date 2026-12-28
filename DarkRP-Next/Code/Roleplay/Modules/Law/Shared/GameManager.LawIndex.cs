public sealed partial class GameManager
{
	/// <summary>Request three active IDs in enactment order. Pages start at one and unused slots are empty.</summary>
	public static void ReadLawChoices( int page, Guid request )
	{
		if ( page is >= 1 and <= 9999 && request != Guid.Empty ) Current?.RequestLawChoices( page, request );
	}

	[Rpc.Host]
	private void RequestLawChoices( int page, Guid request )
	{
#if SERVER
		ShowLawChoices( Rpc.Caller, page, request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string> LawChoicesReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveLawChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( first != "" && !DarkRPNext.AddonMetadata.ValidId( first ) ) return;
		if ( second != "" && (first == "" || second == first || !DarkRPNext.AddonMetadata.ValidId( second )) ) return;
		if ( third != "" && (second == "" || third == first || third == second || !DarkRPNext.AddonMetadata.ValidId( third )) ) return;
		LawChoicesReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>Request one private page of active law IDs in enactment order.</summary>
	[ConCmd( "rp_law_index", Help = "Find active law IDs by page. Read a specific law with rp_law and its ID." )]
	public static void BrowseLawIndex( int page = 1 ) => Current?.RequestLawIndex( page );

	[Rpc.Host]
	private void RequestLawIndex( int page )
	{
#if SERVER
		ShowLawIndex( Rpc.Caller, page );
#endif
	}
}
