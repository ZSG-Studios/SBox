using System;

namespace DarkRPNext.Client;

/// <summary>
/// The player's look preferences (high contrast, interface scale) for the screens shown before and while
/// joining: startup and loading. They read the same settings as the M menu (DrnThemeSheet), so they apply
/// wherever those settings can be read. With no local account yet, both are the defaults.
/// </summary>
internal static class DrnPreJoinLook
{
	internal static bool HighContrast => DrnThemeSheet.HighContrast;

	internal static float Scale
	{
		get
		{
			var scale = DrnThemeSheet.MenuScale;
			return float.IsFinite( scale ) && scale >= 0.5f && scale <= 2f ? scale : 1f;
		}
	}

	/// <summary>Root style that scales a full-screen view from its top-left corner and keeps it covering the screen.</summary>
	internal static string ScaleStyle()
	{
		var scale = Scale;
		if ( MathF.Abs( scale - 1f ) < 0.01f ) return "";
		// Boxes are laid out in whole pixels, rounded down, so the enlarged view could stop a pixel short of the right and
		// bottom edges. The extra 1.5px covers that down to 720p; whatever passes the edge is outside the window.
		var size = 100f / scale;
		return FormattableString.Invariant(
			$" transform: scale({scale:0.###}); transform-origin: 0% 0%; width: calc( {size:0.####}% + 1.5px ); height: calc( {size:0.####}% + 1.5px );" );
	}
}
