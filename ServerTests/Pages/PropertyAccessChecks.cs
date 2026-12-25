// U4-11: the Property page's Access tab. The real DrnPropertyPage.Access.cs and .Dev.cs.
namespace DarkRPNext.Client;

public partial class DrnPropertyPage
{
	public static void CheckAccess( Action<bool, string> check )
	{
		RealTime.NowDouble = 9000;
		CityOverlay.Session++;
		var me = Connection.Local = new() { SteamId = new( 7 ), DisplayName = "Me" };
		Connection.All.Clear();
		Connection.All.AddRange( new[] { me, new() { SteamId = new( 8 ), DisplayName = "Robin" }, new() { SteamId = new( 9 ), DisplayName = "Alex" } } );
		var reads = GameManager.AccessReads;
		var changes = GameManager.Changes;
		var page = new DrnPropertyPage();
		var house = new DrnPropertyAccess( "house", "House", true, true, new[] { new DrnAccessHolder( 9, "Alex", true, true, false ) } );
		var shop = new DrnPropertyAccess( "shop", "Shop", false, false, new[] { new DrnAccessHolder( 20, "", false, true, true ) } );
		void Wait( double seconds ) { RealTime.NowDouble += seconds; page.TickAccess(); }
		void List( params DrnPropertyAccess[] rows ) => GameManager.AccessReply( reads[^1], DrnPropertyAccessStatus.Ok, rows.ToList() );
		void Done( DrnPropertyAccessResult result = DrnPropertyAccessResult.Done ) =>
			GameManager.ChangeReply( changes[^1].Token, changes[^1].Property, changes[^1].Account, result );
		DrnPropertyAccess House() => page.access.Single( p => p.Property == "house" );

		page.OpenAccess();
		check( reads.Count == 1 && page.accessLoad == AccessLoad.Loading, "opening Access reads the list" );
		GameManager.AccessReply( Guid.NewGuid(), DrnPropertyAccessStatus.Ok, new[] { house } );
		check( page.accessLoad == AccessLoad.Loading, "another request's list is ignored" );
		List( house, shop );
		check( page.accessLoad == AccessLoad.Ready && AccessSubtitle( House() ) == "1 person with access"
			&& HolderDetail( shop.Holders[0] ) == "Use and lock · Offline" && HolderTitle( shop.Holders[0] ) == "Offline player", "holders are listed" );

		// Share: pick a player and both rights.
		page.OpenShare( page.accessRevision, House() );
		check( SharePlayers( House() ).Select( p => p.Name ).SequenceEqual( new[] { "Alex", "Robin" } ), "everyone else online can be picked" );
		var stale = page.accessRevision;
		page.ChooseSharePlayer( stale, House(), 8 );
		page.ChooseShareRights( stale, House(), "both" );
		check( page.shareRights == "use", "a button drawn before the list changed does nothing" );
		page.ChooseShareRights( page.accessRevision, House(), "both" );
		page.Share( page.accessRevision, House() );
		check( changes.Count == 1 && changes[0] is { Property: "house", Account: 8, Right: DrnAccessRight.Use, Allow: true } && changes[0].Review == reads[^1],
			"the first right is sent against the list that was reviewed" );
		Done();
		check( changes.Count == 1, "the second right waits for the host's request interval" );
		Wait( 0.7 );
		check( changes.Count == 2 && changes[1].Right == DrnAccessRight.Lock && changes[1].Token != changes[0].Token, "then it is sent" );
		var read = reads.Count;
		Done();
		check( DrnNotify.Shown[^1].Title == "Access updated.", "the result is shown on that property" );
		Wait( 0.7 );
		check( reads.Count == read + 1, "and the list is read again" );
		List( house, shop );

		// Sharing only the missing right.
		page.OpenShare( page.accessRevision, House() );
		page.ChooseSharePlayer( page.accessRevision, House(), 9 );
		page.ChooseShareRights( page.accessRevision, House(), "both" );
		page.Share( page.accessRevision, House() );
		check( changes.Count == 3 && changes[2] is { Account: 9, Right: DrnAccessRight.Lock }, "a holder gets only the right they lack" );
		Done( DrnPropertyAccessResult.RecipientOffline );
		check( DrnNotify.Shown[^1].Title == "They need to be online to get new access." && DrnNotify.Shown[^1].Kind == DrnNotifyKind.Warning, "a refusal says why" );
		Wait( 0.7 ); List( house, shop );

		// Remove needs a confirm, and revoking works where new grants are off.
		var owned = page.access.Single( p => p.Property == "shop" );
		var holder = owned.Holders[0];
		page.OpenShare( page.accessRevision, owned );
		check( page.shareFor != "shop", "no share form where the server allows no new grants" );
		page.Remove( page.accessRevision, owned, holder );
		check( changes.Count == 3, "Remove without a confirm does nothing" );
		page.AskRemove( page.accessRevision, owned, holder );
		page.Remove( page.accessRevision, owned, holder );
		check( changes.Count == 4 && changes[3] is { Property: "shop", Account: 20, Right: DrnAccessRight.Use, Allow: false }, "confirmed Remove revokes" );
		Done(); Wait( 0.7 );
		check( changes.Count == 5 && changes[4] is { Right: DrnAccessRight.Lock, Allow: false }, "both rights are revoked" );
		Done(); Wait( 0.7 ); List( house, shop );

		// A silent host, and a list that changes before the second right goes out.
		page.OpenShare( page.accessRevision, House() );
		page.ChooseSharePlayer( page.accessRevision, House(), 8 );
		page.Share( page.accessRevision, House() );
		Wait( AccessTimeout + 1 );
		check( DrnNotify.Shown[^1].Title == "No answer. Check the refreshed list before trying again.", "no answer says so and reads again" );
		List( house );

		// Another session: nothing of the old list stays.
		page.OpenShare( page.accessRevision, House() );
		page.ChooseSharePlayer( page.accessRevision, House(), 8 );
		page.ChooseShareRights( page.accessRevision, House(), "both" );
		page.Share( page.accessRevision, House() );
		var sent = changes.Count;
		Done();
		CityOverlay.Session++;
		Wait( 1 );
		check( changes.Count == sent, "a new session never sends the queued second right" );
		check( page.access.All( p => p.Property == "house" ) && page.accessLoad == AccessLoad.Loading, "and reads its own list" );
		List( house );

		DrnDevSession.Active = true;
		var before = reads.Count;
		DrnDevPageState.Set( "property.access", "error" );
		page.TickDevState();
		check( page.accessLoad == AccessLoad.Error && reads.Count == before, "rp_dev_page_state property.access error" );
		DrnDevPageState.Set( "property.access", "off" );
		page.TickDevState();
		check( reads.Count == before + 1, "off reads again" );
		DrnDevSession.Active = false;
	}
}
