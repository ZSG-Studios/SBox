using DarkRPNext;

public sealed partial class GameManager
{
	private bool BeginShopRead( Connection caller )
	{
		if ( !Networking.IsHost || Game.IsOnMenu || Scene != Game.ActiveScene
			|| !ProfileReady( caller ) || !Connection.All.Contains( caller ) ) return false;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return false;
		session.NextRequest = now + 0.25;
		return RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" );
	}

	private void SendShopChoices( Connection caller, int page, bool french, Guid request, string term = null, string vendorId = null, string sellerProduct = null, string secondProduct = null )
	{
		if ( request == Guid.Empty || page is < 1 or > 9999 || !Application.IsDedicatedServer
			|| !ProfileReady( caller ) || !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		var shop = ShopStartup.Get( Scene );
		bool CurrentReader() => ProfileReady( caller ) && caller.IsActive && Connection.All.Contains( caller )
			&& ReferenceEquals( Connection.Find( caller.Id ), caller ) && ReferenceEquals( sessions[caller.Id], session )
			&& ReferenceEquals( Accounts.Get( caller.Id ), profile ) && ReferenceEquals( ShopStartup.Get( Scene ), shop );

		if ( profile is null || !BeginShopRead( caller ) || !CurrentReader() ) return;
		var settings = RpConfig.Current;
		var first = "";
		var second = "";
		var more = false;
		var text = french ? "Boutique indisponible." : "Shop unavailable.";
		if ( shop is not null && settings.Enabled( "Commerce" ) && settings.Enabled( "Economy" ) && settings.Enabled( "Inventory" ) )
		{
			if ( sellerProduct is not null )
			{
				var hints = new VendorHintsConfig();
				if ( !hints.TryReload( out _ ) ) hints = null;
				if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
				text = shop.SellerChoicePage( sellerProduct, page, french, hints, out first, out second, out more, secondProduct );
			}
			else
			{
				var labels = inventoryLabels.TryRefresh( out _ ) ? inventoryLabels : null;
				if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
				text = vendorId is not null
					? shop.VendorChoicePage( vendorId, page, french, labels, out first, out second, out more )
					: shop.ChoicePage( page, french, labels, out first, out second, out more, term );
			}
		}

		if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( sellerProduct is not null ) ReceiveSellerChoices( caller.Id, request, page, more, first, second );
			else ReceiveShopChoices( caller.Id, request, page, more, first, second );
		}
		if ( CurrentReader() && ReferenceEquals( settings, RpConfig.Current ) ) Reply( caller, text );
	}

	private void ShowVendorPage( Connection caller, string vendorId, int page )
	{
		if ( !Application.IsDedicatedServer ) return;
		ReplyShopBrowse( caller, shop => !AddonMetadata.ValidId( vendorId ) || page is < 1 or > 8
			? "Use rp_vendor pack.vendor 1 with an exact vendor ID."
			: shop?.BrowseVendor( vendorId, page ) ?? "Vendor unavailable." );
	}

	private enum ShopView { Featured, Budget, Search, Vendors, Sellers, BudgetSearch, JointSellers, VendorStockPair }

	private readonly ShopShelfConfig shopShelf = new();

	private void ShowVendorDirectory( Connection caller, int page, bool french ) =>
		ShowFilteredShop( caller, page, french, ShopView.Vendors );

	private void ShowFeaturedShop( Connection caller, int page, bool french ) =>
		ShowFilteredShop( caller, page, french, ShopView.Featured );

	private void ShowShopBudget( Connection caller, int maximum, int page, bool french ) =>
		ShowFilteredShop( caller, page, french, ShopView.Budget, maximum );

	private void ShowShopSearch( Connection caller, string term, int page, bool french ) =>
		ShowFilteredShop( caller, page, french, ShopView.Search, term: term );

	private void ShowShopBudgetSearch( Connection caller, string term, int maximum, int page, bool french ) =>
		ShowFilteredShop( caller, page, french, ShopView.BudgetSearch, maximum, term );

