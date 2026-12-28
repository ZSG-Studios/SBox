using System.Text.Json;

namespace DarkRPNext;

// Version 5 records one cash movement on one account, create-only like every other row. Bank money is the
// existing Balance, so every v1–v4 row, transfer intent, salary posting and property debit keeps its meaning:
// an account with no v5 row replays to Cash = 0 and its old Balance as bank. Nothing is rewritten.
// The row stores the resulting Cash and Balance; replay recomputes the whole row from the previous position
// and rejects any difference, so a row cannot move money it does not describe.
internal abstract partial class ProfileJournal
{
	/// <summary>Cash row kinds. Values are stored; never renumber.</summary>
	internal enum CashKinds : byte { Opening = 1, Deposit = 2, Withdraw = 3, DeathDrop = 4, Pickup = 5 }

	internal enum CashPostStatus { Unavailable, Refused, Applied, Repeated }

	private readonly record struct CashRow( int Kind, int Amount, int Fee, Guid Reference );

	// Latest accepted time: 9999-12-31T23:59:59Z.
	private const long MaxUnixSeconds = 253402300799;

	/// <summary>Cash and bank deltas for one movement, or null when the movement is not allowed.</summary>
	internal static (int Cash, int Bank)? CashDeltas( int kind, int amount, int fee, Guid reference )
	{
		if ( amount <= 0 || fee < 0 ) return null;
		return (CashKinds)kind switch
		{
			CashKinds.Opening when fee == 0 && reference == Guid.Empty => (amount, 0),
			CashKinds.Deposit when fee < amount && reference == Guid.Empty => (-amount, amount - fee),
			CashKinds.Withdraw when fee <= int.MaxValue - amount && reference == Guid.Empty => (amount, -(amount + fee)),
			CashKinds.DeathDrop when fee == 0 && reference != Guid.Empty => (-amount, 0),
			CashKinds.Pickup when fee == 0 && reference != Guid.Empty => (amount, 0),
			_ => null
		};
	}

	// The only way to build a v5 row. Null when the account cannot take this movement right now.
	private static Entry CashEntry( AccountIndex index, int kind, int amount, int fee, Guid receipt, Guid reference, long time )
	{
		var last = index.Last;
		if ( last is null || last.Sequence >= int.MaxValue - 1 || receipt == Guid.Empty || time is <= 0 or > MaxUnixSeconds
			|| CashDeltas( kind, amount, fee, reference ) is not { } delta ) return null;
		// Opening is only ever the account's first cash row, so a retried opening can never grant twice.
		if ( (CashKinds)kind == CashKinds.Opening && index.CashRows.Count != 0 ) return null;
		if ( reference != Guid.Empty && index.CashReferences.Contains( (kind, reference) ) ) return null;
		var cash = (long)index.Cash + delta.Cash;
		var bank = (long)last.Balance + delta.Bank;
		if ( cash is < 0 or > int.MaxValue || bank is < 0 or > int.MaxValue ) return null;
		return new Entry
		{
			Version = 5, Account = last.Account, Sequence = last.Sequence + 1, Receipt = receipt,
			Balance = (int)bank, Credit = 0,
			CashKind = kind, Amount = amount, Fee = fee, Reference = reference, Cash = (int)cash, Time = time
		};
	}

	// The only way to build a purchase row. Cash pays first (Amount), the bank pays the rest (Debit).
	// An account holding no cash writes the unchanged version 2 row; one holding cash writes version 6.
	private static Entry PurchaseEntry( AccountIndex index, string productId, long cost, Guid receipt )
	{
		var last = index.Last;
		if ( last is null || last.Sequence >= int.MaxValue - 1 || receipt == Guid.Empty || cost is <= 0 or > int.MaxValue
			|| !Purchase.ValidProduct( productId ) || cost > (long)last.Balance + index.Cash ) return null;
		var cashShare = Purchase.CashShare( index.Cash, (int)cost );
		var bankShare = (int)cost - cashShare;
		if ( index.Cash == 0 )
			return new Entry
			{
				Version = 2, Account = last.Account, Sequence = last.Sequence + 1, Receipt = receipt,
				Balance = last.Balance - bankShare, Credit = 0, Debit = bankShare, ProductId = productId
			};
		return new Entry
		{
			Version = 6, Account = last.Account, Sequence = last.Sequence + 1, Receipt = receipt,
			Balance = last.Balance - bankShare, Credit = 0, Debit = bankShare, ProductId = productId,
			Amount = cashShare, Cash = index.Cash - cashShare
		};
	}

	private static void PublishCash( AccountIndex index, Entry entry )
	{
		index.Cash = entry.Cash.Value;
		index.CashRows.Add( entry.Receipt, new CashRow( entry.CashKind.Value, entry.Amount.Value, entry.Fee.Value, entry.Reference.Value ) );
		if ( entry.Reference.Value != Guid.Empty ) index.CashReferences.Add( (entry.CashKind.Value, entry.Reference.Value) );
	}

