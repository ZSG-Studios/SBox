#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
    // GuideShortcut owns the admitted edge and suppression. This endpoint never toggles a menu.
    internal static bool TryOpenInventoryShortcut()
    {
        var scene=Game.ActiveScene;
        var language=Game.Language?.SelectedCode;
        if(!EnglishNavigation(language) || !scene.IsValid() || scene.IsDestroyed || scene.IsLoading ||
            Connection.Local is not { IsActive:true } local || local.Id==Guid.Empty ||
            local.SteamId.Value<=0)return false;

        var frame=Application.FrameCount;
        var source=new TopicVisit();
        var role=GameManager.LocalJobRevision;
        var pawn=Player.FindLocalPlayer();
        bool SameOwner() => ReferenceEquals(scene,Game.ActiveScene) && scene.IsValid() &&
            !scene.IsDestroyed && !scene.IsLoading && language==Game.Language?.SelectedCode &&
            ReferenceEquals(local,Connection.Local) && source.IsCurrent(scene) &&
            pawn.IsValid() && pawn.Active && ReferenceEquals(pawn,Player.FindLocalPlayer()) && pawn.Scene==scene &&
            pawn.GameObject.IsValid() && !pawn.GameObject.IsDestroyed && ReferenceEquals(pawn.Network.Owner,local) &&
            role!=null && ReferenceEquals(role,GameManager.LocalJobRevision) && frame==Application.FrameCount;

        bool QuietEntry() => !Mouse.Active && InputFocus.Current==null && InputFocus.Next==null &&
            !HomeInputMoving(null) && !CityKeyPressed;
        if(!DrnGuideKeys.CityInputFree(scene) || !QuietEntry() || ActiveOverlay(scene)!=null || !SameOwner())
            return false;

        // The I/K key opens the DarkRP Next Inventory page; the old Inventory topic is not reachable.
        return TryOpenPage("inventory");
    }
}
#endif
