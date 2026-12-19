using Sandbox.UI;

namespace DarkRPNext.Client;

public sealed partial class PrivateReplies
{
    // Coordinator hook at ReaderChecks' active English route (its courier indicator checks are retired, D-29).
    internal static void CheckLayout3154( Action<bool, string> check )
    {
        var parent = new Panel();
        var owner = new PrivateReplies();
        var button = owner.Panel.AddChild<Button>();
        owner.Panel.Parent = parent;
        check( owner.OwnsControl( button ), "visible reply control belongs to its current reader" );
        parent.Display = DisplayMode.None;
        check( !button.IsVisible && !owner.OwnsControl( button ), "hidden ancestor denies selection" );
        parent.Display = DisplayMode.Flex;
        button.IsVisible = false;
        check( !owner.OwnsControl( button ), "local visibility veto survives a visible ancestor" );
        button.IsVisible = true;
        check( owner.OwnsControl( button ), "visible control recovers" );
        var old = owner.Panel;
        owner.Panel = new Panel();
        check( button.IsVisible && !owner.OwnsControl( button ) && owner.OwnsControl( owner.Panel.AddChild<Button>() ),
            "retired root cannot supply a visible control to its replacement" );
        old.IsDeleting = true;
        check( !button.IsVisible, "deleting ancestor retires visibility" );

        // Retired (D-29, HUD aec6c8c3): the courier hint placement checks (CourierIndicator on a measured HUD canvas: width and
        // height guards, hidden canvas, wide placement). The courier HUD hint is unmounted; Services' NPCs replace it.
    }
}