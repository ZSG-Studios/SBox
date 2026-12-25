#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Death destroys the player object, and with it the HUD mounted for that pawn. The death card and the emergency
// banner belong to the session, not to a body, so they keep their own place on the scene's canvas while there is
// no live pawn. They are removed before the next pawn's HUD mounts, which adds its own.
internal sealed partial class DrnHudMount
{
    private DrnTopStack deadStack;
    private DrnEmergencyBanner deadBanner;
    private DrnDownedCard deadCard;

    private void ShowWhileDead()
    {
        var layer = Scene.Get<HudLayer>();
        var canvas = layer.IsValid() && layer.Active ? layer.Canvas : null;
        if (!canvas.IsValid() || canvas.IsDeleting || !canvas.IsVisible)
        {
            ReleaseDead();
            return;
        }
        ScaleCanvas(layer);
        ReconcileHint(ref deadStack, canvas, true);
        if (deadStack.IsValid()) ReconcileHint(ref deadBanner, deadStack, true);
        ReconcileHint(ref deadCard, canvas, true);
        var opacity = DrnPlayerHud.MenuCovers(Scene) ? 0f : 1f;
        Fade(deadStack, opacity);
        Fade(deadCard, opacity);
    }

    private void ReleaseDead()
    {
        RemoveHint(ref deadBanner);
        RemoveHint(ref deadStack);
        RemoveHint(ref deadCard);
    }
}
#endif
