using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The HUD's shared left column (PauseReports ruling R-38): the objective card with Activities' chips, then the party
/// card, stacked in normal flow from the top-left edge margin so they can never overlap each other. The column stops at
/// 55% of the HUD height (overflow hidden), which keeps it above the bottom-left vitals card: that card is at most
/// 210 units tall, 273 at 130%, plus the hotbar's height when it lifts beside the bar at 4:3, and so stays inside the
/// bottom 45% (486 of 1080 units). Passive: takes no input.
/// </summary>
public sealed class DrnLeftStack : Panel
{
	public DrnLeftStack()
	{
		Style.PointerEvents = PointerEvents.None;
		StyleSheet.Load( "/Roleplay/Client/Interface/HUD/DrnLeftStack.scss" );
	}
}
