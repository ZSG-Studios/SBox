using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The box one addon HUD element (Rp.Ui.TryRegisterHudElement, H2-21) lives in, in the HUD's top or left column after
/// the game's own cards. It caps the addon to one card (width and DrnHudTokens' $drn-hud-addon-height, overflow hidden)
/// and takes no input, so an addon can never cover vitals, the hotbar or the crosshair, or catch the mouse.
/// </summary>
public sealed class DrnAddonSlot : Panel
{
	public DrnAddonSlot()
	{
		Style.PointerEvents = PointerEvents.None;
		StyleSheet.Load( "/Roleplay/Client/Interface/HUD/DrnAddonSlot.scss" );
	}

	/// <summary>The registry key (pack.id) this slot holds.</summary>
	public string Key { get; set; }
}
