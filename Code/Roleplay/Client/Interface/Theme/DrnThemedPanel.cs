using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Base for any DarkRP Next panel that uses the shared drn-* classes. Loads the component
/// layout (DrnComponents.scss) and keeps the live palette sheet attached, so the panel and
/// all its descendants follow the player's colors without inline styles or rebuilds.
/// Razor: <c>@inherits DrnThemedPanel</c>. Override Tick? Call base.Tick().
/// </summary>
public class DrnThemedPanel : Panel
{
	public const string ComponentSheet = "/Roleplay/Client/Interface/Theme/DrnComponents.scss";
	private StyleSheet palette;
	private string lastTitle;
	private object lastCallback;

	public DrnThemedPanel()
	{
		StyleSheet.Load( ComponentSheet );
		DrnThemeSheet.Bind( this, ref palette );
	}

	public override void Tick()
	{
		base.Tick();
		// Razor assigns Tooltip after construction and may reuse this panel for another title.
		// Keep an explicit Set callback on the same title, but retire its detail on a direct edit.
		if ( Tooltip != lastTitle && TooltipClass == DrnTooltip.Class && ReferenceEquals( OnTooltip, lastCallback ) )
			OnTooltip = null;
		DrnTooltip.Adopt( this );
		lastTitle = Tooltip;
		lastCallback = OnTooltip;
		DrnThemeSheet.Bind( this, ref palette );
	}
}
