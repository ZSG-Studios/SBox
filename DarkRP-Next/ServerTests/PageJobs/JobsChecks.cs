namespace DarkRPNext.Client;

public partial class DrnJobsPage : DrnThemedPanel
{
	private const long Me = 7001;

	private static void Later( double seconds ) => RealTime.NowDouble += seconds;

	private static DrnJobsPage opened;

	private static DrnJobsPage Open()
	{
		Later( 100 );
		GameManager.Current = new GameManager();
		Connection.Local = new Connection { SteamId = new SteamId( Me ) };
		PlayerData.Data = new PlayerData();
		GameManager.LocalJobRevision = new object();
		GameManager.LocalHudEconomy = default;
		GameManager.Sent.Clear();
		Api.JobActions.Accepts = true;
		opened?.OnDeleted();
		var page = opened = new DrnJobsPage();
		page.Tick();
		return page;
	}

	private static int Count( string prefix ) => GameManager.Sent.Count( x => x.StartsWith( prefix ) );

	private const string Listing = "drn.citizen\tCitizen\t3\t0\t25\tA resident of the city.\n"
		+ "drn.courier\tCourier\t1\t4\t60\tDelivers parcels.\n"
		+ "pack.baker\tBaker\t2\t2\t40\tBakes bread.";

	private static void Answer( DrnJobsPage page, string payload = Listing )
	{
		Later( 0.31 );
		page.Tick();
		GameManager.Listing( GameManager.ListingToken, GameManager.ListingPage, false, payload );
	}

