public sealed partial class GameManager
{
	/// <summary>Request a private view of the current advisory ballot.</summary>
	[ConCmd( "rp_ballot", Help = "Open the current poll. Close other menus first." )]
	public static void OpenBallot() => Current?.RequestBallotView();

	[Rpc.Host]
	private void RequestBallotView()
	{
#if SERVER
		using var screen = ScreenReplies();
		SendBallotView( Rpc.Caller );
#else
		DevBallotViewRequest();
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBallotView( Guid recipient, Guid id, string question, string labels, double remaining )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient )
			|| remaining is not (> 0 and <= 600) || string.IsNullOrEmpty( labels ) ) return;
		var rows = labels.Split( '\n' );
		if ( rows.Length is < 2 or > 6 ) return;
		var choices = rows.Select( (label, i) => new DarkRPNext.Client.CivicChoice( (i + 1).ToString(), label ) ).ToArray();
		if ( !DarkRPNext.Client.CivicBallotView.TryCreate( id, question, choices, RealTime.NowDouble + remaining, out var view ) )
			return;
		void Submit( Guid ballot, string key )
		{
			if ( !HasLocalRecipient( recipient ) || ballot != id ) return;
			if ( int.TryParse( key, out var number ) && number >= 1 && number <= rows.Length )
				RequestBallotChoice( id.ToString( "N" ), number );
		}
		if ( DarkRPNext.Client.CivicBallotPanel.TryOpen( view, Submit ) is null && HasLocalRecipient( recipient ) )
			DarkRPNext.Client.DrnNotify.Show( DarkRPNext.Client.DrnNotifyKind.Warning, "Close the other menus, then open the ballot again.", key: "ballot" );
#endif
	}

#if !SERVER
	partial void DevBallotViewRequest();
#endif
}