	/// <summary>
	/// Commit one cash movement. <paramref name="before"/> must be the account's current position and cash.
	/// Repeated: the receipt already holds a cash row with the same kind, amount, fee and reference (nothing
	/// is written). An exception means the row may be committed: reload before any retry.
	/// </summary>
	internal Profile TryPostCash( Profile before, int kind, int amount, int fee, Guid receipt, Guid reference, long unixSeconds,
		out CashPostStatus status )
	{
		status = CashPostStatus.Unavailable;
		if ( before is null || inUse || RosterBlocked ) return null;
		status = CashPostStatus.Refused;
		if ( !before.ValidFor( before.Account ) || receipt == Guid.Empty ) return null;
		var index = RecoverForMutation( before.Account, receipt, out var history );
		if ( index is null ) return null;
		if ( index.CashRows.TryGetValue( receipt, out var saved ) )
		{
			if ( saved == new CashRow( kind, amount, fee, reference ) ) status = CashPostStatus.Repeated;
			return null;
		}
		if ( index.Last != new AccountPosition( before.Account, before.Sequence, before.Balance, before.Receipt ) || index.Cash != before.Cash
			|| history.Contains( receipt ) || index.Receipts.Contains( receipt ) || index.PropertyDebits.ContainsKey( receipt )
			|| IsPropertyIdentity( receipt ) ) return null;
		var entry = CashEntry( index, kind, amount, fee, receipt, reference, unixSeconds );
		if ( entry is null ) return null;
		Append( index, entry );
		status = CashPostStatus.Applied;
		return before with { Balance = entry.Balance, Sequence = entry.Sequence, Receipt = receipt, Cash = entry.Cash.Value };
	}

	/// <summary>
	/// Give carried cash between two current profiles in one version 2 transfer intent (all or nothing).
	/// False with nothing written when either side cannot take it. An exception means the intent may be
	/// committed: reload both profiles before any retry.
	/// </summary>
	internal Transfer TryGiveCash( Profile sender, Profile recipient, int amount, Guid receipt )
	{
		if ( sender is null || recipient is null || !sender.ValidFor( sender.Account ) || !recipient.ValidFor( recipient.Account )
			|| amount <= 0 || sender.Cash < amount || recipient.Cash > int.MaxValue - amount ) return null;
		var pair = Transfer.PlanCash( new( sender.Account, sender.Sequence, sender.Balance, sender.Receipt ),
			new( recipient.Account, recipient.Sequence, recipient.Balance, recipient.Receipt ), amount, receipt );
		return pair is not null && TryAppend( pair ) ? pair : null;
	}

	/// <summary>
	/// What one journal position did to an account. <paramref name="Version"/> is the row version (1–5), or 0 for
	/// a transfer leg. <paramref name="Kind"/> is the cash kind on v5 rows, 1 on a cash transfer leg, else 0. Time is 0 unless the row has one.
	/// </summary>
	internal readonly record struct JournalActivity( int Sequence, int Version, int Kind, int CashDelta, int BankDelta,
		long Counterparty, long UnixSeconds );

	/// <summary>
	/// The newest <paramref name="count"/> positions of one account, newest first, after a full validating
	/// replay. Null when the journal is busy. Never writes.
	/// </summary>
	internal IReadOnlyList<JournalActivity> RecentActivity( long account, int count )
	{
		if ( inUse || account <= 0 || count <= 0 ) return null;
		AccountIndex found = null;
		TransferHistory seen = null;
		inUse = true;
		try
		{
			ReplayMany( new[] { account }, (id, index, history) =>
			{
				if ( id != account ) return;
				found = index;
				seen = history;
			} );
		}
		finally { inUse = false; }
		var list = new List<JournalActivity>();
		if ( found?.Last is null ) return list;
		var legs = seen?.For( account );
		for ( var sequence = found.Last.Sequence; sequence >= 0 && list.Count < count; sequence-- )
		{
			if ( legs is not null && legs.TryGetValue( sequence, out var leg ) )
			{
				var intent = seen.IntentOf( leg );
				if ( intent?.Business is { } business )
				{
					// Version 7 marks a business entry leg; Kind is its BusinessEntryKind.
					list.Add( new( sequence, 7, business.Kind, leg.CashDelta, leg.Delta, 0, business.Time ) );
					continue;
				}
				var pair = intent?.Pair;
				var other = pair is null ? 0 : ReferenceEquals( pair.Debit, leg ) ? pair.Credit.Before.Account : pair.Debit.Before.Account;
				list.Add( leg.Cash ? new( sequence, 0, 1, leg.Delta, 0, other, 0 ) : new( sequence, 0, 0, 0, leg.Delta, other, pair?.Time ?? 0 ) );
				continue;
			}
			if ( !found.Rows.TryGetValue( $"{sequence}.json", out var json ) ) break;
			var entry = JsonSerializer.Deserialize<Entry>( json, Options );
			list.Add( entry.Version switch
			{
				1 => new( sequence, 1, 0, 0, entry.Credit, 0, 0 ),
				2 or 3 => new( sequence, entry.Version, 0, 0, -(entry.Debit ?? 0), 0, 0 ),
				6 => new( sequence, 6, 0, -(entry.Amount ?? 0), -(entry.Debit ?? 0), 0, 0 ),
				5 when CashDeltas( entry.CashKind ?? 0, entry.Amount ?? 0, entry.Fee ?? 0, entry.Reference ?? Guid.Empty ) is { } d =>
					new( sequence, 5, entry.CashKind.Value, d.Cash, d.Bank, 0, entry.Time ?? 0 ),
				_ => new( sequence, entry.Version, 0, 0, 0, 0, 0 )
			} );
		}
		return list;
	}
}
