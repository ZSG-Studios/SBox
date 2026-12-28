using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// One instance per confirmed attempt. The engine owns its own loading overlay.
internal sealed class DrnJoinVisit : IDisposable
{
    internal const string Skyline = "/ui/drn/downtown-arrival.png";
    private Panel parent;
    private readonly Func<string> readMedia;
    private readonly Action<string> writeMedia;
    private readonly bool wordmark;
    private string previous;
    private bool claimed, yielded, engineSeen;
    private DrnJoiningView view;
    internal bool Retired { get; private set; }
    internal DrnJoiningView View => view;

    internal DrnJoinVisit( Panel parent, Func<string> read, Action<string> write, bool wordmark )
    {
        this.parent = parent;
        readMedia = read;
        writeMedia = write;
        this.wordmark = wordmark;
    }

    // Only the current presentation can supply a replacement root for this attempt.
    internal void RefreshRoot( Panel next, bool engineVisible, bool ownPackage )
    {
        if ( Retired ) return;
        if ( !ReferenceEquals( next, parent ) || !parent.IsValid() || parent.IsDeleting )
        {
            // Once the engine takes over, a new root cannot restart the joining panel.
            if ( engineSeen || engineVisible ) { Dispose(); return; }
            RemoveView();
            parent = next;
            if ( !parent.IsValid() || parent.IsDeleting ) return;
        }
        Refresh( true, engineVisible, ownPackage );
    }

    internal void Refresh( bool joining, bool engineVisible, bool ownPackage )
    {
        if ( Retired ) return;
        if ( !joining || !parent.IsValid() || parent.IsDeleting ||
            (view != null && (!view.IsValid() || view.IsDeleting || view.Parent != parent)) )
        {
            Dispose();
            return;
        }
        if ( !engineVisible )
        {
            // Never bring the panel back over a loader that has just finished.
            if ( engineSeen ) { Dispose(); return; }
            if ( view == null )
            {
                view = parent.AddChild<DrnJoiningView>();
                // Only the Cancel button takes the pointer. The rest of the view stays click-through.
                view.Style.PointerEvents = PointerEvents.None;
                view.UseWordmark = wordmark;
                // This child owns the sheet. Its parent can outlive multiple attempts.
                try { view.StyleSheet.Load( "/Roleplay/Client/Interface/Loading/DrnJoiningView.razor.scss" ); }
                catch ( Exception ) { Log.Warning( "Joining view could not explicitly load its stylesheet." ); }
            }
            return;
        }

        engineSeen = true;
        RemoveView();
        if ( !ownPackage )
        {
            if ( claimed ) Dispose();
            return;
        }
        if ( yielded ) return;
        var current = readMedia();
        if ( claimed )
        {
            if ( current != Skyline ) { claimed = false; yielded = true; }
            return;
        }
        if ( !string.IsNullOrWhiteSpace( current ) ) { yielded = true; return; }
        previous = current;
        writeMedia( Skyline );
        claimed = true;
    }

    private void RemoveView()
    {
        var old = view;
        view = null;
        if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
    }

    public void Dispose()
    {
        if ( Retired ) return;
        Retired = true;
        RemoveView();
        if ( claimed && readMedia() == Skyline ) writeMedia( previous );
        claimed = false;
    }
}
