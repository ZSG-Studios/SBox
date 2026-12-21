using DarkRPNext;
using DarkRPNext.Client;

public sealed partial class GameManager
{
	internal const int InventoryBrowseMax = DrnInventoryWire.MaxPage;
	internal static Guid InventoryBrowseRequest { get; set; }
	internal static (int Offset, int Count, string Query, string Category, DrnInventorySort Sort) LastInventoryBrowseRange { get; set; }
	internal static event Action<Guid, long, int, int, IReadOnlyList<DrnInventoryRow>, IReadOnlyList<string>, string> InventoryBrowseReply;

	internal static bool BrowseInventoryRange( Guid request, int offset, int count, string query, string category, DrnInventorySort sort )
	{
		InventoryBrowseRequest = request;
		LastInventoryBrowseRange = (offset, count, query, category, sort);
		return true;
	}

	internal static void DeliverInventoryBrowse( Guid request, long revision, DrnInventoryRow row, int offset = 0 ) =>
		InventoryBrowseReply?.Invoke( request, revision, offset, offset + 1, new[] { row }, new[] { row.Category }, "" );
}

namespace DarkRPNext.Client
{
	internal static partial class DrnInventoryBrowser
	{
		private static bool DevAnswer( ref long revision, ref int total, ref IReadOnlyList<DrnInventoryRow> rows, ref string status ) => false;
	}
}

