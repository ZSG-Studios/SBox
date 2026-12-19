using System;
using System.Collections.Generic;
using System.Globalization;

namespace DarkRPNext;

/// <summary>Why the host refused a banking request. Sent as a byte; the client shows <see cref="DrnBanking.Reason"/>.</summary>
public enum DrnBankRefusal : byte
{
	None = 0,
	/// <summary>Profiles, storage or the bank are unavailable right now.</summary>
	Unavailable = 1,
	/// <summary>The server runs with one balance (Modules.Bank off) or banking is switched off.</summary>
	Disabled = 2,
	/// <summary>The player is not near this ATM, or it no longer exists.</summary>
	TooFar = 3,
	/// <summary>Dead or not spawned.</summary>
	NotAlive = 4,
	/// <summary>Not a whole positive amount.</summary>
	InvalidAmount = 5,
	NotEnoughCash = 6,
	NotEnoughBank = 7,
	/// <summary>Above BankMaxPerTransaction.</summary>
	OverTransactionLimit = 8,
	/// <summary>Above BankDailyLimit for today (UTC).</summary>
	OverDailyLimit = 9,
	/// <summary>Too many requests, or another money action is still being written.</summary>
	Busy = 10,
	/// <summary>No eligible player for a transfer or a cash gift, or no open business by that id for a donation.</summary>
	NoRecipient = 11,
	/// <summary>The recipient could not hold that much.</summary>
	RecipientFull = 12,
	/// <summary>The cash pickup is gone or was already collected.</summary>
	PickupGone = 13
}

/// <summary>What an ATM result answers.</summary>
public enum DrnBankAction : byte { Open = 0, Deposit = 1, Withdraw = 2, Transfer = 3, Activity = 4, GiveCash = 5, Pickup = 6, Donate = 7 }

/// <summary>Where a donation is paid from: carried cash when it covers the amount, else the bank (default); or one named source.</summary>
public enum DrnDonateFrom : byte { CashFirst = 0, Cash = 1, Bank = 2 }

/// <summary>Kind of one activity row, as the owner sees it.</summary>
public enum DrnBankActivityKind : byte
{
	Other = 0, Opening = 1, Salary = 2, Purchase = 3, Property = 4, PaymentSent = 5, PaymentReceived = 6,
	Deposit = 7, Withdraw = 8, CashDropped = 9, CashPickedUp = 10, CashGiven = 11, CashReceived = 12,
	/// <summary>Paid a business or the city: a business deposit, registration fee, fine, city fee or donation.</summary>
	BusinessPayment = 13
}

/// <summary>The rules and balances an ATM screen opens with. Fees are whole percents; zero limits mean unlimited.</summary>
public readonly record struct DrnAtmSnapshot( Guid Atm, string Label, long Cash, long Bank,
	int DepositFeePercent, int WithdrawFeePercent, int TransferFeePercent,
	int MaxPerTransaction, int DailyLimit, long SpentToday, int UseDistance );

/// <summary>One row of recent activity. <paramref name="UnixSeconds"/> is zero when the row has no time.</summary>
public readonly record struct DrnBankActivityRow( DrnBankActivityKind Kind, long CashDelta, long BankDelta,
	long Counterparty, long UnixSeconds );

/// <summary>Shared banking helpers: English refusal text, fee preview and the activity wire format.</summary>
public static class DrnBanking
{
	/// <summary>Rows the ATM's activity list shows.</summary>
	public const int ActivityRows = 10;

	/// <summary>Give-cash reach the client assumes for previews (the default GiveCashDistance). The host enforces its own setting.</summary>
	public const int DefaultGiveDistance = 128;

