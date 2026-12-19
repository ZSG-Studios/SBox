using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Operator food and drink values in <c>darkrp/consumables.json</c>: product ID → Kind, Food, Water, Stamina.
/// A missing file means the built-in table only. An invalid file keeps the previous accepted values.
/// Lookup order: this file, then <see cref="DrnConsumables"/>, then an older food approval (Food only).
/// </summary>
internal sealed class ConsumableValues
{
	internal const string Path = "darkrp/consumables.json";
	internal const int MaxEntries = 256;

	private Dictionary<string, DrnConsumable> active = new( StringComparer.Ordinal );

	internal int Count => active.Count;

	/// <summary>Take another reader's accepted values (a staged reload that already succeeded).</summary>
	internal void Replace( ConsumableValues accepted )
	{
		if ( accepted is not null ) active = accepted.active;
	}

	internal bool TryResolve( string productId, FoodApprovals approvals, out DrnConsumable consumable )
	{
		consumable = default;
		if ( productId is null ) return false;
		if ( active.TryGetValue( productId, out consumable ) ) return consumable.Valid;
		if ( DrnConsumables.TryGet( productId, out consumable ) ) return consumable.Valid;
		if ( approvals is not null && approvals.TryGetPoints( productId, out var points ) && points is > 0 and <= 100 )
		{
			consumable = new DrnConsumable( productId, DrnConsumableKind.Food, points, 0, 0, productId );
			return true;
		}
		return false;
	}

	internal static Dictionary<string, DrnConsumable> Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected an object of product IDs." );
		var result = new Dictionary<string, DrnConsumable>( StringComparer.Ordinal );
		foreach ( var entry in document.RootElement.EnumerateObject() )
		{
			if ( !AddonMetadata.ValidId( entry.Name ) ) throw new JsonException( $"Invalid product ID {entry.Name}." );
			if ( result.ContainsKey( entry.Name ) ) throw new JsonException( "Duplicate product ID." );
			if ( result.Count >= MaxEntries ) throw new JsonException( $"At most {MaxEntries} products." );
			if ( entry.Value.ValueKind != JsonValueKind.Object ) throw new JsonException( "Each product needs an object." );

			var kind = DrnConsumableKind.Food;
			int food = 0, water = 0, stamina = 0;
			string name = entry.Name;
			var seen = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var field in entry.Value.EnumerateObject() )
			{
				if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate field." );
				switch ( field.Name )
				{
					case "Kind":
						kind = field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() switch
						{
							"food" => DrnConsumableKind.Food,
							"drink" => DrnConsumableKind.Drink,
							_ => throw new JsonException( "Kind must be food or drink." ),
						} : throw new JsonException( "Kind must be food or drink." );
						break;
					case "Food": food = PolicyValidation.Integer( field, 0, 100 ); break;
					case "Water": water = PolicyValidation.Integer( field, 0, 100 ); break;
					case "Stamina": stamina = PolicyValidation.Integer( field, 0, 100 ); break;
					case "Name":
						if ( field.Value.ValueKind != JsonValueKind.String || !PolicyValidation.Plain( field.Value.GetString(), 1, 32 ) )
							throw new JsonException( "Name must be plain text of 1 to 32 characters." );
						name = field.Value.GetString();
						break;
					default: throw new JsonException( "Unknown consumable field." );
				}
			}
			var item = new DrnConsumable( entry.Name, kind, food, water, stamina, name );
			if ( !item.Valid ) throw new JsonException( $"{entry.Name} must restore at least one point." );
			result.Add( entry.Name, item );
		}
		return result;
	}

	internal bool TryReload( out string error )
	{
		error = $"Cannot read {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				active = new( StringComparer.Ordinal );
				error = null;
				return true;
			}
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;
			error = $"Invalid {Path}. Each product ID maps to an object with optional Kind (\"food\" or \"drink\"), Food, Water and Stamina (integers 0 to 100, at least one positive) and Name (1 to 32 characters).";
			active = Parse( json );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
