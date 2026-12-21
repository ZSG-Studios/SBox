#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    // Bit i is column i (9 is Slot0). Bar bits are independent of assigned items.
    // A route describes input capability, never a promise of server approval.
    internal const int AllColumns = (1 << DrnLayout.Width) - 1;
    internal const int AllBars = (1 << DrnLayout.Bars) - 1;
    internal readonly record struct BarRoutes(bool HoldH, int SlotMask, int BarMask);
    internal readonly record struct BindingHints(bool Controller, BarRoutes Gameplay, BarRoutes Now);

    internal static bool VerifiedDigit(int column, string origin, string onlyAction) =>
        column >= 0 && column < DrnLayout.Width &&
        origin?.Trim() == "1234567890"[column].ToString() &&
        string.Equals(onlyAction, DrnLayout.Key(column), StringComparison.OrdinalIgnoreCase);

    internal static bool SameHintRole(object expected, object current) =>
        expected != null && ReferenceEquals(expected, current);

    // Manage mode's four keys are the player's own (Settings · Controls); DrnControls marks a key that clashes with a
    // game action or another shortcut as Conflict, so all four must be Ready for the mode to be offered.
    private static bool ManageArrowsReady() =>
        DrnControls.State(DrnControl.HotbarCursorLeft) == DrnControlState.Ready &&
        DrnControls.State(DrnControl.HotbarCursorRight) == DrnControlState.Ready &&
        DrnControls.State(DrnControl.HotbarBarUp) == DrnControlState.Ready &&
        DrnControls.State(DrnControl.HotbarBarDown) == DrnControlState.Ready;

    // ToolNames is the last acknowledged list. The gun and local type table
    // can change before the next reply. A holstered gun is still selectable.
    private bool ToolHintAvailable(string key)
    {
        var name = key[2..];
        if (!ReferenceEquals(inventory, DrnLoadout.Inventory) || !inventory.IsValid() ||
            !DrnLoadout.ToolNames.Contains(name, StringComparer.Ordinal)) return false;

        var gun = inventory.GetWeapon<Toolgun>();
        if (!gun.IsValid() || gun.GameObject.IsDestroyed || !ReferenceEquals(gun.Inventory, inventory) ||
            !inventory.Weapons.Any(item => ReferenceEquals(item, gun))) return false;

        // Match the sender's uniqueness rule and the shared policy/class round trip.
        var matches = Game.TypeLibrary.GetTypes<ToolMode>().Where(t => t.TargetType.Name == name).Take(2).ToArray();
        return matches.Length == 1 && !string.IsNullOrWhiteSpace(matches[0].ClassName) &&
            DrnShortcuts.Tool(key) == matches[0].ClassName;
    }

    private int AssignedShortcutMask()
    {
        int result = 0;
        var layout = DrnLoadout.Layout;
        for (int i = 0; i < DrnLayout.Width; ++i)
        {
            var slot = layout.Start + i;
            var key = layout[slot];
            if (!DrnLayout.ReferenceValid(key)) continue;
            bool eligible = key[0] switch
            {
                'w' => sources[i].IsValid() && !ReferenceEquals(sources[i], equipped),
                't' => ToolHintAvailable(key),
                'i' => DrnLoadout.Stock(slot) is { Count: > 0, Usable: true },
                'g' => DrnLoadout.Availability(slot) is '+' or 'e',
                _ => false
            };
            if (eligible) result |= 1 << i;
        }
        return result;
    }

    internal static BindingHints ProjectHints(bool controller, bool owner, bool freeManagement,
        int digitMask, int assigned, int chords, int active, bool tool, bool suppressed,
        bool heldH, bool alt)
    {
        if (controller || !owner || active < 0 || active >= DrnLayout.Bars)
            return new(controller, default, default);
        var keys = digitMask & AllColumns;
        var slots = keys & assigned;
        // Bar chords come from player controls and need not share a digit with a slot.
        var bars = tool ? 0 : chords & AllBars & ~(1 << active);
        var gameplay = new BarRoutes(freeManagement, slots, bars);
        var now = suppressed || heldH ? default :
            new BarRoutes(freeManagement && !alt, alt ? 0 : slots, bars);
        return new(false, gameplay, now);
    }
}
#endif
