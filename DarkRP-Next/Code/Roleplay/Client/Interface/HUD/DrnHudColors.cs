using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// The HUD's fixed colours, named once. Theme colours come from <see cref="DrnTheme"/>; these are the ones a theme
/// does not carry.
/// </summary>
internal static class DrnHudColors
{
	// Notice signals: the stock notice API takes a colour, and DrnNotices reads it back to pick warning or danger.
	public static Color NoticeWarning => new( 1f, 0.85f, 0.2f );
	public static Color NoticeDanger => new( 1f, 0.2f, 0.2f );

	// A plain notice whose theme accent cannot be read.
	public static Color Plain => Color.White;

	// Meter and armour-tier tints: the light one on dark panels, the dark one on light panels.
	public static (string Light, string Dark) Health => ("#80DA9C", "#0D431D");
	public static (string Light, string Dark) Food => ("#FFAD70", "#622700");
	public static (string Light, string Dark) Water => ("#72CFFF", "#003D5C");
	public static (string Light, string Dark) Stamina => ("#DFB2FF", "#491769");

	// The vitals card. Under the default theme, exactly the approved reference's colours; any other preset, or high
	// contrast, recolours it from the palette. Each meter has its fill and track.
	public sealed record CardColors( string Back, string AccentDim, string Zone, string Medallion, string MedallionEnd, string Text, string Ink, string Muted, string Accent,
		string ShieldFill, string CashMark, string BankMark, string TrackEdge, string RingTrack, (string Fill, string Track) Health, (string Fill, string Track) Armour,
		(string Fill, string Track) Food, (string Fill, string Track) Water, (string Fill, string Track) Stamina,
		(string Fill, string Track) Low, (string Fill, string Track) Critical );

	public const string CardRating = "#ffffff";

	public static CardColors CardFor( DrnTheme.Palette p, bool highContrast )
	{
		// The card is the player's theme; only the meters keep their own colours (dark ink on a light theme).
		(string, string) Meter( (string Light, string Dark) tint, string track )
		{
			if ( DrnTheme.Ratio( tint.Light, p.Background ) >= 4.5 ) return (tint.Light, track);
			var fill = DrnTheme.Ratio( tint.Dark, p.Background ) >= 4.5 ? tint.Dark : p.Text;
			return (fill, DrnItemTints.Alpha( fill, "0.28" ));
		}
		(string, string) Warning( string fill ) => (fill, DrnTheme.Mix( p.Background, fill, 30 ));
		var armour = Meter( Armor, "#2b3654" );
		return new( p.Background, DrnTheme.Mix( p.Panel, p.Accent, 18 ), p.Panel, DrnTheme.Mix( p.Raised, p.Text, 9 ), p.Raised, p.Text, p.Text,
			p.Muted, p.Accent, armour.Item2, p.Success, p.Warning, "#000000", p.Background, Meter( Health, "#24402e" ), armour,
			Meter( Food, "#493526" ), Meter( Water, "#21414f" ), Meter( Stamina, "#3a3052" ), Warning( p.Accent ), Warning( p.Danger ) );
	}

	// The engine blends see-through colours in linear light, where a light tint over a dark panel comes out far lighter
	// than it was drawn (6.4% white read #4C4845 for #252323). So both strengths are worked out here.

	/// <summary>The see-through white or black that, over <paramref name="back"/>, shows as <paramref name="box"/>: white
	/// for a box lighter than its panel (as in the dark theme), black for a darker one.</summary>
	internal static string BoxTint( string back, string box )
	{
		static float Light( string hex )
		{
			var sum = 0f;
			for ( var i = 1; i < 6; i += 2 )
			{
				var v = System.Convert.ToInt32( hex.Substring( i, 2 ), 16 ) / 255f;
				sum += v <= 0.04045f ? v / 12.92f : System.MathF.Pow( (v + 0.055f) / 1.055f, 2.4f );
			}
			return sum;
		}
		var under = Light( back );
		var lighter = Light( box ) > under;
		var over = (lighter ? 3f : 0f) - under; // three channels of white, or of black
		var alpha = System.MathF.Abs( over ) < 0.001f ? 0f : System.Math.Clamp( (Light( box ) - under) / over, 0f, 1f );
		var tone = lighter ? 255 : 0;
		return System.FormattableString.Invariant( $"rgba({tone}, {tone}, {tone}, {alpha:0.####})" );
	}

	/// <summary>"HUD background" as the engine needs it: 85% lets as much of the ground through as it did in the drawing.</summary>
	internal static string PanelAlpha( float setting ) =>
		(1f - System.MathF.Pow( 1f - System.Math.Clamp( setting, 0f, 1f ), 1.55f )).ToString( "0.###", System.Globalization.CultureInfo.InvariantCulture );

	public static (string Light, string Dark) Armor => ("#9db8ff", "#06376A"); // every vest: one blue
}
