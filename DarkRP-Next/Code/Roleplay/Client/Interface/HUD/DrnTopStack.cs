using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The HUD's top-centre column: emergency banner, wanted card, custody card, then a care offer, in flow from the top edge
/// margin so none overlap. Passive: takes no input.
/// </summary>
public sealed class DrnTopStack : Panel
{
	public DrnTopStack()
	{
		Style.PointerEvents = PointerEvents.None;
		StyleSheet.Load( "/Roleplay/Client/Interface/HUD/DrnTopStack.scss" );
	}
}
