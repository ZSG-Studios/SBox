using DarkRPNext;
using System;
using System.Linq;

// Editor dev session: payment review, quote, confirmation and cancellation (see GameManager.DevSession.cs).
// The editor session has one player, so a fixed test recipient stands in for another online player.
// Money moves only between in-memory numbers. Never compiled with SERVER, inert unless
// DrnDevSession.Active, and the dedicated host's handlers are untouched.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>The stand-in recipient's Steam ID. Not a real account (below the individual-account range).</summary>
	internal const long DevPaymentRecipient = 1000000000000001;

	private sealed record DevPaymentQuote( Guid Code, Guid Request, long To, int Amount, double Expires );

	private const int DevPaymentSeconds = 30;

	partial void DevPaymentQuoteRequest( string recipient, string amount, Guid request ) =>
		DevPaymentQuoteFor( Rpc.Caller, recipient, amount, request );
	partial void DevPaymentConfirmRequest( string code ) => DevPaymentConfirm( Rpc.Caller, code );
	partial void DevPaymentCancelRequest( Guid code ) => DevPaymentCancel( Rpc.Caller, code );

	// The host's rule: digits only, no leading zero, at most 19 (account) and 10 (amount) digits.
	private static bool DevDigits( string text, int max ) => !string.IsNullOrEmpty( text ) && text.Length <= max
		&& text[0] != '0' && text.All( c => c is >= '0' and <= '9' );

	private void DevPaymentQuoteFor( Connection caller, string recipient, string amount, Guid request )
	{
		if ( DevSessionFor( caller ) is not { } dev || !DevPaced( dev ) ) return;
		dev.PaymentQuote = null;
		void Refuse( string message )
		{
			DevReply( dev, message );
			if ( request == Guid.Empty ) return;
			using ( Rpc.FilterInclude( Connection.Local ) ) ReceivePaymentRefusal( Connection.Local.Id, request, message );
		}
		if ( !DevDigits( recipient, 19 ) || !DevDigits( amount, 10 ) || !long.TryParse( recipient, out var account )
			|| !int.TryParse( amount, out var value ) )
		{
			Refuse( $"Your Steam ID is {Connection.Local.SteamId.Value}. Use rp_pay <SteamID64> <whole amount> for a quote." );
			return;
		}
		if ( account != DevPaymentRecipient )
		{
			Refuse( $"Choose another online player with a ready profile. In the editor dev session, pay {DevPaymentRecipient}." );
			return;
		}
		if ( value <= 0 || value > dev.Wallet )
		{
			Refuse( "Cannot quote this payment. Check your balance and amount." );
			return;
		}
		var quote = new DevPaymentQuote( Guid.NewGuid(), request, account, value, Time.NowDouble + DevPaymentSeconds );
		dev.PaymentQuote = quote;
		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( Connection.Local ) )
				ReceivePaymentReview( Connection.Local.Id, request,
					account.ToString( System.Globalization.CultureInfo.InvariantCulture ), value, quote.Code );
			return;
		}
		DevReply( dev, $"Pay {DrnMoney.Exact( value )} to Steam ID {account}? No money has moved. Confirm within {DevPaymentSeconds} seconds with rp_pay_confirm {quote.Code:N}" );
	}

	private void DevPaymentConfirm( Connection caller, string code )
	{
		if ( DevSessionFor( caller ) is not { } dev || !DevPaced( dev ) ) return;
		var quote = dev.PaymentQuote;
		// Single use, exact code, within the lifetime, and the wallet still covers it.
		if ( quote is null || code?.Length != 32 || !Guid.TryParseExact( code, "N", out var parsed ) || parsed != quote.Code
			|| Time.NowDouble > quote.Expires )
		{
			DevCommerceResult( dev, code, false, false, "Quote unavailable or changed. Check rp status before requesting a new quote." );
			return;
		}
		dev.PaymentQuote = null;
		if ( quote.Amount > dev.Wallet )
		{
			DevCommerceResult( dev, code, false, false, "Payment declined. Check rp status before requesting a new quote." );
			return;
		}
		dev.Wallet -= quote.Amount;
		DevPushJob( dev, Player.FindLocalPlayer() );
		DevCommerceResult( dev, code, false, true, $"Paid {DrnMoney.Text( quote.Amount )} to Steam ID {quote.To}." );
	}

	private void DevPaymentCancel( Connection caller, Guid code )
	{
		if ( DevSessionFor( caller ) is not { } dev || dev.PaymentQuote is not { } quote || quote.Code != code ) return;
		dev.PaymentQuote = null;
		DevReply( dev, "Payment review cancelled." );
	}
#endif
}
