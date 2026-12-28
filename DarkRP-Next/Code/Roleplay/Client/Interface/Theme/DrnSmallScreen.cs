namespace DarkRPNext.Client;

/// <summary>UI-Plan §36: when space is limited the menu's page list becomes a drawer and Inventory shows an item on its own.
/// Limited: a window under 900 pixels wide (the menu is drawn too small to spare a rail or a column), or a menu under
/// 900 layout units wide (a tall or narrow window).</summary>
internal static class DrnSmallScreen
{
	public const float Limit = 900f;

	internal static bool Is( float menuUnits, float windowPixels ) =>
		(menuUnits > 0 && menuUnits < Limit) || (windowPixels > 0 && windowPixels < Limit);
}
