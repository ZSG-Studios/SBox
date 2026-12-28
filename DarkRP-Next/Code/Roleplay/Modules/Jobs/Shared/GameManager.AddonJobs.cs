public sealed partial class GameManager
{
	/// <summary>Request a page of optional jobs or apply using an exact namespaced ID.</summary>
	[ConCmd( "rp_job", Help = "Use rp_job to list approved jobs, rp_job 2 for page two, or rp_job pack.job to apply." )]
	public static void RequestJob( string id = "" ) => Current?.RequestAddonJob( id );

	/// <summary>Browse optional jobs, including full roles. This cannot submit an application.</summary>
	internal static void BrowseJobsLocalized( int page, bool french ) => Current?.RequestLocalizedJobPage( page, french );

	[Rpc.Host]
	private void RequestLocalizedJobPage( int page, bool french )
	{
#if SERVER
		ShowAddonJobPage( Rpc.Caller, page, french );
#else
		DevJobRequestHook( page.ToString( System.Globalization.CultureInfo.InvariantCulture ), false );
#endif
	}

	[Rpc.Host]
	private void RequestAddonJob( string id )
	{
#if SERVER
		HandleAddonJob( Rpc.Caller, id );
#else
		DevJobRequestHook( id, false );
#endif
	}

	/// <summary>Apply for one exact optional job with private feedback in the requested language.</summary>
	public static void ApplyJobLocalized( string id, bool french ) => Current?.RequestLocalizedJobApplication( id, french );

	[Rpc.Host]
	private void RequestLocalizedJobApplication( string id, bool french )
	{
#if SERVER
		using var screen = ScreenReplies();
		HandleAddonJob( Rpc.Caller, id, applicationOnly: true, french: french );
#else
		DevJobRequestHook( id, true );
#endif
	}

	/// <summary>Options and start take an exact addon ID. Status and stop address this session's watch.</summary>
	public static void RequestJobWatch( string action, string id, bool french ) =>
		Current?.RequestLocalizedJobWatch( action, id, french );

	[Rpc.Host]
	private void RequestLocalizedJobWatch( string action, string id, bool french )
	{
#if SERVER
		HandleJobWatch( Rpc.Caller, action, id, french );
#endif
	}

	/// <summary>Watch a full optional job for 1–3600 seconds, subject to the host's configured maximum.</summary>
	public static void RequestTimedJobWatch( string id, int seconds, bool french ) =>
		Current?.RequestLocalizedTimedWatch( id, seconds, french );

	[Rpc.Host]
	private void RequestLocalizedTimedWatch( string id, int seconds, bool french )
	{
#if SERVER
		HandleLocalizedWatch( Rpc.Caller, "start", id, french, seconds );
#endif
	}

#if !SERVER
	// Editor dev session hook (GameManager.DevSession*.cs). Removed by the compiler where no implementation is built.
	partial void DevJobRequestHook( string id, bool applicationOnly );
#endif
}
