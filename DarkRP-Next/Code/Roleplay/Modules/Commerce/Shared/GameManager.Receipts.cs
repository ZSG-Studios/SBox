using DarkRPNext;

// U4-07 private receipts: client API and wire (Server APIs). The request carries a page index and a request id only;
// the host resolves the account from Rpc.Caller, so a player can only ever read their own receipts
// (GameManager.Receipts.Requests.Server.cs). The editor dev session answers from GameManager.Receipts.Dev.cs.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>
	/// One page of the local player's receipts: request id, status, page index, whether an older page exists, and the
	/// rows (newest first, at most <see cref="DrnReceipts.PageSize"/>). Rows are empty unless status is Ok.
	/// </summary>
	internal static event Action<Guid, DrnReceiptsStatus, int, bool, IReadOnlyList<DrnReceipt>> MyReceiptsReply;
#endif

	/// <summary>Ask for one page (0 = newest) of the local player's purchases and payments. Answered by <c>MyReceiptsReply</c>.</summary>
	internal static void RequestMyReceipts( int page, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestReceiptsPage( DrnReceipts.Page( page ), request );
	}

	[Rpc.Host]
	private void RequestReceiptsPage( int page, Guid request )
	{
#if SERVER
		MyReceiptsOnHost( Rpc.Caller, page, request );
#else
		DevMyReceipts( Rpc.Caller, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveMyReceipts( Guid recipient, Guid request, byte status, int page, bool more, string rows )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnReceiptsStatus ), status ) || page < 0 || page > DrnReceipts.MaxPage ) return;
		var state = (DrnReceiptsStatus)status;
		MyReceiptsReply?.Invoke( request, state, page, state == DrnReceiptsStatus.Ok && more,
			state == DrnReceiptsStatus.Ok ? DrnReceipts.Unpack( rows ) : Array.Empty<DrnReceipt>() );
#endif
	}

#if !SERVER
	partial void DevMyReceipts( Connection caller, int page, Guid request );
#endif
}
