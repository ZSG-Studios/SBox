#if !SERVER
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// The engine does not restyle the children of a hidden panel (display:none or opacity 0) when its screen rescales,
// and never catches up later: a window resized while a menu covered the HUD left the piece at its old pixel size for
// good. So whenever a screen's scale changes, every panel on it is marked to restyle; a hidden one does when shown.
internal sealed partial class DrnHudMount
{
	private readonly Dictionary<ScreenPanel, float> screenScales = new();

	partial void FollowScreenSize()
	{
		// Screens come and go with menus and respawns; forgetting them all only restyles once more.
		if ( screenScales.Count > 64 ) screenScales.Clear();
		foreach ( var screenPanel in Scene.GetAllComponents<ScreenPanel>() )
		{
			var root = screenPanel.GetPanel();
			if ( !root.IsValid() ) continue;
			var scale = root.ScaleToScreen;
			if ( screenScales.TryGetValue( screenPanel, out var last ) && last == scale ) continue;
			screenScales[screenPanel] = scale;
			foreach ( var child in root.Descendants ) child.Style.Dirty();
		}
	}
}
#endif
