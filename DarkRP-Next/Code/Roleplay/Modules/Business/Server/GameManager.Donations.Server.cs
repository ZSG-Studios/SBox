using DarkRPNext;

// Donations (P-23): a player gives money to a business account or to the city treasury, from carried cash or the bank.
// Banking validates the actor (BankActor: ready session, live pawn, pacing), the amount and the per-transaction cap;
// Business posts one atomic entry (player leg out, target account in, kind Donation) exactly once per receipt. The
// receipt is derived from the caller and the client's request id, so a resent request is Repeated, never a second gift.
// "player" donates carried cash to the player you are looking at: exactly give cash (range, live and ready recipient,
// one journal entry). From the bank, a player is paid by transfer (rp_pay), which has its quote and confirm step.
public sealed partial class GameManager
{
	/// <summary>The donation receipt for <paramref name="account"/>'s request <paramref name="request"/>: the same on a resend.</summary>
	internal static Guid DonationReceipt( long account, Guid request )
	{
		var hash = System.Security.Cryptography.SHA256.HashData( System.Text.Encoding.UTF8.GetBytes( $"drn.bank.donation/{account}/{request:N}" ) );
		return new Guid( hash.AsSpan( 0, 16 ) );
	}

	/// <summary>"city", empty or blank names the treasury.</summary>
	internal static bool DonationToCity( string target ) =>
		string.IsNullOrWhiteSpace( target ) || string.Equals( target.Trim(), "city", StringComparison.OrdinalIgnoreCase );

	private void DonateOnHost( Connection caller, string target, string amount, DrnDonateFrom from, Guid request )
	{
		if ( request == Guid.Empty ) return;
		if ( DrnBanking.DonateToPlayer( target ) )
		{
			if ( from != DrnDonateFrom.Bank ) GiveCashOnHost( caller, amount, request, 0 );
			else
			{
				Reply( caller, "A player gets carried cash. To pay from your bank, use a transfer." );
				SendBankResult( caller, request, DrnBankAction.Donate, DrnBankRefusal.NoRecipient );
			}
			return;
		}
		var refusal = BankActor( caller, out _, out var profile, out var settings, out var ledger );
		var value = 0;
		if ( refusal == DrnBankRefusal.None && !BankRules.ParseAmount( amount, out value ) ) refusal = DrnBankRefusal.InvalidAmount;
		var city = DonationToCity( target );
		var business = city || refusal != DrnBankRefusal.None ? null : Businesses.Get( target.Trim() );
		if ( refusal == DrnBankRefusal.None && !city && business is null ) refusal = DrnBankRefusal.NoRecipient;
		// No business ledger loaded: refuse before calling, so an Unavailable from Donate below always means "maybe written".
		if ( refusal == DrnBankRefusal.None && Businesses.Treasury is null ) refusal = DrnBankRefusal.Unavailable;
		var fromCash = false;
		if ( refusal == DrnBankRefusal.None )
			refusal = BankRules.Donate( settings, ledger.Cash( caller.Id ) ?? 0, profile.Balance, value, from, out fromCash );
		if ( refusal == DrnBankRefusal.None )
		{
			DrnBusinessRefusal result;
			try { result = Businesses.Donate( caller, city ? "" : business.Id, value, DonationReceipt( caller.SteamId.Value, request ), fromCash ); }
			catch ( Exception error )
			{
				// The entry may have committed: reload the donor before anything else moves.
				Log.Error( error );
				ProfileUnavailable( caller );
				return;
			}
			if ( result == DrnBusinessRefusal.Unavailable )
			{
				// Business answers Unavailable for a storage exception too: the entry may have committed, so reload the donor
				// exactly as for a payment before a new request (with a new receipt) could move the money again.
				Log.Warning( $"[drn.bank] donation by {caller.SteamId.Value} unavailable; reloading the profile" );
				ProfileUnavailable( caller );
				return;
			}
			refusal = DonationRefusal( result, fromCash );
		}
		var name = city ? "the city" : business?.Name ?? target;
		if ( refusal == DrnBankRefusal.None )
		{
			Log.Info( $"[drn.bank] {caller.SteamId.Value} donated ${value} {(fromCash ? "cash" : "from the bank")} to {(city ? "the treasury" : business.Id)}" );
			Reply( caller, $"You donated {DrnBanking.Money( value )} to {name}." );
			PushBankBalances( caller );
		}
		else if ( refusal != DrnBankRefusal.Busy ) Reply( caller, DrnBanking.Reason( refusal ) );
		SendBankResult( caller, request, DrnBankAction.Donate, refusal );
	}

	private static DrnBankRefusal DonationRefusal( DrnBusinessRefusal result, bool fromCash ) => result switch
	{
		DrnBusinessRefusal.None => DrnBankRefusal.None,
		DrnBusinessRefusal.NotEnoughMoney => fromCash ? DrnBankRefusal.NotEnoughCash : DrnBankRefusal.NotEnoughBank,
		DrnBusinessRefusal.NoBusiness or DrnBusinessRefusal.Closed or DrnBusinessRefusal.CityOwned => DrnBankRefusal.NoRecipient,
		DrnBusinessRefusal.InvalidAmount => DrnBankRefusal.InvalidAmount,
		DrnBusinessRefusal.Disabled => DrnBankRefusal.Disabled,
		_ => DrnBankRefusal.Unavailable
	};
}
