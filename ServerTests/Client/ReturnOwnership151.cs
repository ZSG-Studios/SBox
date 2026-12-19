using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class GuideShortcut
{
    // In CheckShortcut, immediately before "var clickable = (Button)canvas.Descendants.Single();"
    // CheckRetained151( check, scene, canvas, () => Frame() );
    private static void CheckRetained151( Action<bool,string> check, Scene scene, HudCanvas canvas, Action frame )
    {
        var button = (Button)canvas.Descendants.Single();
        var retained = button.Click;
        check( retained != null && button.Parent == canvas && button.IsVisible && !button.IsDeleting &&
            !canvas.IsDeleting && Mouse.Active && !Input.Suppressed && scene.Guide == null,
            "retained guide action starts on a live interactive HUD" );
        var before = GameManager.Requests.Count;
        void Denied( string why )
        {
            retained();
            check( !Input.Suppressed && scene.Guide == null && GameManager.Requests.Count == before &&
                canvas.Descendants.Single() == button, "retained guide click denied before another HUD update: " + why );
        }
        try
        {
            button.IsVisible = false;
            Denied( "hidden hint" );
            button.IsVisible = true;
            canvas.IsVisible = false;
            Denied( "hidden canvas" );
            canvas.IsVisible = true;
            button.IsDeleting = true;
            Denied( "deleting hint" );
            button.IsDeleting = false;
            canvas.IsDeleting = true;
            Denied( "deleting canvas" );
        }
        finally
        {
            button.IsVisible = canvas.IsVisible = true;
            button.IsDeleting = canvas.IsDeleting = false;
        }
        Mouse.Active = false;
        frame();
        Mouse.Active = true;
        frame();
        var fresh = (Button)canvas.Descendants.Single();
        retained();
        check( fresh != button && fresh.Parent == canvas && fresh.IsVisible && fresh.Click != null &&
            !Input.Suppressed && scene.Guide == null, "old click cannot use the new visible shortcut" );
        // Original next two clicks and the one-home assertion exercise this fresh instance.
    }
}