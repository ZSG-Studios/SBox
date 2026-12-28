public sealed partial class GameManager
{
	/// <summary>Request a snapshot of approved optional jobs with free seats.</summary>
	[ConCmd( "rp_open_jobs", Help = "Browse optional jobs with free seats by page. Use rp_job with an exact ID to apply." )]
	public static void BrowseOpenJobs( int page = 1 ) => Current?.RequestOpenJobs( page );

	internal static void BrowseOpenJobsLocalized( int page, bool french ) => Current?.RequestLocalizedOpenJobs( page, french );

	[Rpc.Host]
	private void RequestLocalizedOpenJobs( int page, bool french )
	{
#if SERVER
		ShowOpenJobs( Rpc.Caller, page, french );
#endif
	}

	[Rpc.Host]
	private void RequestOpenJobs( int page )
	{
#if SERVER
		ShowOpenJobs( Rpc.Caller, page );
#endif
	}
}
