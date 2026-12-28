namespace DarkRPNext.Client;

public partial class DrnBusinessPage
{
	private const string Shop = "gun.one";

	private static DrnBusinessRoleRow Owner => new( "owner", "Owner", 0, (DrnBusinessPermission)int.MaxValue, 0, 0, 1, 1 );
	private static DrnBusinessRoleRow Clerk => new( "clerk", "Clerk", 2, DrnBusinessPermission.Sell, 10, 50, 3, 1 );

	private static DrnBusinessPage Open( bool owner, DrnBusinessPermission mine, bool wageWarning = false,
		DrnBusinessGroup group = DrnBusinessGroup.Store )
	{
		Sent.All.Clear();
		Connection.Local = new() { SteamId = new( 7 ) };
		GameManager.LocalBusinesses = new List<DrnMyBusiness> { new( Shop, "Gun Store", owner ? "owner" : "clerk", owner ? "Owner" : "Clerk", owner, false, mine ) };
		var page = new DrnBusinessPage();
		page.Tick();
		var view = new DrnBusinessOverview( Shop, "Gun Store", "Gun store", group, 7, "Sam", false, 100, 0, 0, 2,
			true, 25, 75, DrnBusinessStaffing.Npc, 0, wageWarning, owner ? "owner" : "clerk", mine, false );
		page.ReceiveOverview( page.overviewRequest, view, new[] { Clerk, Owner }, new[] { new DrnBusinessStaffRow( 7, "Sam", owner ? "owner" : "clerk", false, true ) } );
		return page;
	}

	private string Tabs() => string.Join( ",", SectionTabs.Select( t => t.Id ) );

