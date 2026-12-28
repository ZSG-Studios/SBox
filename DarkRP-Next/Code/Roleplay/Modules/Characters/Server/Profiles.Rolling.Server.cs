namespace DarkRPNext;

internal sealed partial class Profiles
{
	/// <summary>One rolling verifier step on the journal (D-78). False when a verified row changed on disk.</summary>
	internal bool VerifyJournalRolling( int budget ) =>
		exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal || journal.VerifyRolling( budget );

	/// <summary>One folder-listing check on the journal (D-78 step 4). False when a folder changed from outside.</summary>
	internal bool VerifyJournalListing() =>
		exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal || journal.VerifyListing();
}
