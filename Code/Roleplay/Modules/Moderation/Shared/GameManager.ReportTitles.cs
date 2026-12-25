using System;

/// <summary>Reason, reported player and age for the reporter's own rows on the Reports page.</summary>
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Request token, then one "id, seconds old, reason, player name" line per open row, tab separated.</summary>
	internal static event Action<Guid, string> OwnReportTitlesReply;
	private Guid reportTitlesRequest;
	private Connection reportTitlesReader;

	internal static bool ReadOwnReportTitles( string ids, Guid request )
	{
		var manager = Current;
		if ( manager is null || request == Guid.Empty || Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return false;
		manager.reportTitlesReader = local;
		manager.reportTitlesRequest = request;
		manager.RequestOwnReportTitles( request, ids );
		return true;
	}
#endif

	[Rpc.Host]
	private void RequestOwnReportTitles( Guid request, string ids )
	{
#if SERVER
		ShowOwnReportTitles( Rpc.Caller, request, ids );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnReportTitles( Guid recipient, Guid request, string rows )
	{
#if !SERVER
		if ( request == Guid.Empty || request != reportTitlesRequest || !HasLocalRecipient( recipient )
			|| !ReferenceEquals( reportTitlesReader, Connection.Local ) ) return;
		reportTitlesReader = null;
		reportTitlesRequest = Guid.Empty;
		OwnReportTitlesReply?.Invoke( request, rows );
#endif
	}
}
