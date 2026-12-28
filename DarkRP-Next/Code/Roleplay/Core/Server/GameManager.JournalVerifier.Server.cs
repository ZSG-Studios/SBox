using DarkRPNext;

/// <summary>Drives the journal's rolling verifier (D-78) at a fixed rate: 200 verified rows re-read per second, at most 16 in
/// one tick (Ops measured 32 per tick at 50 Hz as 5-6 ms a tick). A 20-minute city of about 1,100 rows is fully re-read in
/// under 10 s. A detected change is logged once; the journal then refuses every later payment, purchase and posting (fail
/// closed) until restart.</summary>
public sealed partial class GameManager
{
	internal const int JournalVerifyRowsPerSecond = 200;
	internal const int JournalVerifyMaxPerTick = 16;
	private bool journalChangeLogged;
	private double journalVerifyCredit;
	private double journalVerifyLast;
	private double journalListingNext;

	partial void AdvanceJournalVerifier()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || profiles is null ) return;
		DrnWriterLock.Advance();
		var now = RealTime.NowDouble;
		if ( journalVerifyLast <= 0 ) journalVerifyLast = now;
		journalVerifyCredit = Math.Min( JournalVerifyMaxPerTick, journalVerifyCredit + (now - journalVerifyLast) * JournalVerifyRowsPerSecond );
		journalVerifyLast = now;
		var budget = (int)journalVerifyCredit;
		journalVerifyCredit -= Math.Max( 0, budget );
		// Folder listings (D-78 step 4): payments use the writer's own name sets, so four folders a second are listed and compared (Ops: 0.06-0.5 ms each; 64 accounts cycle in about 16 s).
		var listing = now >= journalListingNext;
		if ( listing ) journalListingNext = now + 0.25;
		if ( budget <= 0 && !listing ) return;
		bool intact;
		try { intact = (budget <= 0 || profiles.VerifyJournalRolling( budget )) && (!listing || profiles.VerifyJournalListing()); }
		catch ( Exception e ) { Log.Warning( $"Journal verifier skipped: {e.Message}" ); return; }
		if ( intact || journalChangeLogged ) return;
		journalChangeLogged = true;
		Log.Error( "A saved transfer or profile record or folder changed on disk during this session. Payments and postings are refused until the server restarts and validates the journal." );
	}
}
