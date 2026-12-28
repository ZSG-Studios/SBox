#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    private DrnDoorLabel doorLabel;
    private DrnUsePrompt usePrompt;
    private DrnToolGuide toolGuide;
    private DrnAmmo ammo;
    private DrnPickups pickups;
    private GameObject noticeLayer;
    private DrnNotices notices;
    private DrnTopStack topStack;
    private DrnEmergencyBanner emergency;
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

        ScaleCanvas(layer);
        ReconcileHint(ref usePrompt, canvas, !Scene.Get<PressableHud>().IsValid());
        ReconcileHint(ref doorLabel, canvas, true);
        ReconcileHint(ref toolGuide, canvas, !Scene.Get<ToolInfoPanel>().IsValid());
        var ownsReadouts = !Scene.Get<Vitals>().IsValid();
        ReconcileHint(ref ammo, canvas, ownsReadouts);
        ReconcileHint(ref pickups, canvas, ownsReadouts);
        ReconcileNotices();
        // The top-centre column: emergency banner (R-39), wanted (R-47), then custody.
        ReconcileHint(ref topStack, canvas, true);
        ReconcileHint(ref emergency, topStack, true);
        ReconcileHint(ref wanted, topStack, true);
        ReconcileHint(ref custody, topStack, true);
        ReconcileHint(ref downedCard, canvas, true);
        ReconcileHint(ref careOffer, topStack, true); // below the banner and cards, never over them
        // The left column holds the objective (with Activities' chips) and the party card in flow (R-38).
        ReconcileHint(ref leftStack, canvas, true);
        ReconcileHint(ref objective, leftStack, true);
        ReconcileHint(ref mailMark, leftStack, true);
        ReconcileHint(ref party, leftStack, true);
        ReconcileHint(ref voiceCard, leftStack, true);
        ReconcileHint(ref afkWarning, canvas, true);
        HearNpcRefusals();
        HearChannelLines();
        HearJobNotices();
        HearPartyInvites();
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
        UpdateAddons();
        CoverUnderMenus();
    }

    // The M menu, roster, inventory and spawn menu own the screen: HUD readouts fade out
    // under them; notifications have their own layer above (the look-at hints already yield via OtherUiOwnsHint).
    // Opacity keeps layout and timers, so a notice that is still current comes back afterwards.
    private void CoverUnderMenus()
    {
        var opacity = DrnPlayerHud.MenuCovers(Scene) ? 0f : 1f;
        Fade(topStack, opacity);
        Fade(downedCard, opacity);
        Fade(careOffer, opacity);
        // Also under the C menu, whose object card has this corner (DrnLeftStack): an inline opacity beats its class.
        Fade(leftStack, leftStack?.HasClass("covered") == true || leftStack?.HasClass("chatting") == true ? 0f : opacity);
        // The AFK warning stays over menus: a player idling in a menu must still see it.
        Fade(crosshair, opacity);
        Fade(ammo, opacity);
        Fade(pickups, opacity);
        Fade(toolGuide, opacity);
    }

    // Notifications sit above the menus (250) and private replies (275), below loading (500): a result of something
    // done in a menu has to be seen there.
    private void ReconcileNotices()
    {
        if (!noticeLayer.IsValid())
        {
            noticeLayer = new GameObject(true, "DarkRP Next notifications")
            {
                Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked
            };
            noticeLayer.AddComponent<ScreenPanel>().ZIndex = 400;
            noticeLayer.AddComponent<DrnNotifyLayer>();
        }
        ScaleScreen(noticeLayer.GetComponent<ScreenPanel>(), SharedScale());
        var root = noticeLayer.GetComponent<DrnNotifyLayer>()?.Panel;
        if (root.IsValid()) ReconcileHint(ref notices, root, true);
        ReconcileChat();
    }

    // Not part of the world hints: the cards stay while the player is dead or the HUD is rebuilt, until the session ends.
    partial void ReleaseNotices()
    {
        RemoveHint(ref notices);
        if (noticeLayer.IsValid()) noticeLayer.Destroy();
        noticeLayer = null;
        ReleaseChat();
        MenuCanvas();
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
        ReleaseDriving();
        RemoveHint(ref usePrompt);
        RemoveHint(ref doorLabel);
        RemoveHint(ref toolGuide);
        RemoveHint(ref pickups);
        ReleaseAddons();
        RemoveHint(ref emergency);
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
