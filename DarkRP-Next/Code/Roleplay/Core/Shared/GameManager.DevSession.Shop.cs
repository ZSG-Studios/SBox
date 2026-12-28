using DarkRPNext;
using System;
using System.Collections.Generic;
using System.Linq;

// Editor dev session: shop pages, purchase review, quote, confirmation and cancellation
// (see GameManager.DevSession.cs). Prices and stock live in memory; nothing is stored. Never compiled
// with SERVER, inert unless DrnDevSession.Active, and the dedicated host's handlers are untouched.
public sealed partial class GameManager
{
#if !SERVER
	private sealed record DevProduct( string Id, string English, int Cost, int StockLimit, bool Featured );

	// Test listings. The consumables and gear reuse the dev catalogue's item IDs, so a purchase shows up in
	// Inventory, Equipment and the hotbar.
	private static readonly DevProduct[] devProducts =
	{
		new( "goods.apple", "Apple", 5, 20, true ),
		new( "goods.bread", "Bread", 8, 20, true ),
		new( "goods.water_large", "Large water", 6, 10, false ),
		new( "drn.coffee", "Coffee", 12, 10, false ),
		new( "goods.medkit", "Medkit", 75, 5, true ),
		new( "goods.notebook", "Notebook", 12, 3, false ),
		new( "dev.vest", "Test vest", 400, 1, false ),
		new( "dev.mask", "Test gas mask", 250, 1, false ),
		new( "dev.badge", "Test job badge", 60, 1, false ),
		new( "dev.pistol", "Test pistol", 300, 1, false ),
		new( "dev.crowbar", "Test crowbar", 40, 1, false ),
	};

	private sealed record DevQuote( Guid Code, string Product, int Cost, double Expires );

	private const int DevQuoteSeconds = 30;

	// Hooks declared beside the host RPCs; the caller is read here, inside the same RPC call.
	partial void DevShopRequest( string view, int page, string term, int maximum )
	{
		var kind = view switch
		{
			"page" => DevShopView.Page,
			"featured" => DevShopView.Featured,
			"search" => DevShopView.Search,
			"budget" => DevShopView.Budget,
			"budget-search" => DevShopView.BudgetSearch,
			_ => DevShopView.Sellers,
		};
		DevShop( Rpc.Caller, kind, page, term, maximum );
	}

	partial void DevPurchaseQuoteRequest( string productId, Guid request ) => DevPurchaseQuote( Rpc.Caller, productId, request );
	partial void DevPurchaseConfirmRequest( string code ) => DevPurchaseConfirm( Rpc.Caller, code );
	partial void DevPurchaseCancelRequest( Guid code ) => DevPurchaseCancel( Rpc.Caller, code );
	partial void DevShopListingRequest( string term, int page, Guid token ) => DevShopListing( Rpc.Caller, term, page, token );

	/// <summary>Structured listing in the host's row format, from the test catalogue.</summary>
	private void DevShopListing( Connection caller, string term, int page, Guid token )
	{
		if ( DevSessionFor( caller ) is not { } dev || page is < 1 or > 999 || token == Guid.Empty || term is not { Length: <= 64 }
			|| !DevPaced( dev ) ) return;
		var rows = devProducts.Where( p => term.Length == 0 || p.Id.Contains( term, StringComparison.OrdinalIgnoreCase )
				|| p.English.Contains( term, StringComparison.OrdinalIgnoreCase ) )
			.Select( p => $"{p.Id}\t{p.English}\t{p.Cost}\t{p.StockLimit}\t{DevOwned( dev, p.Id )}\t{(p.Featured ? "featured" : "")}" )
			.ToArray();
		var first = (page - 1) * ShopListingPageSize;
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveShopListing( Connection.Local.Id, token, page, first + ShopListingPageSize < rows.Length,
				string.Join( "\n", rows.Skip( first ).Take( ShopListingPageSize ) ) );
	}

	private static string DevListing( DevProduct p ) => $"{p.English} ({p.Id}) — {DrnMoney.Text( p.Cost )} each, limit {p.StockLimit}";

	/// <summary>Same three-row layout and next-page line as the host's shop pages.</summary>
	private static string DevShopPage( IEnumerable<DevProduct> source, int page, string nextCommand, string empty )
	{
		const int size = 3;
		if ( page is < 1 or > 9999 ) return "Use rp_shop 1 to browse.";
		var rows = source.Skip( (page - 1) * size ).Take( size + 1 ).ToArray();
		if ( rows.Length == 0 ) return page == 1 ? empty : "No listings on that page.";
		var lines = rows.Take( size ).Select( DevListing ).ToList();
		if ( rows.Length > size ) lines.Add( $"Next page: {nextCommand} {page + 1}" );
		return string.Join( "\n", lines );
	}

	private static bool DevMatches( DevProduct p, string term ) =>
		p.Id.Contains( term, StringComparison.OrdinalIgnoreCase ) || p.English.Contains( term, StringComparison.OrdinalIgnoreCase );

	private enum DevShopView { Page, Featured, Search, Budget, BudgetSearch, Sellers }