	internal static void CheckListing( Action<bool, string> check )
	{
		var rows = Parse( Listing + "\nbad\tNo namespace\t1\t1\t1\nx.y\t \t1\t1\t1\nx.y\tShort\t1\nx.y\tMinus\t-1\t1\t1" ).ToList();
		check( rows.Count == 3, "the listing parser drops bad ids, blank names, short rows and negative numbers" );

		var page = Open();
		check( page.PageState == DrnPage.Status.Loading && Count( "listing" ) == 1, "the page opens loading and reads at once" );
		Later( 0.31 );
		page.Tick();
		check( Count( "listing" ) == 1, "no second request while the first is unanswered" );
		check( GameManager.ListingPage == 1, "page 1 is read" );
		var first = GameManager.ListingToken;
		GameManager.Listing( Guid.NewGuid(), 1, false, Listing );
		check( page.jobs.Count == 0, "a reply for another request is ignored" );
		GameManager.Listing( first, 1, true, "drn.citizen\tCitizen\t3\t0\t25\tA resident of the city." );
		Later( 0.31 );
		page.Tick();
		check( GameManager.ListingPage == 2 && GameManager.ListingToken != first, "a further page is read with a new token" );
		GameManager.Listing( GameManager.ListingToken, 2, false, Listing );
		check( page.jobs.Count == 3 && page.PageState == DrnPage.Status.Ready, "both pages fill the list without duplicates" );

		var baker = page.jobs.Single( j => j.Id == "pack.baker" );
		var courier = page.jobs.Single( j => j.Id == "drn.courier" );
		var citizen = page.jobs.Single( j => j.Id == "drn.citizen" );
		check( Facts( courier ) == "$60 salary · 1/4 slots", "a card shows salary and slots" );
		check( Facts( citizen ) == "$25 salary · Open to all", "an unlimited job is open to all" );
		check( courier.Description == "Delivers parcels.", "the description is kept for the card" );
		check( baker.Full && !courier.Full && !citizen.Full, "a job with every seat taken is full" );

		PlayerData.Data.PublicJobId = "drn.courier";
		check( page.Visible[0].Id == "drn.courier" && page.Visible[0].Current && page.Visible.Count( j => j.Current ) == 1,
			"the host's current job is marked and listed first" );
		PlayerData.Data.PublicJobId = "drn.citizen";
		page.filter = "  bAk ";
		check( page.Visible.Count == 1 && page.Visible[0].Id == "pack.baker", "search trims and ignores case" );
		page.filter = "pilot";
		check( page.Visible.Count == 0, "a search with no match shows nothing" );
		page.filter = "";

		GameManager.LocalHudEconomy = (100, 25, 300);
		check( page.CurrentLine == "Salary $25 every 5 min", "the header shows the salary and its interval" );
		GameManager.LocalHudEconomy = default;
		check( page.CurrentLine == "Salary $25 every 5 min", "the header falls back to the listed salary and last interval" );

		GameManager.Sent.Clear();
		page.Apply( baker );
		page.Apply( citizen );
		check( GameManager.Sent.Count == 0, "Apply does nothing for a full job or the current job" );
		page.Apply( courier );
		page.Apply( courier );
		check( GameManager.Sent.SequenceEqual( new[] { "rp courier" } ) && page.applying == "drn.courier", "Apply sends the built-in command once and waits" );
		PlayerData.Data.PublicJobId = "drn.courier";
		page.Tick();
		check( page.applying == null && page.jobs.Count == 0, "the host's job change ends the wait and reloads the list" );
		Answer( page );

		courier = page.jobs.Single( j => j.Id == "drn.courier" );
		citizen = page.jobs.Single( j => j.Id == "drn.citizen" );
		baker = page.jobs.Single( j => j.Id == "pack.baker" ) with { Occupied = 0 };
		GameManager.Sent.Clear();
		page.Apply( citizen );
		check( GameManager.Sent.SequenceEqual( new[] { "rp citizen" } ), "Citizen uses its command" );
		PlayerData.Data.PublicJobId = "drn.citizen";
		page.Tick();
		Answer( page );
		GameManager.Sent.Clear();
		page.Apply( baker );
		check( GameManager.Sent.SequenceEqual( new[] { "optional pack.baker" } ), "an optional job applies through JobActions" );
		Later( 6.1 );
		page.Tick();
		check( page.applying == null && DrnNotify.Shown[^1].Title == "The server didn't take you on.",
			"with no job change within 6 s a notification shows the refusal" );
		Api.JobActions.Accepts = false;
		page.Apply( baker );
		check( page.applying == null && DrnNotify.Shown[^1].Title == "Couldn't send. Try again in a moment.", "a request that can't be sent says so" );

		page = Open();
		Answer( page, "" );
		check( page.PageState == DrnPage.Status.Empty && page.StateTitle == "No jobs on this server", "an empty listing says so" );
		page = Open();
		for ( var i = 0; i < 12; i++ ) { Later( 2.1 ); page.Tick(); }
		check( page.PageState == DrnPage.Status.Error && page.StateTitle == "Jobs didn't load", "an unanswered listing shows the error" );
		page.Reload();
		Answer( page );
		check( page.PageState == DrnPage.Status.Ready, "Retry loads the list" );
		page.OnDeleted();
		check( !GameManager.Listening, "a closed page stops listening" );
		Connection.Local = null;
		check( new DrnJobsPage().StateTitle == "Not connected", "without a connection the page says so" );
	}

	private static DrnJobDetail Info( DrnJobEligibility eligibility, int cooldown = 0, int rejoin = 0, string rule = "", bool required = false,
		int tint = 0, string hue = "", params string[] loadout ) =>
		new( "pack.baker", "Baker", DrnJobCategory.Addon, "Bakes bread.", 1, 2, 40, eligibility, cooldown, 60, rejoin, rule, required, tint, hue, loadout );

