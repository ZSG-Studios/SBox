#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    private sealed record BarSource(Func<Scene,GameManager,Connection,long,DrnBarSession> Resolve);
    private sealed record BarLink(DrnBarSession Session, object Token, Action Detach);
    private BarSource barSource;
    private BarLink barLink;
    private long barVisit;
    private bool resolvingBar;

    // Owner injection survives a temporary mount rebuild. Only the installing owner can remove it.
    internal Action BindBarPreferences(Func<Scene,GameManager,Connection,long,DrnBarSession> resolve)
    {
        if (resolve == null) return null;
        var same = ReferenceEquals(barSource?.Resolve,resolve);
        var mine = new BarSource(resolve);
        barSource = mine;
        if (same) barVisit++;
        else ReleaseBarPreferences();
        return () =>
        {
            if (!ReferenceEquals(barSource,mine)) return;
            barSource = null;
            ReleaseBarPreferences();
        };
    }

    private bool BarScope(Scene world, GameManager owner, Connection local, long steam) =>
        ReferenceEquals(world,Scene) && world.IsValid() && !world.IsDestroyed && !world.IsLoading &&
        ReferenceEquals(world,Game.ActiveScene) && owner != null && ReferenceEquals(owner,manager) &&
        ReferenceEquals(owner,GameManager.Current) && ReferenceEquals(owner.Scene,world) &&
        local is { IsActive: true } && local.Id != Guid.Empty && BarOwnerCurrent(owner,local,steam) &&
        pawn.Active && pawn.IsLocalPlayer && !pawn.GameObject.IsDestroyed &&
        screen.IsValid() && !screen.IsDestroyed && screen.Scene == world &&
        panel.IsValid() && ReferenceEquals(panel.GameObject,screen) &&
        ReferenceEquals(view.GameObject,screen) && ReferenceEquals(world.Get<DrnPlayerHud>(),view);

    private DrnBarSession ResolveBar(BarSource source, long stamp, Scene world, GameManager owner,
        Connection local, long steam)
    {
        if (source == null || stamp != barVisit || !ReferenceEquals(source,barSource) ||
            !BarScope(world,owner,local,steam)) return null;
        DrnBarSession result;
        try { result = source.Resolve(world,owner,local,steam); }
        catch (Exception) { return null; }
        return stamp == barVisit && ReferenceEquals(source,barSource) &&
            BarScope(world,owner,local,steam) ? result : null;
    }

    // Called immediately before UpdateWeaponBar. A missing visual bar is normal while the bag loads.
    private void UpdateBarPreferences()
    {
        if (resolvingBar) return;
        resolvingBar = true;
        try
        {
            var source = barSource;
            var stamp = barVisit;
            var world = Scene;
            var owner = manager;
            var local = recipient;
            var steam = account;
            var next = ResolveBar(source,stamp,world,owner,local,steam);
            if (stamp != barVisit) return;
            if (next != null && barLink != null && ReferenceEquals(next,barLink.Session) &&
                ReferenceEquals(barLink.Token,barReader.Token)) return;

            if (barLink != null)
            {
                ReleaseBarPreferences();
                if (barVisit != stamp + 1) return;
                stamp = barVisit;
            }
            if (next == null || barReader.Token != null || !BarScope(world,owner,local,steam)) return;

            var detach = AttachBarDisplay(owner,local,steam,next.ReadConfirmed);
            if (detach == null) return;
            var token = barReader.Token;
            if (token == null || !ReferenceEquals(next,ResolveBar(source,stamp,world,owner,local,steam)) ||
                !ReferenceEquals(token,barReader.Token))
            {
                detach();
                return;
            }
            barLink = new BarLink(next,token,detach);
        }
        finally { resolvingBar = false; }
    }

    // Return the original immutable binding only for the same confirmed owner as the HUD.
    internal DrnPreferences.HotbarBinding CurrentBarBinding(Scene world, GameManager owner,
        Connection local, long steam)
    {
        var link = barLink;
        if (resolvingBar || link == null || !ReferenceEquals(link.Token,barReader.Token)) return null;
        resolvingBar = true;
        try
        {
            var source = barSource;
            var stamp = barVisit;
            if (!ReferenceEquals(link.Session,ResolveBar(source,stamp,world,owner,local,steam)) ||
                barReader.Current() == null ||
                !ReferenceEquals(link.Session,ResolveBar(source,stamp,world,owner,local,steam)) ||
                !ReferenceEquals(link,barLink) || !ReferenceEquals(link.Token,barReader.Token)) return null;
            return link.Session.Binding;
        }
        finally { resolvingBar = false; }
    }

    private void ReleaseBarPreferences()
    {
        barVisit++;
        var old = barLink;
        barLink = null;
        old?.Detach();
    }
}
#endif
