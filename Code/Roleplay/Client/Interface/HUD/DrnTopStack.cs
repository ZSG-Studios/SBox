using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The HUD's top-centre column: Government's emergency banner, then the custody card, in normal flow from the top edge
/// margin so the two never overlap. Passive: takes no input.
/// </summary>
public sealed class DrnTopStack : Panel
{
	public DrnTopStack()
	{
		Style.PointerEvents = PointerEvents.None;
		StyleSheet.Load( "/Roleplay/Client/Interface/HUD/DrnTopStack.scss" );
	}
}
