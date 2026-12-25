using DarkRPNext;

public sealed partial class GameManager
{
	private readonly PaymentQuotes paymentQuotes = new();


	private const double PaymentRequestInterval = 0.25;

	private bool PaymentReady( Connection player ) =>
		player is not null && player.IsActive && ReferenceEquals( Connection.Find( player.Id ), player )
		&& Connection.All.Contains( player ) && ProfileReady( player );

	private void CancelGuidePayment( Connection caller, Guid code )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !PaymentReady( caller ) ) return;
		var quote = paymentQuotes.FindReview( caller.Id, sessions[caller.Id], code );
		if ( quote is null || !ReferenceEquals( profiles.Get( caller.Id ), quote.From ) ) return;
		paymentQuotes.Cancel( caller.Id );
		Reply( caller, "Payment review cancelled." );
	}

	private bool CanRequestPayment( Connection caller, out double started, bool confirming = false, string code = null )
	{
		started = Time.NowDouble;
		if ( !Networking.IsHost || !PaymentReady( caller ) || !double.IsFinite( started ) ) return false;
		var session = sessions[caller.Id];
		var profile = profiles.Get( caller.Id );
		if ( started < session.NextRequest )
		{
			// Only a live guide offer can use its own issue interval. Take still consumes it once.
			if ( !confirming || code?.Length != 32 || !Guid.TryParseExact( code, "N", out var id ) ) return false;
			var pending = paymentQuotes.FindReview( caller.Id, session, id );
			if ( pending?.Review is not { } review || started < review.Started
				|| review.Started + PaymentRequestInterval != session.NextRequest
				|| !PaymentQuotes.Current( pending, RealTime.NowDouble ) || !ReferenceEquals( pending.From, profile )
				|| !ReferenceEquals( pending.To, profiles.Get( pending.Recipient ) ) || !ReferenceEquals( pending.Settings, RpConfig.Current )
				|| !sessions.TryGetValue( pending.Recipient, out var target )
				|| !ReferenceEquals( target, review.RecipientAdmission ) ) return false;
		}
		else session.NextRequest = started + PaymentRequestInterval;

		var enabled = RpConfig.EnsureLoaded() && PaymentQuotes.Enabled( RpConfig.Current );
		if ( !PaymentReady( caller ) || !ReferenceEquals( sessions[caller.Id], session )
			|| !ReferenceEquals( profile, profiles.Get( caller.Id ) ) ) return false;
		if ( enabled ) return true;

		if ( !confirming ) paymentQuotes.Cancel( caller.Id );
		else paymentQuotes.Take( profiles, caller.Id, code, RealTime.NowDouble, RpConfig.Current, session );
		Reply( caller, "Payments are unavailable." );
		return false;
	}

	private void IssuePaymentQuote( Connection caller, string target, string amount, Guid request = default )
	{
		if ( request != Guid.Empty && !Application.IsDedicatedServer ) return;
		if ( !CanRequestPayment( caller, out var started ) ) return;
		// A refused M-menu review also gets a structured refusal, so the page can show the reason at once.
		void Refuse( string message )
		{
			Reply( caller, message );
			if ( request == Guid.Empty ) return;
			using ( Rpc.FilterInclude( caller ) ) ReceivePaymentRefusal( caller.Id, request, message );
		}
		paymentQuotes.Cancel( caller.Id );
		if ( !PaymentQuotes.Parse( target, amount, out var account, out var value ) )
		{
			Refuse( $"Your Steam ID is {caller.SteamId.Value}. Use rp_pay <SteamID64> <whole amount> for a quote." );
			return;
		}

		var recipient = Connection.All.FirstOrDefault( c => c.SteamId.Value == account && PaymentReady( c ) );
		if ( recipient is null || recipient.Id == caller.Id )
		{
			Refuse( "Choose another online player with a ready profile." );
			return;
		}

		// Bank rules (fee, per-transaction cap, daily limit) when banking is on; compiled away without Banking.
		string refusal = null;
		int fee = 0;
		long time = 0;
		PaymentBankCheck( caller, value, ref refusal, ref fee, ref time );
		if ( refusal is not null )
		{
			Refuse( refusal );
			return;
		}

		var review = request == Guid.Empty ? null : new PaymentReview( sessions[caller.Id], sessions[recipient.Id], started );
		var quote = paymentQuotes.Issue( profiles, caller.Id, recipient.Id, value, RealTime.NowDouble, RpConfig.Current, review, fee );
		if ( quote is null )
		{
			Refuse( "Cannot quote this payment. Check your balance and amount." );
			return;
		}

		if ( review is not null )
		{
			using ( Rpc.FilterInclude( caller ) )
			{
				// The fee first, so the review never shows without the charge the player is agreeing to.
				if ( quote.Fee > 0 ) ReceivePaymentFee( caller.Id, request, quote.Code, quote.Fee );
				ReceivePaymentReview( caller.Id, request, quote.To.Account.ToString( System.Globalization.CultureInfo.InvariantCulture ), quote.Amount, quote.Code );
			}
			return;
		}

		Reply( caller, $"Pay {DrnMoney.Exact( quote.Amount )}{(quote.Fee > 0 ? $" plus a {DrnMoney.Exact( quote.Fee )} fee" : "")} to Steam ID {quote.To.Account}? No money has moved. Confirm within {PaymentQuotes.Lifetime} seconds with rp_pay_confirm {quote.Code:N}" );
	}

	// Private reply plus the structured result for the M-menu (GameManager.CommerceResults.Server.cs). The hook
	// compiles away where that file is absent.
	private void PaymentOutcome( Connection caller, string code, bool completed, string message )
	{
		Reply( caller, message );
		SendPaymentResult( caller, code, completed, message );
	}

	partial void SendPaymentResult( Connection caller, string code, bool completed, string message );

	// Banking's transfer rules for a bank payment of <amount>: a refusal text, the fee charged to the sender on top, and
	// the time to stamp so it counts toward the daily limit (GameManager.PaymentFees.Server.cs). Without that file a
	// payment has no fee and no time, as on a one-balance server.
	partial void PaymentBankCheck( Connection caller, int amount, ref string refusal, ref int fee, ref long time );
	// A committed payment's fee goes to the city treasury (Banking, R-13); keyed by the quote receipt so a repeat is one credit.
	partial void PaymentFeeTaken( long payer, int fee, Guid receipt );

	private void CompletePayment( Connection caller, string code )
	{
		if ( !CanRequestPayment( caller, out _, confirming: true, code: code ) ) return;
		var quote = paymentQuotes.Take( profiles, caller.Id, code, RealTime.NowDouble, RpConfig.Current, sessions[caller.Id] );
		var recipient = quote is null ? null : Connection.All.FirstOrDefault( c => c.Id == quote.Recipient );
		if ( quote is null || !PaymentReady( recipient )
			|| (quote.Review is { } review && !ReferenceEquals( review.RecipientAdmission, sessions[recipient.Id] )) )
		{
			PaymentOutcome( caller, code, false, "Quote unavailable or changed. Check rp status before requesting a new quote." );
			return;
		}

		// The daily limit or the fee may have changed since the quote (another payment, an ATM withdrawal).
		string refusal = null;
		int fee = 0;
		long time = 0;
		PaymentBankCheck( caller, quote.Amount, ref refusal, ref fee, ref time );
		if ( refusal is not null || fee != quote.Fee )
		{
			PaymentOutcome( caller, code, false, refusal ?? "The transfer fee changed. Request a new quote." );
			return;
		}

		bool paid;
		try
		{
			paid = profiles.TryTransfer( caller.Id, recipient.Id, quote.Amount, quote.Receipt, fee, time );
		}
		catch ( Exception error )
		{
			Log.Error( error );
			// Storage can fail after committing. Reconcile from disk before allowing a retry.
			ProfileUnavailable( caller );
			ProfileUnavailable( recipient );
			return;
		}

		if ( !paid )
		{
			PaymentOutcome( caller, code, false, "Payment declined. Check rp status before requesting a new quote." );
			return;
		}
		PaymentFeeTaken( caller.SteamId.Value, fee, quote.Receipt );
		if ( PaymentReady( caller ) && (quote.Review is null || ReferenceEquals( sessions[caller.Id], quote.Review.SenderAdmission )) )
			PaymentOutcome( caller, code, true, $"Paid {DrnMoney.Text( quote.Amount )}{(quote.Fee > 0 ? $" plus a {DrnMoney.Text( quote.Fee )} fee" : "")} to Steam ID {quote.To.Account}." );
		if ( PaymentReady( recipient ) && (quote.Review is null || ReferenceEquals( sessions[recipient.Id], quote.Review.RecipientAdmission )) )
			Reply( recipient, $"Received {DrnMoney.Text( quote.Amount )} from Steam ID {quote.From.Account}." );
	}
}
