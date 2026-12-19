#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class GuideShortcut
{
    private ulong? inventoryFrame;
    private InventoryRelease? inventoryRelease;
    private readonly record struct InventoryRelease(ulong Frame, DrnChord Chord, string Key,
        GameManager Manager, Connection Local, Guid Recipient, long Account, Player Pawn, object Role);

    partial void CheckInventoryShortcut( ref bool opened ) => opened = TryInventoryShortcut();

    private bool InventoryIdle( DrnControl self = DrnControl.Inventory )
    {
        if ( !DrnFocus.Has || Input.UsingController || !CurrentScene( Scene ) || Scene.IsLoading ||
            Mouse.Active || waitForUiPointerRelease || InputFocus.Current != null || InputFocus.Next != null ||
            !DrnGuideKeys.CityInputFree( Scene ) || Input.Down( "Chat" ) ||
            OtherShortcutHeld( self ) || Input.Down( "Score" ) || Input.Down( "SpawnMenu" ) || Input.Down( "InspectMenu" ) ||
            Scene.Get<DrnScoreboard>().IsValid() || !Available( Scene, null ) ||
            Scene.GetAllComponents<PrivateReplies>().Any( reader => reader.CoversEditor ) ) return false;

        var language = Game.Language?.SelectedCode;
        return string.Equals( language, "en", StringComparison.OrdinalIgnoreCase ) ||
            language?.StartsWith( "en-", StringComparison.OrdinalIgnoreCase ) == true;
    }

    // Any other DarkRP Next shortcut held. The shortcut being handled is down on its own press frame.
    private static bool OtherShortcutHeld( DrnControl self ) =>
        DrnControlCatalog.All.Any( d => d.Id != self && DrnControls.Held( d.Id ) );

    private bool IntroYields( string key ) =>
        CityOverlay.ActiveOverlay( Scene ) is DrnIntro && DrnFocus.Has && !Scene.IsLoading &&
        InputFocus.Current is not TextEntry && InputFocus.Next is not TextEntry &&
        !Input.Keyboard.Down( "ALT" ) && !Input.Keyboard.Down( "RALT" ) && !Input.Keyboard.Down( "CTRL" ) &&
        !Input.Keyboard.Down( "RCTRL" ) && !Input.Keyboard.Down( "SHIFT" ) && !Input.Keyboard.Down( "RSHIFT" ) &&
        Game.Language?.SelectedCode is { } language &&
            (string.Equals( language, "en", StringComparison.OrdinalIgnoreCase ) ||
            language.StartsWith( "en-", StringComparison.OrdinalIgnoreCase )) && DrnMenu.ShowPage( "inventory" );

    internal bool TryInventoryShortcut()
    {
        var frame = Application.FrameCount;
        if ( inventoryFrame == frame ) return false;
        inventoryFrame = frame;
        var previous = inventoryRelease;
        inventoryRelease = null;

        if ( toggledFrame == frame || DrnKeyCapture.HoldsKeys || Input.UsingController || !CurrentScene( Scene ) ||
            DrnControls.State( DrnControl.Inventory ) != DrnControlState.Ready ) return false;
        // The player's Inventory key from Settings · Controls; DrnControls applies Off, conflicts and modifiers.
        var preference = DrnControls.Binding( DrnControl.Inventory );
        var key = preference.Key;
        var pressed = DrnControls.Pressed( DrnControl.Inventory );
        var down = DrnControls.Held( DrnControl.Inventory );
        // The First steps introduction holds the mouse and focus, so the idle checks below cannot pass while it is up.
        // Its own key press opens Inventory: ShowPage closes the introduction (marked seen) and opens the page.
        if ( pressed && down && IntroYields( key ) )
        {
            MarkToggle();
            Input.Suppressed = true;
            return true;
        }
        if ( pressed != down || (pressed && previous == null) ) return false;

        var manager = GameManager.Current;
        var local = Connection.Local;
        var role = GameManager.LocalJobRevision;
        if ( manager == null || local is not { IsActive: true } || role == null || local.SteamId.Value <= 0 ||
            !InventoryIdle() ) return false;
        var pawn = Player.FindLocalPlayer();
        if ( !pawn.IsValid() || !pawn.Active || pawn.Scene != Scene || !pawn.GameObject.IsValid() ||
            pawn.GameObject.IsDestroyed || !ReferenceEquals( pawn.Network.Owner, local ) ) return false;

        // A held, denied or displaced edge cannot arm a later press.
        if ( !pressed )
        {
            inventoryRelease = new InventoryRelease( frame, preference, key, manager, local, local.Id,
                local.SteamId.Value, pawn, role );
            return false;
        }

        var prior = previous.Value;
        if ( prior.Frame != frame - 1 || prior.Key != key || prior.Chord != preference ||
            !ReferenceEquals( prior.Manager, manager ) || !ReferenceEquals( prior.Local, local ) ||
            prior.Recipient != local.Id || prior.Account != local.SteamId.Value ||
            !ReferenceEquals( prior.Pawn, pawn ) || !ReferenceEquals( prior.Role, role ) ||
            !InventoryIdle() || DrnControls.Binding( DrnControl.Inventory ) != preference ||
            !ReferenceEquals( GameManager.Current, manager ) || !ReferenceEquals( Connection.Local, local ) ||
            prior.Recipient != local.Id || prior.Account != local.SteamId.Value ||
            !ReferenceEquals( Player.FindLocalPlayer(), pawn ) || !ReferenceEquals( GameManager.LocalJobRevision, role ) ||
            toggledFrame == frame || Application.FrameCount != frame || !DrnMenu.TryOpenInventoryShortcut() ||
            Application.FrameCount != frame ) return false;

        MarkToggle();
        Input.Suppressed = true;
        return true;
    }
}
#endif
