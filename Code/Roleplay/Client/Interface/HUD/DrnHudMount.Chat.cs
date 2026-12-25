#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    private GameObject chatLayer;
    private DrnChatBox chat;
    private float chatGrown = 1;
    private const float NarrowestChat = 240;

    // Above the HUD and below the menus (250). Lives like the notification layer: it stays while the player is dead.
    private void ReconcileChat()
    {
        if (!chatLayer.IsValid())
        {
            chatLayer = new GameObject(true, "DarkRP Next chat") { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
            chatLayer.AddComponent<ScreenPanel>().ZIndex = 200;
            chatLayer.AddComponent<DrnNotifyLayer>();
            chatGrown = 1;
        }
        chatGrown = SharedScale();
        ScaleScreen(chatLayer.GetComponent<ScreenPanel>(), chatGrown);
        var root = chatLayer.GetComponent<DrnNotifyLayer>()?.Panel;
        if (root.IsValid()) ReconcileHint(ref chat, root, true);
        if (chat.IsValid()) chat.Column = leftStack;
        PlaceSides(root);
    }

    // The chat box and the ammo card, beside the piece or above it (DrnHudMount.SidesLift). Their looks are their own.
    private void PlaceSides(Panel root)
    {
        if (!root.IsValid() || !(root.ScaleFromScreen > 0)) return;
        // Sizes are in the piece's units: its screen carries no Interface scale, the chat's and the ammo card's can.
        var unit = view.IsValid() && view.Panel?.Parent is { } plain && plain.ScaleFromScreen > 0
            ? PieceUnit(plain) : root.ScaleFromScreen * chatGrown;
        var width = root.Box.ClipRect.Width * unit;
        var piece = view.IsValid() ? view.DrawnScale(width) : PieceScale(width, DrnThemeSheet.MenuScale);
        var chatSize = unit / root.ScaleFromScreen;
        var grown = ammo.IsValid() && ammo.Parent is { } canvas && canvas.ScaleFromScreen > 0 ? unit / canvas.ScaleFromScreen : 1;
        var lift = SidesLift(width, piece, chatSize, grown);
        if (chat.IsValid())
        {
            var bottom = Length.Pixels(SideBottom(piece, lift, chatSize));
            if (chat.Style.Bottom != bottom) chat.Style.Bottom = bottom;
            // The C menu's object card has the left side down to the screen bottom.
            var shown = SpawnMenuHost.IsOpen && SpawnMenuHost.GetActiveMode() is ContextMenuHost ? 0f : 1f;
            if (chat.Style.Opacity != shown) chat.Style.Opacity = shown;
        }
        // The downed card, alive or dead: nothing covers it. The chat gets narrower beside it; only where that would leave
        // too little to read does the card stand above the chat instead.
        var downed = downedCard.IsValid() && !downedCard.IsDeleting ? downedCard : deadCard;
        Length? narrow = null;
        if (downed.IsValid() && !downed.IsDeleting && downed.Parent is { } holder && holder.ScaleFromScreen > 0)
        {
            Length? above = null;
            var box = holder.Box.ClipRect;
            var cardSize = unit / holder.ScaleFromScreen;
            var beside = ((width - DownedWidest * cardSize) / 2 - SideGap - BarEdge * chatSize) / chatSize;
            var meets = DownedMeetsChat(width, chatSize, cardSize);
            if (meets && beside >= NarrowestChat) narrow = Length.Pixels(MathF.Floor(beside));
            if (chat.IsValid() && chat.Box.Rect.Height > 0 && meets && narrow == null)
                above = Length.Pixels(MathF.Max(box.Height * 0.3f * holder.ScaleFromScreen, // the sheet's resting 30%
                    MathF.Ceiling((box.Bottom - chat.Box.Rect.Top) * holder.ScaleFromScreen + SideGap)));
            if (downed.Style.Bottom != above) downed.Style.Bottom = above;
        }
        if (chat.IsValid() && chat.Style.Width != narrow) chat.Style.Width = narrow;
        if (ammo.IsValid() && !ammo.IsDeleting)
        {
            var bottom = Length.Pixels(SideBottom(piece, lift, grown));
            if (ammo.Style.Bottom != bottom) ammo.Style.Bottom = bottom;
        }
    }

    private void ReleaseChat()
    {
        RemoveHint(ref chat);
        if (chatLayer.IsValid()) chatLayer.Destroy();
        chatLayer = null;
        DrnChat.Clear();
    }
}
#endif
