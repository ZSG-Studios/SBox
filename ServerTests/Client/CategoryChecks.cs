using DarkRPNext;
using DarkRPNext.Client;

public sealed partial class GameManager
{
	internal static void DeliverInventoryCategoryPage( long revision, int offset, int total,
		IReadOnlyList<DrnInventoryRow> rows, IReadOnlyList<string> categories, string status = "" ) =>
		InventoryBrowseReply?.Invoke( InventoryBrowseRequest, revision, offset, total, rows, categories, status );
}

internal static class CategoryChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var saved = (GameManager.Current, Game.ActiveScene, Connection.Local, Connection.All, Player.Local,
			RealTime.NowDouble, Game.IsOnMenu, Game.IsMainMenuVisible, GameManager.InventoryBrowseRequest);
		try
		{
			Game.ActiveScene = new();
			GameManager.Current = new();
			Game.IsOnMenu = Game.IsMainMenuVisible = false;
			Connection.Local = new Connection( 2410 );
			Connection.All = [Connection.Local];
			Player.Local = new Player { Owner = Connection.Local, GameObject = new( true, "Inventory category QA pawn" ) };
			RealTime.NowDouble = 10;
			DrnInventoryBrowser.Reset();

			const string query = "favorite vest";
			const string filter = DrnInventoryFilters.Favorites;
			const DrnInventorySort sort = DrnInventorySort.QuantityDescending;
			var pageSize = DrnInventoryBrowser.PageSize;
			check( DrnInventoryBrowser.Read( 0, query, filter, sort ), "inventory starts a filtered Favorites read" );
			string[] firstCategories = [DrnItemCategories.Armor, DrnItemCategories.Materials];
			GameManager.DeliverInventoryCategoryPage( 7, 0, 0, [], firstCategories );
			check( DrnInventoryBrowser.Available && DrnInventoryBrowser.Rows.Count == 0 && DrnInventoryBrowser.Total == 0
				&& DrnInventoryBrowser.Category == filter && DrnInventoryBrowser.Query == query
				&& DrnInventoryBrowser.Categories.SequenceEqual( firstCategories ),
				"an empty Favorites page keeps the host's categories for the full inventory" );

			RealTime.NowDouble += 1;
			check( DrnInventoryBrowser.Read( pageSize, query, filter, sort ), "inventory requests a later Favorites page" );
			var row = new DrnInventoryRow( "qa.vest", 1, 0, "Favorite vest", DrnItemCategories.Armor,
				DrnItemActions.None, "", DrnItemFlags.Favorite, 0, "" );
			string[] nextCategories = [DrnItemCategories.Weapons, DrnItemCategories.Armor];
			GameManager.DeliverInventoryCategoryPage( 8, pageSize, pageSize + 1, [row], nextCategories );
			check( DrnInventoryBrowser.Available && DrnInventoryBrowser.Offset == pageSize
				&& DrnInventoryBrowser.Total == pageSize + 1 && DrnInventoryBrowser.Rows.SequenceEqual( [row] )
				&& DrnInventoryBrowser.Categories.SequenceEqual( nextCategories ),
				"a valid reply replaces the prior categories and page" );

			RealTime.NowDouble += 1;
			check( DrnInventoryBrowser.Reload(), "inventory starts a reload of the populated Favorites page" );
			const string unavailable = "Inventory unavailable";
			GameManager.DeliverInventoryCategoryPage( -1, 0, 0, [], [], unavailable );
			check( !DrnInventoryBrowser.Available && !DrnInventoryBrowser.Busy && DrnInventoryBrowser.Revision == -1
				&& DrnInventoryBrowser.Categories.Count == 0 && DrnInventoryBrowser.Rows.Count == 0
				&& DrnInventoryBrowser.Offset == 0 && DrnInventoryBrowser.Total == 0 && DrnInventoryBrowser.Status == unavailable
				&& DrnInventoryBrowser.Query == query && DrnInventoryBrowser.Category == filter && DrnInventoryBrowser.Sort == sort,
				"a failed reply clears the cached page and categories but preserves the explicit filter for retry" );

			RealTime.NowDouble += 1;
			check( DrnInventoryBrowser.Reload() && DrnInventoryBrowser.Query == query
				&& DrnInventoryBrowser.Category == filter && DrnInventoryBrowser.Sort == sort,
				"retry retains the explicit search, Favorites filter and sort" );
			GameManager.DeliverInventoryCategoryPage( 9, 0, 1, [row], [DrnItemCategories.Armor] );
			check( DrnInventoryBrowser.Available && DrnInventoryBrowser.Offset == 0 && DrnInventoryBrowser.Status == ""
				&& DrnInventoryBrowser.Categories.SequenceEqual( [DrnItemCategories.Armor] ),
				"retry restores categories from the new reply" );
		}
		finally
		{
			DrnInventoryBrowser.Reset();
			(GameManager.Current, Game.ActiveScene, Connection.Local, Connection.All, Player.Local,
				RealTime.NowDouble, Game.IsOnMenu, Game.IsMainMenuVisible, GameManager.InventoryBrowseRequest) = saved;
		}
	}
}
