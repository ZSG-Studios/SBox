namespace DarkRPNext;

/// <summary>
/// The owner's capacity limits (MaxInventoryUnits, MaxInventoryStacks, MaxUnitsPerStack) for every way an item arrives.
/// An open process keeps room for what it will give back (its inputs on cancel) or give (its output on finish), so
/// settling one is never refused and never ends over a limit.
/// </summary>
internal static class DrnInventoryRoom
{
	/// <summary>Every holding the account can end up with from here: as it is, or after its open process settles either way.</summary>
	internal static IEnumerable<IReadOnlyDictionary<string, int>> Possible( Profile owner )
	{
		if ( owner.Processes is not { Count: > 0 } )
		{
			yield return owner.Inventory;
			yield break;
		}
		foreach ( var open in owner.Processes.Values )
		{
			yield return With( owner.Inventory, ProfileJournal.ParseProcessItems( open.Items ) );
			yield return With( owner.Inventory, [new( open.ProductId, open.Quantity )] );
		}
	}

	internal static bool Fits( Profile owner, RpSettings settings, string product, int quantity ) =>
		Possible( owner ).All( held => Fits( held, settings, product, quantity ) );

	/// <summary>Whether <paramref name="quantity"/> more units stay within every limit. Zero means unlimited.</summary>
	internal static bool Fits( IReadOnlyDictionary<string, int> held, RpSettings settings, string product, int quantity )
	{
		var units = settings.MaxInventoryUnits;
		var stacks = settings.MaxInventoryStacks;
		var each = settings.MaxUnitsPerStack;
		if ( units == 0 && stacks == 0 && each == 0 ) return true;
		var own = held.GetValueOrDefault( product );
		return (units == 0 || held.Values.Sum( x => (long)Math.Max( 0, x ) ) + quantity <= units)
			&& (stacks == 0 || own > 0 || held.Values.Count( x => x > 0 ) < stacks)
			&& (each == 0 || (long)own + quantity <= each);
	}

	private static Dictionary<string, int> With( IReadOnlyDictionary<string, int> held, IEnumerable<KeyValuePair<string, int>> more )
	{
		var sum = held.ToDictionary( x => x.Key, x => x.Value );
		foreach ( var (product, quantity) in more ?? [] ) sum[product] = sum.GetValueOrDefault( product ) + quantity;
		return sum;
	}
}
