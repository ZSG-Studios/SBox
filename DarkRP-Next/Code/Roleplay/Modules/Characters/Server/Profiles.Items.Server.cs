namespace DarkRPNext;

/// <summary>Item credits (world pickups and returned drops): one version 8 row through the journal.</summary>
internal sealed partial class Profiles : IInventoryCreditSession
{
	/// <summary>
	/// Credit <paramref name="quantity"/> units to the original ready session only. A committed credit can outlive a disconnect,
	/// so a retry must reuse the same receipt (the journal refuses a repeated one).
	/// </summary>
	public int TryCreditItem( Guid session, Profile before, string productId, int quantity, Guid receipt, Guid reference )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not IInventoryCreditStore journal
			|| before is null || !ReferenceEquals( Get( session ), before ) || IsPropertyBlocked( before.Account )
			|| receipt == Guid.Empty || reference == Guid.Empty || !Purchase.ValidProduct( productId )
			|| quantity is < 1 or > ProfileJournal.MaxItemCredit ) return 0;

		exclusiveWrite = true;
		try
		{
			var after = journal.TryCreditItem( before, productId, quantity, receipt, reference );
			if ( after is null || !ReferenceEquals( Get( session ), before ) ) return 0;
			ready[session] = after;
			return after.Sequence;
		}
		catch
		{
			// A complete row may already exist. Require recovery before any retry.
			Close( before.Account, session );
			throw;
		}
		finally { exclusiveWrite = false; }
	}

	public bool HoldsItemReceipt( Guid session, Profile before, Guid receipt )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not IInventoryCreditStore journal
			|| before is null || !ReferenceEquals( Get( session ), before ) || IsPropertyBlocked( before.Account ) ) return false;

		exclusiveWrite = true;
		try { return journal.HoldsReceipt( before, receipt ); }
		catch
		{
			// Recovery failed. The profile is closed like after a failed write.
			Close( before.Account, session );
			throw;
		}
		finally { exclusiveWrite = false; }
	}
}
