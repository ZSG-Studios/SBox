using Sandbox;

namespace DarkRPNext.Client;

/// <summary>Which crosshair the HUD draws (design decision 2026-12-18).</summary>
public enum DrnCrosshairStyle
{
	/// <summary>The DarkRP Next dot. Default.</summary>
	Dot,
	/// <summary>The weapon's own reticle, which keeps spread, lock-on and throw cues.</summary>
	Weapon,
	/// <summary>No crosshair.</summary>
	None,
}

/// <summary>
/// Typed read of the crosshair settings (<c>crosshair.style</c>, <c>.color</c>, <c>.size</c>, <c>.opacity</c> in the
/// settings record). Values follow the settings screen's live preview. A missing or unreadable record gives the defaults:
/// dot, white, 100% size, fully opaque.
/// </summary>
public static class DrnCrosshairPreference
{
	public static DrnCrosshairStyle Style => DrnPlayerSettings.Effective( "crosshair.style" ) switch
	{
		"weapon" => DrnCrosshairStyle.Weapon,
		"none" => DrnCrosshairStyle.None,
		_ => DrnCrosshairStyle.Dot,
	};

	/// <summary>The chosen color (white by default), or null for the color preset's accent, which follows palette changes.</summary>
	public static Color? Tint => DrnPlayerSettings.Effective( "crosshair.color" ) switch
	{
		"accent" => (Color?)null,
		"green" => new Color( 0.36f, 1f, 0.36f ),
		"yellow" => new Color( 1f, 0.89f, 0.36f ),
		"red" => new Color( 1f, 0.36f, 0.36f ),
		"cyan" => new Color( 0.36f, 0.95f, 1f ),
		"magenta" => new Color( 1f, 0.36f, 0.95f ),
		_ => new Color( 1f, 1f, 1f ),
	};

	/// <summary>Size factor: 0.5 to 2, 1 by default.</summary>
	public static float Size => DrnPlayerSettings.Percent( "crosshair.size" ) / 100f;

	/// <summary>Opacity: 0.25 to 1, 1 by default.</summary>
	public static float Opacity => DrnPlayerSettings.Percent( "crosshair.opacity" ) / 100f;

	/// <summary>Advances whenever a saved or previewed setting changes; include it in a BuildHash.</summary>
	public static int Revision => DrnPlayerSettings.Revision;
}
