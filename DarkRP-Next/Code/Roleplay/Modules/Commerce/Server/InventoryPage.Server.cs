namespace DarkRPNext;

internal static class InventoryPage
{
	internal static IEnumerable<KeyValuePair<string, int>> Largest( IReadOnlyDictionary<string, int> holdings,
		HashSet<string> excluded = null ) =>
		holdings.Where( item => item.Value > 0 && excluded?.Contains( item.Key ) != true )
			.OrderByDescending( item => item.Value ).ThenBy( item => item.Key, StringComparer.Ordinal );
	// Saved IDs remain visible even if the corresponding addon is no longer mounted.
	internal static string Format( IReadOnlyDictionary<string, int> holdings, int page )
	{
		const int size = 4;
		if ( page < 1 || page > int.MaxValue / size ) return "Use rp_inventory 1 to browse.";
		if ( holdings.Count == 0 ) return "Your inventory is empty.";
		int skip = (page - 1) * size;
		if ( skip >= holdings.Count ) return "No items on that page.";

		var rows = holdings.OrderBy( item => item.Key, StringComparer.Ordinal )
			.Skip( skip ).Take( size ).Select( item => $"{item.Key} × {item.Value}" ).ToList();
		if ( holdings.Count > skip + size ) rows.Add( $"Next page: rp_inventory {page + 1}" );
		return string.Join( "\n", rows );
	}
}
