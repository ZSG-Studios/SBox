public sealed partial class GameManager
{
	[ConCmd( "rp_job_rejoin", Help = "Check your remaining return delay for one exact job ID." )]
	public static void JobRejoinCommand( string jobId ) => ReadMyJobRejoin( jobId, false );

	public static void ReadMyJobRejoin( string jobId, bool french )
	{
		if ( jobId is { Length: >= 3 and <= 65 } ) Current?.RequestMyJobRejoin( jobId, french );
	}

	[Rpc.Host]
	private void RequestMyJobRejoin( string jobId, bool french )
	{
#if SERVER
		if ( DarkRPNext.AddonMetadata.ValidId( jobId ) )
			ShowMyJobRejoins( Rpc.Caller, 1, french, jobId );
#endif
	}

	[ConCmd( "rp_job_rejoins", Help = "Check your job return delays by page, starting at 1." )]
	public static void JobRejoinsCommand( int page = 1 ) => ReadMyJobRejoins( page, false );

	public static void ReadMyJobRejoins( bool french ) => ReadMyJobRejoins( 1, french );

	public static void ReadMyJobRejoins( int page, bool french )
	{
		if ( page is >= 1 and <= 9999 ) Current?.RequestMyJobRejoins( page, french );
	}

	[Rpc.Host]
	private void RequestMyJobRejoins( int page, bool french )
	{
#if SERVER
		ShowMyJobRejoins( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Request the current job change cooldown without applying or reserving a seat.</summary>
	[ConCmd( "rp_job_wait", Help = "Check your remaining job change cooldown. Returning to Citizen is exempt." )]
	public static void ReadJobWait() => Current?.RequestJobWait();

	[Rpc.Host]
	private void RequestJobWait()
	{
#if SERVER
		ShowJobWait( Rpc.Caller );
#endif
	}
}