	internal static void CheckDetail( Action<bool, string> check )
	{
		var page = Open();
		Answer( page );
		var baker = page.jobs.Single( j => j.Id == "pack.baker" );
		page.ToggleDetail( baker );
		check( page.DetailJob.Id == "pack.baker" && page.detailState == DetailLoad.Loading && GameManager.Sent.Contains( "detail pack.baker" ),
			"Details asks the host about that job" );
		var request = GameManager.DetailRequest;
		GameManager.Detail( Guid.NewGuid(), DrnJobDetailStatus.Ok, Info( DrnJobEligibility.Eligible ) );
		check( page.detail == null, "a detail reply for another request is ignored" );
		GameManager.Detail( request, DrnJobDetailStatus.Busy, null );
		Later( 0.61 );
		page.Tick();
		check( GameManager.DetailRequest != request && page.detailState == DetailLoad.Loading, "a busy answer is asked again" );
		GameManager.Detail( GameManager.DetailRequest, DrnJobDetailStatus.Ok, Info( DrnJobEligibility.Eligible ) with { Id = "pack.other" } );
		check( page.detailState == DetailLoad.Failed, "another job's detail is not shown" );
		page.LoadDetail();
		Later( 6.1 );
		page.Tick();
		check( page.detailState == DetailLoad.Failed, "no answer within 6 s shows the retry state" );
		page.LoadDetail();
		GameManager.Detail( GameManager.DetailRequest, DrnJobDetailStatus.Ok, Info( DrnJobEligibility.Eligible ) );
		check( page.detailState == DetailLoad.Ready && EligibleNow( page.detail ), "Retry shows the job" );

		check( page.EligibilityText( Info( DrnJobEligibility.Eligible ) ) == "You can take this job now.", "eligible text" );
		check( page.EligibilityText( Info( DrnJobEligibility.Current ) ) == "This is your job.", "current text" );
		check( page.EligibilityText( Info( DrnJobEligibility.Full ) ).StartsWith( "Every seat is taken." ), "full text" );
		check( page.EligibilityText( Info( DrnJobEligibility.Cooldown, cooldown: 30 ) ) == "You changed jobs recently. Wait 30 s.", "cooldown text" );
		check( page.EligibilityText( Info( DrnJobEligibility.RejoinWait, rejoin: 45 ) ) == "You left this job recently. You can return in 45 s.", "return delay text" );
		Later( 31 );
		check( page.EligibilityText( Info( DrnJobEligibility.Cooldown, cooldown: 30 ) ).StartsWith( "Your job switch wait is over." ), "the cooldown counts down" );
		check( page.EligibilityText( Info( DrnJobEligibility.Requirement, rule: "pack.licence" ) ) == "You don't meet this job's requirement (pack.licence).", "a requirement names its rule" );
		check( page.EligibilityText( Info( DrnJobEligibility.BusinessDuty ) ).Contains( "go on duty" ), "a city job points to business duty" );
		check( page.EligibilityText( Info( DrnJobEligibility.NotAlive ) ) == "Respawn to take a job.", "dead players are told to respawn" );
		check( page.EligibilityText( Info( DrnJobEligibility.Unavailable ) ) == "This job isn't available right now.", "unavailable text" );
		foreach ( var e in Enum.GetValues<DrnJobEligibility>() )
			check( EligibleNow( Info( e ) ) == (e == DrnJobEligibility.Eligible), "only an eligible job offers Apply: " + e );

		check( CategoryText( DrnJobCategory.Citizen ) == "Default job" && CategoryText( DrnJobCategory.BuiltIn ) == "City job"
			&& CategoryText( DrnJobCategory.City ) == "Public service" && CategoryText( DrnJobCategory.Addon ) == "Server job", "each category has its words" );
		check( SeatsText( Info( DrnJobEligibility.Eligible ) ) == "1 of 2" && SeatsText( Info( DrnJobEligibility.Eligible ) with { Seats = 0 } ) == "1 · no limit", "seats" );
		check( Equipment( Info( DrnJobEligibility.Eligible, loadout: new[] { "weapons/stunbaton/stunbaton.prefab", "weapons/door_ram.prefab" } ) )
			.SequenceEqual( new[] { "Stunbaton", "Door Ram" } ), "equipment paths read as names" );
		check( Equipment( Info( DrnJobEligibility.Eligible ) ).Count == 0, "no equipment is an empty list" );
		check( UniformText( Info( DrnJobEligibility.Eligible ) ) == "None", "no uniform" );
		check( UniformText( Info( DrnJobEligibility.Eligible, tint: 3, hue: "navy_blue", required: true ) ) == "Navy Blue · required while you work", "a required uniform" );
		check( UniformText( Info( DrnJobEligibility.Eligible, tint: 3 ) ) == "Job colours", "a uniform without a hue name" );
		check( CooldownText( Info( DrnJobEligibility.Eligible ) ) == "1 min between job changes"
			&& CooldownText( Info( DrnJobEligibility.Eligible ) with { CooldownTotal = 0 } ) == "None", "job switch wait" );

		page.ToggleDetail( baker );
		check( page.DetailJob == null && page.detailState == DetailLoad.Idle, "pressing Details again closes it" );
		page.OnDeleted();
	}

