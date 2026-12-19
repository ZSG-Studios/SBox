using System;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>Shortens the host's private-reply text for the commerce pages.</summary>
internal static class DrnCommerceText
{
	/// <summary>
	/// The host's refusal reason without the console hints meant for the text reply
	/// ("Check rp_shop", "See rp_inventory") or account numbers. Falls back when nothing is left.
	/// </summary>
	internal static string Reason( string message, string fallback )
	{
		if ( string.IsNullOrWhiteSpace( message ) ) return fallback;
		var kept = message.Split( ". ", StringSplitOptions.RemoveEmptyEntries )
			.Select( s => s.Trim().TrimEnd( '.' ) )
			.Where( s => s.Length > 0 && !s.Contains( "rp_", StringComparison.Ordinal )
				&& !s.Contains( "rp ", StringComparison.Ordinal ) && !s.Contains( "Steam ID", StringComparison.Ordinal ) )
			.ToList();
		return kept.Count == 0 ? fallback : string.Join( ". ", kept ) + ".";
	}
}
