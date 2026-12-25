// U4-02: open positions and applications on the Jobs page. The real DrnJobsPage.Openings.cs and Business shared types.
namespace DarkRPNext.Client;

public partial class DrnJobsPage
{
	public static void CheckOpenings( Action<bool, string> check )
	{
		RealTime.NowDouble = 12000;
		var asks = GameManager.JobAsks;
		var page = new DrnJobsPage();
		var cab = new DrnBusinessOpeningRow( "taxi", "City Cabs", DrnBusinessGroup.Service, "driver", "Driver", 40, 10, 2, true, "" );
		var gun = new DrnBusinessOpeningRow( "gun", "Gun Store", DrnBusinessGroup.Store, "clerk", "Clerk", 0, 15, 1, false, "" );
		var mine = new DrnBusinessApplicationRow( Guid.NewGuid(), "gun", "Gun Store", 7, "Me", true, "clerk", "Clerk",
			DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 120, "", DrnApplicationState.Pending );
		void Lists( params DrnBusinessApplicationRow[] applications )
		{
			GameManager.Applications( GameManager.ApplicationReads[^1], applications.ToList() );
			GameManager.Openings( GameManager.OpeningReads[^1], new[] { gun, cab } );
		}

		page.LoadOpenings();
		check( page.ReadingOpenings && GameManager.OpeningReads.Count == 1 && GameManager.ApplicationReads.Count == 1, "both lists are read" );
		GameManager.Openings( Guid.NewGuid(), new[] { cab } );
		check( page.openings.Count == 0, "another request's list is ignored" );
		Lists();
		check( !page.ReadingOpenings && page.VisibleOpenings.Select( o => o.BusinessId ).SequenceEqual( new[] { "taxi", "gun" } ), "sorted by business" );
		check( page.OpeningDetail( cab ) == "City Cabs · 10% cut · $40 wage · 2 seats open" && page.OpeningDetail( gun ) == "Gun Store · 15% cut · 1 seat open",
			"a row shows the business, pay and seats: " + page.OpeningDetail( cab ) );
		page.filter = "clerk";
		check( page.VisibleOpenings.Single().BusinessId == "gun", "search matches the role" );
		page.filter = "";

		page.TakeOpening( page.openingVersion, cab, false );
		check( asks.Count == 1 && asks[0] is { What: "join", Business: "taxi" }, "a joinable role joins at once" );
		var reads = GameManager.OpeningReads.Count;
		GameManager.Result( asks[0].Token, DrnBusinessAction.Join, DrnBusinessRefusal.None );
		check( DrnNotify.Shown[^1].Title == "Joined. Manage it on the Business page." && GameManager.OpeningReads.Count == reads + 1, "confirmed, and the lists are read again" );
		Lists();

		page.TakeOpening( page.openingVersion, gun, false );
		check( asks.Count == 1 && page.noteFor == "gun/clerk", "another role first offers an optional note" );
		page.noteText = new string( 'x', DrnApplicationRules.MaxNoteLength + 1 );
		page.TakeOpening( page.openingVersion, gun, true );
		check( asks.Count == 1 && page.NoteError != null, "a note over the limit is not sent" );
		page.noteText = "Evenings";
		page.TakeOpening( page.openingVersion, gun, true );
		check( asks.Count == 2 && asks[1] is { What: "apply", Business: "gun", Role: "clerk", Note: "Evenings" }, "then applies with the note" );
		GameManager.Result( asks[1].Token, DrnBusinessAction.Apply, DrnBusinessRefusal.NotOnline );
		check( DrnNotify.Shown[^1].Title == "Nobody who can hire is in the city right now.", "a refusal says why" );

		page.LoadOpenings();
		Lists( mine, mine with { Id = Guid.NewGuid(), Applicant = 99 } );
		check( page.MyApplicationRows.Single().Id == mine.Id, "only your own applications are shown" );
		page.openingStatusKey = null;
		check( System.Text.RegularExpressions.Regex.IsMatch( page.OpeningDetail( gun ), @"^Gun Store · applied 2 min( [0-9]+ s)? ago · waiting for an answer$" ), "a pending application shows on its role: " + page.OpeningDetail( gun ) );
		page.TakeOpening( page.openingVersion, gun, false );
		check( page.noteFor == null, "you cannot apply twice" );
		var stale = page.openingVersion - 1;
		page.WithdrawApplication( stale, mine );
		check( asks.Count == 2, "an old Withdraw button does nothing" );
		page.ChooseOpening( page.openingVersion, gun, mine );
		check( asks.Count == 3 && asks[2].What == "withdraw" && asks[2].Business == mine.Id.ToString(), "Withdraw names the application" );
		reads = GameManager.OpeningReads.Count;
		RealTime.NowDouble += ReplySeconds + 1;
		page.TickOpenings();
		check( GameManager.OpeningReads.Count == reads + 1 && asks.Count == 3, "no answer: read again, never resend" );
		var shown = DrnNotify.Shown.Count;
		GameManager.Result( asks[2].Token, DrnBusinessAction.ApplicationWithdraw, DrnBusinessRefusal.None );
		check( DrnNotify.Shown.Count == shown, "a late answer is ignored" );
		Lists();
		check( page.MyApplicationRows.Count == 0 && page.PendingFor( gun ) == null, "the fresh list is what shows" );

		CityOverlay.Session++;
		GameManager.Openings( GameManager.OpeningReads[^1], Array.Empty<DrnBusinessOpeningRow>() );
		page.TakeOpening( page.openingVersion, cab, false );
		check( page.openings.Count == 2 && asks.Count == 3, "an old session's page takes no answers and sends nothing" );
		page.UnsubscribeOpenings();
	}
}
