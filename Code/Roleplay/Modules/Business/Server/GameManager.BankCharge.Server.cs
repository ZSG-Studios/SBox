using DarkRPNext;

// Host charges other modules raise on a player (first: Protection's prop spawn cost, P-15). The money goes to the city
// treasury as a city fee through Business's PayFee: one atomic ledger entry, the player's bank or carried cash out and the
// treasury in, exactly once per receipt. Cash first: carried cash when it covers the whole amount, else the bank; never
// split, so the charge is all or nothing. No live pawn, range or request pacing is needed: the calling module has already
// validated its own action; this checks only that the actor has a ready profile.
public sealed partial class GameManager
{
	/// <summary>
	/// Host: charge <paramref name="actor"/> <paramref name="amount"/> for <paramref name="reason"/> (a short English label for
	/// the log, e.g. "Prop spawn"), carried cash first, else the bank, into the city treasury. None when charged, or when
	/// this receipt was already charged. NotEnoughBank when neither balance covers it; InvalidAmount for a bad amount or an
	/// empty receipt; Unavailable when profiles or the ledger are not ready. Unavailable after the ledger was called may mean
	/// the charge landed: the actor's profile is then reloaded, and the same receipt later answers None rather than charging
	/// again. Retry only with the same receipt.
	/// </summary>
	internal DrnBankRefusal BankCharge( Connection actor, int amount, string reason, Guid receipt )
	{
		if ( !Networking.IsHost || actor is null || !ProfileReady( actor ) ) return DrnBankRefusal.Unavailable;
		if ( amount <= 0 || receipt == Guid.Empty ) return DrnBankRefusal.InvalidAmount;
		if ( Businesses.Treasury is null || profiles.Get( actor.Id ) is null ) return DrnBankRefusal.Unavailable;
		var settings = RpConfig.Current;
		// With banking off (one balance) there is no carried cash: charge the bank.
		var cash = BankRules.Enabled( settings ) ? BankLedger?.Cash( actor.Id ) ?? 0 : 0;
		// No affordability pre-check: the ledger decides, so a receipt that already landed answers Repeated (None) even if
		// the balance has dropped since. A repeat whose cash-first choice differs from the first reads NotEnoughMoney.
		var fromCash = amount <= cash;

		DrnBusinessRefusal result;
		try { result = Businesses.PayFee( actor, amount, receipt, fromCash ); }
		catch ( Exception error )
		{
			Log.Error( error );
			ProfileUnavailable( actor );
			return DrnBankRefusal.Unavailable;
		}
		switch ( result )
		{
			case DrnBusinessRefusal.None:
				Log.Info( $"[drn.bank] {actor.SteamId.Value} charged ${amount} {(fromCash ? "cash" : "from the bank")} for {Label( reason )} (receipt {receipt:N})" );
				PushBankBalances( actor );
				return DrnBankRefusal.None;
			case DrnBusinessRefusal.NotEnoughMoney:
				return fromCash ? DrnBankRefusal.NotEnoughCash : DrnBankRefusal.NotEnoughBank;
			case DrnBusinessRefusal.InvalidAmount:
				return DrnBankRefusal.InvalidAmount;
			case DrnBusinessRefusal.Unavailable:
				// Business answers Unavailable for a storage exception too: the entry may have committed.
				Log.Warning( $"[drn.bank] charge {receipt:N} for {Label( reason )} unavailable; reloading {actor.SteamId.Value}" );
				ProfileUnavailable( actor );
				return DrnBankRefusal.Unavailable;
			default:
				return DrnBankRefusal.Unavailable;
		}

		static string Label( string text ) =>
			string.IsNullOrWhiteSpace( text ) ? "a charge" : text.Length > 40 ? text[..40] : text.Trim();
	}
}
