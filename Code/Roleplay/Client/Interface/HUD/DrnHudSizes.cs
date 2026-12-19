namespace DarkRPNext.Client;

/// <summary>
/// HUD sizes that both C# and inline Razor styles use, so they compile on client and server alike (DrnHudMount is
/// client-only). Twins of DrnHudMount.BarCell, BarGap and BarEdge (BarOptions.cs, which QA's bar-lane probe reads as
/// literals) and of DrnHudTokens.scss: change all of them together.
/// </summary>
internal static class DrnHudSizes
{
	/// <summary>One hotbar slot and the gap between slots ($drn-hud-cell).</summary>
	public const float BarCell = 86, BarGap = 4;

	/// <summary>The hotbar's distance from the bottom screen edge.</summary>
	public const float BarEdge = 24;

	/// <summary>High-contrast notice border; mirrors $drn-row-border (2px).</summary>
	public const int CardBorder = 2;
}
