#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    // Trusted victim-object adapter only. No global listener or default provider.
    // The owner revokes before a life ends or stock drawing can resume.
    internal interface IDamageSource
    {
        bool Exclusive(Player victim, Guid life);
        event Action<Player, Guid, ulong, double, PlayerDamageParams> Hit;
    }

    private sealed class DamageVisit
    {
        internal readonly object Token = new();
        internal readonly IDamageSource Source;
        internal readonly Guid Life;
        internal readonly CameraComponent Camera;
        internal readonly HudCanvas Canvas;
        internal DrnDamageCue Cue;
        internal DrnDamageCue.Ticket? Ticket;
        internal Action<Player, Guid, ulong, double, PlayerDamageParams> Handler;

        internal DamageVisit(IDamageSource source, Guid life, CameraComponent camera, HudCanvas canvas)
        {
            Source = source;
            Life = life;
            Camera = camera;
            Canvas = canvas;
        }
    }

    private DamageVisit damageVisit;

    internal Action AttachDamage(Player victim, Guid life, IDamageSource source)
    {
        if (damageVisit != null || source == null || life == Guid.Empty ||
            !ReferenceEquals(victim, pawn) || !Scene.IsValid() || Scene.IsDestroyed) return null;
        var layer = Scene.Get<HudLayer>();
        if (!layer.IsValid() || !layer.Active) return null;
        var visit = new DamageVisit(source, life, Scene.Camera, layer.Canvas);
        if (!DamageCurrent(visit) || damageVisit != null) return null;
        damageVisit = visit;
        var token = visit.Token;
        return () => { if (ReferenceEquals(token, damageVisit?.Token)) ReleaseDamage(); };
    }

    private bool DamageCurrent(DamageVisit visit)
    {
        if (!InSession(Scene, recipient) || !ReferenceEquals(manager, GameManager.Current) ||
            !ReferenceEquals(recipient, Connection.Local) || recipient.Id != recipientId ||
            recipient.SteamId.Value != account || !CityOverlay.HasLiveRecipient(manager, recipientId) ||
            !pawn.IsValid() || !pawn.Active || pawn.Scene != Scene || !(pawn.Health > 0) ||
            !pawn.IsLocalPlayer || pawn.GameObject.IsDestroyed || !ReferenceEquals(pawn.Network.Owner, recipient) ||
            !ReferenceEquals(pawn, Player.FindLocalPlayer()) || !view.IsValid() || !view.Active ||
            !panel.IsValid() || !panel.Active || !GamePreferences.DrawHud || !GamePreferences.DrawHealth ||
            (GamePreferences.HiddenHud & HudElement.Vitals) != 0 ||
            pawn.GetComponent<PlayerDamageIndicators>() is { Active: true } ||
            !visit.Camera.IsValid() || !visit.Camera.Active || !ReferenceEquals(visit.Camera, Scene.Camera) ||
            !visit.Canvas.IsValid() || visit.Canvas.IsDeleting || !visit.Canvas.IsVisible ||
            !visit.Canvas.Layer.IsValid() || !visit.Canvas.Layer.Active ||
            !ReferenceEquals(visit.Canvas.Layer, Scene.Get<HudLayer>()) ||
            !ReferenceEquals(visit.Canvas.Layer.Canvas, visit.Canvas)) return false;

        foreach (var child in visit.Canvas.Children)
            if (child is DrnDamageCue && child.IsValid() && !ReferenceEquals(child, visit.Cue)) return false;

        try { return visit.Source.Exclusive(pawn, visit.Life); }
        catch (Exception) { return false; }
    }

    // Always the DarkRP Next cue: Sandbox's damage arrows are switched off on the local pawn, and a local-only
    // DrnDamageSource feeds the cue with that pawn's own damage events.
    private void DriveDamage(Panel canvas)
    {
        DrnDamageSource source = null;
        if (pawn.IsValid() && pawn.Active && pawn.IsLocalPlayer && !pawn.GameObject.IsDestroyed)
        {
            var stock = pawn.GetComponent<PlayerDamageIndicators>();
            if (stock.IsValid() && stock.Enabled) stock.Enabled = false;
            source = pawn.GetComponent<DrnDamageSource>();
            if (!source.IsValid())
            {
                source = pawn.AddComponent<DrnDamageSource>();
                source.Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
            }
            if (damageVisit == null) AttachDamage(pawn, source.Life, source);
        }
        UpdateDamage(canvas);
        if (source.IsValid()) source.Flush();
    }

    private void UpdateDamage(Panel canvas)
    {
        var visit = damageVisit;
        if (visit == null) return;
        var frame = Application.FrameCount;
        if (!ReferenceEquals(canvas, visit.Canvas) || !DamageCurrent(visit) ||
            (visit.Ticket is { } prior && (frame < prior.Frame || frame - prior.Frame > 1)))
        {
            if (ReferenceEquals(visit, damageVisit)) ReleaseDamage();
            return;
        }
        if (!ReferenceEquals(visit, damageVisit)) return;
        if (ReferenceEquals(visit.Cue, null)) visit.Cue = canvas.AddChild<DrnDamageCue>();
        if (!visit.Cue.IsValid() || visit.Cue.IsDeleting || !ReferenceEquals(visit.Cue.Parent, canvas) ||
            visit.Cue.BeginFrame(canvas, visit.Life, pawn, visit.Camera) is not { } ticket)
        {
            ReleaseDamage();
            return;
        }
        visit.Ticket = ticket;
        if (visit.Handler != null) return;
        visit.Handler = (victim, life, tick, time, args) => ReceiveDamage(visit, victim, life, tick, time, args);
        visit.Source.Hit += visit.Handler;
    }

    private void ReceiveDamage(DamageVisit visit, Player victim, Guid life, ulong frame,
        double time, PlayerDamageParams args)
    {
        if (!ReferenceEquals(visit, damageVisit) || !ReferenceEquals(victim, pawn) ||
            life != visit.Life || visit.Ticket is not { } ticket || frame != ticket.Frame ||
            frame != Application.FrameCount || !double.IsFinite(time)) return;
        if (!DamageCurrent(visit) || !visit.Cue.IsValid() || visit.Cue.IsDeleting ||
            !ReferenceEquals(visit.Cue.Parent, visit.Canvas))
        {
            if (ReferenceEquals(visit, damageVisit)) ReleaseDamage();
            return;
        }
        if (!ReferenceEquals(visit, damageVisit) || args.Origin == Vector3.Zero ||
            !args.Instigator.IsValid() || args.Instigator.Scene != Scene ||
            args.Instigator.Root == victim.GameObject.Root) return;
        var offset = (args.Origin - victim.EyeTransform.Position).WithZ(0);
        if (!float.IsFinite(offset.Length) || offset.Length < 16f) return;
        visit.Cue.Offer(ticket, time, MathF.Atan2(offset.y, offset.x) * (180f / MathF.PI));
    }

    private void ReleaseDamage()
    {
        var visit = damageVisit;
        damageVisit = null;
        if (visit == null) return;
        visit.Ticket = null;
        if (visit.Cue.IsValid()) visit.Cue.Retire();
        RemoveHint(ref visit.Cue);
        if (visit.Handler != null) visit.Source.Hit -= visit.Handler;
        visit.Handler = null;
    }
}
#endif
