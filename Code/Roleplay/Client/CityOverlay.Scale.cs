using Sandbox;

namespace DarkRPNext.Client;

public abstract partial class CityOverlay
{
	// Every M-menu overlay opens on its own ScreenPanel; scale it once, on open, by the player's Interface scale.
	static partial void ApplyMenuScale( ScreenPanel screen )
	{
		var scale = DrnThemeSheet.MenuScale;
		if ( screen.IsValid() && float.IsFinite( scale ) && scale > 0f ) screen.Scale *= scale;
	}
}
