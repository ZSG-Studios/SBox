#if !SERVER
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnPreferences
{
	// Each Razor Panel instance is its own style root, including after a keyed replacement.
	public DrnPreferences()
	{
		StyleSheet.Load( "/Roleplay/Client/Interface/Theme/DrnPreferences.razor.scss" );
	}
}
#endif
