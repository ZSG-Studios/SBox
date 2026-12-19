using System;

// Structured outcome of a purchase or payment confirmation, sent only to the confirming player beside
// the usual private text reply. Informational: the host has already applied (or refused) the change.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>
	/// Confirmation code, whether the purchase completed, and the short English message the host also sent
	/// as a private reply (the receipt line on success, the refusal reason otherwise).
	/// </summary>
	internal static event Action<Guid, bool, string> PurchaseResultReply;

	/// <summary>Confirmation code, whether the payment completed, and the host's short English message.</summary>
	internal static event Action<Guid, bool, string> PaymentResultReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePurchaseResult( Guid recipient, Guid code, bool completed, string message )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || code == Guid.Empty ) return;
		PurchaseResultReply?.Invoke( code, completed, message is { Length: <= 512 } ? message : "" );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePaymentResult( Guid recipient, Guid code, bool completed, string message )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || code == Guid.Empty ) return;
		PaymentResultReply?.Invoke( code, completed, message is { Length: <= 512 } ? message : "" );
#endif
	}
}
