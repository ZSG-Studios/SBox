using DarkRPNext;

// U4-02 job detail: client API and wire (Server APIs). The request carries a job id and a request id only; the host
// works out eligibility for Rpc.Caller (GameManager.JobDetail.Requests.Server.cs) and applies nothing: joining still
// goes through RequestJob / rp job, which runs every check again. The editor dev session answers from
// GameManager.JobDetail.Dev.cs.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Request id, status, and the job (null unless status is Ok).</summary>
	internal static event Action<Guid, DrnJobDetailStatus, DrnJobDetail> JobDetailReply;
#endif

	/// <summary>Ask for one job's detail and this player's eligibility. Answered by <c>JobDetailReply</c>.</summary>
	internal static void RequestJobDetail( string jobId, Guid request )
	{
		if ( request != Guid.Empty && jobId is { Length: > 0 and <= 64 } ) Current?.RequestJobDetailRead( jobId, request );
	}

	[Rpc.Host]
	private void RequestJobDetailRead( string jobId, Guid request )
	{
#if SERVER
		JobDetailOnHost( Rpc.Caller, jobId, request );
#else
		DevJobDetail( Rpc.Caller, jobId, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveJobDetail( Guid recipient, Guid request, byte status, string detail )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnJobDetailStatus ), status ) ) return;
		var state = (DrnJobDetailStatus)status;
		var job = state == DrnJobDetailStatus.Ok ? DrnJobDetailWire.Unpack( detail ) : null;
		if ( state == DrnJobDetailStatus.Ok && job is null ) state = DrnJobDetailStatus.Unavailable;
		JobDetailReply?.Invoke( request, state, job );
#endif
	}

#if !SERVER
	partial void DevJobDetail( Connection caller, string jobId, Guid request );
#endif
}
