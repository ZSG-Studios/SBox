using System;

namespace DarkRPNext.Client;

// The HUD's backgrounds, for the piece and for any card that should look like it (DrnHudMeter, the party card).
public sealed partial class DrnPlayerHud
{
	/// <summary>A card's own background: the theme's, as see-through as Settings · HUD "HUD background" says.</summary>
	internal static string PanelBack( DrnHudColors.CardColors card ) =>
		DrnItemTints.Alpha( card.Back, DrnHudColors.PanelAlpha( DrnThemeSheet.HighContrast ? 1f : SettingBackground ) );

	/// <summary>A box on that background: a light tint, or solid and outlined in high contrast.</summary>
	internal static string BoxStyle( DrnHudColors.CardColors card )
	{
		if ( DrnThemeSheet.HighContrast )
		{
			var colors = DrnTheme.Current;
			return $"background-color:{card.Zone};border-color:{DrnTheme.Mix( colors.Raised, colors.Text, 55 )};";
		}
		return $"background-color:{DrnHudColors.BoxTint( card.Back, card.Zone )};border-color:transparent;";
	}

	// A top-row icon, about side wide or high. Its box (.glyph, 28) is taller than any icon's line: a label whose line
	// (1.2 x the font) is taller than its box is drawn too high. The line is made a whole even number, so the space
	// above and below it is a whole number too and nothing is floored away.
	internal static string Glyph( string icon, float side, string color, int box = 28 )
	{
		var shape = DrnIconCentre.Of( icon );
		var largest = MathF.Max( shape.Width, shape.Height );
		var font = MathF.Round( side / largest * 0.6f ) / 0.6f;
		return DrnIconCentre.Style( icon, box, box, font * largest ) + $" color: {color};";
	}

	/// <summary>Changes when the background setting does, for a card's BuildHash.</summary>
	internal static float BackgroundRevision => SettingBackground;
}
