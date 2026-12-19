using System;

// Active laws with their text for the M-menu City page. Read-only. Host: GameManager.LawPage.Server.cs.
public sealed partial class GameManager
{
	/// <summary>Laws per page.</summary>
	internal const int LawPageSize = 6;

#if !SERVER
	private Guid lawPageRequest;
	private int lawPagePage;

	/// <summary>
	/// Token, page, whether a next page exists, and LF-separated rows of <c>number TAB id TAB text</c>
	/// in enactment order (number is 1-based across pages). Empty means no active laws on that page,
	/// or laws are disabled.
	/// </summary>
	internal static event Action<Guid, int, bool, string> LawPageReply;
#endif

	/// <summary>Ask for one page of active laws with a fresh nonempty token.</summary>
	internal static void ReadLawPage( int page, Guid token )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || page is < 1 or > 999 || token == Guid.Empty || token == manager.lawPageRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.lawPageRequest = token;
		manager.lawPagePage = page;
		manager.FetchLawPage( page, token );
#endif
	}

	[Rpc.Host]
	private void FetchLawPage( int page, Guid token )
	{
#if SERVER
		SendLawPage( Rpc.Caller, page, token );
#else
		DevLawPageRequest( page, token );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveLawPage( Guid recipient, Guid token, int page, bool hasNext, string payload )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || token == Guid.Empty || token != lawPageRequest || page != lawPagePage ) return;
		lawPagePage = 0;
		LawPageReply?.Invoke( token, page, hasNext, payload is { Length: <= 8192 } ? payload : "" );
#endif
	}

#if !SERVER
	partial void DevLawPageRequest( int page, Guid token );
#endif
}
