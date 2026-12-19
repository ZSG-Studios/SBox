using Sandbox;
using System;
using System.Collections.Generic;

namespace DarkRPNext;

public static partial class RpConfig
{
	static partial void DiagnosePrices( string productId )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !Game.ActiveScene.IsValid() || Game.ActiveScene.IsDestroyed ) return;
		if ( productId != null && !NamespacedId.IsValid( productId ) )
		{
			Log.Info( "Invalid product ID. Use the exact lowercase pack.product ID." );
			return;
		}
		var scene = Game.ActiveScene;
		var result = PreviewShopPrices( productId );
		if ( ReferenceEquals( scene, Game.ActiveScene ) && scene.IsValid() && !scene.IsDestroyed )
			Log.Info( result );
	}

	// Running a catalog refresh here would change quote eligibility even on rejection.
	private static string PreviewShopPrices( string productId )
	{
		const string path = ShopPrices.Path;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( path ) )
				return $"Missing {path}. Startup skips this file. A manual refresh requires a file. Use {{}} for no approvals.";

			var json = data.ReadAllText( path );
			if ( json is null ) return $"Cannot read {path}. Check the file and server read access.";
			if ( !ShopPrices.TryParse( json, out var prices, out var error ) ) return error;

			if ( productId != null )
			{
				var selected = new SelectedShopPricePreview( prices, productId );
				return $"Shop price dry run valid, not applied — {productId}. {ShopPriceComparison.Describe( selected )} "
					+ $"Pending override: {selected.PendingOverride}. Product definitions unchecked. "
					+ EmptyInventoryIllustration( selected, Current );
			}

			var blocked = 0;
			foreach ( var price in prices.Values )
				if ( price.StockLimit == 0 ) blocked++;
			return $"Shop price dry run valid, not applied — {prices.Count} entries, {blocked} with zero stock limit. "
				+ ShopPriceComparison.Describe( prices ) + " "
				+ "Product definitions unchecked. Use rp_shop_refresh to validate definitions and apply prices.";
		}
		catch ( Exception )
		{
			return $"Cannot read {path}. Check the file and server read access.";
		}
	}

	private static string EmptyInventoryIllustration( SelectedShopPricePreview selected, RpSettings settings )
	{
		const string label = "Empty inventory illustration only";
		if ( !selected.TryGetValue( selected.ProductId, out var price ) )
			return $"{label} · No proposed stock limit.";
		if ( price.StockLimit == 0 ) return $"{label} · Blocked by zero stock (0 units).";
		if ( settings is null ) return $"{label} · No active settings to calculate a ceiling.";

		var stack = settings.MaxUnitsPerStack;
		var total = settings.MaxInventoryUnits;
		var ceiling = price.StockLimit;
		if ( stack > 0 ) ceiling = Math.Min( ceiling, stack );
		if ( total > 0 ) ceiling = Math.Min( ceiling, total );
		static string Cap( int limit ) => limit == 0 ? "0 (unlimited)" : limit.ToString();
		return $"{label} · Unit ceiling = {ceiling} · Active MaxUnitsPerStack = {Cap( stack )} · MaxInventoryUnits = {Cap( total )}.";
	}
}

// A configuration-only host may have no scene shop to supply a published baseline.
internal static partial class ShopPriceComparison
{
	internal static string Describe( IReadOnlyDictionary<string, ShopPrice> candidate )
	{
		string result = "Comparison pending. No current shop snapshot available.";
		try { ComparePublished( candidate, ref result ); }
		catch ( Exception ) { return "Comparison pending. Cannot inspect the current shop."; }
		return result;
	}

	static partial void ComparePublished( IReadOnlyDictionary<string, ShopPrice> candidate, ref string result );
}
