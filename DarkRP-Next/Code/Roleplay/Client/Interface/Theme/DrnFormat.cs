using System.Globalization;

namespace DarkRPNext.Client;

/// <summary>
/// The one way the UI writes money, durations and counts, so the HUD, the menu and world labels agree:
/// <c>$2,500</c>, <c>45 s</c>, <c>5 min</c>, <c>1 h 20 min</c>, <c>3 players</c>. English text only; pages that
/// still carry a French line keep their own wording for it.
/// </summary>
public static class DrnFormat
{
	private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

	/// <summary>Grouped whole number: 2,500.</summary>
	public static string Number( long value ) => value.ToString( "N0", Invariant );

	/// <summary>Dollars, shortened by DrnMoney: $950, $2.5K, -$40.</summary>
	public static string Money( long amount ) => DrnMoney.Text( amount );

	/// <summary>Signed change for gains and costs: +$150, -$40, $0.</summary>
	public static string MoneyChange( long amount ) =>
		amount > 0 ? "+" + Money( amount ) : Money( amount );

	/// <summary>Whole seconds as 45 s, 5 min, 5 min 30 s, 2 h, 1 h 20 min. Seconds are dropped once there are hours.</summary>
	public static string Duration( long seconds )
	{
		if ( seconds < 0 ) seconds = 0;
		if ( seconds < 60 ) return $"{seconds} s";
		var hours = seconds / 3600;
		var minutes = seconds % 3600 / 60;
		var rest = seconds % 60;
		if ( hours > 0 )
			return minutes > 0 ? $"{Number( hours )} h {minutes} min" : $"{Number( hours )} h";
		return rest > 0 ? $"{minutes} min {rest} s" : $"{minutes} min";
	}

	/// <summary>How long ago: just now, 5 min ago, 3 h 20 min ago, 4 d ago, and from a month on the date.</summary>
	public static string Ago( long unixSeconds )
	{
		var seconds = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() - unixSeconds;
		if ( seconds < 60 ) return "just now";
		if ( seconds < 86400 ) return $"{Duration( seconds - seconds % 60 )} ago";
		if ( seconds < 30 * 86400 ) return $"{seconds / 86400} d ago";
		return System.DateTimeOffset.FromUnixTimeSeconds( unixSeconds ).ToLocalTime().ToString( "d MMM yyyy", Invariant );
	}

	/// <summary>A count with its noun: 1 player, 0 players, 2,500 players. Plural defaults to singular + "s".</summary>
	public static string Count( long count, string singular, string plural = null ) =>
		$"{Number( count )} {(count == 1 ? singular : plural ?? singular + "s")}";
}
