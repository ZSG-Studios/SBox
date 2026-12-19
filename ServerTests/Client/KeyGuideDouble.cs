// Stand-ins the compiled DrnMenuShell partials still reference: input and scroll state, and the HUD mount (the real HUD is
// not compiled here). The old key-guide screen (DrnShortcutGuide) and its stand-in are gone (Client UI 850209b);
// Settings · Controls replaces it.
// Match the current input and scroll boundary exposed to the Home partial.
public static partial class Input
{
    public static Vector2 MouseWheel { get; set; }
}

namespace Sandbox.UI
{
    public partial class Panel
    {
        public bool IsDragScrolling { get; set; }
    }
}

namespace DarkRPNext.Client
{
    internal sealed class DrnHudMount(Scene scene) : global::GameObjectSystem(scene)
    {
        internal const int AllColumns = (1 << DrnLayout.Width) - 1;
        internal const int AllBars = (1 << DrnLayout.Bars) - 1;
        internal readonly record struct BarRoutes(bool HoldH, int SlotMask, int BarMask);
        internal readonly record struct BindingHints(bool Controller, BarRoutes Gameplay, BarRoutes Now);
        internal BindingHints ReadBindingHints(Player actor, object role, string[] origins) => default;
    }

}
