using DarkRPNext.Client;

// Offline checks for the Shop rail page logic (DrnShopPage.razor.cs, compiled for real).
// The Razor markup is not rendered here; this covers the listing parser, paced paging and retries,
// tabs and filters, the wallet and limit guards, quote replies and expiry, refusals, purchase results,
// cancellation and the reply events, and cash and bank on banking servers (UI Commerce 31600c6).
public sealed partial class GameManager
{
	internal static readonly List<(string Term, int Page, Guid Token)> ShopListingReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void FetchShopListing( string term, int page, Guid token, bool capture = true ) =>
		ShopListingReads.Add( (term, page, token) );
	internal void DeliverShopListing( Guid player, Guid token, int page, bool hasNext, string payload ) =>
		ReceiveShopListing( player, token, page, hasNext, payload );
	internal void DeliverShopRefusal( Guid player, Guid request, string message ) =>
		ReceiveShopRefusal( player, request, message );
	internal void DeliverPurchaseResult( Guid player, Guid code, bool completed, string message ) =>
		ReceivePurchaseResult( player, code, completed, message );
#if SHOP_QUANTITY_CHECKS
	// Quantity lane links the real page partial and shared quantity RPC. Capture only the RPC's dev transport.
	internal static readonly List<(string Id, int Units, Guid Request)> ShopQuantityRequests = [];
	partial void DevShopQuantityReview( Connection caller, string productId, int quantity, Guid request )
	{
		ShopQuantityRequests.Add( (productId, quantity, request) );
		ShopReviews.Add( (productId, request) );
	}
	internal void DeliverShopQuantity( Guid player, Guid request, Guid code, int units, int max, long total ) =>
		ReceiveShopQuantity( player, request, code, units, max, total );
#endif
}

namespace DarkRPNext.Client
{
	public partial class DrnShopPage
	{
		private const string Catalogue = "pack.water\tWater\t5\t0\t0\tfeatured\npack.radio\tRadio\t150\t1\t1\t\npack.kit\tMedkit\t40\t3\t1\tfeatured";

