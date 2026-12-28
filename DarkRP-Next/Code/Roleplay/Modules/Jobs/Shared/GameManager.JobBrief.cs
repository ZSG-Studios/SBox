public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Compare by reference to discard a local preview from an earlier job visit.</summary>
	internal static object LocalJobRevision { get; private set; } = new();
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveJobRevision( Guid recipient )
	{
#if !SERVER
		if ( recipient != Guid.Empty && HasLocalRecipient( recipient ) ) LocalJobRevision = new object();
#endif
	}

#if !SERVER
	private Connection jobChoicesOwner;
	private Guid jobChoicesRequest;
	private int jobChoicesPage;

	/// <summary>Request, page and up to three LF-separated rows of exact ID, TAB, literal label. Empty clears the page.</summary>
	public static event Action<Guid, int, string> JobChoicesReply;
#endif

	/// <summary>Request a private approved addon page using a fresh nonempty nonce. No job is selected.</summary>
	public static void ReadJobChoices( int page, Guid request, bool french ) =>
		BeginJobChoices( page, request, french, openOnly: false );

	/// <summary>Read a page of approved jobs with space. A free seat does not reserve or guarantee admission.</summary>
	public static void ReadOpenJobChoices( int page, Guid request, bool french ) =>
		BeginJobChoices( page, request, french, openOnly: true );

	private static void BeginJobChoices( int page, Guid request, bool french, bool openOnly )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || page is < 1 or > 9999 || request == Guid.Empty || request == manager.jobChoicesRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.jobChoicesOwner = local;
		manager.jobChoicesRequest = request;
		manager.jobChoicesPage = page;
		if ( openOnly ) manager.FetchOpenJobChoices( page, request, french );
		else manager.FetchJobChoices( page, request, french );
#endif
	}

	[Rpc.Host]
	private void FetchOpenJobChoices( int page, Guid request, bool french )
	{
#if SERVER
		SendJobChoices( Rpc.Caller, page, request, french, openOnly: true );
#endif
	}

	[Rpc.Host]
	private void FetchJobChoices( int page, Guid request, bool french )
	{
#if SERVER
		SendJobChoices( Rpc.Caller, page, request, french );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveJobChoices( Guid recipient, Guid request, int page, string payload )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( jobChoicesOwner, Connection.Local )
			|| request == Guid.Empty || request != jobChoicesRequest || page != jobChoicesPage ) return;
		jobChoicesOwner = null;
		jobChoicesPage = 0;
		// Three 65-character IDs, tabs and 48-character names plus two line breaks.
		JobChoicesReply?.Invoke( request, page, payload is { Length: <= 344 } ? payload : "" );
#endif
	}

	/// <summary>Read public information about one approved job without applying.</summary>
	[ConCmd( "rp_job_info", Help = "Read an optional job description and seat count by exact job ID." )]
	public static void ReadJobBrief( string id ) => ReadLocalizedJobBrief( id, false );

	/// <summary>Request the current approved brief in French or English, with English fallback.</summary>
	public static void ReadLocalizedJobBrief( string id, bool french ) => Current?.RequestJobBrief( id, french );

	[Rpc.Host]
	private void RequestJobBrief( string id, bool french )
	{
#if SERVER
		ShowJobBrief( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	private Connection tintLookupOwner;
	private Guid tintLookupRequest;
	private string tintLookupJob;

	/// <summary>Latest local request, exact job ID and approved preset. Zero means unavailable.</summary>
	public static event Action<Guid, string, int> SuggestedTintReply;
#endif

	/// <summary>Request a private uniform suggestion with a fresh nonce. No preview or change is applied.</summary>
	public static void ReadSuggestedTint( string id, Guid request, bool french )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.tintLookupRequest
			|| id is not { Length: >= 3 and <= 65 } || Connection.Local is not { } local
			|| !manager.HasLocalRecipient( local.Id ) ) return;
		var parts = id.Split( '.' );
		if ( parts.Length != 2 ) return;
		foreach ( var part in parts )
		{
			if ( part.Length is < 1 or > 32 || part[0] is < 'a' or > 'z' ) return;
			foreach ( var c in part )
				if ( c is not ( >= 'a' and <= 'z' or >= '0' and <= '9' or '_' ) ) return;
		}
		manager.tintLookupOwner = local;
		manager.tintLookupRequest = request;
		manager.tintLookupJob = id;
		manager.RequestSuggestedTint( id, request, french );
#endif
	}

	[Rpc.Host]
	private void RequestSuggestedTint( string id, Guid request, bool french )
	{
#if SERVER
		if ( request != Guid.Empty && DarkRPNext.NamespacedId.IsValid( id ) )
			ReadJobBriefCore( Rpc.Caller, id, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveSuggestedTint( Guid recipient, Guid request, string id, int preset )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( tintLookupOwner, Connection.Local )
			|| request == Guid.Empty || request != tintLookupRequest || id != tintLookupJob
			|| preset is not (0 or 1 or 2 or 3 or 5 or 6 or 7 or 8 or 9 or 10 or 12 or 13 or 14) ) return;
		tintLookupOwner = null;
		tintLookupJob = null;
		SuggestedTintReply?.Invoke( request, id, preset );
#endif
	}
}
