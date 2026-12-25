using DarkRPNext;

public sealed partial class GameManager
{
	private readonly TipConfig tipPolicy = new();
	private bool tipPolicyLoaded;

	// RunRoleplay already checked the caller and consumed the shared request budget.
	partial void RequestTip( Connection owner, ref string message )
	{
		if ( !Application.IsDedicatedServer || !sessions.TryGetValue( owner.Id, out var sender ) ) return;
		if ( !tipPolicyLoaded )
		{
			tipPolicyLoaded = true;
			if ( !tipPolicy.TryReload( out _ ) ) return;
		}
		if ( !tipPolicy.Enabled || !PaymentQuotes.Enabled( RpConfig.Current ) ) return;

		Connection target = null;
		FindTipTarget( owner, tipPolicy.Range, ref target );
		if ( !sessions.TryGetValue( owner.Id, out var current ) || sender != current || !PaymentReady( owner ) ) return;
		paymentQuotes.Cancel( owner.Id );
		if ( !PaymentReady( target ) || target.Id == owner.Id )
		{
			message = "Aim at another nearby player to request a tip quote.";
			return;
		}

		var quote = paymentQuotes.Issue( profiles, owner.Id, target.Id, tipPolicy.SuggestedAmount,
			RealTime.NowDouble, RpConfig.Current );
		message = quote is null
			? "Cannot quote this tip. Check your balance and amount."
			: $"Tip {DrnMoney.Exact( quote.Amount )} to Steam ID {quote.To.Account}? No money has moved. Confirm within {PaymentQuotes.Lifetime} seconds with rp_pay_confirm {quote.Code:N}";
	}
}