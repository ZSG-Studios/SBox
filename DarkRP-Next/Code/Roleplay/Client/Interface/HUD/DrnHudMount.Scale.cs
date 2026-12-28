#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// The one scale of the whole HUD: the interface size, smaller only where the bar would not fit, so every
// piece shrinks together. The bar takes it as its own drawn size (DrnPlayerHud.DrawnScale); every other piece stands on
// a screen set to it here, so its text, icons, padding, widths and edge gaps grow with the bar. No piece has its own.
internal sealed partial class DrnHudMount
{
    private float SharedScale()
    {
        // The screen's width in the drawing's units: 1080 is the view height.
        var width = Screen.Height > 0 ? Screen.Width * 1080f / Screen.Height : 0;
        return view.IsValid() ? view.DrawnScale(width) : PieceScale(width, DrnThemeSheet.MenuScale);
    }

    private static void ScaleScreen(ScreenPanel screen, float scale)
    {
        if (!screen.IsValid() || !float.IsFinite(scale) || scale <= 0) return;
        if (!screen.AutoScreenScale) screen.AutoScreenScale = true;
        if (screen.ScaleStrategy != ScreenPanel.AutoScale.ConsistentHeight) screen.ScaleStrategy = ScreenPanel.AutoScale.ConsistentHeight;
        if (MathF.Abs(screen.Scale - scale) > 0.0001f) screen.Scale = scale;
    }

    // Sandbox's HUD screen carries our cards and also the Q and C menus. It is the HUD's while those are shut; while one is
    // open the cards are faded out and the screen is the menu's again: the M menu's scale (screen height / 1080) times Interface
    // size. Desktop scaling made Q and C half size at 4K.
    private ScreenPanel canvasScreen;

    private void ScaleCanvas(HudLayer layer)
    {
        var screen = layer.GameObject.Components.GetInAncestorsOrSelf<ScreenPanel>();
        if (!screen.IsValid()) return;
        canvasScreen = screen;
        if (SpawnMenuHost.IsOpen) MenuCanvas();
        else ScaleScreen(screen, SharedScale());
    }

    private void MenuCanvas()
    {
        ScaleScreen(canvasScreen, DrnThemeSheet.MenuScale);
    }
}
#endif
