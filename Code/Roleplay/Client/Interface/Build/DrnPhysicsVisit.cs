#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;
using Form = DarkRPNext.Client.DrnPhysicsOptions;

namespace DarkRPNext.Client;

/// <summary>One permitted settings outlet. Apply transfers a proposal, never a write.</summary>
internal sealed partial class DrnPhysicsVisit : IDisposable
{
    internal sealed record Saved(Form.Values Drawing, string Beam, string Pull);
    internal sealed record Review(Guid Visit, Saved Expected, Form.Change Proposed);

    private readonly Panel host;
    private readonly Panel[] path;
    private readonly Guid visit;
    private Func<bool> allowed;
    private Func<Saved> read;
    private Action<Review> review;
    private Action<Guid> cancel;
    private Form child;
    private Saved observed;
    private Form.Snapshot snapshot;
    private bool lost, disposed;

    internal static DrnPhysicsVisit Mount(Panel outlet, Guid visit, Func<Guid,bool> permitted,
        Action<Review> onReview, Action<Guid> onCancel)
    {
        var scene = Game.ActiveScene;
        var manager = GameManager.Current;
        var local = Connection.Local;
        if (local is not { IsActive: true } || permitted == null) return null;
        var id = local.Id;
        var account = local.SteamId.Value;
        bool Current() => ReferenceEquals(scene,Game.ActiveScene) && scene.IsValid() &&
            !scene.IsDestroyed && !scene.IsLoading && ReferenceEquals(manager,GameManager.Current) &&
            ReferenceEquals(local,Connection.Local) && local.IsActive && id != Guid.Empty && local.Id == id &&
            account > 0 && local.SteamId.Value == account && CityOverlay.HasSession(manager,id);
        return Attach(outlet,visit,() => Current() && permitted(visit) && Current(),ReadSaved,onReview,onCancel);
    }

    private static Saved ReadSaved() => new(new Form.Values(
        GamePreferences.PhysgunBeams,GamePreferences.PhysgunOutline,
        GamePreferences.PhysgunFreezeEffect,GamePreferences.PhysgunUnfreezeEffect,
        GamePreferences.OutlineWidth,GamePreferences.OutlineObscuredOpacity),
        GamePreferences.PhysgunColor,GamePreferences.PhysgunPullColor);

    private static bool Live(Panel p) => p.IsValid() && !p.IsDeleting && p.IsVisible;

    private DrnPhysicsVisit(Panel outlet, Guid token, Func<bool> gate, Func<Saved> reader,
        Action<Review> owner, Action<Guid> close)
    {
        host = outlet;
        path = host.AncestorsAndSelf.ToArray();
        visit = token;
        allowed = gate;
        read = reader;
        review = owner;
        cancel = close;
    }

    private static DrnPhysicsVisit Attach(Panel outlet, Guid token, Func<bool> gate, Func<Saved> reader,
        Action<Review> owner, Action<Guid> close)
    {
        if (token == Guid.Empty || !Live(outlet) || outlet.Children.Any(p => p.IsValid() && !p.IsDeleting))
            return null;
        var handle = new DrnPhysicsVisit(outlet,token,gate,reader,owner,close);
        if (!handle.Authorized()) { handle.Dispose(); return null; }
        var form = new Form { Visit = token, Read = handle.Read, CanAct = handle.CanEdit,
            Apply = handle.Request, Cancel = handle.Discard };
        handle.child = form;
        form.Parent = outlet;
        return handle;
    }

    private bool Authorized()
    {
        if (disposed || lost) return false;
        try
        {
            if (allowed() && !disposed && path.All(Live) && host.AncestorsAndSelf.SequenceEqual(path) &&
                !host.Children.Any(p => !ReferenceEquals(p,child) && p.IsValid() && !p.IsDeleting) &&
                (ReferenceEquals(child,null) || (Live(child) && ReferenceEquals(child.Parent,host) && child.Visit == visit)))
                return true;
        }
        catch (Exception) { }
        lost = true;
        return false;
    }

    private bool CanEdit() => review != null && Authorized();

    // Hex is a display approximation. Raw override text (including HDR) stays in Expected.
    private static string Swatch(string raw, Color fallback)
    {
        if (raw == null) return null;
        Color? color = raw.Length == 0 ? fallback : GamePreferences.ParseColor(raw);
        if (color is not { } c || !float.IsFinite(c.r) || !float.IsFinite(c.g) ||
            !float.IsFinite(c.b) || !float.IsFinite(c.a)) return null;
        static int ByteValue(float channel) => (int)MathF.Round(Math.Clamp(channel,0f,1f) * 255f);
        return $"#{ByteValue(c.r):X2}{ByteValue(c.g):X2}{ByteValue(c.b):X2}";
    }

    private static bool Supported(Form.Values v) =>
        v is { Width: >= 0.05f and <= 1f, Obscured: >= 0f and <= 1f };

    private Form.Snapshot Read()
    {
        if (!Authorized()) return null;
        try
        {
            var next = read();
            if (!Authorized()) return null;
            if (next == observed) return snapshot;
            observed = next;
            snapshot = null;
            if (!Supported(next?.Drawing)) return null;
            var beam = Swatch(next.Beam,Physgun.DefaultBeamColor);
            var pull = Swatch(next.Pull,Physgun.DefaultPullColor);
            if (beam != null && pull != null) snapshot = new Form.Snapshot(next.Drawing,beam,pull);
            return snapshot;
        }
        catch (Exception)
        {
            observed = null;
            snapshot = null;
            return null;
        }
    }

    private void Request(Guid token, Form.Snapshot original, Form.Change change)
    {
        if (token != visit || original == null || !Supported(change?.Drawing) ||
            (change.BeamOverride != null && !DrnTheme.IsHex(change.BeamOverride)) ||
            (change.PullOverride != null && !DrnTheme.IsHex(change.PullOverride)) ||
            (change.Drawing == original.Drawing && change.BeamOverride == null && change.PullOverride == null) ||
            !CanEdit() || !ReferenceEquals(original,Read())) return;
        var proposal = new Review(token,observed,change);
        var send = review;
        Dispose();
        send(proposal);
    }

    private void Discard(Guid token)
    {
        if (token != visit || !Authorized()) return;
        var close = cancel;
        Dispose();
        close?.Invoke(token);
    }

    // Poll from the existing settings owner. Never register a global listener.
    internal bool Update()
    {
        Read();
        if (!lost && !disposed) return true;
        Dispose();
        return false;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        allowed = null;
        read = null;
        review = null;
        cancel = null;
        observed = null;
        snapshot = null;
        var old = child;
        child = null;
        if (!old.IsValid() || old.IsDeleting) return;
        old.Visit = Guid.Empty;
        old.Read = null;
        old.CanAct = null;
        old.Apply = null;
        old.Cancel = null;
        old.Delete(true);
    }
}
#endif
