public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Private quote data for the requesting guide. The code is for explicit confirmation or cancellation only.</summary>
	internal static event Action<Guid, string, int, Guid> PaymentReviewReply;
	/// <summary>The payment review for this request was refused: request, English reason (the same text as the private reply).</summary>
	internal static event Action<Guid, string> PaymentReviewRefused;
	/// <summary>
	/// The bank transfer fee for this review, charged to the sender on top of the amount: request, code, fee. Raised just
	/// before <see cref="PaymentReviewReply"/> for the same request and code, and only when the fee is above 0; a review
	/// with no preceding fee has none.
	/// </summary>
	internal static event Action<Guid, Guid, int> PaymentReviewFee;
#endif

	internal static void RequestPaymentReview( string recipient, string amount, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGuidePayment( recipient, amount, request );
	}

	internal static void CancelPaymentReview( Guid code )
	{
		if ( code != Guid.Empty ) Current?.RequestPaymentCancellation( code );
	}

	[Rpc.Host]
	private void RequestGuidePayment( string recipient, string amount, Guid request )
	{
#if SERVER
		using var screen = ScreenReplies();
		if ( request != Guid.Empty ) IssuePaymentQuote( Rpc.Caller, recipient, amount, request );
#else
		if ( request != Guid.Empty ) DevPaymentQuoteRequest( recipient, amount, request );
#endif
	}

	[Rpc.Host]
	private void RequestPaymentCancellation( Guid code )
	{
#if SERVER
		CancelGuidePayment( Rpc.Caller, code );
#else
		DevPaymentCancelRequest( code );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePaymentReview( Guid recipient, Guid request, string account, int amount, Guid code )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| request == Guid.Empty || code == Guid.Empty || amount <= 0 ) return;
		PaymentReviewReply?.Invoke( request, account, amount, code );
#endif
	}

	// Separate from ReceivePaymentReview so its signature (and every caller and test double) stays the same.
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePaymentFee( Guid recipient, Guid request, Guid code, int fee )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| request == Guid.Empty || code == Guid.Empty || fee <= 0 ) return;
		PaymentReviewFee?.Invoke( request, code, fee );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePaymentRefusal( Guid recipient, Guid request, string message )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty ) return;
		PaymentReviewRefused?.Invoke( request, message is { Length: > 0 and <= 240 } ? message : "Cannot quote this payment." );
#endif
	}

	/// <summary>Requests a private quote. With no arguments, shows usage and your Steam ID.</summary>
	[ConCmd( "rp_pay", Help = "Quote a payment with rp_pay <SteamID64> <whole amount>. No money moves until you confirm." )]
	public static void QuotePayment( string recipient = "", string amount = "" )
	{
		Current?.RequestPaymentQuote( recipient, amount );
	}

	/// <summary>Confirms one specific quote issued to the local player.</summary>
	[ConCmd( "rp_pay_confirm", Help = "Confirm the exact code shown in your private rp_pay quote within 30 seconds." )]
	public static void ConfirmPayment( string code = "" )
	{
		Current?.RequestPaymentConfirmation( code );
	}

	[Rpc.Host]
	private void RequestPaymentQuote( string recipient, string amount )
	{
#if SERVER
		IssuePaymentQuote( Rpc.Caller, recipient, amount );
#else
		DevPaymentQuoteRequest( recipient, amount, Guid.Empty );
#endif
	}

	/// <summary>The Payments and ATM screens' Confirm: the same payment as rp_pay_confirm, answered without command hints.</summary>
	internal static void ScreenConfirmPayment( string code ) => Current?.RequestScreenPaymentConfirmation( code );

	[Rpc.Host]
	private void RequestScreenPaymentConfirmation( string code )
	{
#if SERVER
		using var screen = ScreenReplies();
		CompletePayment( Rpc.Caller, code );
#else
		DevPaymentConfirmRequest( code );
#endif
	}

	[Rpc.Host]
	private void RequestPaymentConfirmation( string code )
	{
#if SERVER
		CompletePayment( Rpc.Caller, code );
#else
		DevPaymentConfirmRequest( code );
#endif
	}

#if !SERVER
	// Editor dev session hooks (GameManager.DevSession.Payments.cs). Removed by the compiler where no implementation is built.
	partial void DevPaymentQuoteRequest( string recipient, string amount, Guid request );
	partial void DevPaymentConfirmRequest( string code );
	partial void DevPaymentCancelRequest( Guid code );
#endif
}
