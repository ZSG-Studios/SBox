using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>Whether an item is eaten or drunk. Used for wording and item tile category.</summary>
public enum DrnConsumableKind { Food, Drink }

/// <summary>What one unit restores. Each value is 0–100.</summary>
public readonly record struct DrnConsumable( string Id, DrnConsumableKind Kind, int Food, int Water, int Stamina, string Name )
{
	/// <summary>True when at least one value restores something and all are in range.</summary>
	public bool Valid => Food is >= 0 and <= 100 && Water is >= 0 and <= 100 && Stamina is >= 0 and <= 100
		&& Food + Water + Stamina > 0;
}

/// <summary>
/// Built-in food and drink. The host may override values per product ID in <c>darkrp/consumables.json</c>;
/// the host's values decide. Clients use this table only to label item tiles before a reply arrives.
/// </summary>
public static class DrnConsumables
{
	private static readonly Dictionary<string, DrnConsumable> builtIn = new( StringComparer.Ordinal );

	static DrnConsumables()
	{
		foreach ( var item in new DrnConsumable[]
		{
			new( "drn.apple", DrnConsumableKind.Food, 15, 5, 0, "Apple" ),
			new( "drn.bread", DrnConsumableKind.Food, 25, 0, 0, "Bread loaf" ),
			new( "drn.sandwich", DrnConsumableKind.Food, 40, 0, 0, "Sandwich" ),
			new( "drn.burger", DrnConsumableKind.Food, 60, 0, 0, "Burger" ),
			new( "drn.water", DrnConsumableKind.Drink, 0, 40, 0, "Bottled water" ),
			new( "drn.soda", DrnConsumableKind.Drink, 0, 25, 15, "Soda" ),
			new( "drn.coffee", DrnConsumableKind.Drink, 0, 15, 40, "Coffee" ),
			// The editor dev session's test profile.
			new( "goods.apple", DrnConsumableKind.Food, 15, 5, 0, "Apple" ),
			new( "goods.bread", DrnConsumableKind.Food, 25, 0, 0, "Bread" ),
			new( "goods.water_large", DrnConsumableKind.Drink, 0, 40, 0, "Large water" ),
		} )
			builtIn.Add( item.Id, item );
	}

	/// <summary>Built-in products in a stable order.</summary>
	public static IReadOnlyCollection<DrnConsumable> BuiltIn => builtIn.Values;

	/// <summary>The built-in values for one product ID.</summary>
	public static bool TryGet( string productId, out DrnConsumable consumable )
	{
		consumable = default;
		return productId is not null && builtIn.TryGetValue( productId, out consumable );
	}
}
