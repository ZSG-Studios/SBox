#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

public partial class DrnIntro
{
	// The menu key (M or its alternate) never gets swallowed: it finishes the introduction and opens the menu.
	private protected override bool HandleShortcut()
	{
		if ( !GuideShortcut.CityPressed ) return false;
		var scene = Scene;
		var owner = viewer;
		Finish();
		// Closing can synchronously change the player or mount another menu.
		if ( scene.IsValid() && !scene.IsDestroyed && ReferenceEquals( scene, Game.ActiveScene ) &&
			owner?.Current == true && ActiveOverlay( scene ) == null &&
			Sandbox.UI.InputFocus.Next == null ) DrnMenu.Toggle();
		return true;
	}
}
#endif
