namespace DarkRPNext;

/// <summary>
/// Signal wiring status for the wiring UI (U3-23). The client asks with <see cref="RequestStatus"/> when the C card or the
/// Wiring entry opens and after a link or unlink; the host replies with whether wiring is allowed (Building on and
/// MaxWireLinks above zero), the operator's limit and the caller's live links. Advice only: the host decides every link.
/// </summary>
public static partial class DrnWiring
{
	/// <summary>Client: wiring is allowed on this server. False until the first reply.</summary>
	public static bool Allowed { get; private set; }

	/// <summary>Client: links a player may have at once (MaxWireLinks).</summary>
	public static int Limit { get; private set; }

	/// <summary>Client: the local player's live links.</summary>
	public static int Used { get; private set; }

	/// <summary>Client: raised after each status reply.</summary>
	public static event Action StatusChanged;

	[Rpc.Host]
	public static void RequestStatus()
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( !Networking.IsHost || caller is null ) return;
		var (allowed, limit, used) = StatusFor( caller );
		using ( Rpc.FilterInclude( caller ) ) RpcStatus( allowed, limit, used );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void RpcStatus( bool allowed, int limit, int used )
	{
		Allowed = allowed;
		Limit = Math.Max( 0, limit );
		Used = Math.Max( 0, used );
		try { StatusChanged?.Invoke(); } catch ( Exception ex ) { Log.Warning( $"DrnWiring.StatusChanged: {ex.Message}" ); }
	}
}