		internal static void Run( Action<bool, string> check )
		{
			var saved = (Game.ActiveScene, GameManager.Current, Connection.Local, Connection.All, RealTime.NowDouble,
				GameManager.LocalHudEconomy);
			try
			{
				var parsed = Parse( "pack.a\t A \t10\t2\t1\tfood\nBad.id\tX\t1\t0\t0\npack.b\t\t1\t0\t0\npack.c\tC\t0\t0\t0\n"
					+ "pack.d\tD\t-1\t0\t0\npack.e\tE\t1\tx\t0\npack.f\tF\t1\t0\npack.g\tG\t7\t0\t0" ).ToList();
				check( parsed.Count == 2 && parsed[0] == new Product( "pack.a", "A", 10, 2, 1, "food" )
					&& parsed[1] == new Product( "pack.g", "G", 7, 0, 0, "" ) && !Parse( null ).Any() && !Parse( "" ).Any(),
					"the listing parser keeps valid rows, trims names and skips bad ids, names, costs and short rows" );

				Game.ActiveScene = new();
				var manager = GameManager.Current = new();
				Connection.Local = null;
				var page = new DrnShopPage();
				check( page.PageState == DrnPage.Status.Error && page.StateTitle == "Not connected"
					&& page.StateDetail == "Join a server to shop.", "without a connection the page shows Not connected" );

				var local = Connection.Local = new( 76561198000000001 ) { DisplayName = "Local" };
				Connection.All = [local];
				RealTime.NowDouble = 2000;
				void DeliverQuote( Guid request, string product, int cost, Guid code, bool throughEvent = false )
				{
#if SHOP_QUANTITY_CHECKS
					manager.DeliverShopQuantity( local.Id, request, code, 1, 1, cost );
#endif
					if ( throughEvent ) manager.DeliverShopReview( local.Id, request, product, cost, code );
					else page.ReceiveReview( request, product, cost, code );
				}

				GameManager.LocalHudEconomy = (100, null, null);
				GameManager.ShopListingReads.Clear();
				page.Tick();
				check( page.PageState == DrnPage.Status.Loading && GameManager.ShopListingReads.Count == 1,
					"an eligible first tick reads page 1 while showing Loading" );
				var first = GameManager.ShopListingReads.Single();
				check( first.Term == "" && first.Page == 1 && first.Token == page.token && first.Token != Guid.Empty,
					"the immediate first read uses an empty term and a fresh token" );

				manager.DeliverShopListing( local.Id, first.Token, 1, true, "pack.water\tWater\t5\t0\t0\tfeatured" );
				page.Tick();
				check( page.products.Count == 0 && page.PageState == DrnPage.Status.Loading && GameManager.ShopListingReads.Count == 1,
					"a page with more to come is held back and the next page waits for the gap" );
				RealTime.NowDouble += 0.31;
				page.Tick();
				var second = GameManager.ShopListingReads.Last();
				check( GameManager.ShopListingReads.Count == 2 && second.Page == 2 && second.Token != first.Token,
					"page 2 is read after the gap with a new token" );
				page.ReceivePage( Guid.NewGuid(), 2, false, Catalogue );
				page.ReceivePage( second.Token, 3, false, Catalogue );
				check( page.products.Count == 0, "a reply for another token or page is ignored" );
				manager.DeliverShopListing( local.Id, second.Token, 2, false, Catalogue );
				check( page.products.Select( p => p.Id ).SequenceEqual( ["pack.water", "pack.radio", "pack.kit"] )
					&& page.PageState == DrnPage.Status.Ready && !page.loading,
					"the last page swaps in the whole catalogue once, without duplicates" );

				check( page.Tabs.Select( t => t.Id ).SequenceEqual( ["all", "featured"] )
					&& page.Tabs.Select( t => t.Label ).SequenceEqual( ["All", "Featured"] ), "tabs are All plus each category, titled" );
				page.category = "FEATURED";
				check( page.Visible.Select( p => p.Id ).SequenceEqual( ["pack.water", "pack.kit"] ), "a category tab ignores case" );
				page.filter = " med ";
				check( page.Visible.Single().Id == "pack.kit", "the search trims and ignores case" );
				page.filter = "";
				page.category = All;

				var water = page.products[0];
				var radio = page.products[1];
				var kit = page.products[2];
				check( Facts( water ) == "$5 each" && Facts( radio ) == "$150 each · You own 1 of 1" && Facts( kit ) == "$40 each · You own 1 of 3"
					&& Facts( water with { Owned = 2 } ) == "$5 each · You own 2", "facts show the price and what you own" );
				// 3c0ee8d: food and drink append Survival's restore amounts, each only when above zero.
				check( Facts( water with { Id = "drn.apple", Owned = 2, Limit = 20 } ) == "$5 each · You own 2 of 20 · +15 Food · +5 Water"
					&& Facts( water with { Id = "drn.soda" } ) == "$5 each · +25 Water · +15 Stamina"
					&& Facts( water with { Id = "drn.coffee", Owned = 1 } ) == "$5 each · You own 1 · +15 Water · +40 Stamina"
					&& Facts( radio with { Id = "pack.radio" } ) == "$150 each · You own 1 of 1",
					"consumable facts add only the restore amounts above zero, other items no suffix" );
				page.Select( radio );
				check( !page.CanReview( radio ) && page.StatusLine( radio ) == "You already have the most you can hold.",
					"a product at its limit cannot be bought" );
				GameManager.LocalHudEconomy = (30, null, null);
				check( !page.CanReview( kit ) && page.StatusLine( kit ) == "Not enough money in your wallet." && page.CanReview( water ),
					"a product above the wallet cannot be bought" );
				GameManager.LocalHudEconomy = default;
				check( page.CanReview( kit ), "an unknown wallet leaves the decision to the host" );
				GameManager.LocalHudEconomy = (100, null, null);

				// Banking (UI Commerce 31600c6): cash and bank, cash first, by the host's Purchase.CashShare rule.
				check( page.WalletLine == "Wallet $100" && SplitLine( 40 ) == "", "with one balance the subtitle is the wallet and no split is shown" );
				GameManager.LocalBankBalances = (30, 20);
				check( page.WalletLine == "Cash $30 · Bank $20 · Cash first, then bank" && page.CanReview( kit ) && page.StatusLine( kit ) == null,
					"with banking the subtitle shows cash and bank, and a price within cash plus bank can be bought" );
				GameManager.LocalBankBalances = (10, 20);
				check( !page.CanReview( kit ) && page.StatusLine( kit ) == "Not enough cash and bank money." && page.CanReview( water ),
					"a price above cash plus bank cannot be bought and says so" );
				GameManager.LocalBankBalances = (30, 20);
				check( SplitLine( 5 ) == " · From cash" && SplitLine( 30 ) == " · From cash" && SplitLine( 40 ) == " · $30 cash + $10 bank"
					&& SplitLine( 0 ) == "", "the split takes cash first and the rest from the bank" );
				page.review = new Review( Guid.NewGuid(), Guid.NewGuid(), "pack.kit", 40, RealTime.NowDouble + 30 );
				check( page.StatusLine( kit ) == "Quote held for 30 s · $30 cash + $10 bank", "a held quote ends with how it will be paid" );
				page.review = null;
				GameManager.LocalBankBalances = (0, 100);
				check( SplitLine( 5 ) == " · From bank", "with no cash the whole price comes from the bank" );
				GameManager.LocalBankBalances = (null, 100);
				check( SplitLine( 5 ) == "", "no split without a cash balance" );
				GameManager.LocalBankBalances = default;

				page.Select( kit );
				var reviews = GameManager.ShopReviews.Count;
				page.RequestReview( radio );
				check( GameManager.ShopReviews.Count == reviews && !page.waiting, "Buy on a product at its limit sends nothing" );
				page.RequestReview( kit );
				check( GameManager.ShopReviews.Count == reviews + 1 && GameManager.ShopReviews.Last() == ("pack.kit", page.pendingRequest)
					&& page.waiting, "Buy asks the host for a quote for that exact product" );
				page.RequestReview( kit );
				check( GameManager.ShopReviews.Count == reviews + 1, "a second Buy waits for the first reply" );
				RealTime.NowDouble += 7;
				page.Tick();
				check( !page.waiting && DrnNotify.Shown[^1].Title == "The server didn't quote this item. Check your balance and limit.",
					"no quote within 6 s ends the wait with a message" );

				page.RequestReview( kit );
				var code = Guid.NewGuid();
				DeliverQuote( Guid.NewGuid(), "pack.kit", 40, code, throughEvent: true );
				check( page.waiting && page.review == null, "a quote for another request is ignored" );
				DeliverQuote( page.pendingRequest, "pack.kit", 40, code, throughEvent: true );
				check( page.review is { } quote && quote.Code == code && quote.Cost == 40 && !page.waiting
					&& page.StatusLine( kit ) == "Quote held for 30 s" && !page.CanReview( water ),
					"the host's quote reaches the page and holds for 30 s" );
				RealTime.NowDouble += 31;
				page.Tick();
				check( page.review == null && DrnNotify.Shown[^1].Title == "That quote expired. Buy again for a new one.", "an expired quote is cleared" );

				var cancels = GameManager.ShopCancellations.Count;
				page.RequestReview( kit );
				var other = Guid.NewGuid();
				page.Select( water );
				DeliverQuote( page.pendingRequest, "pack.kit", 40, other );
				check( page.review == null && GameManager.ShopCancellations.Count == cancels + 1 && GameManager.ShopCancellations.Last() == other,
					"a quote that arrives after picking another product is cancelled" );

				page.Select( kit );
				page.RequestReview( kit );
				var held = Guid.NewGuid();
				DeliverQuote( page.pendingRequest, "pack.kit", 40, held );
				page.Select( water );
				check( page.review == null && GameManager.ShopCancellations.Last() == held && page.selectedId == "pack.water",
					"picking another product cancels the open quote" );

				page.RequestReview( water );
				var reads = GameManager.ShopListingReads.Count;
				manager.DeliverShopRefusal( local.Id, page.pendingRequest, "Limit reached. Check rp_shop." );
				RealTime.NowDouble += 0.31;
				page.Tick();
				check( !page.waiting && DrnNotify.Shown[^1].Title == "Limit reached." && DrnNotify.Shown[^1].Kind == DrnNotifyKind.Warning && GameManager.ShopListingReads.Count == reads + 1,
					"a refusal shows the host's reason without console text and reloads the listing" );
				manager.DeliverShopListing( local.Id, GameManager.ShopListingReads.Last().Token, 1, false, Catalogue );

				var confirmations = GameManager.ShopConfirmations.Count;
				page.RequestReview( water );
				var buy = Guid.NewGuid();
				DeliverQuote( page.pendingRequest, "pack.water", 5, buy );
				page.ConfirmReview();
				check( GameManager.ShopConfirmations.Count == confirmations + 1 && GameManager.ShopConfirmations.Last() == buy.ToString( "N" )
					&& page.review == null && page.StatusLine( water ) == "Buying…", "Confirm sends that exact code once" );
				manager.DeliverPurchaseResult( local.Id, Guid.NewGuid(), true, "" );
				check( page.StatusLine( water ) == "Buying…", "a result for another code is ignored" );
				reads = GameManager.ShopListingReads.Count;
				manager.DeliverPurchaseResult( local.Id, buy, true, "Bought." );
				RealTime.NowDouble += 0.31;
				page.Tick();
				check( DrnNotify.Shown[^1].Title == "Bought Water." && DrnNotify.Shown[^1].Kind == DrnNotifyKind.Money
					&& GameManager.ShopListingReads.Count == reads + 1, "a completed purchase names the product and reloads owned counts" );
				manager.DeliverShopListing( local.Id, GameManager.ShopListingReads.Last().Token, 1, false, Catalogue );

				page.RequestReview( water );
				var refused = Guid.NewGuid();
				DeliverQuote( page.pendingRequest, "pack.water", 5, refused );
				page.ConfirmReview();
				manager.DeliverPurchaseResult( local.Id, refused, false, "Not enough money. See rp_inventory." );
				check( DrnNotify.Shown[^1].Title == "Not enough money." && DrnNotify.Shown[^1].Kind == DrnNotifyKind.Warning,
					"a refused purchase keeps the host's reason" );

				page.RequestReview( water );
				var silent = Guid.NewGuid();
				DeliverQuote( page.pendingRequest, "pack.water", 5, silent );
				page.ConfirmReview();
				RealTime.NowDouble += 7;
				page.Tick();
				check( DrnNotify.Shown[^1].Title == "No answer from the server. Check your inventory before buying again.",
					"no result within 6 s says to check the inventory" );

				page.RequestReview( water );
				var stale = Guid.NewGuid();
				DeliverQuote( page.pendingRequest, "pack.water", 5, stale );
				RealTime.NowDouble += QuoteSeconds + 1;
				confirmations = GameManager.ShopConfirmations.Count;
				page.ConfirmReview();
				check( GameManager.ShopConfirmations.Count == confirmations && DrnNotify.Shown[^1].Title == "That quote expired. Buy again for a new one.",
					"Confirm on an expired quote sends nothing" );

				page.RequestReview( water );
				var dropped = Guid.NewGuid();
				DeliverQuote( page.pendingRequest, "pack.water", 5, dropped );
				var told = DrnNotify.Shown.Count;
				page.CancelReview();
				check( page.review == null && DrnNotify.Shown.Count == told && GameManager.ShopCancellations.Last() == dropped,
					"Cancel withdraws that exact quote" );

				page.category = "featured";
				page.selectedId = "pack.radio";
				page.Reload();
				RealTime.NowDouble += 0.31;
				page.Tick();
				manager.DeliverShopListing( local.Id, GameManager.ShopListingReads.Last().Token, 1, false, "pack.water\tWater\t5\t0\t0\t" );
				check( page.selectedId == null && page.category == All && page.products.Count == 1,
					"a reload drops a product and a category that are no longer listed" );

				page.Reload();
				RealTime.NowDouble += 0.31;
				page.Tick();
				reads = GameManager.ShopListingReads.Count;
				for ( var i = 0; i < 3; i++ )
				{
					RealTime.NowDouble += 2.1;
					page.Tick();
					RealTime.NowDouble += 0.31;
					page.Tick();
				}
				check( GameManager.ShopListingReads.Count == reads + 2 && !page.loading && !page.failed && page.products.Count == 1,
					"an unanswered refresh is asked twice more, then keeps the catalogue it has" );

				var empty = new DrnShopPage();
				empty.Tick();
				for ( var i = 0; i < 4; i++ )
				{
					RealTime.NowDouble += 2.1;
					empty.Tick();
					RealTime.NowDouble += 0.31;
					empty.Tick();
				}
				check( empty.failed && empty.PageState == DrnPage.Status.Error && empty.StateTitle == "The shop didn't load"
					&& empty.StateDetail == "The server didn't answer.", "a first load with no answer shows the error state" );
				empty.Reload();
				RealTime.NowDouble += 0.31;
				empty.Tick();
				manager.DeliverShopListing( local.Id, GameManager.ShopListingReads.Last().Token, 1, false, "" );
				check( empty.PageState == DrnPage.Status.Empty && empty.StateTitle == "Nothing for sale"
					&& empty.StateDetail == "This server lists no products.", "Retry then an empty listing shows Nothing for sale" );

				var closingProduct = page.products.Single();
				page.Select( closingProduct );
				var priorRequest = page.pendingRequest;
				page.RequestReview( closingProduct );
				check( page.waiting && page.pendingRequest != priorRequest, "closing fixture requests a quote for the current selected listing row" );
				var open = Guid.NewGuid();
				DeliverQuote( page.pendingRequest, closingProduct.Id, closingProduct.Cost, open );
				check( page.review?.Code == open, "closing fixture holds the quote before deletion" );
				cancels = GameManager.ShopCancellations.Count;
				page.OnDeleted();
				check( page.review == null && GameManager.ShopCancellations.Count == cancels + 1
					&& GameManager.ShopCancellations.Last() == open, "closing the page cancels an open quote" );
				var late = page.pendingRequest;
				page.waiting = true;
				manager.DeliverShopReview( local.Id, late, "pack.water", 5, Guid.NewGuid() );
				check( page.review == null && page.waiting, "a closed page no longer listens for quotes" );
#if SHOP_QUANTITY_CHECKS
				CheckQuantityAndSplit( manager, local, check );
#endif
				CheckListingRemount( check );
			}
			finally
			{
				GameManager.LocalBankBalances = default;
				(Game.ActiveScene, GameManager.Current, Connection.Local, Connection.All, RealTime.NowDouble,
					GameManager.LocalHudEconomy) = saved;
			}
		}

