namespace DarkRPNext;

internal sealed partial class ShopStartup : GameObjectSystem<ShopStartup>, ISceneStartup
{
	private readonly ShopCatalog catalog = new();

	private bool OwnsActiveShop() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor && Scene == Game.ActiveScene && Get( Scene ) == this;

	internal object CatalogIdentity => OwnsActiveShop() ? catalog.CatalogIdentity : null;
	internal object ApprovalIdentity( string id ) => OwnsActiveShop() ? catalog.ApprovalIdentity( id ) : null;

	internal static void ProviderChanged( string id )
	{
		if ( Game.ActiveScene.IsValid() ) Get( Game.ActiveScene )?.catalog.ProviderChanged( id );
	}

	private bool Available => OwnsActiveShop() && RpConfig.EnsureLoaded() && OwnsActiveShop()
		&& RpConfig.Current.Enabled( "Characters" ) && RpConfig.Current.Enabled( "Economy" )
		&& RpConfig.Current.Enabled( "Commerce" ) && RpConfig.Current.Enabled( "Inventory" );

	internal string BrowseVendor( string vendorId, int page )
	{
		if ( !Available ) return "Vendor unavailable.";
		var result = catalog.BrowseVendor( vendorId, page );
		return OwnsActiveShop() ? result : "Vendor unavailable.";
	}

	internal string VendorDirectory( int page, bool french, VendorHintsConfig hints, string productId = null, string second = null, string vendorId = null ) =>
		VendorDirectoryCore( page, french, hints, productId, second, vendorId, false, out _, out _, out _ );

	internal string SellerChoicePage( string productId, int page, bool french, VendorHintsConfig hints,
		out string firstId, out string secondId, out bool more, string secondProduct = null ) =>
		VendorDirectoryCore( page, french, hints, productId, secondProduct, null, true, out firstId, out secondId, out more );

