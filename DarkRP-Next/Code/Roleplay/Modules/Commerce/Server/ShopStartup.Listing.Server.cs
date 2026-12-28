#if SERVER
using System.Collections.Generic;

namespace DarkRPNext;

internal sealed partial class ShopStartup
{
	/// <summary>
	/// Every approved, currently priced product in directory order, filtered by an optional validated term.
	/// Null when the shop is unavailable. Read-only: nothing is quoted or reserved.
	/// </summary>
	internal List<(ProductDefinition Product, ShopPrice Price)> ListingRows( string term, InventoryLabelsConfig labels )
	{
		if ( (term is not null && !Api.InventorySearch.IsValidPhrase( term )) || !TryGetApprovedProducts( out var products ) )
			return null;
		var rows = new List<(ProductDefinition, ShopPrice)>();
		foreach ( var item in products.Products )
		{
			if ( term is not null && !MatchesShopTerm( item, term, labels, false ) ) continue;
			if ( !CurrentSellerListing( products, item.Id, out var price ) ) return null;
			rows.Add( (item, price) );
		}
		return rows;
	}
}
#endif
