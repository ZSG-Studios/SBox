public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Private review of one issued quote. Confirmation is a separate action.</summary>
	internal static event Action<Guid, string, int, Guid> ShopReviewReply;
	/// <summary>The shop review for this request was refused: request, English reason (the same text as the private reply).</summary>
	internal static event Action<Guid, string> ShopReviewRefused;
#endif

	/// <summary>Withdraw only the exact pending in-game review.</summary>
	internal static void CancelShopReview( Guid quoteCode )
	{
		if ( quoteCode != Guid.Empty ) Current?.RequestReviewCancellation( quoteCode );
	}

	[Rpc.Host]
	private void RequestReviewCancellation( Guid quoteCode )
	{
#if SERVER
		CancelPurchaseReview( Rpc.Caller, quoteCode );
#else
		DevPurchaseCancelRequest( quoteCode );
#endif
	}

	internal static void RequestShopReview( string productId, Guid request )
	{
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( productId ) )
			Current?.RequestPurchaseReview( productId, request );
	}

	[Rpc.Host]
	private void RequestPurchaseReview( string productId, Guid request )
	{
#if SERVER
		using var screen = ScreenReplies();
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( productId ) )
			IssuePurchaseQuote( Rpc.Caller, productId, request );
#else
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( productId ) )
			DevPurchaseQuoteRequest( productId, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveShopReview( Guid recipient, Guid request, string productId, int cost, Guid quoteCode )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| request == Guid.Empty || quoteCode == Guid.Empty || cost <= 0
			|| !DarkRPNext.AddonMetadata.ValidId( productId ) ) return;
		ShopReviewReply?.Invoke( request, productId, cost, quoteCode );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveShopRefusal( Guid recipient, Guid request, string message )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty ) return;
		ShopReviewRefused?.Invoke( request, message is { Length: > 0 and <= 240 } ? message : "Cannot buy this item." );
#endif
	}

	/// <summary>Ask for a private server quote for one unit of an exact product ID.</summary>
	[ConCmd( "rp_buy", Help = "Use rp_shop to find an ID, then rp_buy <pack.product> for a one-unit quote." )]
	public static void QuotePurchase( string productId = "" ) => Current?.RequestPurchaseQuote( productId );

	/// <summary>Approve only the offer identified by the private confirmation code.</summary>
	[ConCmd( "rp_buy_confirm", Help = "Use rp_buy_confirm <code> within 30 seconds of your quote." )]
	public static void ConfirmPurchase( string code = "" ) => Current?.RequestPurchaseConfirmation( code );

	[Rpc.Host]
	private void RequestPurchaseQuote( string productId )
	{
#if SERVER
		IssuePurchaseQuote( Rpc.Caller, productId );
#else
		if ( DarkRPNext.AddonMetadata.ValidId( productId ) ) DevPurchaseQuoteRequest( productId, Guid.Empty );
#endif
	}

	/// <summary>The Shop page's Confirm: the same purchase as rp_buy_confirm, answered without command hints.</summary>
	internal static void ScreenConfirmPurchase( string code ) => Current?.RequestScreenPurchaseConfirmation( code );

	[Rpc.Host]
	private void RequestScreenPurchaseConfirmation( string code )
	{
#if SERVER
		using var screen = ScreenReplies();
		CompletePurchase( Rpc.Caller, code );
#else
		DevPurchaseConfirmRequest( code );
#endif
	}

	[Rpc.Host]
	private void RequestPurchaseConfirmation( string code )
	{
#if SERVER
		CompletePurchase( Rpc.Caller, code );
#else
		DevPurchaseConfirmRequest( code );
#endif
	}

#if !SERVER
	// Editor dev session hook (GameManager.DevSession*.cs). Removed by the compiler where no implementation is built.
	partial void DevPurchaseQuoteRequest( string productId, Guid request );
	partial void DevPurchaseConfirmRequest( string code );
	partial void DevPurchaseCancelRequest( Guid code );
#endif
}
