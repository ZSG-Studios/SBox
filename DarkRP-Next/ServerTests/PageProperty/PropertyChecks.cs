// U4-11: property search, door groups, titles, access management, shared access and revoke. The real page files,
// driven through their own members as the markup's buttons and Tick drive them.
namespace DarkRPNext.Client;

public partial class DrnPropertyPage
{
	private const long Me = 76561198000000001, Friend = 76561198000000002, Stranger = 76561198000000003;

	private static DrnPropertySummary Door( string key, string group, PropertyDoorOwnership ownership, string owner = "",
		long account = 0, string title = "", int price = 0, bool locked = false ) =>
		new( new GameObject(), key, group, ownership, owner, account, title, price, locked );

	private void Step( double seconds ) { RealTime.NowDouble += seconds; Tick(); }

	private void Aim( DrnPropertySummary door ) { Game.ActiveScene.Trace.Aim = door?.GameObject; Step( 0.3 ); }

	internal static void CheckProperty( Action<bool, string> Check )
	{
		var me = new Connection { SteamId = new( Me ), DisplayName = "Me" };
		Connection.Local = me;
		Connection.All.Add( me );
		Connection.All.Add( new Connection { SteamId = new( Friend ), DisplayName = "Friend" } );
		Player.Current = new Player();

		var loftA = Door( "loft_a", "loft", PropertyDoorOwnership.Owned, "Me", Me, "Harbour Loft" );
		var loftB = Door( "loft_b", "loft", PropertyDoorOwnership.Owned, "Me", Me, "Harbour Loft", locked: true );
		var shopA = Door( "shop_a", "shop", PropertyDoorOwnership.ForSale, title: "Corner Shop", price: 900 );
		var shopB = Door( "shop_b", "shop", PropertyDoorOwnership.ForSale, title: "Corner Shop", price: 1200 );
		var flat = Door( "flat", "", PropertyDoorOwnership.ForSale, price: 400 );
		var bar = Door( "bar", "bar", PropertyDoorOwnership.Owned, "Robin", Stranger, "Night Bar" );
		var hall = Door( "city_hall", "hall", PropertyDoorOwnership.City );
		DrnPropertyDoors.Doors = new() { loftA, loftB, shopA, shopB, flat, bar, hall };

		// Door groups and titles.
		var page = new DrnPropertyPage();
		Check( page.rows.Count == 5, "seven doors make five properties: grouped doors are one row" );
		var loft = page.rows[0];
		Check( loft.Mine && loft.Name == "Harbour Loft" && loft.Doors == 2 && loft.LockedDoors == 1, "your property is first, with its title, door count and locked count" );
		Check( page.rows[1].Name == "Flat" && page.rows[1].Price == 400, "for sale follows, cheapest first; an untitled door is named from its key" );
		Check( page.rows[2].Name == "Corner Shop" && page.rows[2].Price == 1200, "a group's price is its highest door price" );
		Check( page.tab == "mine" && page.shown.Count == 1, "an owner starts on Yours" );
		Check( page.Subtitle() == "You own 1 property.", "the subtitle counts your properties" );
		Check( RowDetail( loft ) == "2 doors" && RowDetail( page.rows.Single( r => r.Name == "Night Bar" ) ) == "Robin · 1 door", "row facts name the owner of another's property" );
		Check( StatusText( loft ) == "Yours" && StatusText( page.rows.Single( r => r.Name == "City hall" ) ) == "City", "status text" );
		var tabs = page.Tabs();
		Check( tabs.Select( t => t.Id ).SequenceEqual( new[] { "mine", "sale", "all", "access", "rooms" } ), "Yours, For sale, All, Access and Rooms tabs" );
		Check( tabs[0].Count == "1" && tabs[1].Count == "2" && tabs[2].Count == "5", "tab counts" );

		// Search.
		page.SelectTab( "all" );
		page.Search( "  loft " );
		Check( page.shown.Single().Name == "Harbour Loft", "search by title ignores case and outer spaces" );
		page.Search( "robin" );
		Check( page.shown.Single().Name == "Night Bar", "search by owner name" );
		page.Search( "zzz" );
		Check( page.shown.Count == 0 && page.EmptyTitle() == "No properties match", "a search with no match says so" );
		page.SelectTab( "sale" );
		page.Search( "shop" );
		Check( page.shown.Single().Name == "Corner Shop", "search applies inside the tab" );
		page.Search( "" );
		Check( page.shown.Count == 2, "clearing the search shows the tab again" );

		// Area filter: buildings with two or more properties in the tab, then everything else.
		Check( page.Areas().Count == 0, "no building has two properties, so no area choice is offered" );
		var saved = DrnPropertyDoors.Doors;
		DrnPropertyDoors.Doors = new()
		{
			Door( "t1", "t1", PropertyDoorOwnership.ForSale, title: "Central Tower, Flat 2A", price: 500 ),
			Door( "t2", "t2", PropertyDoorOwnership.ForSale, title: "Central Tower, Flat 2B", price: 500 ),
			Door( "one", "one", PropertyDoorOwnership.ForSale, title: "Elm House, Unit 1", price: 500 ),
			Door( "boiler", "boiler", PropertyDoorOwnership.ForSale, title: "Boiler Room", price: 500 ),
		};
		page.Step( 0.3 );
		Check( page.Areas().Select( a => a.Label ).SequenceEqual( new[] { "All areas", "Central Tower", "Elsewhere" } ), "areas: all, each building with two or more, elsewhere" );
		page.SelectArea( "Central Tower" );
		Check( page.shown.Count == 2 && page.shown.All( r => r.Name.StartsWith( "Central Tower," ) ), "an area shows only its building" );
		page.Search( "2B" );
		Check( page.shown.Single().Name == "Central Tower, Flat 2B", "search applies inside the area" );
		page.Search( "" );
		page.SelectArea( "elsewhere" );
		Check( page.shown.Select( r => r.Name ).OrderBy( n => n ).SequenceEqual( new[] { "Boiler Room", "Elm House, Unit 1" } ), "elsewhere holds the rest" );
		page.SelectTab( "mine" );
		Check( page.area == "any" && page.Areas().Count == 0, "a tab without that area falls back to everything" );
		page.SelectTab( "sale" );
		DrnPropertyDoors.Doors = saved;
		page.Step( 0.3 );

		// Page states.
		Check( page.PageState() == DrnPage.Status.Ready, "published doors are ready" );
		var all = DrnPropertyDoors.Doors;
		DrnPropertyDoors.Doors = new();
		page.Step( 0.3 );
		Check( page.PageState() == DrnPage.Status.Empty && page.RetryAction() == null, "a map with no doors is empty without Retry" );
		DrnPropertyDoors.Doors = new() { Door( "x", "x", PropertyDoorOwnership.Unknown ) };
		page.Step( 0.3 );
		page.sinceWait = 0;
		Check( page.PageState() == DrnPage.Status.Loading, "unpublished doors wait" );
		page.Step( 3.5 );
		Check( page.PageState() == DrnPage.Status.Error && page.RetryAction() != null, "then offer Retry" );
		DrnPropertyDoors.Doors = all;
		page.Step( 0.3 );

		// Buy the aimed door.
		page.Aim( flat );
		Check( page.CanBuy && !page.CanSell && page.BuyText() == "Buy · $400", "the aimed for-sale door can be bought" );
		page.StartDeal( Deal.Buy, page.facing.Door );
		Check( GameManager.Quotes.Count == 1 && !page.CanBuy, "Buy asks for one quote" );
		var code = Guid.NewGuid();
		GameManager.Quote( Guid.NewGuid(), code, 400, "Flat", PropertyMarketReason.None );
		Check( page.dealStep == DealStep.Asking, "another request's quote is ignored" );
		GameManager.Quote( GameManager.Quotes[0], code, 400, "Flat", PropertyMarketReason.None );
		Check( page.dealStep == DealStep.Offer && page.OfferText() == "Buy Flat for $400?", "the offer names the title and price" );
		page.ConfirmDeal( Guid.NewGuid() );
		Check( GameManager.Purchases.Count == 0, "confirming another offer sends nothing" );
		page.ConfirmDeal( code );
		page.ConfirmDeal( code );
		Check( GameManager.Purchases.SequenceEqual( new[] { code } ), "confirm is sent once" );
		GameManager.Purchase( code, false, PropertyMarketReason.Funds );
		Check( DrnNotify.Shown[^1].Title == "You can't afford it.", "a refusal shows the host's reason" );
		page.StartDeal( Deal.Buy, page.facing.Door );
		GameManager.Quote( GameManager.Quotes[1], Guid.Empty, 0, "", PropertyMarketReason.Limit );
		Check( DrnNotify.Shown[^1].Title == "You already own as many properties as you're allowed." && !page.Dealing, "a refused quote shows why" );
		page.StartDeal( Deal.Buy, page.facing.Door );
		GameManager.Quote( GameManager.Quotes[2], code, 400, "Flat", PropertyMarketReason.None );
		page.Aim( null );
		Check( !page.Dealing, "looking away drops the offer" );
		page.Aim( flat );
		page.StartDeal( Deal.Buy, page.facing.Door );
		page.Step( 6.5 );
		Check( DrnNotify.Shown[^1].Title == "The server didn't answer.", "a silent quote times out" );

		// Sell your own, and lock it.
		page.Aim( loftA );
		Check( page.CanSell && !page.CanBuy, "your aimed door can be sold" );
		page.StartDeal( Deal.Sell, page.facing.Door );
		var sell = Guid.NewGuid();
		GameManager.Release( GameManager.Releases[0], sell, 250, "Harbour Loft", PropertyMarketReason.None );
		Check( page.OfferText() == "Sell Harbour Loft? You get $250 back.", "the sell offer states the refund" );
		page.ConfirmDeal( sell );
		GameManager.Released( sell, true, 250, PropertyMarketReason.None );
		Check( DrnNotify.Shown[^1].Title == "Sold Harbour Loft. $250 refunded.", "a sale reports the refund" );
		var lockable = new PropertyDoorInteraction();
		loftA.GameObject.Components.Item = lockable;
		page.RequestLock( page.facing.Door, true );
		Check( lockable.Requests.SequenceEqual( new[] { true } ), "Lock asks the door once" );
		page.Step( 3.5 );
		Check( DrnNotify.Shown[^1].Title == "The door didn't change. You may not have the key to it.", "an unchanged door says so" );

		// Access list.
		page.Aim( null );
		GameManager.AccessReads.Clear();
		page.SelectTab( "access" );
		Check( GameManager.AccessReads.Count == 1 && page.accessLoad == AccessLoad.Loading, "opening Access reads the list once" );
		var holder = new DrnAccessHolder( Stranger, "", false, true, true );
		var place = new DrnPropertyAccess( "loft", "Harbour Loft", true, true, new[] { holder } );
		GameManager.Access( Guid.NewGuid(), DrnPropertyAccessStatus.Ok, new[] { place } );
		Check( page.accessLoad == AccessLoad.Loading, "a foreign list is ignored" );
		GameManager.Access( GameManager.AccessReads[0], DrnPropertyAccessStatus.Ok, new[] { place } );
		var review = GameManager.AccessReads[0];
		Check( page.accessLoad == AccessLoad.Ready && AccessSubtitle( place ) == "1 person with access", "the list shows who has access" );
		Check( HolderTitle( holder ) == "Offline player" && HolderDetail( holder ) == "Use and lock · Offline", "an offline holder and their rights are named" );

		// Share: pick a player and rights.
		page.OpenShare( page.accessRevision, place );
		Check( page.shareFor == "loft" && page.shareRights == "use", "Share opens for that property, on Use" );
		Check( SharePlayers( place ).Select( p => p.Account ).SequenceEqual( new[] { Friend } ), "only other online players can be picked" );
		page.ChooseSharePlayer( page.accessRevision, place, Stranger );
		Check( page.sharePlayer == 0 && !page.CanShare( place ), "an offline stranger cannot be picked" );
		page.ChooseSharePlayer( page.accessRevision, place, Friend );
		page.ChooseShareRights( page.accessRevision, place, "both" );
		var stale = page.accessRevision - 1;
		page.Share( stale, place );
		Check( GameManager.Changes.Count == 0, "a stale Share button sends nothing" );
		page.Share( page.accessRevision, place );
		Check( GameManager.Changes.Count == 1 && GameManager.Changes[0] is var first && first.Property == "loft" && first.Account == Friend
			&& first.Right == DrnAccessRight.Use && first.Allow && first.Review == review, "Use is granted first, against the reviewed list" );
		page.Share( page.accessRevision, place );
		Check( GameManager.Changes.Count == 1, "a second Share waits" );
		GameManager.Changed( GameManager.Changes[0].Token, "loft", Friend, DrnPropertyAccessResult.Done );
		page.Step( 0.7 );
		Check( GameManager.Changes.Count == 2 && GameManager.Changes[1].Right == DrnAccessRight.Lock
			&& GameManager.Changes[1].Token != GameManager.Changes[0].Token, "then Lock, paced, with its own token" );
		GameManager.Changed( GameManager.Changes[1].Token, "loft", Friend, DrnPropertyAccessResult.Done );
		Check( DrnNotify.Shown[^1].Title == "Access updated.", "success is shown on the property" );
		page.Step( 0.7 );
		Check( GameManager.AccessReads.Count == 2, "and the list is read again" );
		var friend = new DrnAccessHolder( Friend, "Friend", true, true, true );
		var both = place with { Holders = new[] { holder, friend } };
		GameManager.Access( GameManager.AccessReads[1], DrnPropertyAccessStatus.Ok, new[] { both } );

		// Revoke: ask, cancel, ask, confirm.
		var shown = page.accessRevision;
		page.Remove( shown, both, holder );
		Check( GameManager.Changes.Count == 2, "Remove without the confirm step sends nothing" );
		page.AskRemove( page.accessRevision, both, holder );
		Check( page.Removing( "loft", Stranger ), "Remove asks to confirm that person" );
		page.CancelRemove( page.accessRevision, both, holder );
		Check( !page.Removing( "loft", Stranger ) && GameManager.Changes.Count == 2, "Cancel keeps their access" );
		page.AskRemove( page.accessRevision, both, holder );
		page.Remove( page.accessRevision, both, holder );
		Check( GameManager.Changes.Count == 3 && !GameManager.Changes[2].Allow && GameManager.Changes[2].Account == Stranger
			&& GameManager.Changes[2].Right == DrnAccessRight.Use, "an offline holder can be revoked, Use first" );
		GameManager.Changed( GameManager.Changes[2].Token, "loft", Stranger, DrnPropertyAccessResult.NotOwner );
		page.Step( 0.7 );
		Check( GameManager.Changes.Count == 3 && DrnNotify.Shown[^1].Title == "You don't own this property any more.", "a refusal stops the second right and says why" );
		GameManager.Access( GameManager.AccessReads[^1], DrnPropertyAccessStatus.Ok, new[] { both } );
		page.AskRemove( page.accessRevision, both, holder );
		page.Remove( page.accessRevision, both, holder );
		var unanswered = GameManager.Changes.Count;
		var reads = GameManager.AccessReads.Count;
		page.Step( 6.5 );
		Check( GameManager.Changes.Count == unanswered && GameManager.AccessReads.Count == reads + 1
			&& DrnNotify.Shown[^1].Title == "No answer. Check the refreshed list before trying again.", "a silent change is not repeated; the list is re-read" );

		// List errors.
		GameManager.Access( GameManager.AccessReads[^1], DrnPropertyAccessStatus.Disabled, null );
		Check( page.accessLoad == AccessLoad.Error && page.AccessErrorTitle() == "Access lists are off on this server", "a disabled list says so" );

		// Losing the property or leaving retires what was shown.
		page.SelectTab( "all" );
		page.SelectTab( "access" );
		GameManager.Access( GameManager.AccessReads[^1], DrnPropertyAccessStatus.Ok, new[] { both } );
		var sent = GameManager.Changes.Count;
		var oldRevision = page.accessRevision;
		DrnPropertyDoors.Doors = new() { flat };
		page.Step( 0.3 );
		page.AskRemove( oldRevision, both, holder );
		page.Remove( oldRevision, both, holder );
		Check( GameManager.Changes.Count == sent && !page.Removing( "loft", Stranger ), "buttons from before the property was lost send nothing" );
		DrnPropertyDoors.Doors = new() { loftA, loftB, flat };
		page.Step( 0.3 );
		page.Step( 0.3 ); // Read retired the list; the next tick opens it again.
		GameManager.Access( GameManager.AccessReads[^1], DrnPropertyAccessStatus.Ok, new[] { both } );
		Check( page.accessLoad == AccessLoad.Ready && page.access.Count == 1, "the list is shown again" );
		var before = page.accessRevision;
		var readsBefore = GameManager.AccessReads.Count;
		CityOverlay.Session++;
		page.Step( 0.3 );
		Check( page.access.Count == 0 && page.accessLoad == AccessLoad.Loading && GameManager.AccessReads.Count == readsBefore + 1,
			"a new session drops the old list and reads a new one" );
		page.OpenShare( before, both );
		Check( page.shareFor == null, "a Share button from the old session does nothing" );

		page.OnDeleted();
		Check( GameManager.Listeners == 0, "a closed page stops listening" );
	}
}
