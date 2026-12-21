#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    private DrnOwnerLabel ownerLabel;
    private DrnDoorLabel doorLabel;
    private DrnUsePrompt usePrompt;
    private DrnToolGuide toolGuide;
    private DrnAmmo ammo;
    private DrnPickups pickups;
    private DrnNotices notices;
    private DrnTopStack topStack;
    private DrnEmergencyBanner emergency;
    private DrnJobAlert jobAlert;
    private DrnWantedCard wanted;
    private DrnCustodyCard custody;
    private DrnDownedCard downedCard;
    private DrnCareOffer careOffer;
    private DrnLeftStack leftStack;
    private DrnObjective objective;
    private DrnMailMark mailMark;
    private DrnVoiceCard voiceCard;
    private DrnPartyCard party;
    private DrnAfkWarning afkWarning;
    private DrnCrosshair crosshair;

    // Each hint is a direct child of the existing canvas. An alternate scene
    // that still contains its old presenter keeps exclusive ownership.
    partial void UpdateWorldHints()
    {
        var layer = Scene.Get<HudLayer>();
        var canvas = layer.IsValid() && layer.Active ? layer.Canvas : null;
        if (!canvas.IsValid() || canvas.IsDeleting || !canvas.IsVisible || !view.Active ||
            !panel.Active || !CityOverlay.HasLiveRecipient(manager, recipientId))
        {
            ReleaseWorldHints();
            return;
        }

        ReconcileHint(ref usePrompt, canvas, !Scene.Get<PressableHud>().IsValid());
        ReconcileHint(ref ownerLabel, canvas, true); // Sandbox's OwnerLabel is vetoed (DrnHudVeto); ours covers select tools
        ReconcileHint(ref doorLabel, canvas, true);
        ReconcileHint(ref toolGuide, canvas, !Scene.Get<ToolInfoPanel>().IsValid());
        var ownsReadouts = !Scene.Get<Vitals>().IsValid();
        ReconcileHint(ref ammo, canvas, ownsReadouts);
        ReconcileHint(ref pickups, canvas, ownsReadouts);
        ReconcileHint(ref notices, canvas, true);
        // The top-centre column: emergency banner (R-39), wanted (R-47), then custody.
        ReconcileHint(ref topStack, canvas, true);
        ReconcileHint(ref emergency, topStack, true);
        ReconcileHint(ref jobAlert, topStack, true);
        ReconcileHint(ref wanted, topStack, true);
        ReconcileHint(ref custody, topStack, true);
        ReconcileHint(ref downedCard, canvas, true);
        ReconcileHint(ref careOffer, canvas, true);
        // The left column holds the objective (with Activities' chips) and the party card in flow (R-38).
        ReconcileHint(ref leftStack, canvas, true);
        leftStack?.ReserveGuideSpace(canvas);
        ReconcileHint(ref objective, leftStack, true);
        ReconcileHint(ref mailMark, leftStack, true);
        ReconcileHint(ref party, leftStack, true);
        ReconcileHint(ref voiceCard, leftStack, true);
        ReconcileHint(ref afkWarning, canvas, true);
        HearNpcRefusals();
        HearChannelLines();
        HearJobNotices();
        HearProcessing();
        ReconcileHint(ref crosshair, canvas, true);
        if (ammo.IsValid()) ammo.Pawn = pawn;
        if (pickups.IsValid())
        {
            pickups.Pawn = pawn;
            pickups.Inventory = inventory;
            pickups.Recipient = recipient;
            // Notices.cs knows only PickupFeed. Reserve its measured height from this side.
            var top = (Hud.Margin + Notices.Height + 8f * Hud.Scale) * canvas.ScaleFromScreen;
            pickups.TopInset = float.IsFinite(top) ? (int)System.Math.Ceiling(top) : int.MaxValue;
        }
        if (toolGuide.IsValid()) toolGuide.PickupClearance = pickups.IsValid() ? pickups.GuideClearance() : 0;
        UpdateDriving(canvas);
        DriveDamage(canvas);
        DriveKills(canvas);
        UpdateEliminations(canvas);
        UpdateAddons();
        CoverUnderMenus();
    }

    // The M menu, roster, inventory and spawn menu own the screen: HUD readouts and the
    // notice stack fade out under them (the look-at hints already yield via OtherUiOwnsHint).
    // Opacity keeps layout and timers, so a notice that is still current comes back afterwards.
    private void CoverUnderMenus()
    {
        var opacity = DrnPlayerHud.MenuCovers(Scene) ? 0f : 1f;
        Fade(notices, opacity);
        Fade(topStack, opacity);
        Fade(downedCard, opacity);
        Fade(careOffer, opacity);
        Fade(leftStack, opacity);
        // The AFK warning stays over menus: a player idling in a menu must still see it.
        Fade(crosshair, opacity);
        Fade(ammo, opacity);
        Fade(pickups, opacity);
        Fade(toolGuide, opacity);
        Fade(ownerLabel, opacity);
    }

    private static void Fade(Panel target, float opacity)
    {
        if (!target.IsValid() || target.IsDeleting) return;
        if (target.Style.Opacity != opacity) target.Style.Opacity = opacity;
    }

    private static void ReconcileHint<T>(ref T hint, Panel canvas, bool available) where T : Panel, new()
    {
        if (available && hint.IsValid() && !hint.IsDeleting && hint.Parent == canvas) return;
        RemoveHint(ref hint);
        if (!available) return;
        foreach (var other in canvas.Children)
            if (other is T && other.IsValid() && !other.IsDeleting) return;
        hint = canvas.AddChild<T>();
    }

    private static void RemoveHint<T>(ref T hint) where T : Panel
    {
        var old = hint;
        hint = null;
        if (old.IsValid() && !old.IsDeleting) old.Delete(true);
    }

    partial void ReleaseWorldHints()
    {
        ReleaseDamage();
        ReleaseEliminations();
        ReleaseDriving();
        RemoveHint(ref usePrompt);
        RemoveHint(ref ownerLabel);
        RemoveHint(ref doorLabel);
        RemoveHint(ref toolGuide);
        RemoveHint(ref pickups);
        RemoveHint(ref notices);
        ReleaseAddons();
        RemoveHint(ref emergency);
        RemoveHint(ref jobAlert);
        RemoveHint(ref wanted);
        RemoveHint(ref custody);
        RemoveHint(ref topStack);
        RemoveHint(ref downedCard);
        RemoveHint(ref careOffer);
        RemoveHint(ref objective);
        RemoveHint(ref mailMark);
        RemoveHint(ref voiceCard);
        RemoveHint(ref party);
        RemoveHint(ref leftStack);
        RemoveHint(ref afkWarning);
        RemoveHint(ref crosshair);
        RemoveHint(ref ammo);
    }
}
#endif
