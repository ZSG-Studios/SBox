namespace DarkRPNext.Client;

/// <summary>
/// HUD sizes that both C# and inline Razor styles use, so they compile on client and server alike (DrnHudMount is
/// client-only). Twins of DrnHudMount.BarCell, SlotHeight, BarGap and BarEdge (BarOptions.cs, which a test reads as
/// literals) and of DrnHudTokens.scss: change all of them together.
/// </summary>
internal static class DrnHudSizes
{
	/// <summary>One hotbar slot's width and height and the gap between slots ($drn-hud-cell, $drn-card-slot).</summary>
	public const float BarCell = 56, SlotHeight = 56, BarGap = 5;

	/// <summary>The hotbar's distance from the bottom screen edge.</summary>
	public const float BarEdge = 24;

	/// <summary>High-contrast notice border; mirrors $drn-row-border (2px).</summary>
	public const int CardBorder = 2;

	/// <summary>The other cards' clear edge beside their stripe; mirrors $drn-hairline (1px).</summary>
	public const int CardEdge = 1;
}
