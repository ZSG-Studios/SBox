#if SERVER
using System;

public sealed partial class GameManager
{
	// Structured results (GameManager.CommerceResults.cs), to the confirming player only. The private
	// text reply has already been sent by PurchaseOutcome / PaymentOutcome.
	partial void SendPurchaseResult( Connection caller, string code, bool completed, string message ) =>
		SendCommerceResult( caller, code, true, completed, message );

	partial void SendPaymentResult( Connection caller, string code, bool completed, string message ) =>
		SendCommerceResult( caller, code, false, completed, message );

	partial void LogCommerceResult( Connection caller, bool purchase, bool completed, string message );
	private void SendCommerceResult( Connection caller, string code, bool purchase, bool completed, string message )
	{
		LogCommerceResult( caller, purchase, completed, message );
		if ( caller is null || !Guid.TryParseExact( code ?? "", "N", out var parsed ) || parsed == Guid.Empty ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( purchase ) ReceivePurchaseResult( caller.Id, parsed, completed, message );
			else ReceivePaymentResult( caller.Id, parsed, completed, message );
		}
	}
}
#endif
