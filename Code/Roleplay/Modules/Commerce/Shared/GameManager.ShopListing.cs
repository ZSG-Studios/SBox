using System;

// Structured shop listing for the M-menu Shop page. Read-only: buying still goes through the
// quote and confirm calls, which the host checks as before. Host answer: GameManager.ShopListing.Server.cs.
public sealed partial class GameManager
{
	/// <summary>Rows per shop listing page.</summary>
	internal const int ShopListingPageSize = 12;

#if !SERVER
	private Guid shopListingRequest;
	private int shopListingPage;

	/// <summary>
	/// Token, page, whether a next page exists, and LF-separated rows of
	/// <c>id TAB name TAB unit cost TAB limit per account TAB units you own TAB category</c>.
	/// Category is <c>featured</c> for products on the server's featured shelf, else empty.
	/// An empty payload means no rows or no answer (shop disabled, page past the end, no match).
	/// </summary>
	internal static event Action<Guid, int, bool, string> ShopListingReply;
#endif

	/// <summary>Ask for one page of products. An empty term lists everything. Use a fresh nonempty token.</summary>
	internal static void ReadShopListing( string term, int page, Guid token )
	{
#if !SERVER
		var manager = Current;
		term ??= "";
		if ( manager is null || page is < 1 or > 999 || token == Guid.Empty || token == manager.shopListingRequest
			|| (term.Length > 0 && !DarkRPNext.Api.InventorySearch.IsValidPhrase( term ))
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.shopListingRequest = token;
		manager.shopListingPage = page;
		manager.FetchShopListing( term, page, token );
#endif
	}

	[Rpc.Host]
	private void FetchShopListing( string term, int page, Guid token )
	{
#if SERVER
		SendShopListing( Rpc.Caller, term, page, token );
#else
		DevShopListingRequest( term, page, token );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveShopListing( Guid recipient, Guid token, int page, bool hasNext, string payload )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || token == Guid.Empty || token != shopListingRequest || page != shopListingPage ) return;
		shopListingPage = 0;
		ShopListingReply?.Invoke( token, page, hasNext, payload is { Length: <= 4096 } ? payload : "" );
#endif
	}

#if !SERVER
	partial void DevShopListingRequest( string term, int page, Guid token );
#endif
}
