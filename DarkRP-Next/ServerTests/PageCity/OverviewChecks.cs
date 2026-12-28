// U4-17: City Overview (summary, laws, elections, ballot button, standing) and Notices (local notices, board,
// bulletin, event registration). The real page files, driven as their buttons and Tick drive them.
namespace DarkRPNext.Client;

public partial class DrnCityPage
{
	private static DrnCityPage Fresh( long account = 100 )
	{
		GameTask.Pump();
		RealTime.NowDouble += 100;
		Networking.IsActive = true;
		GameManager.Current = new();
		Connection.All.Clear();
		Connection.Local = new() { SteamId = new( account ), DisplayName = "Me" };
		Connection.All.Add( Connection.Local );
		livePage = null;
		pendingTab = null;
		Sent.All.Clear();
		return new DrnCityPage();
	}

	private static CitySummary Summary( CityElectionPhase phase, int seconds = 300, string poll = "", int pollSeconds = 0,
		Guid window = default, bool voting = true, bool law = true, string representative = "", int laws = 0 ) =>
		new( voting, law, representative, phase, seconds, poll, pollSeconds, laws, window );

	private void Deliver( CitySummary reply )
	{
		if ( summaryToken == Guid.Empty ) Reload();
		ReceiveSummary( summaryToken, reply );
	}

	private void Step( double seconds ) { RealTime.NowDouble += seconds; Tick(); }

