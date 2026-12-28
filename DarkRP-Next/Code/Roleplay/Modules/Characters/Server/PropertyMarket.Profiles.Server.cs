namespace DarkRPNext;

// Money legs of property purchase and release (GameManager.PropertyMarket.Server.cs).
internal sealed partial class Profiles
{
	/// <summary>
	/// Post one property debit for an online buyer: block, write the version 3 debit row, unblock.
	/// The row is keyed by <paramref name="transactionId"/>, so a retry of the same request is <c>Repeated</c>, never a second charge.
	/// </summary>
	internal PropertyDebitResult DebitProperty( Guid session, Profile expected, Guid transactionId, Guid postingId, int price )
	{
		if ( session == Guid.Empty || expected is null || !ReferenceEquals( Get( session ), expected )
			|| price <= 0 || price > expected.Balance ) return PropertyDebitResult.Rejected;
		var before = new AccountPosition( expected.Account, expected.Sequence, expected.Balance, expected.Receipt );
		var debit = new PropertyDebit( before, transactionId, postingId, price );
		if ( !debit.Valid || !TryBeginProperty( session, expected, transactionId, out var block ) ) return PropertyDebitResult.Rejected;
		var result = PropertyDebitResult.Unavailable;
		try
		{
			result = PostPropertyDebit( block, debit );
			return result;
		}
		finally
		{
			if ( result is PropertyDebitResult.Applied or PropertyDebitResult.Repeated ) TryReleasePostedProperty( block, debit );
			if ( HoldsPropertyBlock( block ) ) TryReleaseProperty( block );
		}
	}

	/// <summary>The price an account paid in one property transaction, or null when there is no such debit.</summary>
	internal int? PropertyPrice( long account, Guid transactionId ) =>
		exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal ? null
			: journal.FindPropertyDebit( account, transactionId )?.Price;

	/// <summary>Every property debit in the journal. Null while unavailable.</summary>
	internal IReadOnlyList<PropertyDebit> AllPropertyDebits() =>
		exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal ? null : journal.AllPropertyDebits();

	/// <summary>
	/// Credit <paramref name="amount"/> exactly once under <paramref name="receipt"/>: online through the live session,
	/// offline straight to the journal. True when the credit is now on record (just written or already there).
	/// </summary>
	internal bool CreditOnce( long account, int amount, Guid receipt, out bool credited )
	{
		credited = false;
		if ( account <= 0 || amount <= 0 || receipt == Guid.Empty || exclusiveWrite || busy.Count != 0
			|| IsPropertyBlocked( account ) || store is not ProfileJournal journal ) return false;
		switch ( journal.HasReceipt( account, receipt ) )
		{
			case true: return true;
			case null: return false;
		}

		if ( owners.TryGetValue( account, out var session ) )
		{
			var before = Get( session );
			return credited = before is not null && Rewards.Credit( before, amount, receipt ) is { } after && Commit( session, before, after );
		}

		if ( !busy.Add( account ) ) return false;
		try
		{
			var stored = store.Load( account );
			if ( stored is null || stored.Account != account || Rewards.Credit( stored, amount, receipt ) is not { } next ) return false;
			store.Save( next );
			return credited = true;
		}
		finally { busy.Remove( account ); }
	}
}