		private static void CheckListingRemount( Action<bool, string> check )
		{
			var manager = GameManager.Current = new();
			var account = 76561198000000001L;
			var local = Connection.Local = new( account );
			Connection.All = [local];
			RealTime.NowDouble = 3000;
			GameManager.ShopListingReads.Clear();

			var before = new DrnShopPage();
			before.Tick();
			var first = GameManager.ShopListingReads.Single();
			before.OnDeleted();
			var remounted = new DrnShopPage();
			RealTime.NowDouble = 3000.1;
			remounted.Tick();
			check( GameManager.ShopListingReads.Count == 1 && remounted.loading && remounted.token == Guid.Empty,
				"same-viewer remount does not send again inside the shared pacing window" );
			RealTime.NowDouble = 3000.251;
			remounted.Tick();
			var dropped = GameManager.ShopListingReads.Last();
			check( GameManager.ShopListingReads.Count == 2 && dropped.Token != first.Token,
				"remount sends at the end of the viewer wait with a new correlation token" );
			manager.DeliverShopListing( local.Id, first.Token, 1, false, Catalogue );
			check( before.products.Count == 0 && remounted.products.Count == 0 && remounted.loading,
				"late first-mount reply cannot fill either the retired page or its replacement" );

			// Simulate a host that silently drops the remount's first read.
			RealTime.NowDouble = 3002.1;
			remounted.Tick();
			check( GameManager.ShopListingReads.Count == 2, "a dropped read does not retry before the reply deadline" );
			RealTime.NowDouble = 3002.3;
			remounted.Tick();
			RealTime.NowDouble = 3002.65;
			remounted.Tick();
			var retry = GameManager.ShopListingReads.Last();
			manager.DeliverShopListing( local.Id, dropped.Token, 1, false, Catalogue );
			check( GameManager.ShopListingReads.Count == 3 && retry.Token != dropped.Token && remounted.products.Count == 0 && remounted.loading,
				"the timed retry uses a fresh token and rejects the delayed earlier response" );

			var replacement = Connection.Local = new( account ) { Id = local.Id };
			Connection.All = [replacement];
			var replaced = new DrnShopPage();
			RealTime.NowDouble = 3002.66;
			replaced.Tick();
			var fresh = GameManager.ShopListingReads.Last();
			check( GameManager.ShopListingReads.Count == 4 && fresh.Token != retry.Token,
				"same-ID replacement has its own eligibility for an immediate listing" );
			manager.DeliverShopListing( replacement.Id, retry.Token, 1, false, Catalogue );
			check( remounted.products.Count == 0 && replaced.products.Count == 0 && replaced.loading,
				"response for the previous connection cannot fill the replacement" );
			manager.DeliverShopListing( replacement.Id, fresh.Token, 1, false, Catalogue );
			check( replaced.products.Count == 3 && replaced.PageState == DrnPage.Status.Ready,
				"the replacement's valid response fills the listing" );
			remounted.OnDeleted();
			replaced.OnDeleted();
		}

#if SHOP_QUANTITY_CHECKS
		private static void CheckQuantityAndSplit( GameManager manager, Connection local, Action<bool, string> check )
		{
			var page = new DrnShopPage();
			GameManager.LocalBankBalances = (6, 20);
			page.Tick();
			RealTime.NowDouble += 0.31;
			page.Tick();
			manager.DeliverShopListing( local.Id, GameManager.ShopListingReads.Last().Token, 1, false, "pack.water\tWater\t5\t0\t0\t" );
			var water = page.products.Single();
			page.Select( water );

			void Deliver( Guid code, int units, long total )
			{
				manager.DeliverShopQuantity( local.Id, page.pendingRequest, code, units, 3, total );
				manager.DeliverShopReview( local.Id, page.pendingRequest, water.Id, water.Cost, code );
			}

			try
			{
				var requests = GameManager.ShopQuantityRequests.Count;
				var cancels = GameManager.ShopCancellations.Count;
				page.RequestReview( water );
				var malformed = Guid.NewGuid();
				Deliver( malformed, 1, 6 );
				check( page.review == null && !page.waiting && GameManager.ShopCancellations.Count == cancels + 1
					&& GameManager.ShopCancellations.Last() == malformed,
					"a matching quote with an inconsistent quantity total is withdrawn" );

				page.RequestReview( water );
				var firstRequest = page.pendingRequest;
				var first = Guid.NewGuid();
				Deliver( first, 1, 5 );
				check( GameManager.ShopQuantityRequests.Count == requests + 2
					&& GameManager.ShopQuantityRequests.Last() == (water.Id, 1, firstRequest)
					&& page.ShowsStepper( water ) && page.StatusLine( water ) == "Quote held for 30 s · From cash",
					"the one-unit quote uses the quantity endpoint, exposes the host's stepper and fits cash" );

				cancels = GameManager.ShopCancellations.Count;
				page.StepQuantity( water, 2 );
				var next = page.pendingRequest;
				var confirmations = GameManager.ShopConfirmations.Count;
				page.ConfirmReview();
				check( next != firstRequest && page.waiting && page.review == null
					&& GameManager.ShopCancellations.Count == cancels + 1 && GameManager.ShopCancellations.Last() == first
					&& GameManager.ShopQuantityRequests.Count == requests + 3
					&& GameManager.ShopQuantityRequests.Last() == (water.Id, 3, next)
					&& GameManager.ShopConfirmations.Count == confirmations,
					"stepping quantity withdraws the one-unit quote, asks for three, and cannot confirm while waiting" );

				var multi = Guid.NewGuid();
				Deliver( multi, 3, 15 );
				check( page.review is { Units: 3, Cost: 5, Total: 15 } quote && quote.Code == multi
					&& page.StatusLine( water ) == "Quote held for 30 s · $6 cash + $9 bank"
					&& page.ConfirmText( quote ) == "Confirm 3 for $15",
					"multi-unit review and cash-first split use the host quote total instead of the unit price" );
				page.ConfirmReview();
				page.ConfirmReview();
				check( GameManager.ShopConfirmations.Count == confirmations + 1
					&& GameManager.ShopConfirmations.Last() == multi.ToString( "N" ), "only the current quantity quote confirms once" );
				manager.DeliverPurchaseResult( local.Id, multi, true, "Bought 2 of 3." );
				check( DrnNotify.Shown[^1].Title == "Bought 2 of 3 × Water. The rest was refused." && DrnNotify.Shown[^1].Kind == DrnNotifyKind.Money,
					"partial completion reports the number bought and the refused remainder" );
			}
			finally { page.OnDeleted(); }
		}
#endif
	}
}
