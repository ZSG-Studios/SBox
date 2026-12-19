using Sandbox.UI;

namespace DarkRPNext.Client;

public sealed partial class PrivateReplies
{
    // ReaderChecks.CheckInterruptedAudience, after both typing iterations, before the final effects check:
    // PrivateReplies.CheckClear142( check, () => { manager.ReceiveRoleplay( local.Id, ticket, quote ); return manager.privateReplies; }, Expand );
    // Use HUD-3067 CaptureActions to bind the actual displayed Clear delegate before disturbing its control.
    private Action CheckClearBinding142( Action<bool, string> check )
    {
        var item = Entries.Single();
        var clear = CaptureActions( item ).Clear;
        var displayed = revision;
        var button = ClearButton;
        check( Scene.Replies == this && group == ReplyGroup.All && !newOnly && CanUse( displayed ) &&
            OwnsControl( button ), "Clear starts with a usable revision and owned button" );
        var bar = button.Parent;
        var unread = item.Unread;
        void Denied( string reason )
        {
            check( CanUse( displayed ) && !OwnsControl( ClearButton ), "isolated Clear veto: " + reason );
            clear();
            check( Scene.Replies == this && expanded && revision == displayed && Entries.Single() == item &&
                item.Unread == unread && CanUse( displayed ), "Clear preserves the current reply: " + reason );
        }

        try
        {
            ClearButton = null;
            Denied( "missing reference" );
            ClearButton = button;
            button.Parent = null;
            check( button.IsVisible, "detachment alone leaves the local control visible" );
            Denied( "detached button" );
            button.Parent = bar;
            bar.Display = DisplayMode.None;
            check( !button.IsVisible && button.AncestorsAndSelf.Contains( Panel ), "hidden Clear retains reader ancestry" );
            Denied( "hidden action bar" );
        }
        finally
        {
            ClearButton = button;
            button.Parent = bar;
            bar.Display = DisplayMode.Flex;
        }

        var current = CaptureActions( item ).Clear;
        check( CanUse( displayed ) && OwnsControl( ClearButton ), "restored Clear is actionable" );
        current();
        check( Scene.Replies == null && !expanded && entries.Count == 0, "fresh owned Clear releases the reader" );
        return clear;
    }

    internal static void CheckClear142( Action<bool, string> check, Func<PrivateReplies> deliver, Action<PrivateReplies> expand )
    {
        var scene = Game.ActiveScene;
        var keys = Input.Keyboard.Keys;
        var focus = (InputFocus.Current, InputFocus.Next);
        check( scene.Replies == null, "Clear ownership starts after the typing controls released their reader" );
        try
        {
            InputFocus.Clear();
            var first = deliver();
            expand( first );
            var epoch = first.revision;
            var retired = first.CheckClearBinding142( check );

            var next = deliver();
            expand( next );
            var item = next.Entries.Single();
            var initial = next.CaptureActions( item ).Clear;
            check( next != first && next.revision == epoch && next.CanUse( epoch ) &&
                next.OwnsControl( next.ClearButton ), "replacement reader independently owns Clear at the same displayed revision" );
            retired();
            check( scene.Replies == next && next.revision == epoch && next.Entries.Single() == item &&
                next.CanUse( epoch ) && first.entries.Count == 0, "old reader cannot clear its replacement" );

            next.CheckClearFilters142( check, initial );
            check( scene.Replies == null && next.entries.Count == 0, "fresh All action leaves no reader in the scene" );
        }
        finally
        {
            scene.Replies?.ForceDestroy();
            Input.Keyboard.Keys = keys;
            (InputFocus.Current, InputFocus.Next) = focus;
        }
    }

    private void CheckClearFilters142( Action<bool, string> check, Action beforeFilters )
    {
        var item = entries.Single();
        var language = Game.Language?.SelectedCode;
        foreach ( var choice in Groups ) filterButtons[(int)choice] = new Button { Parent = Panel };
        NewFilter = new Button { Parent = Panel };

        // Exercise the handler before the next tree diff removes the old reference.
        // A valid current revision and owned button isolate each filter veto.
        void RejectFiltered( ReplyGroup expected, bool onlyNew )
        {
            var displayed = revision;
            check( group == expected && newOnly == onlyNew && InGroup( item ) && !item.Unread &&
                item.NewThisVisit && CanUse( displayed ) && OwnsControl( ClearButton ),
                "read reply still matches the active visit filter with an owned Clear reference" );
            ClearDisplayed( displayed );
            check( Scene.Replies == this && expanded && group == expected && newOnly == onlyNew &&
                revision == displayed && entries.Single() == item && !item.Unread && item.NewThisVisit,
                "Clear is denied in " + (onlyNew ? "New only" : "Reviews") );
        }

        ChangeFilter( revision, language, ReplyGroup.Reviews );
        RejectFiltered( ReplyGroup.Reviews, false );
        ChangeFilter( revision, language, ReplyGroup.All );
        ChangeFilter( revision, language, null );
        RejectFiltered( ReplyGroup.All, true );
        ChangeFilter( revision, language, null );

        var current = CaptureActions( item ).Clear;
        var restored = revision;
        check( group == ReplyGroup.All && !newOnly && OwnsControl( ClearButton ) && CanUse( restored ),
            "All restores an eligible Clear action" );
        beforeFilters();
        check( Scene.Replies == this && entries.Single() == item && revision == restored && expanded,
            "an older All action stays retired after the filter round trip" );
        current();
    }
}
