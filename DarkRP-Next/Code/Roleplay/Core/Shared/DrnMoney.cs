using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DarkRPNext;

/// <summary>
/// The one way players read money: $950, $1.2K, $25K, $3.4M. One decimal at most, always cut toward zero, so a balance
/// never shows more than the player has. Display only: stored values, typed amounts and logs stay exact.
/// </summary>
public static class DrnMoney
{
	private static readonly (ulong Size, string Suffix)[] Units =
		{ (1_000_000_000_000, "T"), (1_000_000_000, "B"), (1_000_000, "M"), (1_000, "K") };

	/// <summary>$1.2K; negative as -$1.2K.</summary>
	public static string Text( long amount ) => (amount < 0 ? "-$" : "$") + Short( amount );

	/// <summary>Every digit, $1,299: for a prompt the player agrees to, which must not show less than the charge.</summary>
	public static string Exact( long amount ) => (amount < 0 ? "-$" : "$") + Math.Abs( (decimal)amount ).ToString( "N0", CultureInfo.InvariantCulture );

	/// <summary>The same without the dollar sign, for wording that writes its own ("1.2K $", "${0}").</summary>
	public static string Number( long amount ) => (amount < 0 ? "-" : "") + Short( amount );

	/// <summary>Signed change: +$1.2K, -$40, $0.</summary>
	public static string Change( long amount ) => amount > 0 ? "+" + Text( amount ) : Text( amount );

	/// <summary>Shortens the exact "$12,500" amounts inside an already written text, such as a stored log line.</summary>
	public static string InText( string text ) => string.IsNullOrEmpty( text ) ? text : Regex.Replace( text,
		@"\$(\d{1,3}(?:,\d{3})+|\d+)(?![\d.]?\d)(?![KMBT])",
		m => long.TryParse( m.Groups[1].Value.Replace( ",", "" ), NumberStyles.None, CultureInfo.InvariantCulture, out var value )
			? Text( value ) : m.Value );

	private static string Short( long amount )
	{
		// The unsigned size, so long.MinValue has one too.
		var size = amount < 0 ? unchecked((ulong)(-(amount + 1)) + 1) : (ulong)amount;
		foreach ( var (unit, suffix) in Units )
		{
			if ( size < unit ) continue;
			var tenths = size / (unit / 10);
			var rest = tenths % 10;
			return (tenths / 10).ToString( "N0", CultureInfo.InvariantCulture )
				+ (rest == 0 ? "" : "." + rest.ToString( CultureInfo.InvariantCulture )) + suffix;
		}
		return size.ToString( CultureInfo.InvariantCulture );
	}
}
