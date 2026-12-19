#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Project launcher owns this object. No automatic scene registration.
public sealed class DrnJoinPresentation : IDisposable
{
    private readonly DrnJoinVisit visit;
    private readonly Func<bool> ownsAttempt;
    private static DrnJoinPresentation current;

    /// <summary>Set when the player cancels, so the menu does not report the attempt as a failure.</summary>
    public static bool Cancelled { get; internal set; }

    private DrnJoinPresentation( Panel panel, Func<bool> owns, bool wordmark )
    {
        ownsAttempt = owns;
        visit = new DrnJoinVisit( panel, () => LoadingScreen.Media,
            value => LoadingScreen.Media = value, wordmark );
    }

    public static DrnJoinPresentation TryBegin( Panel panel, Func<bool> owns, bool wordmarkAvailable )
    {
        if ( Application.IsDedicatedServer || !panel.IsValid() || panel.IsDeleting ||
            !Networking.IsConnecting || owns?.Invoke() != true ) return null;
        current?.Dispose();
        var next = new DrnJoinPresentation( panel, owns, wordmarkAvailable );
        current = next;
        return next.Refresh( panel ) ? next : null;
    }

    public bool Refresh( Panel liveParent )
    {
        if ( !ReferenceEquals( current, this ) ) return false;
        if ( !Networking.IsConnecting || !ownsAttempt() )
        {
            Dispose();
            return false;
        }

        var visible = LoadingScreen.IsVisible;
        var package = visible ? LoadingScreen.Package : null;
        var ours = package != null && !string.IsNullOrWhiteSpace( Game.Ident ) &&
            string.Equals( package.FullIdent, Game.Ident, StringComparison.OrdinalIgnoreCase );
        visit.RefreshRoot( liveParent, visible, ours );
        if ( visit.Retired ) { Dispose(); return false; }
        return true;
    }

    public void Dispose()
    {
        if ( ReferenceEquals( current, this ) ) current = null;
        visit.Dispose();
    }
}
#endif
