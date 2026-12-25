public sealed partial class GameManager
{
	// Titles for the reporter's own open rows: one read-budget token per page of three. Closed rows keep no reason.
	private void ShowOwnReportTitles( Connection actor, Guid request, string ids )
	{
		if ( request == Guid.Empty || ids is not { Length: > 0 and <= 200 } || Current != this
			|| actor is not { IsActive: true } || !ProfileReady( actor ) ) return;
		var admission = sessions[actor.Id];
		var account = actor.SteamId.Value;
		if ( !BeginReportLookup( actor ) || !CurrentReportAuthor( actor, admission, account ) ) return;
		if ( !reportPolicyAttempted ) LoadReportPolicy();
		if ( !reports.ShowMyReports ) return;

		var now = RealTime.NowDouble;
		var rows = new List<string>();
		foreach ( var id in ids.Split( ',' ).Take( 3 ) )
		{
			// Only a row this account submitted is ever described.
			if ( reports.FindOwnOpen( account, id ) is not { } report ) continue;
			var target = Connection.All.FirstOrDefault( x => x.SteamId.Value == report.Target );
			rows.Add( $"{id}\t{(long)Math.Max( 0, now - report.SubmittedAt )}\t{OneField( report.Reason )}\t{OneField( target?.DisplayName )}" );
		}

		using ( Rpc.FilterInclude( actor ) )
		{
			if ( Current != this || !CurrentReportAuthor( actor, admission, account ) ) return;
			ReceiveOwnReportTitles( actor.Id, request, string.Join( "\n", rows ) );
		}
	}

	private static string OneField( string text ) => (text ?? "").Replace( '\t', ' ' ).Replace( '\n', ' ' ).Replace( '\r', ' ' );
}
