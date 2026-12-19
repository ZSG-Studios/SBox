namespace DarkRPNext;

// What Banking needs from the profile journal. Bank is the existing journaled balance
// (Profile.Balance); cash is a second running total that only cash rows change. Server
// implements this on Profiles. Until it does, every call reports Unavailable.

/// <summary>One cash movement on one account.</summary>
internal enum CashMoveKind : byte { Opening = 1, Deposit = 2, Withdraw = 3, DeathDrop = 4, Pickup = 5 }

/// <summary>A cash row. <paramref name="Reference"/> links a death drop to its pickup; empty otherwise.</summary>
internal readonly record struct CashMove( CashMoveKind Kind, int Amount, int Fee, Guid Receipt, Guid Reference )
{
	internal int CashDelta => Kind switch
	{
		CashMoveKind.Deposit or CashMoveKind.DeathDrop => -Amount,
		CashMoveKind.Withdraw or CashMoveKind.Pickup or CashMoveKind.Opening => Amount,
		_ => 0
	};

	internal int BankDelta => Kind switch
	{
		CashMoveKind.Deposit => Amount - Fee,
		CashMoveKind.Withdraw => -(Amount + Fee),
		_ => 0
	};

	internal bool Valid => Amount > 0 && Fee >= 0 && Receipt != Guid.Empty && Kind switch
	{
		CashMoveKind.Deposit => Fee < Amount,
		CashMoveKind.Withdraw => Fee <= int.MaxValue - Amount,
		CashMoveKind.DeathDrop or CashMoveKind.Pickup => Fee == 0 && Reference != Guid.Empty,
		CashMoveKind.Opening => Fee == 0,
		_ => false
	};

	/// <summary>True when an account holding <paramref name="cash"/> and <paramref name="bank"/> can take this move.</summary>
	internal bool Fits( int cash, int bank ) => Valid && cash >= 0 && bank >= 0
		&& (long)cash + CashDelta is >= 0 and <= int.MaxValue
		&& (long)bank + BankDelta is >= 0 and <= int.MaxValue;
}

internal enum BankPostResult { Unavailable, Refused, Applied, Repeated }

internal enum MoneyActivityKind : byte
{
	Opening, Credit, Purchase, Property, PaymentSent, PaymentReceived,
	Deposit, Withdraw, DeathDrop, Pickup, CashGiven, CashReceived, Other,
	/// <summary>A player paid a business or the treasury (deposit, registration, fine). Not a transfer, so outside the daily limit.</summary>
	BusinessPayment
}

/// <summary>One journal row as the owner may see it. Zero <paramref name="UnixSeconds"/> means the row has no time.</summary>
internal readonly record struct MoneyActivity( int Sequence, MoneyActivityKind Kind, int CashDelta, int BankDelta,
	long Counterparty, long UnixSeconds );

internal interface IBankLedger
{
	/// <summary>The ready session's carried cash, or null when it has no ready profile.</summary>
	int? Cash( Guid session );

	/// <summary>Commit one cash row for the ready session. <paramref name="before"/> must be its current profile instance.
	/// An exception means the row may have been committed: reload the profile before any retry.</summary>
	BankPostResult PostCash( Guid session, Profile before, CashMove move );

	/// <summary>Move cash between two ready sessions in one all-or-nothing journal entry.</summary>
	BankPostResult GiveCash( Guid sender, Profile senderBefore, Guid recipient, Profile recipientBefore, int amount, Guid receipt );

	/// <summary>Newest first, at most <paramref name="count"/> rows of the ready session's own account.</summary>
	IReadOnlyList<MoneyActivity> RecentActivity( Guid session, int count );
}