	private void DevShop( Connection caller, DevShopView view, int page, string term = null, int maximum = 0 )
	{
		if ( DevSessionFor( caller ) is not { } dev || !DevPaced( dev ) ) return;
		var phrase = term?.Trim() ?? "";
		string Argument() => phrase.Contains( ' ' ) ? $"\"{phrase}\"" : phrase;
		DevReply( dev, view switch
		{
			DevShopView.Page => DevShopPage( devProducts, page, "rp_shop", "No products listed." ),
			DevShopView.Featured => page is < 1 or > 4 ? "Featured products unavailable."
				: DevShopPage( devProducts.Where( p => p.Featured ), page, "rp_shop_featured", "No featured products listed." ),
			DevShopView.Search when phrase.Length is < 1 or > 32 => "Invalid shop search.",
			DevShopView.Search => DevShopPage( devProducts.Where( p => DevMatches( p, phrase ) ), page, $"rp_shop_find {Argument()}", "No matching products." ),
			DevShopView.Budget when maximum <= 0 => "Invalid shop search.",
			DevShopView.Budget => DevShopPage( devProducts.Where( p => p.Cost <= maximum ), page, $"rp_shop_budget {maximum}", "No products within budget." ),
			DevShopView.BudgetSearch when maximum <= 0 || phrase.Length is < 1 or > 32 => "Invalid shop search.",
			DevShopView.BudgetSearch => DevShopPage( devProducts.Where( p => p.Cost <= maximum && DevMatches( p, phrase ) ), page,
				$"rp_shop_find_budget {Argument()} {maximum}", "No matching products." ),
			_ => "No vendors in the editor dev session. Products are sold at the city shop.",
		} );
	}

	// Review (structured reply for the F4 purchase review) or quote (private text with the confirmation code).
	private void DevPurchaseQuote( Connection caller, string productId, Guid request )
	{
		if ( DevSessionFor( caller ) is not { } dev || !DevPaced( dev ) ) return;
		var product = devProducts.FirstOrDefault( p => p.Id == productId );
		void Refuse( string message )
		{
			DevReply( dev, message );
			if ( request == Guid.Empty ) return;
			using ( Rpc.FilterInclude( Connection.Local ) ) ReceiveShopRefusal( Connection.Local.Id, request, message );
		}
		if ( product is null ) { Refuse( "Listing unavailable. Check rp_shop." ); return; }
		if ( DevOwned( dev, product.Id ) >= product.StockLimit || dev.Wallet < product.Cost )
		{
			Refuse( "Cannot buy this item. Check your balance and inventory limit." );
			return;
		}
		var quote = new DevQuote( Guid.NewGuid(), product.Id, product.Cost, Time.NowDouble + DevQuoteSeconds );
		dev.PurchaseQuote = quote;
		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( Connection.Local ) )
				ReceiveShopReview( Connection.Local.Id, request, quote.Product, quote.Cost, quote.Code );
			return;
		}
		DevReply( dev, $"Buy 1 × {product.Id} for {DrnMoney.Exact( product.Cost )}? No charge yet. Confirm within {DevQuoteSeconds} seconds with rp_buy_confirm {quote.Code:N}" );
	}

	private void DevPurchaseCancel( Connection caller, Guid code )
	{
		if ( DevSessionFor( caller ) is not { } dev ) return;
		if ( dev.PurchaseQuote is { } quote && quote.Code == code )
		{
			dev.PurchaseQuote = null;
			DevReply( dev, "Purchase review cancelled." );
			return;
		}
		DevReply( dev, "Purchase review unavailable." );
	}

	/// <summary>The dev reply plus the structured purchase or payment result, as the host sends them.</summary>
	private void DevCommerceResult( DevProfile dev, string code, bool purchase, bool completed, string message )
	{
		DevReply( dev, message );
		if ( !Guid.TryParseExact( code ?? "", "N", out var parsed ) || parsed == Guid.Empty ) return;
		using ( Rpc.FilterInclude( Connection.Local ) )
		{
			if ( purchase ) ReceivePurchaseResult( Connection.Local.Id, parsed, completed, message );
			else ReceivePaymentResult( Connection.Local.Id, parsed, completed, message );
		}
	}

	private void DevPurchaseConfirm( Connection caller, string code )
	{
		if ( DevSessionFor( caller ) is not { } dev || !DevPaced( dev ) ) return;
		var quote = dev.PurchaseQuote;
		// A quote is single use: a wrong, late or repeated code never charges.
		if ( quote is null || !Guid.TryParse( code, out var parsed ) || parsed != quote.Code || Time.NowDouble > quote.Expires )
		{
			DevCommerceResult( dev, code, true, false, "Quote unavailable. Check rp_inventory before requesting another quote." );
			return;
		}
		dev.PurchaseQuote = null;
		var product = devProducts.First( p => p.Id == quote.Product );
		if ( dev.Wallet < quote.Cost || DevOwned( dev, product.Id ) >= product.StockLimit )
		{
			DevCommerceResult( dev, code, true, false, "Purchase declined. Review rp_shop before requesting another quote." );
			return;
		}
		dev.Wallet -= quote.Cost;
		dev.Inventory[product.Id] = DevOwned( dev, product.Id ) + 1;
		dev.InventoryRevision++;
		DevPushJob( dev, Player.FindLocalPlayer() );
		var message = $"Bought 1 × {product.Id} for {DrnMoney.Text( quote.Cost )}. See rp_inventory.";
		DevShopQuoteCompleted( quote.Code, product.Id, quote.Cost, ref message );
		DevCommerceResult( dev, code, true, true, message );
	}

	// Dev shop quantities (Server APIs, U4-05): extra units after the first commits. Compiles away until implemented.
	partial void DevShopQuoteCompleted( Guid code, string productId, int cost, ref string message );
#endif
}
