namespace DarkRPNext;

/// <summary>
/// Banking decisions as pure functions of settings, balances and positions, so they can be tested without a scene.
/// The host calls these before any journal write; a refusal never reaches the journal.
/// </summary>
internal static class BankRules
{
	/// <summary>Farthest a player may stand from a cash pickup, in world units.</summary>
	internal const int PickupDistance = 128;
	/// <summary>Minimum seconds between two banking requests from one connection.</summary>
	internal const double RequestInterval = 0.25;
	/// <summary>Height above an ATM's origin (floor) that the host's line-of-sight trace aims at: about the screen.</summary>
	internal const float AtmSightHeight = 44f;
	/// <summary>A hit this close to the ATM end of the sight line still counts as seeing it.</summary>
	internal const float AtmSightSlack = 8f;
	/// <summary>Rows read to total today's withdrawals and transfers.</summary>
	internal const int DailyWindowRows = 200;

	/// <summary>Separate cash and bank balances are in force.</summary>
	internal static bool Enabled( RpSettings settings ) => settings is not null && settings.Enabled( "Characters" )
		&& settings.Enabled( "Economy" ) && settings.BankEnabled;

	/// <summary>Whole amount typed by a player: digits only, no leading zero, at most 10 digits, within int.</summary>
	internal static bool ParseAmount( string text, out int amount )
	{
		amount = 0;
		return !string.IsNullOrEmpty( text ) && text.Length <= 10 && text[0] != '0'
			&& text.All( c => c is >= '0' and <= '9' ) && int.TryParse( text, out amount ) && amount > 0;
	}

	/// <summary>True when <paramref name="a"/> and <paramref name="b"/> are within <paramref name="distance"/> units.</summary>
	internal static bool InRange( Vector3 a, Vector3 b, int distance ) =>
		distance > 0 && (a - b).LengthSquared <= (float)distance * distance;

	/// <summary>Plan a deposit of <paramref name="amount"/> carried cash. The fee comes out of the deposit.</summary>
	internal static DrnBankRefusal Deposit( RpSettings settings, int cash, int bank, int amount, Guid receipt, out CashMove move )
	{
		move = default;
		if ( !Enabled( settings ) ) return DrnBankRefusal.Disabled;
		if ( amount <= 0 ) return DrnBankRefusal.InvalidAmount;
		if ( !settings.WithinTransactionLimit( amount ) ) return DrnBankRefusal.OverTransactionLimit;
		if ( amount > cash ) return DrnBankRefusal.NotEnoughCash;
		var fee = RpSettings.Fee( amount, settings.BankDepositFeePercent );
		move = new CashMove( CashMoveKind.Deposit, amount, fee, receipt, Guid.Empty );
		return move.Fits( cash, bank ) ? DrnBankRefusal.None : DrnBankRefusal.InvalidAmount;
	}

	/// <summary>Plan a withdrawal of <paramref name="amount"/> as cash. The fee is charged to the bank on top.</summary>
	internal static DrnBankRefusal Withdraw( RpSettings settings, int cash, int bank, int amount, long spentToday,
		Guid receipt, out CashMove move )
	{
		move = default;
		if ( !Enabled( settings ) ) return DrnBankRefusal.Disabled;
		if ( amount <= 0 ) return DrnBankRefusal.InvalidAmount;
		if ( !settings.WithinTransactionLimit( amount ) ) return DrnBankRefusal.OverTransactionLimit;
		if ( !settings.WithinDailyLimit( spentToday, amount ) ) return DrnBankRefusal.OverDailyLimit;
		var fee = RpSettings.Fee( amount, settings.BankWithdrawFeePercent );
		if ( (long)amount + fee > bank ) return DrnBankRefusal.NotEnoughBank;
		move = new CashMove( CashMoveKind.Withdraw, amount, fee, receipt, Guid.Empty );
		return move.Fits( cash, bank ) ? DrnBankRefusal.None : DrnBankRefusal.RecipientFull;
	}

	/// <summary>Checks before a bank transfer (ATM or payment flow), fee included. The payment flow writes it.</summary>
	internal static DrnBankRefusal Transfer( RpSettings settings, int bank, int amount, long spentToday ) =>
		Transfer( settings, bank, amount, spentToday, out _ );

