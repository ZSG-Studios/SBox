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

	public DrnThemedPanel()
	{
		StyleSheet.Load( ComponentSheet );
		DrnThemeSheet.Bind( this, ref palette );
		// Tooltip="…" on any Drn component shows a DarkRP Next tooltip, not the Sandbox one.
		DrnTooltip.Adopt( this );
	}

	public override void Tick()
	{
		base.Tick();
		DrnThemeSheet.Bind( this, ref palette );
	}
}