	private string VendorDirectoryCore( int page, bool french, VendorHintsConfig hints, string productId, string second,
		string vendorId, bool picker, out string firstId, out string secondId, out bool more )
	{
		firstId = secondId = "";
		more = false;
		var size = picker ? 2 : 3;
		var choices = picker ? new List<string>( size ) : null;
		var hasNext = false;
		var unavailable = french ? "Vendeurs indisponibles." : "Vendors unavailable.";
		if ( page is < 1 or > 9999 || (picker && !AddonMetadata.ValidId( productId )) || !Available ) return unavailable;
		if ( vendorId is not null && (second is null || !AddonMetadata.ValidId( vendorId )) ) return unavailable;
		if ( second is not null && (second == productId || !AddonMetadata.ValidId( productId ) || !AddonMetadata.ValidId( second )) )
			return unavailable;
		var settings = RpConfig.Current;
		ProductCatalog products;
		IReadOnlyList<VendorDefinition> vendors;
		try
		{
			// The SDK snapshot rechecks every product and approval identity after vendor discovery.
			if ( !Api.Rp.Server.TryGetApprovedProducts( Scene, out products )
				|| !VendorCatalog.TryDiscover( products, out vendors, out _ )
				|| !OwnsActiveShop() || !ReferenceEquals( settings, RpConfig.Current ) ) return unavailable;
		}
		catch ( Exception )
		{
			return unavailable;
		}

		if ( vendorId is not null )
		{
			foreach ( var seller in vendors )
			{
				if ( !string.Equals( seller.Id, vendorId, StringComparison.Ordinal ) ) continue;
				if ( !CurrentSellerListing( products, productId, out var firstPrice )
					|| !CurrentSellerListing( products, second, out var secondPrice ) ) return unavailable;
				var title = hints?.GetName( seller.Id, french ) ?? seller.DisplayName;
				var firstRow = VendorStockRow( seller, productId, firstPrice, french );
				var secondRow = VendorStockRow( seller, second, secondPrice, french );
				return $"{title} ({seller.Id})\n{firstRow}\n{secondRow}";
			}
			return unavailable;
		}

		// VendorCatalog has already validated every reference and sorted by ordinal ID.
		var skip = (page - 1) * size;
		var rows = new List<string>( productId is null ? size + 1 : size + 2 );
		foreach ( var vendor in vendors )
		{
			if ( productId is not null && !vendor.ProductIds.Contains( productId, StringComparer.Ordinal ) ) continue;
			if ( second is not null && !vendor.ProductIds.Contains( second, StringComparer.Ordinal ) ) continue;
			if ( skip > 0 )
			{
				skip--;
				continue;
			}
			if ( rows.Count == size )
			{
				if ( page == 9999 ) break;
				if ( picker ) { hasNext = true; break; }
				if ( second is not null )
				{
					rows.Add( french ? $"Page suivante : {page + 1}" : $"Next page: {page + 1}" );
					break;
				}
				var command = productId is null ? "rp_vendors" : $"rp_sellers {productId}";
				rows.Add( french ? $"Page suivante : {command} {page + 1} true" : $"Next page: {command} {page + 1}" );
				break;
			}
			choices?.Add( vendor.Id );
			var count = vendor.ProductIds.Count;
			var quantity = french ? $"Produits : {count}" : $"Products: {count}";
			var name = hints?.GetName( vendor.Id, french ) ?? vendor.DisplayName;
			var row = $"{name} ({vendor.Id}) — {quantity}";
			rows.Add( hints?.Get( vendor.Id, french ) is string hint ? $"{row} — {hint}" : row );
		}
		if ( second is not null )
		{
			if ( !OwnsActiveShop() || !ReferenceEquals( settings, RpConfig.Current )
				|| !CurrentSellerListing( products, productId, out _ ) || !CurrentSellerListing( products, second, out _ ) )
				return unavailable;
			if ( rows.Count == 0 )
				return page == 1
					? (french ? "Aucun vendeur ne répertorie ces deux produits." : "No seller lists both products.")
					: (french ? "Aucun vendeur commun sur cette page." : "No common sellers on that page.");
		}
		else if ( productId is not null )
		{
			// Vendor discovery has already revalidated this snapshot and its approval identities.
			if ( !OwnsActiveShop() || !ReferenceEquals( settings, RpConfig.Current ) ) return unavailable;
			if ( products.Resolve( productId ).Definition is null )
				return french ? "Aucune offre approuvée pour ce produit." : "No approved listing for this product.";
			if ( !CurrentSellerListing( products, productId, out var price ) ) return unavailable;

			if ( rows.Count == 0 )
				rows.Add( page == 1
					? (french ? "Aucun vendeur répertorié pour ce produit." : "No sellers listed for this product.")
					: (french ? "Aucun vendeur sur cette page." : "No sellers on that page.") );
			rows.Insert( 0, french
				? $"{productId} — {DrnMoney.Number( price.Cost )} $ l’unité, limite par compte : {price.StockLimit}"
				: $"{productId} — {DrnMoney.Text( price.Cost )} each, limit per account: {price.StockLimit}" );
		}
		if ( picker )
		{
			if ( choices.Count > 0 ) firstId = choices[0];
			if ( choices.Count > 1 ) secondId = choices[1];
			more = hasNext;
		}

		if ( rows.Count == 0 ) return french ? "Aucun vendeur sur cette page." : "No vendors on that page.";
		return string.Join( "\n", rows );
	}

	private static string VendorStockRow( VendorDefinition seller, string id, ShopPrice price, bool french )
	{
		var listed = seller.ProductIds.Contains( id, StringComparer.Ordinal );
		var status = listed ? (french ? "Répertorié" : "Listed") : (french ? "Non répertorié" : "Not listed");
		return french
			? $"{id} — {status} | Prix unitaire au catalogue : {DrnMoney.Number( price.Cost )} $"
			: $"{id} — {status} | Catalog unit price: {DrnMoney.Text( price.Cost )}";
	}

	private bool CurrentSellerListing( ProductCatalog products, string id, out ShopPrice price )
	{
		price = default;
		return products.Resolve( id ).Definition is { } approved && approved.Id == id
			&& catalog.TryGet( id, out var current, out price ) && current == approved
			&& price.Cost > 0 && price.StockLimit > 0 && catalog.ApprovalIdentity( id ) is not null;
	}

	internal string BrowseBudget( int maximum, int page, bool french )
	{
		const int size = 3;
		if ( maximum <= 0 || page < 1 || page > int.MaxValue / size )
			return french ? "Prix maximal ou page invalide." : "Invalid maximum price or page.";
		return FilteredPage( maximum, null, page, french, null );
	}

	internal string Search( string term, int page, bool french, InventoryLabelsConfig labels )
	{
		if ( page is < 1 or > 9999 || !Api.InventorySearch.IsValidPhrase( term ) )
			return french ? "Recherche invalide." : "Invalid shop search.";
		return FilteredPage( int.MaxValue, term, page, french, labels );
	}