	private void ShowFilteredShop( Connection caller, int page, bool french, ShopView view, int maximum = 0, string term = null, string second = null, string vendorId = null )
	{
		if ( !Application.IsDedicatedServer || !ProfileReady( caller ) || !caller.IsActive
			|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;
		var session = sessions[caller.Id];
		var shop = ShopStartup.Get( Scene );
		bool CurrentRequest() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& ProfileReady( caller ) && caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller )
			&& sessions[caller.Id] == session && Connection.All.Contains( caller )
			&& ReferenceEquals( ShopStartup.Get( Scene ), shop );

		if ( !BeginShopRead( caller ) || !CurrentRequest() ) return;
		var settings = RpConfig.Current;
		var message = french ? "Boutique indisponible." : "Shop unavailable.";
		if ( view == ShopView.Budget )
			message = shop?.BrowseBudget( maximum, page, french ) ?? message;
		else if ( view is (ShopView.Search or ShopView.BudgetSearch)
			&& (page is < 1 or > 9999 || !DarkRPNext.Api.InventorySearch.IsValidPhrase( term )
				|| (view == ShopView.BudgetSearch && maximum <= 0)) )
			message = french ? "Recherche invalide." : "Invalid shop search.";
		else if ( shop is not null && settings.Enabled( "Commerce" ) && settings.Enabled( "Inventory" ) && settings.Enabled( "Economy" ) )
		{
			// Read display settings before product discovery so no approval predates a data callback.
			if ( view is ShopView.Vendors or ShopView.Sellers or ShopView.JointSellers or ShopView.VendorStockPair )
			{
				if ( page is < 1 or > 9999 )
					message = french ? "Page invalide." : "Invalid vendor page.";
				else if ( view == ShopView.VendorStockPair && !AddonMetadata.ValidId( vendorId ) )
					message = french ? "Identifiant de vendeur invalide." : "Invalid vendor ID.";
				else if ( view is (ShopView.JointSellers or ShopView.VendorStockPair)
					&& (term == second || !AddonMetadata.ValidId( term ) || !AddonMetadata.ValidId( second )) )
					message = french ? "Choisissez deux produits distincts." : "Choose two distinct product IDs.";
				else if ( view == ShopView.Sellers && !AddonMetadata.ValidId( term ) )
					message = french ? "Identifiant de produit invalide." : "Invalid product ID.";
				else
				{
					var hints = new VendorHintsConfig();
					if ( !hints.TryReload( out _ ) ) hints = null;
					if ( !CurrentRequest() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
					message = shop.VendorDirectory( page, french, hints, term, second, vendorId );
				}
			}
			else if ( view is ShopView.Search or ShopView.BudgetSearch )
			{
				var labels = inventoryLabels.TryRefresh( out _ ) ? inventoryLabels : null;
				var publication = inventoryLabels.ActiveSnapshot;
				if ( !CurrentRequest() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
				message = view == ShopView.BudgetSearch
					? shop.SearchBudget( term, maximum, page, french, labels )
					: shop.Search( term, page, french, labels );
				var catalog = shop.CatalogIdentity;
				bool CurrentSearch() => CurrentRequest() && ReferenceEquals( settings, RpConfig.Current )
					&& ReferenceEquals( catalog, shop.CatalogIdentity )
					&& ReferenceEquals( publication, inventoryLabels.ActiveSnapshot );
				if ( CurrentSearch() ) ReplyIfCurrent( caller, message, CurrentSearch );
				return;
			}
			else if ( page is < 1 or > 4 || !shopShelf.TryReload( out _ ) || !shopShelf.Enabled )
				message = french ? "Sélection indisponible." : "Featured products unavailable.";
			else
			{
				var featured = shopShelf.Featured;
				if ( !CurrentRequest() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
				message = shop.BrowseFeatured( page, french, featured );
				if ( !ReferenceEquals( featured, shopShelf.Featured ) ) return;
			}
		}
		if ( CurrentRequest() && ReferenceEquals( settings, RpConfig.Current ) ) Reply( caller, message );
	}

	private void ShowShopPage( Connection caller, int page ) =>
		ReplyShopBrowse( caller, shop => shop?.Browse( page ) ?? "Shop unavailable." );

	private void ReplyShopBrowse( Connection caller, Func<ShopStartup, string> browse )
	{
		if ( !ProfileReady( caller ) || !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		var shop = ShopStartup.Get( Scene );
		if ( profile is null || !BeginShopRead( caller ) || !ReferenceEquals( shop, ShopStartup.Get( Scene ) ) ) return;
		var settings = RpConfig.Current;
		var catalog = shop?.CatalogIdentity;
		bool CurrentBrowse() => Current == this && Networking.IsHost && !Game.IsOnMenu && Scene == Game.ActiveScene
			&& ProfileReady( caller ) && caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller )
			&& Connection.All.Contains( caller ) && ReferenceEquals( sessions[caller.Id], session )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) ) && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( shop, ShopStartup.Get( Scene ) ) && ReferenceEquals( catalog, shop?.CatalogIdentity );

		if ( !CurrentBrowse() ) return;
		var message = browse( shop );
		if ( CurrentBrowse() ) ReplyIfCurrent( caller, message, CurrentBrowse );
	}
}
