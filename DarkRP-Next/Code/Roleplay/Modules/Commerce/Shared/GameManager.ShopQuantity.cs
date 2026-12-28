using DarkRPNext;

// U4-05 shop quantities (Server APIs, project rule): a quantity on the shop review and purchase, for stackable items
// only (food, drink, ammo, materials), bounded by the stack limit, free inventory room and funds. Weapons, gear, vehicles
// and anything else stay at one. The review and confirmation are Server's (GameManager.Purchases.Server.cs); its two hooks
// ShopQuoteIssued / ShopQuoteCompleted are implemented in GameManager.ShopQuantity.Requests.Server.cs. Each unit is its
// own journal row with its own receipt and checks; a buy that stops early reports how many units were bought.
public sealed partial class GameManager
{
	/// <summary>Largest quantity one review can carry.</summary>
	internal const int ShopQuantityMax = 99;

#if !SERVER
	/// <summary>
	/// The quantity for one shop review: request, quote code, quantity the quote will buy, the most this player could buy
	/// now (1 for single-unit items), and the total cost. Raised just before <c>ShopReviewReply</c> for the same request
	/// (whose cost stays the unit price). Every M-menu review gets one, so the page can draw the quantity stepper.
	/// </summary>
	internal static event Action<Guid, Guid, int, int, long> ShopQuantityReply;
#endif

	/// <summary>
	/// Ask for a review of <paramref name="quantity"/> units (clamped to 1..max on the host). Answered by
	/// <c>ShopQuantityReply</c> then <c>ShopReviewReply</c>, or <c>ShopReviewRefused</c>. Confirm with <c>ConfirmPurchase</c>
	/// and the quote code as usual; the result message says how many units were bought.
	/// </summary>
	internal static void RequestShopReviewQuantity( string productId, int quantity, Guid request )
	{
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( productId ) )
			Current?.RequestPurchaseReviewQuantity( productId, Math.Clamp( quantity, 1, ShopQuantityMax ), request );
	}

	[Rpc.Host]
	private void RequestPurchaseReviewQuantity( string productId, int quantity, Guid request )
	{
		if ( request == Guid.Empty || !DarkRPNext.AddonMetadata.ValidId( productId ) ) return;
#if SERVER
		using var screen = ScreenReplies();
		quantity = Math.Clamp( quantity, 1, ShopQuantityMax );
		ShopQuantityReview( Rpc.Caller, productId, quantity, request );
#else
		DevShopQuantityReview( Rpc.Caller, productId, quantity, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveShopQuantity( Guid recipient, Guid request, Guid code, int quantity, int maximum, long total )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty || code == Guid.Empty
			|| maximum is < 1 or > ShopQuantityMax || quantity < 1 || quantity > maximum || total <= 0 ) return;
		ShopQuantityReply?.Invoke( request, code, quantity, maximum, total );
#endif
	}

#if !SERVER
	partial void DevShopQuantityReview( Connection caller, string productId, int quantity, Guid request );
#endif
}
