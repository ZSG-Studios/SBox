namespace DarkRPNext;

// Read-only lookups for the property purchase and release flow (GameManager.PropertyMarket.Server.cs).
internal abstract partial class ProfileJournal
{
	/// <summary>
	/// Whether the account's history already holds this receipt (any profile row, including property debits,
	/// or a transfer). Null while the journal is busy or unreadable. Use before an exactly-once credit.
	/// </summary>
	internal bool? HasReceipt( long account, Guid receipt )
	{
		if ( inUse || account <= 0 || receipt == Guid.Empty ) return null;
		inUse = true;
		try
		{
			bool? found = null;
			ReplayMany( new[] { account }, (id, index, history) =>
			{
				if ( id == account ) found = index.Receipts.Contains( receipt ) || history.Contains( receipt );
			} );
			return found ?? false;
		}
		catch ( Exception ) { return null; }
		finally { inUse = false; }
	}

	/// <summary>The account's property debit for one transaction, or null when absent or unreadable.</summary>
	internal PropertyDebit? FindPropertyDebit( long account, Guid transactionId )
	{
		if ( inUse || account <= 0 || transactionId == Guid.Empty ) return null;
		inUse = true;
		try
		{
			PropertyDebit? found = null;
			ReplayMany( new[] { account }, (id, index, _) =>
			{
				if ( id == account && index.PropertyDebits.TryGetValue( transactionId, out var debit ) ) found = debit;
			} );
			return found;
		}
		catch ( Exception ) { return null; }
		finally { inUse = false; }
	}

	/// <summary>Every property debit row across all accounts, from a full replay. Null if unavailable.</summary>
	internal IReadOnlyList<PropertyDebit> AllPropertyDebits()
	{
		if ( inUse ) return null;
		inUse = true;
		try
		{
			if ( PropertyRoster() is not { } roster ) return Array.Empty<PropertyDebit>();
			var debits = new List<PropertyDebit>();
			ReplayMany( roster, (_, index, _) => debits.AddRange( index.PropertyDebits.Values ) );
			return debits.AsReadOnly();
		}
		catch ( Exception ) { return null; }
		finally { inUse = false; }
	}
}
