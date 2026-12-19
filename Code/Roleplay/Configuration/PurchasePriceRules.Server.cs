using System.Collections.Generic;
using System.Text.Json;

namespace DarkRPNext;

internal static class PurchasePriceRules
{
	// A present null value is an explicit block. All keys must resolve, including blocked entries.
	internal static Dictionary<string, int?> Parse( string json, string kind, string idExample )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( $"Expected a {kind} price object." );

		var rules = new Dictionary<string, int?>( StringComparer.Ordinal );
		foreach ( var entry in document.RootElement.EnumerateObject() )
		{
			if ( !NamespacedId.IsValid( entry.Name ) )
				throw new JsonException( $"Expected a lowercase {idExample} ID." );
			if ( !rules.TryAdd( entry.Name, ReadRule( entry ) ) )
				throw new JsonException( $"Duplicate {kind} {entry.Name}." );
		}
		return rules;
	}

	private static int? ReadRule( JsonProperty entry )
	{
		if ( entry.Value.ValueKind == JsonValueKind.Object )
		{
			var fields = entry.Value.EnumerateObject();
			if ( fields.MoveNext() )
			{
				var field = fields.Current;
				if ( fields.MoveNext() ) throw new JsonException( $"Expected one field in {entry.Name}." );
				if ( field.Name == "Purchasable" && field.Value.ValueKind == JsonValueKind.False ) return null;
				if ( field.Name == "Price" && field.Value.ValueKind == JsonValueKind.Number
					&& field.Value.TryGetInt32( out var price ) && price > 0 ) return price;
			}
		}
		throw new JsonException( $"Expected a positive integer Price or Purchasable set to false for {entry.Name}." );
	}
}
