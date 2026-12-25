namespace DarkRPNext;

// The ready-session guard around the read, the same as IBankLedger.RecentActivity (BankLedger.Profiles.Server.cs).
internal sealed partial class Profiles
{
	/// <summary>The ready session's newest receipt rows; null when it has no ready profile or the journal is busy.</summary>
	internal IReadOnlyList<ProfileJournal.ReceiptActivity> RecentReceipts( Guid session, int count )
	{
		var profile = Get( session );
		if ( profile is null || exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal ) return null;
		try { return journal.RecentReceipts( profile.Account, Math.Clamp( count, 1, 1000 ) ); }
		catch ( InvalidOperationException ) { return null; }
	}
}