internal static class InventoryBrowserChecks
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
			DrnInventoryBrowser.Reset();

			var oldOwner = new Connection( 2401 );
			var newOwner = new Connection( 2402 ) { Id = oldOwner.Id };
			void Bind( Connection owner, Player pawn )
			{
				Connection.Local = owner;
				Connection.All = [owner];
				Player.Local = pawn;
			}
			Player Pawn( Connection owner ) => new() { Owner = owner, GameObject = new( true, "Inventory QA pawn" ) };

			var oldRow = new DrnInventoryRow( "qa.old", 1, 0, "Old account item", DrnItemCategories.Gear,
				DrnItemActions.None, "", DrnItemFlags.None, 0, "" );
			var newRow = oldRow with { Id = "qa.new", Name = "New account item" };
			bool Read( string query ) => DrnInventoryBrowser.Read( 0, query, "", DrnInventorySort.Name );
			bool Empty() => DrnInventoryBrowser.Revision == -1 && !DrnInventoryBrowser.Available
				&& DrnInventoryBrowser.Rows.Count == 0 && DrnInventoryBrowser.Categories.Count == 0 && DrnInventoryBrowser.Total == 0;

			Bind( oldOwner, Pawn( oldOwner ) );
			check( Read( "old page" ), "inventory starts a read for the original account" );
			GameManager.DeliverInventoryBrowse( GameManager.InventoryBrowseRequest, 7, oldRow );
			check( DrnInventoryBrowser.Available && DrnInventoryBrowser.Find( oldRow.Id ) == oldRow,
				"inventory presents the original account's accepted rows" );
			RealTime.NowDouble += 1;
			check( Read( "old pending" ), "inventory starts an in-flight request before account turnover" );
			var oldRequest = GameManager.InventoryBrowseRequest;

			Bind( newOwner, Pawn( newOwner ) );
			check( Read( "new page" ) && Empty() && DrnInventoryBrowser.Busy && DrnInventoryBrowser.Query == "new page"
				&& GameManager.InventoryBrowseRequest != oldRequest,
				"same-manager account turnover clears rows before Tick and reads without the old throttle" );
			var newRequest = GameManager.InventoryBrowseRequest;
			GameManager.DeliverInventoryBrowse( oldRequest, 8, oldRow );
			check( Empty() && DrnInventoryBrowser.Busy, "the retired account reply leaves the replacement request pending" );
			GameManager.DeliverInventoryBrowse( newRequest, 1, newRow );
			check( DrnInventoryBrowser.Available && DrnInventoryBrowser.Revision == 1
				&& DrnInventoryBrowser.Find( newRow.Id ) == newRow && DrnInventoryBrowser.Find( oldRow.Id ) == null,
				"the replacement account accepts its own lower revision" );

			RealTime.NowDouble += 1;
			check( Read( "old pawn pending" ), "inventory starts a read before same-account pawn turnover" );
			var oldPawnRequest = GameManager.InventoryBrowseRequest;
			Bind( newOwner, Pawn( newOwner ) );
			GameManager.DeliverInventoryBrowse( oldPawnRequest, 2, oldRow );
			check( DrnInventoryBrowser.Find( oldRow.Id ) == null,
				"matching reply from a retired pawn is ignored even before Tick" );
			DrnInventoryBrowser.Tick();
			check( Empty() && !DrnInventoryBrowser.Busy && Read( "new pawn" ),
				"pawn turnover resets the stale page and lets the new pawn read immediately" );
			var newPawnRequest = GameManager.InventoryBrowseRequest;
			GameManager.DeliverInventoryBrowse( newPawnRequest, 2, newRow );
			check( DrnInventoryBrowser.Available && DrnInventoryBrowser.Revision == 2
				&& DrnInventoryBrowser.Find( newRow.Id ) == newRow, "new pawn accepts its own matching reply" );

			RealTime.NowDouble += 1;
			check( Read( "late" ), "inventory starts a request that will exceed its deadline" );
			var lateRequest = GameManager.InventoryBrowseRequest;
			RealTime.NowDouble += 6;
			GameManager.DeliverInventoryBrowse( lateRequest, 3, oldRow );
			check( DrnInventoryBrowser.Revision != 3 && DrnInventoryBrowser.Find( oldRow.Id ) == null,
				"matching reply at the deadline cannot replace the inventory snapshot before Tick" );
			DrnInventoryBrowser.Tick();
			check( !DrnInventoryBrowser.Busy && Read( "retry" ), "an expired inventory read can be retried" );
			GameManager.DeliverInventoryBrowse( GameManager.InventoryBrowseRequest, 4, newRow );
			check( DrnInventoryBrowser.Available && DrnInventoryBrowser.Revision == 4,
				"inventory accepts the fresh reply after timing out the old request" );
			var session = DrnInventoryBrowser.Session;
			DrnInventoryBrowser.Tick();
			check( DrnInventoryBrowser.Session == session && DrnInventoryBrowser.Query == "retry"
				&& DrnInventoryBrowser.Find( newRow.Id ) == newRow, "a stable session retains filters and rows" );
			newOwner.SteamId = new( 2403 );
			check( DrnInventoryBrowser.Find( newRow.Id ) == null && Empty() && DrnInventoryBrowser.Query == "",
				"item art lookup forgets the old account before the inventory ticks" );
			check( Read( "retiring" ), "rebound account can browse immediately" );
			newOwner.IsActive = false;
			GameManager.DeliverInventoryBrowse( GameManager.InventoryBrowseRequest, 5, oldRow );
			check( Empty() && !DrnInventoryBrowser.Busy && !DrnInventoryBrowser.Reload(),
				"an inactive connection cannot consume a reply or reload the old filter" );

			Bind( oldOwner, Pawn( oldOwner ) );
			var offset = DrnInventoryBrowser.PageSize;
			var page = (Offset: offset, Count: DrnInventoryBrowser.PageSize, Query: "gear",
				Category: DrnItemCategories.Gear, Sort: DrnInventorySort.QuantityDescending);
			bool ReadGear() => DrnInventoryBrowser.Read( page.Offset, page.Query, page.Category, page.Sort );
			check( ReadGear(), "inventory starts a filtered browse beyond the first page" );
			var beforeRefresh = GameManager.InventoryBrowseRequest;
			var purchasedRow = oldRow with { Quantity = 2 };
			DrnInventoryBrowser.Reload();
			DrnInventoryBrowser.Reload();
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == beforeRefresh && DrnInventoryBrowser.Busy,
				"repeated refreshes never overlap a pending browse" );
			GameManager.DeliverInventoryBrowse( beforeRefresh, 7, oldRow, offset );
			check( GameManager.InventoryBrowseRequest == beforeRefresh && DrnInventoryBrowser.Offset == offset,
				"receiving the pending page accepts its offset and defers the queued refresh to Tick" );
			DrnInventoryBrowser.Tick();
			var refreshed = GameManager.InventoryBrowseRequest;
			check( refreshed != beforeRefresh && GameManager.LastInventoryBrowseRange == page && DrnInventoryBrowser.Busy,
				"one queued refresh keeps the accepted page offset, search, category and sort" );
			GameManager.DeliverInventoryBrowse( refreshed, 8, purchasedRow, offset );
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == refreshed && DrnInventoryBrowser.Find( purchasedRow.Id ) == purchasedRow,
				"repeated refreshes coalesce and the authoritative result replaces the previous quantity" );

			check( ReadGear(), "inventory starts a browse to exercise the local pace window" );
			var paced = GameManager.InventoryBrowseRequest;
			GameManager.DeliverInventoryBrowse( paced, 8, purchasedRow, offset );
			DrnInventoryBrowser.Reload();
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == paced && !DrnInventoryBrowser.Busy,
				"refresh waits for pacing even after the prior browse has settled" );
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Tick();
			var afterPace = GameManager.InventoryBrowseRequest;
			check( afterPace != paced && GameManager.LastInventoryBrowseRange == page,
				"the first eligible Tick sends the paced refresh for the accepted page" );
			GameManager.DeliverInventoryBrowse( afterPace, 8, purchasedRow, offset );
			RealTime.NowDouble += 1;
			GameManager.Current.DeliverPurchaseResult( oldOwner.Id, Guid.NewGuid(), false, "Not enough money." );
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == afterPace && !DrnInventoryBrowser.Busy,
				"a refused purchase does not refresh the inventory" );
			GameManager.Current.DeliverPurchaseResult( oldOwner.Id, Guid.NewGuid(), true, "Bought." );
			DrnInventoryBrowser.Tick();
			var afterPurchase = GameManager.InventoryBrowseRequest;
			check( afterPurchase != afterPace && GameManager.LastInventoryBrowseRange == page && DrnInventoryBrowser.Busy,
				"a completed purchase refreshes the current page through the existing result event" );

			DrnInventoryBrowser.Reload();
			var replacement = new Connection( 2404 ) { Id = oldOwner.Id };
			Bind( replacement, Pawn( replacement ) );
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Tick();
			GameManager.DeliverInventoryBrowse( afterPurchase, 9, purchasedRow, offset );
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == afterPurchase && Empty() && !DrnInventoryBrowser.Busy,
				"same-ID owner turnover discards both the pending reply and queued refresh" );
			check( Read( "replacement" ), "replacement owner can issue an independent browse" );
			var replacementRequest = GameManager.InventoryBrowseRequest;
			GameManager.DeliverInventoryBrowse( replacementRequest, 1, newRow );
			RealTime.NowDouble += 1;
			DrnInventoryBrowser.Tick();
			check( GameManager.InventoryBrowseRequest == replacementRequest && DrnInventoryBrowser.Find( newRow.Id ) == newRow,
				"queued work from the prior owner cannot refresh the replacement page" );
		}
		finally
		{
			DrnInventoryBrowser.Reset();
			(GameManager.Current, Game.ActiveScene, Connection.Local, Connection.All, Player.Local,
				RealTime.NowDouble, Game.IsOnMenu, Game.IsMainMenuVisible, GameManager.InventoryBrowseRequest, GameManager.LastInventoryBrowseRange) = scope;
		}
	}
}