	/// <summary>Bank transfer checks with the sender's fee (<c>BankTransferFeePercent</c>, rounded down, charged on top):
	/// the bank must cover amount plus fee. Server's v4 transfer intent (f8300e3) charges the same fee.</summary>
	internal static DrnBankRefusal Transfer( RpSettings settings, int bank, int amount, long spentToday, out int fee )
	{
		fee = 0;
		if ( !Enabled( settings ) ) return DrnBankRefusal.Disabled;
		if ( amount <= 0 ) return DrnBankRefusal.InvalidAmount;
		if ( !settings.WithinTransactionLimit( amount ) ) return DrnBankRefusal.OverTransactionLimit;
		if ( !settings.WithinDailyLimit( spentToday, amount ) ) return DrnBankRefusal.OverDailyLimit;
		fee = RpSettings.Fee( amount, settings.BankTransferFeePercent );
		return (long)amount + fee > bank ? DrnBankRefusal.NotEnoughBank : DrnBankRefusal.None;
	}

	/// <summary>
	/// Checks a donation to a business or the city treasury and picks where it is paid from (<paramref name="fromCash"/>):
	/// CashFirst takes carried cash when it covers the whole amount, else the bank; Cash or Bank use only that one. No fee,
	/// and it stays outside the daily limit (the money goes to an account the donor cannot draw from); it keeps the
	/// per-transaction cap.
	/// </summary>
	internal static DrnBankRefusal Donate( RpSettings settings, int cash, int bank, int amount, DrnDonateFrom from, out bool fromCash )
	{
		fromCash = false;
		if ( !Enabled( settings ) ) return DrnBankRefusal.Disabled;
		if ( amount <= 0 ) return DrnBankRefusal.InvalidAmount;
		if ( !settings.WithinTransactionLimit( amount ) ) return DrnBankRefusal.OverTransactionLimit;
		switch ( from )
		{
			case DrnDonateFrom.Cash:
				fromCash = true;
				return amount > cash ? DrnBankRefusal.NotEnoughCash : DrnBankRefusal.None;
			case DrnDonateFrom.Bank:
				return amount > bank ? DrnBankRefusal.NotEnoughBank : DrnBankRefusal.None;
			case DrnDonateFrom.CashFirst:
				fromCash = amount <= cash;
				return fromCash || amount <= bank ? DrnBankRefusal.None : DrnBankRefusal.NotEnoughBank;
			default:
				return DrnBankRefusal.InvalidAmount;
		}
	}

	/// <summary>Checks a cash gift between two ready, live players already found in range.</summary>
	internal static DrnBankRefusal Give( RpSettings settings, int cash, int recipientCash, int amount )
	{
		if ( !Enabled( settings ) ) return DrnBankRefusal.Disabled;
		if ( amount <= 0 ) return DrnBankRefusal.InvalidAmount;
		if ( amount > cash ) return DrnBankRefusal.NotEnoughCash;
		return recipientCash < 0 || recipientCash > int.MaxValue - amount ? DrnBankRefusal.RecipientFull : DrnBankRefusal.None;
	}

	/// <summary>Cash that drops when a player carrying <paramref name="cash"/> is killed. Zero when banking is off.</summary>
	internal static int DeathDrop( RpSettings settings, int cash ) =>
		Enabled( settings ) && cash > 0 ? Math.Clamp( settings.CashDroppedOnDeath( cash ), 0, cash ) : 0;

	/// <summary>What to do with a drop whose death-drop or pickup row was retried after a storage error.</summary>
	internal enum PendingOutcome { Wait, Complete, Undo }

	/// <summary>
	/// The retry of an uncertain cash row, sent again with its original receipt once the account is ready. Applied or
	/// Repeated: the row is in the journal now (it had committed, or it committed on this retry), so finish the action:
	/// show the death drop, or remove the picked-up drop. Refused: the first write never committed and cannot now, so
	/// undo: no drop for a death drop (the cash never left), the drop back for a pickup (the cash was never credited).
	/// Unavailable or an exception (null): try again later.
	/// </summary>
	internal static PendingOutcome Resolve( BankPostResult? result ) => result switch
	{
		BankPostResult.Applied or BankPostResult.Repeated => PendingOutcome.Complete,
		BankPostResult.Refused => PendingOutcome.Undo,
		_ => PendingOutcome.Wait
	};

