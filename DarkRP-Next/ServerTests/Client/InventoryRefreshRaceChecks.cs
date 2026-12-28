using DarkRPNext;
using DarkRPNext.Client;

internal static class InventoryRefreshRaceChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var scope = (GameManager.Current, Game.ActiveScene, Connection.Local, Connection.All, Player.Local,
			RealTime.NowDouble, Game.IsOnMenu, Game.IsMainMenuVisible, GameManager.InventoryBrowseRequest, GameManager.LastInventoryBrowseRange);
		try
		{
			Game.ActiveScene = new();
			GameManager.Current = new();
			Game.IsOnMenu = Game.IsMainMenuVisible = false;
			RealTime.NowDouble = 10;
			var buyer = new Connection( 2411 );
			var replacement = new Connection( 2412 ) { Id = buyer.Id };
			var original = new DrnInventoryRow( "qa.gear", 1, 0, "Gear", DrnItemCategories.Gear,
				DrnItemActions.None, "", DrnItemFlags.None, 0, "" );
			var purchased = original with { Quantity = 2 };
			var favorite = original with { Id = "qa.favorite", Name = "Favorite" };
			var oldFilter = (Offset: DrnInventoryBrowser.PageSize, Count: DrnInventoryBrowser.PageSize, Query: "gear",
				Category: DrnItemCategories.Gear, Sort: DrnInventorySort.QuantityDescending);
			var newFilter = (Offset: 0, Count: DrnInventoryBrowser.PageSize, Query: "fav",
				Category: DrnInventoryFilters.Favorites, Sort: DrnInventorySort.Name);

			void Bind( Connection owner )
			{
				Connection.Local = owner;
				Connection.All = [owner];
				Player.Local = new() { Owner = owner, GameObject = new( true, "Inventory race QA pawn" ) };
			}

			Guid StartPendingPurchaseBrowse()
			{
				DrnInventoryBrowser.Reset();
				Bind( buyer );
				check( DrnInventoryBrowser.Read( oldFilter.Offset, oldFilter.Query, oldFilter.Category, oldFilter.Sort )
					&& DrnInventoryBrowser.Busy && DrnInventoryBrowser.Revision == -1,
					"purchase race starts with the first filtered browse pending and no accepted snapshot" );
				var pending = GameManager.InventoryBrowseRequest;
				GameManager.Current.DeliverPurchaseResult( buyer.Id, Guid.NewGuid(), true, "Bought." );
				RealTime.NowDouble += 1;
				DrnInventoryBrowser.Tick();
				check( GameManager.InventoryBrowseRequest == pending && DrnInventoryBrowser.Busy,
					"purchase completion leaves the in-flight browse alone even after pacing expires" );
				GameManager.DeliverInventoryBrowse( pending, 7, original, oldFilter.Offset );
				check( GameManager.InventoryBrowseRequest == pending && DrnInventoryBrowser.Available
					&& DrnInventoryBrowser.Find( original.Id ) == original,
					"the first browse settles with its own quantity and defers the purchase refresh to Tick" );
				return pending;
			}

			var firstBrowse = StartPendingPurchaseBrowse();
			DrnInventoryBrowser.Tick();
			var refresh = GameManager.InventoryBrowseRequest;
			check( refresh != firstBrowse && GameManager.LastInventoryBrowseRange == oldFilter && DrnInventoryBrowser.Busy,
				"a purchase completed during the first browse refreshes the accepted range once it settles" );
			GameManager.DeliverInventoryBrowse( refresh, 8, purchased, oldFilter.Offset );
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == refresh && DrnInventoryBrowser.Available
				&& DrnInventoryBrowser.Find( purchased.Id ) == purchased,
				"the authoritative refresh supplies the purchased quantity without another request" );

			var retiringBrowse = StartPendingPurchaseBrowse();
			Bind( replacement );
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == retiringBrowse && !DrnInventoryBrowser.Busy
				&& !DrnInventoryBrowser.Available && DrnInventoryBrowser.Revision == -1
				&& DrnInventoryBrowser.Rows.Count == 0 && DrnInventoryBrowser.Categories.Count == 0
				&& DrnInventoryBrowser.Total == 0 && DrnInventoryBrowser.Query == "",
				"same-ID owner replacement after the browse settles drops the purchase refresh before Tick can send it" );
			check( DrnInventoryBrowser.Read( newFilter.Offset, newFilter.Query, newFilter.Category, newFilter.Sort ),
				"the replacement owner can browse without waiting for the prior owner's refresh" );
			var replacementBrowse = GameManager.InventoryBrowseRequest;
			GameManager.DeliverInventoryBrowse( replacementBrowse, 1, favorite );
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == replacementBrowse && DrnInventoryBrowser.Available
				&& DrnInventoryBrowser.Find( favorite.Id ) == favorite && DrnInventoryBrowser.Find( original.Id ) == null,
				"only the replacement owner's explicit browse supplies its inventory" );

			var olderBrowse = StartPendingPurchaseBrowse();
			check( DrnInventoryBrowser.Read( newFilter.Offset, newFilter.Query, newFilter.Category, newFilter.Sort ),
				"a newer explicit filter read starts before the deferred purchase refresh" );
			var newerBrowse = GameManager.InventoryBrowseRequest;
			check( newerBrowse != olderBrowse && GameManager.LastInventoryBrowseRange == newFilter,
				"the explicit read sends the new search, category, sort and first-page range" );
			GameManager.DeliverInventoryBrowse( newerBrowse, 8, favorite );
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == newerBrowse && DrnInventoryBrowser.Available
				&& DrnInventoryBrowser.Query == newFilter.Query && DrnInventoryBrowser.Category == newFilter.Category
				&& DrnInventoryBrowser.Sort == newFilter.Sort && DrnInventoryBrowser.Offset == newFilter.Offset
				&& DrnInventoryBrowser.Find( favorite.Id ) == favorite && DrnInventoryBrowser.Find( original.Id ) == null,
				"the newer filter satisfies the queued refresh without replaying it or restoring the older filter" );
		}
		finally
		{
			DrnInventoryBrowser.Reset();
			(GameManager.Current, Game.ActiveScene, Connection.Local, Connection.All, Player.Local,
				RealTime.NowDouble, Game.IsOnMenu, Game.IsMainMenuVisible, GameManager.InventoryBrowseRequest, GameManager.LastInventoryBrowseRange) = scope;
		}
	}
}