	private static DrnBusinessOpeningRow Opening( string business, bool joinable ) =>
		new( business, business == "shop.bakery" ? "Bakery" : "Garage", DrnBusinessGroup.Store, "staff", "Staff", 20, 10, 1, joinable, "" );

	private static DrnBusinessApplicationRow Application( string business, long applicant, DrnApplicationState state, long applied ) =>
		new( Guid.NewGuid(), business, business == "shop.bakery" ? "Bakery" : "Garage", applicant, "Me", true, "staff", "Staff", applied, "", state );

	private static void Lists( DrnJobsPage page, params DrnBusinessApplicationRow[] mine )
	{
		GameManager.Openings( GameManager.OpeningsRequest, Opening( "shop.garage", true ), Opening( "shop.bakery", false ) );
		GameManager.Applications( GameManager.ApplicationsRequest, mine );
	}

	internal static void CheckApplications( Action<bool, string> check )
	{
		var page = Open();
		check( page.OpeningBusy, "openings and applications are read when the page opens" );
		Lists( page );
		var bakery = page.VisibleOpenings[0];
		var garage = page.VisibleOpenings[1];
		check( bakery.BusinessName == "Bakery" && !page.OpeningBusy, "openings are sorted by business" );
		check( page.OpeningDetail( bakery ) == "Bakery · 10% cut · $20 wage · 1 seat open", "an opening shows its terms" );
		page.filter = "gar";
		check( page.VisibleOpenings.Count == 1, "search covers openings" );
		page.filter = "";

		GameManager.Sent.Clear();
		page.ChooseOpening( page.openingVersion, bakery, null );
		check( page.noteFor == "shop.bakery/staff" && GameManager.Sent.Count == 0, "Apply first opens the note for review and sends nothing" );
		page.noteText = new string( 'x', 121 );
		page.TakeOpening( page.openingVersion, bakery, true );
		check( page.NoteError != null && GameManager.Sent.Count == 0, "a note over 120 characters can't be sent" );
		page.noteText = "  I bake\nwell ";
		var stale = page.openingVersion - 1;
		page.TakeOpening( stale, bakery, true );
		check( GameManager.Sent.Count == 0, "a button from an older render does nothing" );
		page.TakeOpening( page.openingVersion, bakery, true );
		check( GameManager.Sent.SequenceEqual( new[] { "apply shop.bakery staff [I bakewell]" } ) && page.OpeningBusy, "Send application sends the cleaned note once" );
		GameManager.Result( Guid.NewGuid(), DrnBusinessAction.Apply, DrnBusinessRefusal.None );
		check( page.OpeningBusy, "a result for another request is ignored" );
		GameManager.Result( GameManager.ActionRequest, DrnBusinessAction.Apply, DrnBusinessRefusal.None );
		check( DrnNotify.Shown[^1].Title.StartsWith( "Applied." ), "an accepted application says so" );
		var pending = Application( "shop.bakery", Me, DrnApplicationState.Pending, DateTimeOffset.UtcNow.ToUnixTimeSeconds() );
		var old = Application( "shop.garage", Me, DrnApplicationState.Declined, 0 );
		var other = Application( "shop.garage", 1, DrnApplicationState.Pending, 0 );
		var recent = Application( "shop.garage", Me, DrnApplicationState.Accepted, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60 );
		Lists( page, old, recent, other, pending );
		check( page.MyApplicationRows.Select( a => a.Id ).SequenceEqual( new[] { pending.Id, recent.Id } ),
			"Your applications lists mine only, pending first, and drops answers older than a day" );
		check( DrnApplicationRules.StateText( recent.State ) == "Hired" && MyApplicationTone( recent.State ) == DrnBadge.Tone.Success, "an answer shows its state" );
		check( page.PendingFor( bakery ) == pending, "the opening knows it has a pending application" );

		GameManager.Sent.Clear();
		page.ChooseOpening( page.openingVersion, bakery, pending );
		check( GameManager.Sent.SequenceEqual( new[] { "withdraw " + pending.Id } ), "Withdraw sends that application's id" );
		GameManager.Result( GameManager.ActionRequest, DrnBusinessAction.ApplicationWithdraw, DrnBusinessRefusal.None );
		check( DrnNotify.Shown[^1].Title == "Application withdrawn.", "the withdrawal is confirmed" );
		Lists( page );

		page.ChooseOpening( page.openingVersion, bakery, null );
		check( page.noteFor == "shop.bakery/staff" && !page.AppliedEverywhere, "the note is open" );
		page.LoadOpenings();
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		Lists( page, Application( "shop.bakery", Me, DrnApplicationState.Pending, now ), Application( "shop.garage", Me, DrnApplicationState.Pending, now ) );
		check( page.noteFor == null, "an open note closes when the applications list shows that role pending" );
		check( page.AppliedEverywhere, "with every role applied for, Open positions says so" );
		page.filter = "bak";
		check( !page.AppliedEverywhere, "a search hides that message" );
		page.filter = "";
		page.LoadOpenings();
		Lists( page );
		check( !page.AppliedEverywhere, "with nothing pending the roles are listed again" );

		GameManager.Sent.Clear();
		page.ChooseOpening( page.openingVersion, garage, null );
		check( GameManager.Sent.SequenceEqual( new[] { "join shop.garage" } ), "a joinable opening joins at once" );
		GameManager.Result( GameManager.ActionRequest, DrnBusinessAction.Join, DrnBusinessRefusal.RoleFull );
		check( DrnNotify.Shown[^1].Title == "Every seat in that role is taken." && DrnNotify.Shown[^1].Key == "job-openings", "a refusal shows its reason" );
		page.ChooseOpening( page.openingVersion, garage, null );
		GameManager.Result( GameManager.ActionRequest, DrnBusinessAction.Join, DrnBusinessRefusal.NotOnline );
		check( DrnNotify.Shown[^1].Title == "Nobody who can hire is in the city right now.", "no one to hire has its own words" );

		page.ChooseOpening( page.openingVersion, garage, null );
		GameManager.Sent.Clear();
		Later( 6.1 );
		page.Tick();
		check( GameManager.Sent.Contains( "openings" ) && GameManager.Sent.Contains( "applications" ) && Count( "join" ) == 0,
			"an unanswered request re-reads both lists and is not sent again" );
		check( page.openingAction == Guid.Empty && page.OpeningMessage( "shop.garage/staff" ) == "No reply. Checking openings and applications…", "and says so" );
		Later( 6.1 );
		check( page.OpeningDelayed, "unanswered lists offer Retry" );
		GameManager.Sent.Clear();
		page.RetryOpenings( page.openingVersion );
		check( Count( "openings" ) == 1, "Retry reads them again" );
		Lists( page );
		check( !page.OpeningDelayed && page.openingStatusKey == null, "the answer clears the message" );
		page.OnDeleted();
		check( !GameManager.Listening, "a closed page stops listening for applications" );
	}
}
