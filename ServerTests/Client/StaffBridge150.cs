using Sandbox.UI;

// StaffChecks.CheckStaffPanel, after "cancel clears inbox, draft, undo and focus":
// manager.CheckStaffBridge150( check );
public sealed partial class GameManager
{
    private void CheckStaffBridge150( Action<bool,string> check )
    {
        var scene = Game.ActiveScene;
        var recipient = Connection.Local.Id;
        var before = StaffTraffic;
        var sent = new List<string>();
        var savedFocus = (InputFocus.Current, InputFocus.Next);
        try
        {
            InputFocus.Clear();
            ReceiveStaffMessage( recipient, "Staff · 702\nFirst update" );
            var firstInbox = scene.Inbox;
            OpenStaffComposer( sent.Add );
            var first = scene.Composer;
            var field = first.RenderDraft();
            first.Compose();
            field.Text = "First unsent draft";
            field.Focus();
            var retired = first.CaptureActions();
            first.ClickCancel();
            check( scene.Inbox == null && scene.Composer == null && field.Text == "" && field.UndoCleared,
                "first staff cancellation retires its private draft and inbox" );

            const string fresh = "Staff · 702\nSecond update";
            ReceiveStaffMessage( recipient, fresh );
            OpenStaffComposer( sent.Add );
            var second = scene.Composer;
            check( first != second && scene.Inbox != firstInbox && second.ReadingStaffUpdates &&
                scene.Inbox.Entries.Single().Text == fresh, "new update starts a new private staff visit" );
            var draft = second.RenderDraft();
            second.Compose();
            draft.Text = "Second unsent draft";
            draft.Focus();
            retired.Send();
            retired.Cancel();
            check( scene.Composer == second && scene.Inbox.Entries.Single().Text == fresh &&
                draft.Text == "Second unsent draft" && InputFocus.Current == draft &&
                StaffTraffic == before && sent.Count == 0, "cancelled staff callbacks cannot affect the next alert or draft" );
            second.ClickCancel();
            check( scene.Inbox == null && scene.Composer == null && draft.Text == "" && draft.UndoCleared &&
                StaffTraffic == before && sent.Count == 0, "the current staff cancellation clears only its own visit" );
        }
        finally { (InputFocus.Current, InputFocus.Next) = savedFocus; }
    }
}