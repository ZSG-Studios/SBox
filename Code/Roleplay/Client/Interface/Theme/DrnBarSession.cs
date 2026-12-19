#if !SERVER
using System;
using Sandbox;
using Bar = DarkRPNext.Client.DrnBarOptions;
using Preferences = DarkRPNext.Client.DrnBarPreferences;

namespace DarkRPNext.Client;

/// <summary>One settings and confirmed display source per admitted local UI lifetime.</summary>
internal sealed partial class DrnBarSession : IDisposable
{
    // Retain this slot on the common owner, never on a transient settings page or HUD child.
    internal sealed class Slot : IDisposable
    {
        private DrnBarSession active;
        private bool disposed, resolving;

        internal DrnBarSession Retain(GameManager manager, Connection actor, long account,
            object lifetime, Func<bool> admitted, Preferences.IStore store)
        {
            if (disposed || resolving || active?.checking == true) return null;
            resolving = true;
            try
            {
                var previous = active;
                if (previous != null && previous.Current())
                {
                    // A late request cannot evict the current owner or silently swap its backend.
                    return previous.Matches(manager,actor,account) &&
                        ReferenceEquals(previous.lifetime,lifetime) &&
                        ReferenceEquals(previous.admitted,admitted) &&
                        ReferenceEquals(previous.store,store) ? previous : null;
                }
                previous?.Dispose();
                active = null;
                if (disposed || lifetime == null || admitted == null || store == null ||
                    actor is not { IsActive: true } || account <= 0) return null;
                var scene = Game.ActiveScene;
                var id = actor.Id;
                bool Live() => !disposed && id != Guid.Empty && actor.Id == id &&
                    ReferenceEquals(Connection.Local,actor) && actor.IsActive && actor.SteamId.Value == account &&
                    ReferenceEquals(Game.ActiveScene,scene) && scene.IsValid() && !scene.IsDestroyed &&
                    !scene.IsLoading && Networking.IsActive && ReferenceEquals(GameManager.Current,manager) &&
                    CityOverlay.HasSession(manager,id);
                if (!Live()) return null;
                var next = new DrnBarSession(manager,actor,account,lifetime,admitted,store,Live);
                if (!next.Current()) { next.Dispose(); return null; }
                return active = next;
            }
            finally { resolving = false; }
        }

        internal void Release(DrnBarSession expected)
        {
            if (expected == null || !ReferenceEquals(active,expected)) return;
            active = null;
            expected.Dispose();
        }

        public void Dispose()
        {
            disposed = true;
            Release(active);
        }
    }

    private static readonly Preferences.Support Supported = new(
        new Bar.Values("Always",true,true,100), SelectionOnly:true, Compact:true,
        Numbers:true, Indicator:true, Small:true, Large:true);

    private readonly GameManager manager;
    private readonly Connection actor;
    private readonly long account;
    private readonly object lifetime;
    private readonly Preferences.IStore store;
    private readonly Preferences provider;
    private Func<bool> admitted, live;
    private bool disposed, checking;

    internal DrnPreferences.HotbarBinding Binding { get; }

    private DrnBarSession(GameManager manager, Connection actor, long account, object lifetime,
        Func<bool> admitted, Preferences.IStore store, Func<bool> live)
    {
        this.manager = manager;
        this.actor = actor;
        this.account = account;
        this.lifetime = lifetime;
        this.store = store;
        this.admitted = admitted;
        this.live = live;
        provider = new Preferences(account,lifetime,
            (id,token) => id == account && ReferenceEquals(token,lifetime) && Current(),Supported,store);
        Binding = new DrnPreferences.HotbarBinding(provider.Read,provider.Publish);
    }

    private bool Current()
    {
        if (disposed || checking) return false;
        checking = true;
        try
        {
            if (live() && admitted() && !disposed && live()) return true;
        }
        catch (Exception) { }
        finally { checking = false; }
        Dispose();
        return false;
    }

    private bool Matches(GameManager owner, Connection viewer, long user) =>
        owner != null && viewer != null && ReferenceEquals(owner,manager) &&
        ReferenceEquals(viewer,actor) && account == user;

    // A caller with stale arguments sees nothing. Its request cannot invalidate a newer scope.
    internal Bar.Snapshot ReadConfirmed(GameManager owner, Connection viewer, long user)
    {
        if (!Current() || !Matches(owner,viewer,user)) return null;
        return provider.Read();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        admitted = null;
        live = null;
        provider.Dispose();
    }
}
#endif