	internal static void CheckPage( Action<bool, string> check )
	{
		var all = (DrnBusinessPermission)int.MaxValue;
		// B-12: the manager's sections follow permissions and what the business offers.
		var page = Open( true, all );
		check( page.PageState == DrnPage.Status.Ready && page.Tabs() == "Overview,Staff,Stock,Settings,Log", "an owner's store: " + page.Tabs() );
		check( Open( false, DrnBusinessPermission.Sell ).Tabs() == "Overview,Staff,Log", "a clerk gets no Stock or Settings" );
		page = Open( true, all, group: DrnBusinessGroup.Medical );
		page.ReceiveServices( page.servicesRequest, Shop, new[] { new DrnBusinessServiceRow( "heal", "Heal", 100, 50, 200 ) } );
		check( page.Tabs() == "Overview,Staff,Services,Settings,Log", "services add their tab, no Stock outside stores: " + page.Tabs() );
		page.ChooseSection( "Log" );
		check( Sent.Count( "log" ) == 1, "opening Log reads it" );
		page.ReceiveLog( page.logRequest, Shop, Array.Empty<DrnBusinessLogRow>() );
		check( page.logState == Load.Ready, "the log arrives" );

		// "Your contracts" is the player's own offers: on Overview only, and with no business, where there are no tabs.
		var own = Open( true, all );
		own.MyContractRows.Add( 1 ); // one offer; the rows themselves are stood in here
		check( own.ShowMyContracts, "an offer shows on Overview" );
		foreach ( var tab in new[] { "Staff", "Stock", "Settings", "Log" } )
		{
			own.ChooseSection( tab );
			check( own.SectionId == tab && !own.ShowMyContracts, "not repeated on " + tab );
		}
		own.overview = null;
		check( own.ShowMyContracts, "shown to a player with no business" );
		check( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "page.razor.txt" ) ).Contains( "@if ( ShowMyContracts )" ), "the card uses it (read as source)" );

		// R-76: the fee is set on this page, inside the service's range, by someone with Prices.
		page.ChooseSection( "Services" );
		page.ChooseService( page.services[0] );
		check( page.feeText == "100", "choosing a service fills its fee" );
		foreach ( var bad in new[] { "49", "201", "abc", "" } )
		{
			page.feeText = bad;
			page.SaveFee();
			check( page.Fee is null, $"'{bad}' is outside 50 to 200" );
		}
		check( Sent.Count( "fee" ) == 0, "nothing sent for a bad fee" );
		page.feeText = "150";
		page.SaveFee();
		page.SaveFee();
		check( Sent.Count( "fee" ) == 1 && (int)Sent.Last( "fee" )[2] == 150 && page.Busy, "one SetFee, then wait" );
		page.ReceiveResult( Guid.NewGuid(), DrnBusinessAction.SetFee, DrnBusinessRefusal.None, Shop );
		check( page.Busy, "someone else's answer is ignored" );
		page.ReceiveResult( page.pending, DrnBusinessAction.SetFee, DrnBusinessRefusal.None, Shop );
		check( !page.Busy && DrnNotify.Shown[^1].Title == "Fee saved." && DrnNotify.Shown[^1].Kind == DrnNotifyKind.Success && page.editService is null, "saved" );
		var clerk = Open( false, DrnBusinessPermission.Sell, group: DrnBusinessGroup.Medical );
		clerk.ReceiveServices( clerk.servicesRequest, Shop, new[] { new DrnBusinessServiceRow( "heal", "Heal", 100, 50, 200 ) } );
		clerk.ChooseService( clerk.services[0] );
		clerk.SaveFee();
		check( clerk.EditedService is null && Sent.Count( "fee" ) == 0, "no Prices permission, no fee change" );

		// B-10: the skipped-wage warning; only someone who can fix it is told how.
		page = Open( true, all, wageWarning: true );
		check( page.overview?.WageWarning == true && page.WageWarningText.Contains( "Deposit below" ), "the owner is told to deposit" );
		var staff = Open( false, DrnBusinessPermission.Sell, wageWarning: true );
		check( staff.WageWarningText.EndsWith( "couldn't cover it." ) && !staff.WageWarningText.Contains( "Deposit" ), "staff are only told why" );

		// B-06: the offer is read again on Refresh and when the business list changes, not only on first open.
		var reads = Sent.Count( "found-options" );
		page.Refresh();
		check( Sent.Count( "found-options" ) == reads + 1, "Refresh reads the founding options again" );
		page.ReceiveMine();
		check( Sent.Count( "found-options" ) == reads + 1, "an unchanged business list asks nothing" );
		page.foundFor = "sold.shop*";
		page.ReceiveMine();
		check( Sent.Count( "found-options" ) == reads + 2, "a changed business list reads the founding options again" );
		page.ReceiveReadRefusal( page.foundRequest, DrnBusinessAction.FoundOptions, DrnBusinessRefusal.Busy, "" );
		check( page.foundRetryAt > 0, "a paced read is asked again" );

		// B-06: founding.
		page = Open( true, all );
		var types = new[] { new DrnBusinessFoundType( "general", "General store", DrnBusinessGroup.Store ) };
		page.ReceiveFoundOptions( page.foundRequest, new DrnBusinessFoundOptions( 5000, 0, 1, "door.1", "Corner shop", types ) );
		check( page.foundType == "general" && FoundSubtitle( page.foundOptions ) == "Registration $5K from your bank · 0 of 1 founded", "fee and cap: " + FoundSubtitle( page.foundOptions ) );
		page.OpenFounding();
		page.foundName = "   ";
		page.Found();
		check( page.ShowFounding && Sent.Count( "register" ) == 0, "a blank name is not sent" );
		page.ReceiveFoundOptions( page.foundRequest, new DrnBusinessFoundOptions( 5000, 0, 1, "", "", types ) );
		page.foundName = "Ana's";
		page.Found();
		check( Sent.Count( "register" ) == 0, "no owned building, not sent" );
		page.ReceiveFoundOptions( page.foundRequest, new DrnBusinessFoundOptions( 5000, 1, 1, "door.1", "Corner shop", types ) );
		page.Found();
		check( !page.CanOfferFounding && Sent.Count( "register" ) == 0, "at the cap, not offered or sent" );
		page.ReceiveFoundOptions( page.foundRequest, new DrnBusinessFoundOptions( 5000, 0, 1, "door.1", "Corner shop", types ) );
		page.foundName = "  Ana's  ";
		page.Found();
		check( Sent.Count( "register" ) == 1 && (string)Sent.Last( "register" )[1] == "Ana's", "one registration, name trimmed" );
		page.ReceiveResult( page.pending, DrnBusinessAction.Register, DrnBusinessRefusal.NotPropertyOwner, "" );
		check( DrnNotify.Shown[^1].Kind == DrnNotifyKind.Warning && page.foundName.Length > 0, "a refusal keeps the draft" );
		page.Found();
		page.ReceiveResult( page.pending, DrnBusinessAction.Register, DrnBusinessRefusal.None, "ana.shop" );
		check( DrnNotify.Shown[^1].Title == "Business founded." && page.businessId == "ana.shop" && page.foundName == "" && !page.founding, "shows the new business" );
	}
}
