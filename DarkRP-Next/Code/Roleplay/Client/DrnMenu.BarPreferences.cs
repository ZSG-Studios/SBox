#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Client;

public static partial class DrnMenu
{
	/// <summary>Feeds the HUD's hotbar binding to the open menu's Settings page. Returns the unbind, or null when the menu
	/// is not the active screen.</summary>
	internal static Action BindBarPreferences( Scene scene,
		Func<Scene, GameManager, Connection, long, DrnPreferences.HotbarBinding> read ) =>
		scene.IsValid() && CityOverlay.ActiveOverlay( scene ) is DrnMenuShell menu ? menu.BindBarPreferences( read ) : null;

	/// <summary>Re-reads the hotbar binding on the open menu's Settings page. Does nothing when the menu is closed.</summary>
	internal static void RefreshBarPreferences( Scene scene )
	{
		if ( scene.IsValid() && CityOverlay.ActiveOverlay( scene ) is DrnMenuShell menu ) menu.RefreshBarPreferences();
	}
}
#endif
