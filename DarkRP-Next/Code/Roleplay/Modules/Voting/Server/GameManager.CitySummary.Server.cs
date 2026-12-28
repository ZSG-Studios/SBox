#if SERVER
using System;
using DarkRPNext;
using System.Linq;

public sealed partial class GameManager
{
	// Read-only snapshot of election, poll and law state for one caller. Advances nothing.
	private void SendCitySummary( Connection caller, Guid token )
	{
		if ( token == Guid.Empty || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !ProfileReady( caller ) || !caller.IsActive || !Connection.All.Contains( caller )
			|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;
		var session = sessions[caller.Id];
		var time = Time.NowDouble;
		if ( !double.IsFinite( time ) || time < session.NextRequest ) return;
		session.NextRequest = time + 0.25;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || !RpConfig.EnsureLoaded() ) return;

		var settings = RpConfig.Current;
		var characters = settings.Enabled( "Characters" );
		var voting = characters && settings.Enabled( "Voting" );
		var law = characters && settings.Enabled( "Law" );
		int Seconds( double deadline ) => (int)Math.Clamp( Math.Ceiling( deadline - now ), 0, int.MaxValue );

		var representative = "";
		var phase = CityElectionPhase.None;
		var phaseSeconds = 0;
		var window = Guid.Empty;
		var question = "";
		var pollSeconds = 0;
		if ( voting )
		{
			if ( electionReserved && poll is { } ballot )
			{
				if ( ballot.IsOpenAt( now ) ) { phase = CityElectionPhase.Voting; phaseSeconds = Seconds( ballot.ClosesAt ); }
			}
			else if ( electionReserved && Seconds( nominationsEnd ) > 0 )
			{
				phase = CityElectionPhase.Nominations;
				phaseSeconds = Seconds( nominationsEnd );
				window = nominationId;
			}
			if ( phase == CityElectionPhase.None && officeHolder != 0 && Seconds( termEnd ) > 0 )
			{
				phase = CityElectionPhase.Term;
				phaseSeconds = Seconds( termEnd );
			}
			if ( officeHolder != 0 )
				representative = Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == officeHolder )?.DisplayName ?? "";
			if ( !electionReserved && poll is { } open && proposal is not null && open.IsOpenAt( now ) )
			{
				question = proposal.Question ?? "";
				pollSeconds = Seconds( open.ClosesAt );
			}
		}
		var laws = law ? activeLaws.Count : 0;

		if ( !ProfileReady( caller ) || !ReferenceEquals( sessions[caller.Id], session ) || !Connection.All.Contains( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !ReferenceEquals( settings, RpConfig.Current ) || !ProfileReady( caller ) ||
				!ReferenceEquals( sessions[caller.Id], session ) ) return;
			if ( phase == CityElectionPhase.Nominations && (!electionReserved || poll is not null ||
				window != nominationId || !(RealTime.NowDouble < nominationsEnd)) ) return;
			ReceiveCitySummary( caller.Id, token, voting, law, ListingField( representative, 64 ), (int)phase, phaseSeconds,
				ListingField( question, 256 ), pollSeconds, laws, window );
		}
	}
}
#endif
