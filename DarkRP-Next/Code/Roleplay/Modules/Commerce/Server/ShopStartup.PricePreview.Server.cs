using Sandbox;
using System.Collections.Generic;

namespace DarkRPNext;

internal static partial class ShopPriceComparison
{
	static partial void ComparePublished( IReadOnlyDictionary<string, ShopPrice> candidate, ref string result )
	{
		var shop = ShopStartup.Get( Game.ActiveScene );
		if ( shop != null ) result = shop.DescribePriceChanges( candidate ) ?? result;
	}
}

internal sealed partial class ShopStartup
{
	internal string DescribePriceChanges( IReadOnlyDictionary<string, ShopPrice> candidate ) =>
		OwnsActiveShop() ? catalog.DescribePriceChanges( candidate ) : null;
}

internal sealed partial class ShopCatalog
{
	internal string DescribePriceChanges( IReadOnlyDictionary<string, ShopPrice> candidate )
	{
		// The reader may have accepted a candidate that never passed the final publication guard.
		var snapshot = active;
		if ( snapshot is null )
			return "Comparison pending. No prices have loaded. Without a price file only the built-in food and drink are listed.";
		var source = VendorApprovalsReady ? "Loaded prices" : "Retained prices (refresh rejected or pending)";
		return $"{source}. {snapshot.Prices.DescribeChanges( candidate )}";
	}
}
