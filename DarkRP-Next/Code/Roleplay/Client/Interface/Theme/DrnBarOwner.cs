#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Client;

// Retained by the common client UI service, never by a window, pawn or individual HUD.
internal sealed class DrnBarOwner : IDisposable
{
    private sealed class Admission
    {
        internal readonly Scene World;
        internal readonly GameManager Manager;
        internal readonly Connection Local;
        internal readonly Guid Id;
        internal readonly long Account;
        internal readonly Func<bool> Permitted;
        internal readonly object Lifetime = new();
        internal DrnBarSession Session;
        internal object ReleaseToken;

        internal Admission(Scene world, GameManager manager, Connection local, long account, Func<bool> permitted)
        {
            World = world;
            Manager = manager;
            Local = local;
            Id = local.Id;
            Account = account;
            Permitted = permitted;
        }

        internal bool Matches(Scene world, GameManager manager, Connection local, long account) =>
            ReferenceEquals(world,World) && ReferenceEquals(manager,Manager) &&
            ReferenceEquals(local,Local) && account == Account;

        internal bool Live() => World.IsValid() && !World.IsDestroyed && !World.IsLoading &&
            ReferenceEquals(World,Game.ActiveScene) && Manager != null &&
            ReferenceEquals(Manager,GameManager.Current) && ReferenceEquals(Manager.Scene,World) &&
            ReferenceEquals(Local,Connection.Local) && Local.IsActive && Id != Guid.Empty &&
            Local.Id == Id && Account > 0 && Local.SteamId.Value == Account &&
            Networking.IsActive && CityOverlay.HasSession(Manager,Id);
    }

    private readonly DrnBarSession.Slot slot = new();
    private readonly DrnBarDisplayStore store;
    private Admission active;
    private bool disposed, checking, admitting;

    internal Func<Scene,GameManager,Connection,long,DrnBarSession> Resolver { get; }

    internal DrnBarOwner(DrnBarDisplayStore.ReadString read, Action<string,string> write)
    {
        Resolver = Resolve;
        if (read != null && write != null)
            store = new DrnBarDisplayStore(CurrentLifetime,read,write);
    }

    // Call on explicit admission only. Repeated admission of the same scope renews just
    // the release handle. A stale caller cannot displace a still-authorized scope.
    internal Action Admit(Scene world, GameManager manager, Connection local, long account, Func<bool> permitted)
    {
        if (disposed || store == null || checking || admitting || permitted == null ||
            local is not { IsActive: true } || account <= 0) return null;
        admitting = true;
        try
        {
            var mine = active;
            if (mine != null && Current(mine))
            {
                if (!mine.Matches(world,manager,local,account) ||
                    !ReferenceEquals(mine.Permitted,permitted)) return null;
            }
            else
            {
                if (disposed) return null;
                mine = new Admission(world,manager,local,account,permitted);
                active = mine;
                if (!Current(mine)) return null;
                var next = slot.Retain(manager,local,account,mine.Lifetime,() => Current(mine),store);
                if (next == null || !Current(mine))
                {
                    slot.Release(next);
                    Withdraw(mine);
                    return null;
                }
                mine.Session = next;
            }

            var token = mine.ReleaseToken = new object();
            return () =>
            {
                if (ReferenceEquals(mine.ReleaseToken,token)) Withdraw(mine);
            };
        }
        finally { admitting = false; }
    }

    private bool Current(Admission expected)
    {
        if (disposed || expected == null || !ReferenceEquals(expected,active) || checking) return false;
        checking = true;
        try
        {
            if (expected.Live() && expected.Permitted() && !disposed &&
                ReferenceEquals(expected,active) && expected.Live()) return true;
        }
        catch (Exception) { }
        finally { checking = false; }
        Withdraw(expected);
        return false;
    }

    private object CurrentLifetime(long account)
    {
        var mine = active;
        return mine != null && mine.Account == account && Current(mine) ? mine.Lifetime : null;
    }

    private DrnBarSession Resolve(Scene world, GameManager manager, Connection local, long account)
    {
        var mine = active;
        if (admitting || !Current(mine) || !mine.Matches(world,manager,local,account)) return null;
        return mine.Session;
    }

    private void Withdraw(Admission expected)
    {
        if (expected == null || !ReferenceEquals(expected,active)) return;
        active = null;
        expected.ReleaseToken = null;
        slot.Release(expected.Session);
        expected.Session = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Withdraw(active);
        slot.Dispose();
    }
}
#endif
