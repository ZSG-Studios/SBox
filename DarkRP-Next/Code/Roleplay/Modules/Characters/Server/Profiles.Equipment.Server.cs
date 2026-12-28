namespace DarkRPNext;

internal sealed partial class Profiles
{
	/// <summary>
	/// Equipped units per account and product, installed by the host's equipment service. Debits never take a
	/// unit that is equipped. A failing reader blocks the debit rather than risk consuming equipped gear.
	/// </summary>
	internal Func<long, string, int> ReservedUnits { get; set; }

	private int Reserved( long account, string productId )
	{
		try { return Math.Max( 0, ReservedUnits?.Invoke( account, productId ) ?? 0 ); }
		catch ( Exception ) { return int.MaxValue; }
	}
}
