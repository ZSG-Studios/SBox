namespace DarkRPNext.Client;

/// <summary>What every HUD card shares beside its background (DrnPlayerHud.PanelBack): the outline in high contrast. The
/// widths are in each card's sheet, under its .outlined.</summary>
internal static class DrnHudCard
{
	/// <summary>The class that gives a card its outline, or none.</summary>
	internal static string Mark => DrnThemeSheet.HighContrast ? "outlined" : "";

	/// <summary>The outline's colour. Always stated: an emptied inline style would keep the old one. Put the card's own
	/// coloured stripe after it.</summary>
	internal static string Outline( DrnTheme.Palette colors ) =>
		$"border-color:{(DrnThemeSheet.HighContrast ? DrnTheme.Mix( colors.Raised, colors.Text, 55 ) : "transparent")};";
}
