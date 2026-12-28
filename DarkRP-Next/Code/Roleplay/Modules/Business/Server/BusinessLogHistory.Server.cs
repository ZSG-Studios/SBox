using DarkRPNext;

// The business log across restarts: rows logged since the host loaded businesses come from memory (names and details);
// money history from before that comes from the ledger (IBusinessLedger.Recent on the business account), merged by
// BusinessLogMerge (pure, checked offline).
public sealed partial class GameManager
{
	/// <summary>Unix time the business book was loaded on this host; ledger rows older than this fill the log.</summary>
	private long businessLogSince;

	internal IReadOnlyList<DrnBusinessLogRow> BusinessLogRows( BusinessRecord b, int count )
	{
		var live = businessBook.LogOf( b.Id, count );
		if ( live.Count >= count || BusinessLedger is not { } ledger ) return live;
		IReadOnlyList<BusinessLedgerRow> history;
		try { history = ledger.Recent( b.Account, count ); }
		catch ( Exception e )
		{
			Log.Warning( $"[drn.business] Log history for {b.Id} skipped: {e.Message}" );
			return live;
		}
		return BusinessLogMerge.Merge( live, history, businessLogSince, count, actor => businessBook.NameOf( b.Id, actor ) );
	}
}