	internal static void CheckOverview( Action<bool, string> check )
	{
		var page = Fresh();
		check( page.PageState() == DrnPage.Status.Loading, "Overview starts loading" );
		page.ReceiveSummary( Guid.NewGuid(), Summary( CityElectionPhase.Term ) );
		check( page.PageState() == DrnPage.Status.Loading, "a reply for another request is ignored" );
		page.Step( 7 );
		check( page.PageState() == DrnPage.Status.Error && page.StateDetail() == "The server didn't answer.", "no reply in 6 s shows the error" );
		page.RetryTab();
		check( page.PageState() == DrnPage.Status.Loading, "Retry asks again" );

		page.Deliver( Summary( CityElectionPhase.None, 0 ) );
		check( page.PageState() == DrnPage.Status.Ready && page.PhaseValue() == "No election" && page.RepresentativeValue() == "Vacant"
			&& page.ElectionDetail() == "None scheduled" && page.PollTitle() == "No open poll", "no election, no poll" );
		check( !page.NominationsOpen && !page.ElectionBallotOpen && !page.PollOpen, "no Stand or Vote button with nothing running" );

		page.Deliver( Summary( CityElectionPhase.Voting, 120 ) );
		check( page.ElectionBallotOpen && !page.PollOpen, "a Mayor ballot shows the Election row's Vote button, not a poll" );
		check( page.ElectionDetail() == "Voting closes in 2 min" && page.PhaseLabel() == "2 min left", "voting counts down" );
		page.Step( 121 );
		check( !page.ElectionBallotOpen, "the Vote button goes when voting time runs out" );
		page.Deliver( Summary( CityElectionPhase.Voting, 120, voting: false ) );
		check( !page.ElectionBallotOpen && page.RepresentativeValue() == "None", "voting off shows no ballot button" );
		page.Deliver( Summary( CityElectionPhase.Term, representative: "Sam" ) );
		check( !page.ElectionBallotOpen && page.RepresentativeValue() == "Sam" && page.PhaseValue() == "In office", "a term names the representative" );
		page.Deliver( Summary( CityElectionPhase.Term ) );
		check( page.RepresentativeValue() == "Offline", "an absent representative reads Offline" );

		page.Deliver( Summary( CityElectionPhase.None, 0, "Build a park?", 90 ) );
		check( page.PollOpen && page.PollTitle() == "Build a park?" && page.PollDetail() == "Closes in 1 min 30 s", "an open poll has its question and time" );
		Sent.All.Clear();
		page.OpenBallot();
		check( Sent.Count( "menu-toggle" ) == 1 && Sent.Count( "ballot" ) == 0, "Vote closes the menu first" );
		GameTask.Pump();
		check( Sent.Count( "ballot" ) == 1, "then asks the host for the ballot" );
		Networking.IsActive = false;
		page.OpenBallot();
		GameTask.Pump();
		check( Sent.Count( "ballot" ) == 1 && DrnNotify.Shown[^1].Key == $"city-{Civic}" && DrnNotify.Shown[^1].Title.StartsWith( "Not sent." ), "offline Vote sends nothing and says so" );

		// A phase that just ended is read again once, quietly.
		page = Fresh();
		page.Deliver( Summary( CityElectionPhase.Nominations, 3, window: Guid.NewGuid() ) );
		var before = page.summaryToken;
		page.Step( 4 );
		var asked = page.summaryToken;
		page.Step( 2 );
		check( before == Guid.Empty && asked != Guid.Empty && page.summaryToken == asked && page.state == LoadState.Ready,
			"an ended countdown re-reads once and keeps the page" );

		// Standing.
		var window = Guid.NewGuid();
		page = Fresh();
		page.Deliver( Summary( CityElectionPhase.Nominations, window: window ) );
		check( page.NominationsOpen && !page.ElectionBallotOpen, "nominations show Stand, not Vote" );
		var viewer = page.summaryViewer;
		page.ReviewStand( viewer, Guid.NewGuid() );
		check( page.standReview == null, "Stand for a replaced nomination window does nothing" );
		page.ReviewStand( viewer, window );
		var shown = page.standReview;
		check( shown != null && Sent.Count( "stand" ) == 0, "Stand asks to confirm first" );
		page.FinishStand( shown, false );
		check( Sent.Count( "stand" ) == 0 && page.standReview == null, "Cancel stands for nothing" );
		page.FinishStand( shown, true );
		check( Sent.Count( "stand" ) == 0, "a cancelled confirmation cannot be replayed" );
		page.ReviewStand( viewer, window );
		page.FinishStand( page.standReview, true );
		check( Sent.Count( "stand" ) == 1 && (Guid)Sent.Last( "stand" )[0] == window && DrnNotify.Shown[^1].Key == $"city-{Civic}" && DrnNotify.Shown[^1].Title.StartsWith( "Sent." ),
			"Confirm stands once, in the reviewed window" );
		page.ReviewStand( viewer, window );
		shown = page.standReview;
		page.Deliver( Summary( CityElectionPhase.Nominations, window: Guid.NewGuid() ) );
		page.FinishStand( shown, true );
		check( Sent.Count( "stand" ) == 1, "a new reply retires the old confirmation" );
		var current = page.summary.NominationId;
		page.ReviewStand( page.summaryViewer, current );
		Connection.Local = new() { SteamId = new( 200 ), DisplayName = "Other" };
		page.Tick();
		check( page.standReview == null && Sent.Count( "stand" ) == 1, "a new player on this screen loses the confirmation" );

		// Laws: paged, deduplicated, and the failure state.
		page = Fresh();
		page.Deliver( Summary( CityElectionPhase.None, 0, laws: 3 ) );
		check( page.LawCountValue() == "3" && page.LawsStateTitle() == "Loading laws…", "laws load after the summary" );
		GameTask.Pump();
		var first = (Guid)Sent.Last( "laws" )[1];
		page.ReceiveLaws( Guid.NewGuid(), 1, false, "1\ta\tStale" );
		check( page.lawRows.Count == 0, "laws for another request are ignored" );
		page.ReceiveLaws( first, 1, true, "1\tlaw.a\tNo noise\nbroken\n2\tlaw.b\t " );
		GameTask.Pump();
		check( page.lawPage == 2 && page.lawRows.Count == 1, "bad rows are skipped and the next page is read" );
		page.ReceiveLaws( (Guid)Sent.Last( "laws" )[1], 2, false, "1\tlaw.a\tNo noise\n3\tlaw.c\tDrive slowly" );
		check( page.laws == LawState.Ready && page.lawRows.Select( x => x.Text ).SequenceEqual( new[] { "No noise", "Drive slowly" } ), "both pages, no repeats" );
		page = Fresh();
		page.Deliver( Summary( CityElectionPhase.None, 0 ) );
		GameTask.Pump();
		page.Step( 7 );
		check( page.LawsStateTitle() == "Laws didn't load" && page.LawsStateDetail() == "The server didn't answer.", "no law reply shows the failure" );
		page = Fresh();
		page.Deliver( Summary( CityElectionPhase.None, 0, law: false ) );
		GameTask.Pump();
		check( page.LawCountValue() == "Off" && page.laws == LawState.Ready && Sent.Count( "laws" ) == 0, "laws off asks for none" );
	}