	/// <summary>Most uncertain rows kept waiting for their account at once; past this the oldest is logged and dropped.</summary>
	internal const int MaxPendingCash = 256;

	/// <summary>UTC day number of a unix time.</summary>
	internal static long Day( long unixSeconds ) => unixSeconds <= 0 ? -1 : unixSeconds / 86_400;

	/// <summary>Withdrawals plus transfers sent on the UTC day of <paramref name="nowUnix"/>. Deposits and rows without a time
	/// never count. A withdrawal counts without its fee; a transfer counts with it (its journal leg is amount plus fee).</summary>
	internal static long SpentToday( IEnumerable<MoneyActivity> rows, long nowUnix )
	{
		var today = Day( nowUnix );
		long total = 0;
		if ( rows is null || today < 0 ) return 0;
		foreach ( var row in rows )
		{
			if ( Day( row.UnixSeconds ) != today ) continue;
			if ( row.Kind == MoneyActivityKind.Withdraw && row.CashDelta > 0 ) total += row.CashDelta;
			else if ( row.Kind == MoneyActivityKind.PaymentSent && row.BankDelta < 0 ) total -= row.BankDelta;
		}
		return total;
	}

	/// <summary>
	/// The player's view of their leg in a business entry (journal Version 7, <paramref name="kind"/> = the stored
	/// BusinessEntryKind byte, Modules/Business/Server/BusinessLedger.Server.cs). Money in (wage, cut, withdraw from a
	/// business, any positive leg) is Credit; paying as a buyer is Purchase; deposit, registration and fine are
	/// BusinessPayment (its own ATM row, outside the daily limit). Server's activity adapter calls this so the wording stays Banking's. Matched on the stored byte
	/// values (never renumbered), so this file builds without Business's.
	/// </summary>
	internal static MoneyActivityKind BusinessKind( int kind, int cashDelta, int bankDelta )
	{
		var net = (long)cashDelta + bankDelta;
		if ( net > 0 ) return kind == 16 ? MoneyActivityKind.PaymentReceived : MoneyActivityKind.Credit;
		if ( net == 0 ) return MoneyActivityKind.Other;
		return kind switch
		{
			1 or 2 or 3 => MoneyActivityKind.Purchase,       // Sale, Service, NpcSale
			7 or 8 or 11 or 13 or 15 or 16 => MoneyActivityKind.BusinessPayment, // Deposit, Registration, Fine, Fee, Donation
			_ => MoneyActivityKind.Other
		};
	}

	/// <summary>The owner-facing kind of one journal row.</summary>
	internal static DrnBankActivityKind Kind( MoneyActivityKind kind ) => kind switch
	{
		MoneyActivityKind.Opening => DrnBankActivityKind.Opening,
		MoneyActivityKind.Credit => DrnBankActivityKind.Salary,
		MoneyActivityKind.Purchase => DrnBankActivityKind.Purchase,
		MoneyActivityKind.Property => DrnBankActivityKind.Property,
		MoneyActivityKind.PaymentSent => DrnBankActivityKind.PaymentSent,
		MoneyActivityKind.BusinessPayment => DrnBankActivityKind.BusinessPayment,
		MoneyActivityKind.PaymentReceived => DrnBankActivityKind.PaymentReceived,
		MoneyActivityKind.Deposit => DrnBankActivityKind.Deposit,
		MoneyActivityKind.Withdraw => DrnBankActivityKind.Withdraw,
		MoneyActivityKind.DeathDrop => DrnBankActivityKind.CashDropped,
		MoneyActivityKind.Pickup => DrnBankActivityKind.CashPickedUp,
		MoneyActivityKind.CashGiven => DrnBankActivityKind.CashGiven,
		MoneyActivityKind.CashReceived => DrnBankActivityKind.CashReceived,
		_ => DrnBankActivityKind.Other
	};

	/// <summary>Activity rows for the ATM screen, newest first.</summary>
	internal static IEnumerable<DrnBankActivityRow> Rows( IEnumerable<MoneyActivity> rows ) =>
		(rows ?? Enumerable.Empty<MoneyActivity>()).Take( DrnBanking.ActivityRows )
			.Select( x => new DrnBankActivityRow( Kind( x.Kind ), x.CashDelta, x.BankDelta, Math.Max( 0, x.Counterparty ),
				Math.Max( 0, x.UnixSeconds ) ) );
}
