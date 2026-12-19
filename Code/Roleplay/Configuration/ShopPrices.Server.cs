using Sandbox;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>Per-unit integer cost and maximum units of this product held per account.</summary>
internal readonly record struct ShopPrice( int Cost, int StockLimit );

// Carry the selector through the read-only comparison without changing the catalog or filtering the file.
internal sealed class SelectedShopPricePreview : System.Collections.ObjectModel.ReadOnlyDictionary<string, ShopPrice>
{
	internal string ProductId { get; }
	internal string PendingOverride => DescribeOverride( this );

	internal SelectedShopPricePreview( Dictionary<string, ShopPrice> prices, string productId ) : base( prices )
	{
		ProductId = productId;
	}

	internal string DescribeOverride( IReadOnlyDictionary<string, ShopPrice> prices )
	{
		if ( !prices.TryGetValue( ProductId, out var price ) ) return "omitted";
		var state = price.StockLimit == 0 ? "blocked, " : "";
		return $"{state}Cost = {price.Cost}, StockLimit = {price.StockLimit}";
	}
}

/// <summary>Trusted server pricing. No startup, transaction or inventory side effects.</summary>
internal sealed class ShopPrices
{
	internal const string Path = "darkrp/shop-prices.json";

	private IReadOnlyDictionary<string, ShopPrice> active;

	// Compare overrides, including explicitly blocked products omitted by TryGet.
	internal string DescribeChanges( IReadOnlyDictionary<string, ShopPrice> candidate )
	{
		var loaded = active;
		if ( loaded is null ) return "Comparison pending. No loaded price snapshot.";
		if ( candidate is SelectedShopPricePreview selected )
		{
			var removal = loaded.ContainsKey( selected.ProductId ) && !selected.ContainsKey( selected.ProductId );
			return $"Current override: {selected.DescribeOverride( loaded )}." + (removal ? " Removal pending." : "");
		}
		var added = 0;
		var changed = 0;
		foreach ( var pair in candidate )
		{
			if ( !loaded.TryGetValue( pair.Key, out var previous ) ) added++;
			else if ( previous != pair.Value ) changed++;
		}
		var removed = loaded.Count - (candidate.Count - added);
		return $"Override keys added = {added}, changed = {changed}, removed = {removed}.";
	}

	/// <summary>Look up an exact approved ID. A zero stock ceiling disables the listing.</summary>
	internal bool TryGet( string productId, out ShopPrice price )
	{
		price = default;
		if ( active is null || productId is null || !active.TryGetValue( productId, out var entry )
			|| entry.StockLimit == 0 ) return false;
		price = entry;
		return true;
	}

	/// <summary>
	/// On the server game thread, resolve the proposed IDs against trusted product definitions.
	/// Return false without replacing the previous snapshot on read, validation or discovery failure.
	/// </summary>
	internal bool TryReload( Func<IReadOnlyList<string>, IEnumerable<string>> resolveDefinitions, out string error )
	{
		// Read and discovery failures can include operator data. Only report the current stage.
		error = $"Cannot read {Path}. Check the file and server read access.";
		try
		{
			var json = FileSystem.Data.ReadAllText( Path );
			if ( json is null ) return false;

			if ( !TryParse( json, out var candidate, out error ) ) return false;
			var ids = new List<string>( candidate.Keys );
			ids.Sort( StringComparer.Ordinal );

			error = "Product discovery failed. Check mounted and registered products for duplicate IDs or invalid metadata.";
			var resolved = resolveDefinitions?.Invoke( ids.AsReadOnly() );
			if ( resolved is null ) return false;

			var defined = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var id in resolved )
			{
				if ( !NamespacedId.IsValid( id ) || !defined.Add( id ) )
				{
					error = "Invalid or duplicate product definition. Check mounted and registered IDs.";
					return false;
				}
			}
			foreach ( var id in ids )
			{
				if ( defined.Contains( id ) ) continue;
				// Only validated, length-bounded approval IDs reach this diagnostic.
				error = $"Missing product definition for {id}. Check mounts and registrations.";
				return false;
			}

			active = new System.Collections.ObjectModel.ReadOnlyDictionary<string, ShopPrice>( candidate );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

	internal static bool TryParse( string json, out Dictionary<string, ShopPrice> candidate, out string error )
	{
		error = $"Invalid {Path}. Expected a JSON object with unique lowercase pack.product IDs.";
		candidate = null;
		var entries = new Dictionary<string, ShopPrice>( StringComparer.Ordinal );
		try
		{
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;
			foreach ( var product in document.RootElement.EnumerateObject() )
			{
				if ( !NamespacedId.IsValid( product.Name ) || entries.ContainsKey( product.Name ) ) return false;
				if ( !TryReadPrice( product.Value, out var price ) )
				{
					error = $"Invalid {Path}. Each entry needs exactly one integer Cost (1-2147483647) and StockLimit (0-2147483647).";
					return false;
				}
				entries.Add( product.Name, price );
			}
		}
		catch ( JsonException )
		{
			return false;
		}
		candidate = entries;
		error = null;
		return true;
	}

	private static bool TryReadPrice( JsonElement entry, out ShopPrice price )
	{
		price = default;
		if ( entry.ValueKind != JsonValueKind.Object ) return false;

		int? cost = null;
		int? limit = null;
		foreach ( var field in entry.EnumerateObject() )
		{
			if ( field.Value.ValueKind != JsonValueKind.Number || !field.Value.TryGetInt32( out var value ) )
				return false;
			switch ( field.Name )
			{
				case "Cost" when cost is null && value > 0:
					cost = value;
					break;
				case "StockLimit" when limit is null && value >= 0:
					limit = value;
					break;
				default:
					return false;
			}
		}
		if ( cost is null || limit is null ) return false;
		price = new ShopPrice( cost.Value, limit.Value );
		return true;
	}
}

// Shared grammar for server-configured product, property group and job IDs.
internal static class NamespacedId
{
	internal static bool IsValid( string id )
	{
		if ( id is null || id.Length > 65 ) return false;
		var parts = id.Split( '.' );
		if ( parts.Length != 2 ) return false;
		foreach ( var part in parts )
		{
			if ( part.Length is < 1 or > 32 || part[0] is < 'a' or > 'z' ) return false;
			foreach ( var c in part )
				if ( c is not ( >= 'a' and <= 'z' or >= '0' and <= '9' or '_' ) ) return false;
		}
		return true;
	}
}
