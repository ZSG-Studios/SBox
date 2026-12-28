using System;

// Structured job listing for the M-menu Jobs page. Read-only: applying still goes through
// RequestJob / rp_job, which the host checks as before. Host answer: GameManager.JobListing.Server.cs.
public sealed partial class GameManager
{
	/// <summary>Rows per job listing page.</summary>
	internal const int JobListingPageSize = 8;

#if !SERVER
	private Guid jobListingRequest;
	private int jobListingPage;

	/// <summary>
	/// Token, page, whether a next page exists, and LF-separated rows of
	/// <c>id TAB name TAB occupied TAB seats TAB gross salary TAB description</c>. Seats 0 means unlimited.
	/// Built-in jobs (<c>drn.citizen</c>, then <c>drn.courier</c> when enabled) come first on page 1.
	/// An empty payload means no rows or no answer (jobs disabled, page past the end).
	/// </summary>
	internal static event Action<Guid, int, bool, string> JobListingReply;
#endif

	/// <summary>Ask for one page of jobs with a fresh nonempty token. Nothing is applied for.</summary>
	internal static void ReadJobListing( int page, Guid token )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || page is < 1 or > 999 || token == Guid.Empty || token == manager.jobListingRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.jobListingRequest = token;
		manager.jobListingPage = page;
		manager.FetchJobListing( page, token );
#endif
	}

	[Rpc.Host]
	private void FetchJobListing( int page, Guid token )
	{
#if SERVER
		SendJobListing( Rpc.Caller, page, token );
#else
		DevJobListingRequest( page, token );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveJobListing( Guid recipient, Guid token, int page, bool hasNext, string payload )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || token == Guid.Empty || token != jobListingRequest || page != jobListingPage ) return;
		jobListingPage = 0;
		JobListingReply?.Invoke( token, page, hasNext, payload is { Length: <= 4096 } ? payload : "" );
#endif
	}

	/// <summary>Replace tabs and line breaks so one value can never split a listing row.</summary>
	internal static string ListingField( string value, int max )
	{
		if ( string.IsNullOrEmpty( value ) ) return "";
		var clean = value.Replace( '\t', ' ' ).Replace( '\r', ' ' ).Replace( '\n', ' ' ).Trim();
		return clean.Length <= max ? clean : clean[..max];
	}

#if !SERVER
	partial void DevJobListingRequest( int page, Guid token );
#endif
}
