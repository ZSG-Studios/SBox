public sealed partial class GameManager
{
	private void SendBallotView( Connection caller )
	{
		if ( !ProfileReady( caller ) || !Connection.All.Contains( caller ) ) return;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var session = sessions[recipient];
		var scene = Scene;
		if ( !VotingEnabled() ) return;
		var settings = DarkRPNext.RpConfig.Current;
		bool CurrentViewer() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& Scene == scene && OwnsActiveScene() && ReferenceEquals( settings, DarkRPNext.RpConfig.Current )
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Voting" )
			&& caller.IsActive && caller.Id == recipient && caller.SteamId.Value == account
			&& ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller )
			&& ProfileReady( caller ) && ReferenceEquals( sessions[recipient], session );
		if ( !CurrentViewer() ) return;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextBallotView ) return;
		session.NextBallotView = now + 0.5;
		AdvancePoll();
		if ( !CurrentViewer() ) return;
		var ballot = poll;
		var text = proposal;
		if ( ballot is null )
		{
			ReplyIfCurrent( caller, "No active poll.", () => CurrentViewer() && poll is null && proposal is null );
			return;
		}
		if ( ballot.Closed || text is null ) return;

		// The validated labels cannot contain line breaks. Send no account list or live tally.
		var labels = text.Labels.ToArray();
		using ( Rpc.FilterInclude( caller ) )
		{
			var deliveredAt = RealTime.NowDouble;
			var remaining = ballot.ClosesAt - deliveredAt;
			if ( !CurrentViewer() || !ReferenceEquals( poll, ballot ) || ballot.Closed || !ReferenceEquals( proposal, text )
				|| !text.Labels.SequenceEqual( labels ) || deliveredAt < now || remaining is not (> 0 and <= 600) ) return;
			ReceiveBallotView( recipient, ballot.Id, text.Question, string.Join( "\n", labels ), remaining );
		}
	}
}
