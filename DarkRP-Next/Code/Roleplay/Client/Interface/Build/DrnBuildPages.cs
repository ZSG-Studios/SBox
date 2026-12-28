#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;
using Shell = DarkRPNext.Client.DrnWorkspace;
using Source = DarkRPNext.Client.DrnPieceBrowser.Source;

namespace DarkRPNext.Client;

// One offer per authenticated Build visit and immutable approval revision.
// The workspace owns navigation and is the only creator of the outlet.
internal sealed class DrnBuildPages : IDisposable
{
    private readonly CityOverlay.Audience actor;
    private readonly Source accepted;
    private readonly Shell.Entry entry;
    private Func<Source> read;
    private Page active;
    private bool reading, retired;

    private DrnBuildPages( CityOverlay.Audience viewer, Source source, Func<Source> reader,
        Guid guideId, Guid routeId )
    {
        actor = viewer;
        accepted = source;
        read = reader;
        var route = new DrnWorkspaceHistory.Route( DrnWorkspaceNav.Area.Build, routeId,
            "Construction catalogue", guideId );
        entry = new Shell.Entry( route, true, false, Mount );
    }

    internal static DrnBuildPages Offer( CityOverlay.Audience actor, Guid buildVisit,
        Shell.Entry guide, Guid routeId, Func<Source> read )
    {
        if ( actor?.IsCurrent != true || buildVisit == Guid.Empty || routeId == Guid.Empty ||
            guide is not { Allowed: true, Advanced: false, Mount: not null,
                Route: { Area: DrnWorkspaceNav.Area.Build, Parent: null } } ||
            guide.Route.Id == Guid.Empty || guide.Route.Id == routeId || read == null ) return null;

        Source source;
        try { source = read(); }
        catch { return null; }
        if ( !actor.IsCurrent || source == null || !ReferenceEquals( source.Actor, actor ) ||
            source.Visit != buildVisit || source.Approval is not { ModeAvailable: true, Version: > 0 } approval ||
            approval.Visit != buildVisit ) return null;

        // Reuse the catalogue's exact ID, duplicate and permission rules without a selection callback.
        var projection = new DrnPieceCatalogue( buildVisit, () => approval, null ).Read();
        if ( projection == null || !projection.Entries.Any( x => x.Permitted && x.Available == true ) )
            return null;
        var offer = new DrnBuildPages( actor, source, read, guide.Route.Id, routeId );
        return offer.Current() ? offer : null;
    }

    private bool Current()
    {
        if ( retired ) return false;
        if ( reading || !actor.IsCurrent ) { Dispose(); return false; }
        reading = true;
        try
        {
            var next = read();
            if ( !retired && actor.IsCurrent && next != null && ReferenceEquals( next.Actor, actor ) &&
                next.Visit == accepted.Visit && ReferenceEquals( next.Approval, accepted.Approval ) ) return true;
        }
        catch { /* A failed approval read withdraws the offer. */ }
        finally { reading = false; }
        Dispose();
        return false;
    }

    // Poll outside the shell's Pages reader. A source may itself check PageVisit.Current.
    internal Shell.Entry CurrentEntry() => Current() ? entry : null;

    private Panel Mount( Panel outlet, Shell.PageVisit visit )
    {
        if ( active != null || !outlet.IsValid() || outlet.IsDeleting || outlet.Children.Any( p => !p.IsDeleting ) ||
            !ReferenceEquals( visit?.Initial?.Destination, entry.Route ) || !Current() ) return null;
        var page = new Page( this, visit );
        active = page;
        page.Parent = outlet;
        try
        {
            if ( page.Start() ) return page;
        }
        catch { Dispose(); throw; }
        Dispose();
        return null;
    }

    public void Dispose()
    {
        if ( retired ) return;
        retired = true;
        read = null;
        var prior = active;
        active = null;
        prior?.Stop();
    }

    private sealed class Page : Panel
    {
        private readonly DrnBuildPages owner;
        private readonly Shell.PageVisit visit;
        private DrnConstructionHost host;

        internal Page( DrnBuildPages owner, Shell.PageVisit visit )
        {
            this.owner = owner;
            this.visit = visit;
            Style.Set( "width:100%;height:100%;min-width:0;min-height:0;" );
        }

        private Source Read() => ReferenceEquals( owner.active, this ) && visit.Current &&
            owner.Current() && visit.Current && ReferenceEquals( owner.active, this ) ? owner.accepted : null;

        internal bool Start()
        {
            if ( Read() == null ) return false;
            host = DrnConstructionHost.Attach( this, owner.actor, owner.accepted.Visit, Read );
            if ( host != null && Read() != null ) return true;
            Stop();
            return false;
        }

        public override void Tick()
        {
            base.Tick();
            var retained = host;
            if ( retained != null && (Read() == null || !retained.Refresh()) ) owner.Dispose();
        }

        internal void Stop()
        {
            var prior = host;
            host = null;
            prior?.Dispose();
        }

        public override void OnDeleted()
        {
            owner.Dispose();
            base.OnDeleted();
        }
    }
}
#endif
