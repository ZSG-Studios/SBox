#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

public sealed partial class GameManager
{
	// One page of the structured shop listing. Read-only: nothing is quoted, reserved or charged.
	private void SendShopListing( Connection caller, string term, int page, Guid token )
	{
		term ??= "";
		if ( token == Guid.Empty || page is < 1 or > 999 || !Application.IsDedicatedServer
			|| (term.Length > 0 && !DarkRPNext.Api.InventorySearch.IsValidPhrase( term ))
			|| !ProfileReady( caller ) || !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		var shop = ShopStartup.Get( Scene );
		bool CurrentReader() => ProfileReady( caller ) && caller.IsActive && Connection.All.Contains( caller )
			&& ReferenceEquals( Connection.Find( caller.Id ), caller ) && ReferenceEquals( sessions[caller.Id], session )
			&& ReferenceEquals( Accounts.Get( caller.Id ), profile ) && ReferenceEquals( ShopStartup.Get( Scene ), shop );

		if ( profile is null || !BeginShopRead( caller ) || !CurrentReader() ) return;
		var settings = RpConfig.Current;
		List<(ProductDefinition Product, ShopPrice Price)> rows = null;
		IReadOnlyList<string> featured = Array.Empty<string>();
		if ( shop is not null && settings.Enabled( "Commerce" ) && settings.Enabled( "Economy" ) && settings.Enabled( "Inventory" ) )
		{
			var labels = inventoryLabels.TryRefresh( out _ ) ? inventoryLabels : null;
			if ( shopShelf.TryReload( out _ ) && shopShelf.Enabled ) featured = shopShelf.Featured;
			if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
			rows = shop.ListingRows( term.Length == 0 ? null : term, labels );
		}

		var first = (page - 1) * ShopListingPageSize;
		var lines = rows?.Skip( first ).Take( ShopListingPageSize ).Select( row =>
			$"{row.Product.Id}\t{ListingField( row.Product.DisplayName, 48 )}\t{row.Price.Cost}\t{row.Price.StockLimit}"
			+ $"\t{profile.Inventory.GetValueOrDefault( row.Product.Id )}\t{(featured.Contains( row.Product.Id ) ? "featured" : "")}" );
		var hasNext = rows is not null && first + ShopListingPageSize < rows.Count;
		var payload = lines is null ? "" : string.Join( "\n", lines );

		if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveShopListing( caller.Id, token, page, hasNext, payload );
	}
}
#endif
