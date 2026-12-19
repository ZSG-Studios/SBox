namespace DarkRPNext;

/// <summary>Processing (P-11): start and settle rows (version 9) through the journal, for the original ready session only.</summary>
internal sealed partial class Profiles : IProcessingSession
{
	public int TryStartProcess( Guid session, Profile before, IEnumerable<KeyValuePair<string, int>> inputs, string output, int quantity,
		long due, Guid receipt, Guid process )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not IProcessingStore journal
			|| before is null || !ReferenceEquals( Get( session ), before ) || IsPropertyBlocked( before.Account )
			|| receipt == Guid.Empty || process == Guid.Empty || inputs is null ) return 0;
		var list = inputs.ToList();
		// Equipped units stay where they are: only free units can be used up.
		foreach ( var (product, need) in list )
			if ( need <= 0 || (long)before.Inventory.GetValueOrDefault( product ) - Reserved( before.Account, product ) < need ) return 0;
		return CommitProcess( session, before, () => journal.TryStartProcess( before, list, output, quantity, due, receipt, process ) );
	}

	public int TrySettleProcess( Guid session, Profile before, Guid process, bool finish, long time, Guid receipt )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not IProcessingStore journal
			|| before is null || !ReferenceEquals( Get( session ), before ) || IsPropertyBlocked( before.Account )
			|| receipt == Guid.Empty || !before.Processes.ContainsKey( process ) ) return 0;
		return CommitProcess( session, before, () => journal.TrySettleProcess( before, process, finish, time, receipt ) );
	}

	private int CommitProcess( Guid session, Profile before, Func<Profile> write )
	{
		exclusiveWrite = true;
		try
		{
			var after = write();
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
}
