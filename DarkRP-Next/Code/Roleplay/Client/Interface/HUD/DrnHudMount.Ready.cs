#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

// Whether the HUD under the arrival screen shows its real values, so that screen can go (DrnArrival, which has its own limit).
internal sealed partial class DrnHudMount
{
    // The engine holds pictures only weakly; keep the first bar's until its tiles draw them.
    private readonly Dictionary<string, Texture> firstIcons = new(StringComparer.Ordinal);

    internal static bool Complete(Scene scene) => scene.IsValid() && scene.GetSystem<DrnHudMount>()?.HasFirstValues() == true;

    private bool HasFirstValues()
    {
        // Nothing to wait for: the player turned the HUD off, or is dead and has the death screen.
        if (!GamePreferences.DrawHud) return true;
        if (Player.FindLocalPlayer() is { } body && body.IsValid() && body.Health <= 0) return true;
        return view.IsValid() && DrnPlayerHud.CardDrawn(Scene) != null &&
            GameManager.JoinStateReady &&
            bar.IsValid() && DrnLoadout.Ready && FirstIconsLoaded();
    }

    // A picture is read and decoded the first time it is drawn: one a frame, still under the arrival screen.
    private bool FirstIconsLoaded()
    {
        var layout = DrnLoadout.Layout;
        for (var i = 0; i < DrnLayout.Width; i++)
        {
            var key = layout[layout.Start + i];
            if (key == "") continue;
            var path = DrnItemLook.Shortcut(key).Image;
            if (string.IsNullOrEmpty(path) || firstIcons.ContainsKey(path)) continue;
            // A missing picture is remembered too, so it is tried once.
            firstIcons[path] = Texture.Load(path);
            return false;
        }
        return true;
    }
}
#endif