	internal string SearchBudget( string term, int maximum, int page, bool french, InventoryLabelsConfig labels )
	{
		if ( maximum <= 0 || page is < 1 or > 9999 || !Api.InventorySearch.IsValidPhrase( term ) )
			return french ? "Recherche invalide." : "Invalid shop search.";
		return FilteredPage( maximum, term, page, french, labels, budgetSearch: true );
	}

	internal string BrowseFeatured( int page, bool french, IReadOnlyList<string> featured )
	{
		if ( page is < 1 or > 4 || featured is not { Count: > 0 } )
			return french ? "Sélection indisponible." : "Featured products unavailable.";
		return FilteredPage( int.MaxValue, null, page, french, null, featured );
	}

	private static IEnumerable<ProductDefinition> FeaturedProducts( ProductCatalog products, IReadOnlyList<string> featured )
	{
		foreach ( var id in featured )
			if ( products.Resolve( id ).Definition is { } item ) yield return item;
	}

	private static bool MatchesShopTerm( ProductDefinition item, string term, InventoryLabelsConfig labels, bool french ) =>
		item.Id.Contains( term, StringComparison.OrdinalIgnoreCase )
		|| item.DisplayName.Contains( term, StringComparison.OrdinalIgnoreCase )
		|| labels?.MatchesMetadata( item.Id, term, french ) == true;

	internal string VendorChoicePage( string vendorId, int page, bool french, InventoryLabelsConfig labels,
		out string first, out string second, out bool more )
	{
		first = second = "";
		more = false;
		var unavailable = french ? "Vendeur indisponible." : "Vendor unavailable.";
		if ( page is < 1 or > 8 || !AddonMetadata.ValidId( vendorId ) || !Available ) return unavailable;
		var settings = RpConfig.Current;
		try
		{
			// Exact vendor discovery rechecks the approved product identities after mount callbacks.
			if ( !Api.Rp.Server.TryGetApprovedProducts( Scene, out var products )
				|| !VendorCatalog.TryGet( products, vendorId, out var vendor )
				|| !OwnsActiveShop() || !ReferenceEquals( settings, RpConfig.Current ) ) return unavailable;

			var ids = vendor.ProductIds;
			var start = (page - 1) * 2;
			if ( start >= ids.Count ) return unavailable;
			var lines = new List<string>( 3 ) { $"{vendor.DisplayName} ({page}/{(ids.Count + 1) / 2})" };
			for ( var i = 0; i < ids.Count; i++ )
			{
				if ( !CurrentSellerListing( products, ids[i], out var price )
					|| products.Resolve( ids[i] ).Definition is not { } item ) return unavailable;
				if ( i >= start && i < start + 2 ) lines.Add( ShopListingText( item, price, labels, french ) );
			}
			var text = string.Join( "\n", lines );
			first = ids[start];
			if ( start + 1 < ids.Count ) second = ids[start + 1];
			more = start + 2 < ids.Count;
			return text;
		}
		catch ( Exception )
		{
			first = second = "";
			more = false;
			return unavailable;
		}
	}

	internal string ChoicePage( int page, bool french, InventoryLabelsConfig labels,
		out string first, out string second, out bool more, string term = null )
	{
		first = second = "";
		more = false;
		var unavailable = french ? "Boutique indisponible." : "Shop unavailable.";
		if ( page is < 1 or > 9999 || (term is not null && !Api.InventorySearch.IsValidPhrase( term ))
			|| !TryGetApprovedProducts( out var products ) ) return unavailable;

		var items = products.Products.Where( item => term is null || MatchesShopTerm( item, term, labels, french ) )
			.Skip( (page - 1) * 2 ).Take( 3 ).ToArray();
		if ( items.Length == 0 ) return french ? "Aucun produit sur cette page." : "No listings on that page.";
		var lines = new List<string>( 2 );
		foreach ( var item in items )
		{
			if ( !CurrentSellerListing( products, item.Id, out var price ) ) return unavailable;
			if ( lines.Count < 2 ) lines.Add( ShopListingText( item, price, labels, french ) );
		}
		first = items[0].Id;
		if ( items.Length > 1 ) second = items[1].Id;
		more = items.Length == 3 && page < 9999;
		return string.Join( "\n", lines );
	}

	private static string ShopListingText( ProductDefinition item, ShopPrice price, InventoryLabelsConfig labels, bool french )
	{
		var name = item.DisplayName;
		if ( labels?.Get( item.Id, french ) is string label && label != name ) name += $" — {label}";
		return french ? $"{name} ({item.Id}) — {DrnMoney.Number( price.Cost )} $ l’unité, limite {price.StockLimit}"
			: $"{name} ({item.Id}) — {DrnMoney.Text( price.Cost )} each, limit {price.StockLimit}";
	}