	internal static void CheckNotices( Action<bool, string> check )
	{
		NoticeboardCatalog.Error = null;
		NoticeboardCatalog.Mounted =
		[
			new( 1, "harbor.market", "Read", "Harbour market", "Saturday" ),
			new( 1, "yard.swap", "Read", "Book swap", "Sunday" ),
		];
		var page = Fresh();
		page.SelectTab( NoticesTab );
		check( page.PageState() == DrnPage.Status.Ready && page.shownNotices.Count == 2 && page.ShowNoticeSearch, "Notices lists mounted notices without the host" );
		page.FilterNotices( " MARKET " );
		check( page.shownNotices.Single().Id == "harbor.market", "search matches titles without case" );
		page.FilterNotices( "yard." );
		check( page.shownNotices.Single().Id == "yard.swap", "search matches ids" );
		page.ChooseNotice( "yard.swap" );
		check( page.ChosenNotice()?.Heading == "Book swap", "a notice opens" );
		page.ChooseNotice( "yard.swap" );
		check( page.ChosenNotice() == null, "and closes on a second press" );
		page.FilterNotices( "zzz" );
		check( page.NoticesStateTitle() == "Nothing matches", "a search with no match says so" );
		NoticeboardCatalog.Error = "Duplicate id.";
		page.RetryNotices();
		check( page.NoticesStateTitle() == "Local notices are broken" && page.NoticesCanRetry, "an invalid pack is reported with Retry" );
		NoticeboardCatalog.Error = "Noticeboard discovery failed.";
		page.RetryNotices();
		check( page.NoticesStateTitle() == "Local notices didn't load", "a failed read is reported" );
		NoticeboardCatalog.Error = null;
		NoticeboardCatalog.Mounted = [];
		page.RetryNotices();
		check( page.NoticesStateTitle() == "No local notices" && !page.ShowNoticeSearch, "no packs says so" );

		// Event registration and boards: host requests only.
		Sent.All.Clear();
		foreach ( var ask in Enum.GetValues<EventAsk>() ) if ( ask != EventAsk.Withdraw ) page.Ask( ask );
		check( new[] { "venue", "attendance", "join", "waitlist", "leave", "volunteer-status" }.All( x => Sent.Count( x ) == 1 ), "each event button sends its own request" );
		page.ReadBulletin();
		page.ReadEvent();
		page.ReadNearbyBoard();
		check( Sent.Count( "bulletin" ) == 1 && Sent.Count( "event" ) == 1 && Sent.Count( "board" ) == 1
			&& DrnNotify.Shown[^1].Key == $"city-{BoardCard}" && DrnNotify.Shown[^1].Title.StartsWith( "Sent." ), "bulletin, event and nearby board are asked for" );
		var viewer = Viewer();
		page.ReviewVolunteer( viewer );
		check( page.confirmVolunteer && Sent.Count( "rp" ) == 0, "volunteering asks to confirm" );
		var shown = page.volunteerViewer;
		page.FinishVolunteer( shown, false );
		page.FinishVolunteer( shown, true );
		check( Sent.Count( "rp" ) == 0, "Cancel enters nothing and cannot be replayed" );
		page.ReviewVolunteer( Viewer() );
		page.FinishVolunteer( page.volunteerViewer, true );
		check( Sent.Count( "rp" ) == 1 && (string)Sent.Last( "rp" )[0] == "volunteer", "Confirm enters once" );
		page.WithdrawVolunteer();
		check( (string)Sent.Last( "rp" )[0] == "unvolunteer", "withdraw leaves the draw" );
		page.ReviewVolunteer( Viewer() );
		shown = page.volunteerViewer;
		page.SelectTab( Overview );
		page.FinishVolunteer( shown, true );
		check( Sent.Count( "rp" ) == 2, "leaving the tab drops the pending confirmation" );
		page.SelectTab( NoticesTab );
		Networking.IsActive = false;
		page.Ask( EventAsk.Join );
		page.WithdrawVolunteer();
		check( Sent.Count( "rp" ) == 2 && DrnNotify.Shown[^1].Key == $"city-{EventCard}" && DrnNotify.Shown[^1].Title.StartsWith( "Not sent." ), "offline sends no command and says so" );
	}
}
