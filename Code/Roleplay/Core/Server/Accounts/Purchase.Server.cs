namespace DarkRPNext;

internal static class Purchase
{
	// Match the persistent pack.product syntax. Recovery must not consult
	// the mounted catalog, which can change independently of the journal.
	internal static bool ValidProduct( string id )
	{
		if ( id is null || id.Length is < 3 or > 65 ) return false;
		var parts = id.Split( '.' );
		return parts.Length == 2 && parts.All( part => part.Length is >= 1 and <= 32
			&& part[0] is >= 'a' and <= 'z'
			&& part.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' ) );
	}

	// Cash pays first, then bank (Balance): the buyer can afford cost <= cash + bank.
	internal static bool CanBuy( AccountPosition current, IReadOnlyDictionary<string, int> inventory,
		string productId, int cost, int stockLimit, Guid receipt, int cash = 0 ) =>
		current?.Valid == true && current.Sequence < int.MaxValue && receipt != Guid.Empty && cash >= 0
		&& cost > 0 && cost <= (long)current.Balance + cash && stockLimit > 0 && ValidProduct( productId )
		&& inventory.GetValueOrDefault( productId ) < stockLimit;

	/// <summary>The cash share of a purchase: min(cash, cost). The rest comes from the bank balance.</summary>
	internal static int CashShare( int cash, int cost ) => Math.Max( 0, Math.Min( cash, cost ) );
}