	private string FilteredPage( int maximum, string term, int page, bool french, InventoryLabelsConfig labels,
		IReadOnlyList<string> featured = null, bool budgetSearch = false )
	{
		const int size = 3;
		if ( !TryGetApprovedProducts( out var products ) )
			return french ? "Boutique indisponible." : "Shop unavailable.";

		var skip = (page - 1) * size;
		var lines = new List<string>( size + 1 );
		var ordered = featured is null ? products.Products : FeaturedProducts( products, featured );
		foreach ( var item in ordered )
		{
			if ( !catalog.TryGet( item.Id, out _, out var price ) || price.Cost > maximum ) continue;
			if ( term is not null && !MatchesShopTerm( item, term, labels, french ) ) continue;
			if ( skip > 0 )
			{
				skip--;
				continue;
			}
			if ( lines.Count == size )
			{
				if ( term is not null && page == 9999 ) break;
				// Keep a validated phrase together as one console argument.
				var argument = term?.Contains( ' ' ) == true ? $"\"{term}\"" : term;
				var command = featured is not null ? "rp_shop_featured"
					: budgetSearch ? $"rp_shop_find_budget {argument} {maximum}"
					: term is null ? $"rp_shop_budget {maximum}" : $"rp_shop_find {argument}";
				lines.Add( french ? $"Page suivante : {command} {page + 1} true"
					: $"Next page: {command} {page + 1}" );
				break;
			}
			lines.Add( ShopListingText( item, price, labels, french ) );
		}

		if ( lines.Count > 0 ) return string.Join( "\n", lines );
		if ( page == 1 && featured is not null ) return french ? "Aucun produit en vedette." : "No featured products listed.";
		if ( page == 1 && term is not null ) return french ? "Aucun produit correspondant." : "No matching products.";
		if ( page == 1 ) return french ? "Aucun produit dans ce budget." : "No products within budget.";
		return french ? "Aucun produit sur cette page." : "No listings on that page.";
	}

	internal string Browse( int page )
	{
		if ( !Available ) return "Shop unavailable.";
		const int size = 3;
		if ( page < 1 || page > int.MaxValue / size ) return "Use rp_shop 1 to browse.";
		var products = catalog.Listings().Skip( (page - 1) * size ).Take( size + 1 ).ToArray();
		if ( products.Length == 0 ) return page == 1 ? "No products listed." : "No listings on that page.";
		var lines = new List<string>();
		foreach ( var item in products.Take( size ) )
			if ( catalog.TryGet( item.Id, out _, out var price ) )
				lines.Add( $"{item.DisplayName} ({item.Id}) — {DrnMoney.Text( price.Cost )} each, limit {price.StockLimit}" );
		if ( products.Length > size ) lines.Add( $"Next page: rp_shop {page + 1}" );
		return string.Join( "\n", lines );
	}

	public ShopStartup( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		// No price file: list the built-in food and drink so players can eat (ShopCatalog.BuiltInPrices).
		if ( Application.IsDedicatedServer && !Game.IsOnMenu ) Refresh();
	}

	[ConCmd( "rp_shop_refresh", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload shop prices and mounted product approvals together." )]
	public static void RefreshCommand( Connection caller )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || !Game.ActiveScene.IsValid() ) return;
		Get( Game.ActiveScene )?.Refresh();
	}

	private void Refresh()
	{
		if ( !OwnsActiveShop() ) return;
		var file = FileSystem.Data.FileExists( ShopPrices.Path );
		var refreshed = file ? catalog.TryRefresh( out var error, OwnsActiveShop ) : catalog.TryUseDefaults( out error, OwnsActiveShop );
		if ( !refreshed ) Log.Warning( $"Shop refresh rejected. Listings unchanged. {error}" );
		else if ( file ) Log.Info( "Shop definitions and price approvals refreshed." );
		else Log.Info( $"No {ShopPrices.Path}: listing the built-in food and drink at default prices." );
	}

	internal bool TryGetApprovedProducts( out ProductCatalog products )
	{
		products = null;
		if ( !Available ) return false;
		var settings = RpConfig.Current;
		if ( !catalog.TryGetApprovedProducts( out var fresh ) || !OwnsActiveShop()
			|| !ReferenceEquals( settings, RpConfig.Current ) ) return false;
		products = fresh;
		return true;
	}

	internal bool TryGet( string id, out ProductDefinition product, out ShopPrice price )
	{
		product = default;
		price = default;
		return Available && catalog.TryGet( id, out product, out price );
	}
}
