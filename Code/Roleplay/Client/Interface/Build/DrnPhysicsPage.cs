#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed class DrnPhysicsPage : Panel
{
    private Panel outlet, host;
    private Panel[] path;
    private Label status;
    private Func<bool> current;
    private Action back;
    private DrnPhysicsVisit visit;
    private DrnPhysicsStore writer;
    private Guid token => writer?.Visit ?? Guid.Empty;

    private void ReleaseWriter()
    {
        writer?.Retire();
        writer = null;
    }
    private bool retired, checking, busy;
    private int theme;

    internal static Panel Mount(Panel outlet, Func<bool> current, Action back)
    {
        var scene = Game.ActiveScene;
        var manager = GameManager.Current;
        var local = Connection.Local;
        if (current == null || back == null || !Live(outlet) || outlet.Children.Any(Present) ||
            local is not { IsActive: true }) return null;
        var id = local.Id;
        var account = local.SteamId.Value;
        bool Actor() => ReferenceEquals(scene, Game.ActiveScene) && scene.IsValid() &&
            !scene.IsDestroyed && !scene.IsLoading && ReferenceEquals(manager, GameManager.Current) &&
            ReferenceEquals(local, Connection.Local) && local.IsActive && id != Guid.Empty &&
            local.Id == id && account > 0 && local.SteamId.Value == account && CityOverlay.HasSession(manager,id);

        if (!Actor()) return null;
        var page = new DrnPhysicsPage
        {
            outlet = outlet, current = () => Actor() && current() && Actor(), back = back, busy = true
        };
        try
        {
            page.Parent = outlet;
            page.path = page.AncestorsAndSelf.ToArray();
            page.StyleSheet.Load("/Roleplay/Client/Interface/Build/DrnBuildHosts.scss");
            page.status = page.AddChild<Label>();
            page.status.Tokenize = false;
            page.status.AddClass("drn-build-status");
            page.host = page.AddChild<Panel>();
            page.host.AddClass("drn-build-outlet");
            page.Paint();
            if (page.StartVisit()) return page;
        }
        finally
        {
            page.busy = false;
            if (page.visit == null) page.Retire();
        }
        return null;
    }

    private static bool Present(Panel panel) => panel.IsValid() && !panel.IsDeleting;
    private static bool Live(Panel panel) => Present(panel) && panel.IsVisible;

    private void Paint()
    {
        var colors = DrnTheme.Current;
        Style.Set($"width:100%;height:100%;min-width:0;min-height:0;flex-direction:column;background-color:{colors.Panel};color:{colors.Text};");
        theme = DrnTheme.Revision;
    }

    private bool Attached() => !retired && Live(this) && ReferenceEquals(Parent,outlet) &&
        Live(host) && ReferenceEquals(host.Parent,this) && Present(status) && ReferenceEquals(status.Parent,this) &&
        path.All(Live) && AncestorsAndSelf.SequenceEqual(path) &&
        !outlet.Children.Any(p => Present(p) && !ReferenceEquals(p,this));

    // The terminal callback runs after the form has been removed. Authority belongs to
    // the retained page and this exact visit, never to a surviving form reference.
    private bool Current(Guid id)
    {
        if (checking || id == Guid.Empty || id != token || !Attached()) return false;
        checking = true;
        try { return current?.Invoke() == true && id == token && Attached(); }
        catch (Exception) { return false; }
        finally { checking = false; }
    }

    private bool StartVisit(bool readOnly = false)
    {
        if (retired || visit != null || !Attached() || host.Children.Any(Present)) return false;
        writer = new DrnPhysicsStore(readOnly);
        var next = DrnPhysicsVisit.Mount(host, token, Current, readOnly ? null : Apply, Cancel);
        if (next == null) return false;
        if (!Current(token))
        {
            next.Dispose();
            return false;
        }
        visit = next;
        return true;
    }

    private void Apply(DrnPhysicsVisit.Review review)
    {
        if (review != null) Finish(review.Visit,review);
    }

    private void Cancel(Guid id) => Finish(id,null);

    private void Finish(Guid id, DrnPhysicsVisit.Review review)
    {
        if (busy || checking || retired || visit == null || id != token) return;
        busy = true;
        visit = null; // DrnPhysicsVisit has already disposed this handle.
        try
        {
            bool lost = false;
            bool Authorized()
            {
                if (lost || !Current(id) || host.Children.Any(Present)) lost = true;
                return !lost;
            }
            if (!Authorized()) return;
            if (review == null)
            {
                ReleaseWriter();
                back();
                return;
            }

            bool applied;
            try { applied = writer.TryApply(review, Authorized); }
            catch (Exception) { applied = false; }
            if (!Authorized()) return;
            ReleaseWriter();
            if (!StartVisit(readOnly: !applied)) return;
            status.Text = applied ? "Changes applied." : "Apply incomplete. Reopen to edit.";
            status.Style.Display = DisplayMode.Flex;
        }
        finally
        {
            busy = false;
            if (visit == null) Retire();
        }
    }

    public override void Tick()
    {
        base.Tick();
        if (busy || checking || retired) return;
        busy = true;
        try
        {
            if (visit == null || !visit.Update() || retired) { Retire(); return; }
            if (theme != DrnTheme.Revision) Paint();
        }
        finally { busy = false; }
    }

    private void Release()
    {
        if (retired) return;
        retired = true;
        ReleaseWriter();
        current = null;
        back = null;
        var old = visit;
        visit = null;
        old?.Dispose();
    }

    private void Retire()
    {
        Release();
        if (Present(this)) Delete(true);
    }

    public override void OnDeleted()
    {
        Release();
        base.OnDeleted();
    }
}
#endif