	/// <summary>Short English reason for a refusal, for the ATM screen and notices.</summary>
	public static string Reason( DrnBankRefusal refusal ) => refusal switch
	{
		DrnBankRefusal.None => "Done.",
		DrnBankRefusal.Unavailable => "The bank is unavailable right now. Try again shortly.",
		DrnBankRefusal.Disabled => "Banking is switched off on this server.",
		DrnBankRefusal.TooFar => "Move closer to the ATM.",
		DrnBankRefusal.NotAlive => "You can't do that right now.",
		DrnBankRefusal.InvalidAmount => "Enter a whole amount above zero.",
		DrnBankRefusal.NotEnoughCash => "You don't carry that much cash.",
		DrnBankRefusal.NotEnoughBank => "Your bank balance is too low, fees included.",
		DrnBankRefusal.OverTransactionLimit => "That's above the limit for one transaction.",
		DrnBankRefusal.OverDailyLimit => "That's above today's withdrawal and transfer limit.",
		DrnBankRefusal.Busy => "Please wait a moment and try again.",
		DrnBankRefusal.NoRecipient => "No eligible player or business for that.",
		DrnBankRefusal.RecipientFull => "They can't hold that much.",
		DrnBankRefusal.PickupGone => "That cash is gone.",
		_ => "Refused."
	};

	/// <summary>Fee for <paramref name="amount"/> at a whole <paramref name="percent"/>, rounded down, as the host charges it.</summary>
	/// <summary>The donation source a player typed: "cash", "bank", or anything else for cash first.</summary>
	public static DrnDonateFrom DonateSource( string word ) =>
		string.Equals( word?.Trim(), "cash", StringComparison.OrdinalIgnoreCase ) ? DrnDonateFrom.Cash
		: string.Equals( word?.Trim(), "bank", StringComparison.OrdinalIgnoreCase ) ? DrnDonateFrom.Bank : DrnDonateFrom.CashFirst;

	/// <summary>"player" names the player you are looking at, for a donation in cash.</summary>
	public static bool DonateToPlayer( string target ) => string.Equals( target?.Trim(), "player", StringComparison.OrdinalIgnoreCase );

	public static long Fee( long amount, int percent ) => amount <= 0 || percent <= 0 ? 0 : amount * percent / 100;

	/// <summary>"$1,250" in the invariant culture.</summary>
	public static string Money( long amount ) =>
		(amount < 0 ? "-$" : "$") + Math.Abs( amount ).ToString( "N0", CultureInfo.InvariantCulture );

	// Wire format for activity: one row per line, five invariant integers separated by spaces.
	internal static string Pack( IEnumerable<DrnBankActivityRow> rows )
	{
		var text = new System.Text.StringBuilder();
		var count = 0;
		foreach ( var row in rows )
		{
			if ( count++ == ActivityRows ) break;
			if ( text.Length > 0 ) text.Append( '\n' );
			text.Append( ((byte)row.Kind).ToString( CultureInfo.InvariantCulture ) ).Append( ' ' )
				.Append( row.CashDelta.ToString( CultureInfo.InvariantCulture ) ).Append( ' ' )
				.Append( row.BankDelta.ToString( CultureInfo.InvariantCulture ) ).Append( ' ' )
				.Append( row.Counterparty.ToString( CultureInfo.InvariantCulture ) ).Append( ' ' )
				.Append( row.UnixSeconds.ToString( CultureInfo.InvariantCulture ) );
		}
		return text.ToString();
	}

	internal static IReadOnlyList<DrnBankActivityRow> Unpack( string text )
	{
		var rows = new List<DrnBankActivityRow>();
		if ( string.IsNullOrEmpty( text ) || text.Length > 2048 ) return rows;
		foreach ( var line in text.Split( '\n' ) )
		{
			if ( rows.Count == ActivityRows ) break;
			var parts = line.Split( ' ' );
			if ( parts.Length != 5
				|| !byte.TryParse( parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var kind )
				|| !Enum.IsDefined( typeof( DrnBankActivityKind ), kind )
				|| !long.TryParse( parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var cash )
				|| !long.TryParse( parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var bank )
				|| !long.TryParse( parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var counterparty )
				|| !long.TryParse( parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var time ) ) return new List<DrnBankActivityRow>();
			rows.Add( new DrnBankActivityRow( (DrnBankActivityKind)kind, cash, bank, counterparty, time ) );
		}
		return rows;
	}
}
