using System;
using System.Linq;
using Sandbox;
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
#if !SERVER
	private const float GuideGap = 10f; // Matches $drn-hud-pad.
	// GuideShortcut.scss top + minimum chip height - stack edge, before the first layout.
	private const float MinimumGuidePadding = 16f + 30f - 24f + GuideGap;
	private float guidePadding;

	internal void ReserveGuideSpace( Panel canvas )
	{
		var shortcut = canvas.Children.FirstOrDefault( panel =>
			panel.IsValid() && !panel.IsDeleting && panel.IsVisible && GuideShortcut.IsShortcutHint( panel ) );
		var nextPadding = 0f;
		if ( shortcut != null )
		{
			// Both rectangles use screen pixels. The padding uses logical panel units.
			var clearance = (shortcut.Box.Rect.Bottom - Box.Rect.Top) * canvas.ScaleFromScreen + GuideGap;
			nextPadding = shortcut.Box.Rect.Height > 0 && canvas.ScaleFromScreen > 0 && float.IsFinite( clearance )
				? MathF.Max( MinimumGuidePadding, MathF.Ceiling( clearance ) )
				: MathF.Max( MinimumGuidePadding, guidePadding );
		}

		if ( guidePadding == nextPadding ) return;
		guidePadding = nextPadding;
		Style.PaddingTop = nextPadding;
	}
#endif

	public DrnLeftStack()
	{
		Style.PointerEvents = PointerEvents.None;
		StyleSheet.Load( "/Roleplay/Client/Interface/HUD/DrnLeftStack.scss" );
	}
}
