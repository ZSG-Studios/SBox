using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

internal static class DrnBagPage
{
	private const int PageSize = 24;
	private const int UsableOnly = 1;
	private const int ByQuantity = 2;

	internal static (string Rows, int Start, int Count) Read(
		IReadOnlyDictionary<string, int> items, int start, string query, int flags, Func<string, bool> usable )
	{
		if ( items == null || items.Count == 0 ) return (string.Empty, 0, 0);

		var term = query?.Trim() ?? string.Empty;
		var onlyUsable = (flags & UsableOnly) != 0;
		var matches = items.Where( pair => pair.Value > 0 && AddonMetadata.ValidId( pair.Key )
			&& Matches( pair.Key, term ) );
		var ordered = (flags & ByQuantity) != 0
			? matches.OrderByDescending( pair => pair.Value ).ThenBy( pair => pair.Key, StringComparer.Ordinal )
			: matches.OrderBy( pair => pair.Key, StringComparer.Ordinal );

		// Snapshot before asking for capability. Filter across all pages only when
		// required, and reuse each positive answer for the matching wire row.
		var stacks = ordered.ToArray();
		if ( onlyUsable ) stacks = stacks.Where( pair => CanUse( pair.Key ) ).ToArray();
		if ( start < 0 || start >= stacks.Length ) start = 0;

		var rows = stacks.Skip( start ).Take( PageSize ).Select( pair =>
			$"{pair.Key}:{pair.Value}:{(onlyUsable || CanUse( pair.Key ) ? 1 : 0)}" );
		return (string.Join( "|", rows ), start, stacks.Length);

		bool CanUse( string id )
		{
			try { return usable?.Invoke( id ) == true; }
			catch ( Exception ) { return false; }
		}
	}

	private static bool Matches( string id, string term )
	{
		if ( term.Length == 0 || id.Contains( term, StringComparison.OrdinalIgnoreCase ) ||
			id.Replace( '_', ' ' ).Contains( term, StringComparison.OrdinalIgnoreCase ) ) return true;

		// Mirror the English DrnItemPresentation.Name without importing client UI.
		var key = id[(id.IndexOf( '.' ) + 1)..];
		var name = key == "water_large" ? "Large water"
			: string.Join( " ", key.Split( '_', StringSplitOptions.RemoveEmptyEntries ) );
		return name.Contains( term, StringComparison.OrdinalIgnoreCase );
	}
}
