using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
#if !SERVER
    // Called only after the owner-only shortcut reply confirms the selected slot.
    internal static void OpenMealShortcut(string product)
    {
        // A confirmed hotbar item opens the DarkRP Next Inventory page; the old Inventory topic is not reachable.
        if (!AddonMetadata.ValidId(product) || Input.Pressed("Chat") || !DrnFocus.Has) return;
        TryOpenPage("inventory");
    }

#endif

    private sealed record FoodControls(TopicVisit Visit, MealRequest Request, Func<bool> CanAct,
        Action<Guid> Confirm, Action<Guid> Cancel);
    private FoodControls foodControls;

    partial void RetireMealControls()
    {
        foodControls = null;
    }
}
