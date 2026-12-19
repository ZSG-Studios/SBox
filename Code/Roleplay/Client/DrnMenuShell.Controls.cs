using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// The old in-menu key guide (DrnShortcutGuide) is gone: every key is listed and rebound in Settings · Controls.
public partial class DrnMenuShell
{
    // Bumped when the Home frame gives way to another screen (the Build workspace): rail and tile clicks captured in an
    // older frame are ignored.
    private int controlsRevision = 0; // bumped only in client code (Workspace); explicit so the server build has no CS0649
}

#if !SERVER
// Outside DrnMenuShell so Inventory resolves to the same engine menu as in GuideShortcut.cs.
internal static class DrnGuideKeys
{
    internal static bool CityInputFree(Scene scene) =>
        scene.IsValid() && scene==Game.ActiveScene && !scene.IsEditor && !scene.IsDestroyed &&
        Networking.IsActive && !Game.IsOnMenu && !Game.IsMainMenuVisible && !Input.Suppressed &&
        !SpawnMenuHost.IsOpen && !Inventory.IsOpen && !Input.Down("Score") && !Input.Down("ToolMenu") &&
        !Input.Down("SpawnMenu") && !Input.Down("InspectMenu") && !Input.Pressed("Chat") &&
        !PrivateReplies.KeyPressed && !Input.EscapePressed && !PrivateReplies.CoversQuote(scene) &&
        InputFocus.Current is not TextEntry && InputFocus.Next is not TextEntry &&
        !Input.Keyboard.Down("ALT") && !Input.Keyboard.Down("RALT") &&
        !Input.Keyboard.Down("CTRL") && !Input.Keyboard.Down("RCTRL") &&
        !Input.Keyboard.Down("SHIFT") && !Input.Keyboard.Down("RSHIFT");
}
#endif
