#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.Movement;
using Sandbox.UI;
using Band = DarkRPNext.Client.DrnRideVisit.Band;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    private readonly DrnRideVisit ride = new();
    private readonly List<Rect> rideRegions = new();
    private RideEntry rideEntry;
    private ulong rideFrame;
    private Band? offeredRideBand;

    // A different reference is the opaque token. Nothing from the previous occupant is reused.
    private sealed record RideEntry(HudCanvas Canvas, CameraComponent Camera, Connection Viewer,
        Player Pawn, BaseChair Seat, object Mode, GameObject Root, FourWheelVehicle Car, BaseChair DriverSeat);

    internal Band? RideOccupied { get; private set; }

    private Guid passengerRequest;
    private double passengerSent, passengerApproved = double.NaN;
    private Func<bool> passengerCurrent;
    private double nextPassengerRequest;

    private void EndProbe()
    {
        if (passengerRequest != Guid.Empty) GameManager.PassengerVisitReply -= ReceivePassenger;
        passengerRequest = Guid.Empty;
    }

    private bool CurrentPassenger(RideEntry entry)
    {
        var age = RealTime.NowDouble - passengerApproved;
        return ReferenceEquals(entry,rideEntry) && age >= 0 && age < GameManager.PassengerVisitLifetime &&
            Networking.IsActive && recipient is { IsActive: true } && ReferenceEquals(entry.Viewer,Connection.Local) &&
            ReferenceEquals(entry.Viewer,recipient) && recipient.Id == recipientId && recipient.SteamId.Value == account &&
            ReferenceEquals(manager,GameManager.Current) && CityOverlay.HasLiveRecipient(manager,recipientId) &&
            entry.Pawn.IsValid() && entry.Pawn.Controller.IsValid() && ReferenceEquals(entry.Mode,entry.Pawn.Controller.Mode);
    }

    private void ReceivePassenger(Guid token, Guid player, Guid root, Guid part, bool approved)
    {
        if (token == Guid.Empty || token != passengerRequest) return;
        EndProbe();
        passengerApproved = double.NaN;
        var age = RealTime.NowDouble - passengerSent;
        if (!approved || !(age >= 0 && age < GameManager.PassengerVisitLifetime) || rideEntry is not { } entry ||
            !entry.Pawn.IsValid() || entry.Pawn.GameObject.Id != player || !entry.Root.IsValid() || entry.Root.Id != root ||
            !entry.Seat.IsValid() || entry.Seat.GameObject.Id != part) return;
        passengerApproved = passengerSent;
        if (!CurrentPassenger(entry)) passengerApproved = double.NaN;
    }

    private void ProbePassenger(RideEntry entry)
    {
        var now = RealTime.NowDouble;
        if (!double.IsFinite(now)) return;
        if (passengerRequest != Guid.Empty)
        {
            if (now >= passengerSent && now - passengerSent < GameManager.PassengerVisitLifetime) return;
            EndProbe();
        }
        if (now < nextPassengerRequest) return;
        passengerSent = now;
        nextPassengerRequest = now + GameManager.PassengerVisitLifetime / 2;
        passengerRequest = Guid.NewGuid();
        GameManager.PassengerVisitReply += ReceivePassenger;
        GameManager.RequestPassengerVisit(passengerRequest,entry.Pawn.GameObject.Id,entry.Root.Id,entry.Seat.GameObject.Id);
    }

    private void ReleaseDriving()
    {
        EndProbe();
        passengerApproved = double.NaN;
        passengerCurrent = null;
        RideOccupied = null;
        offeredRideBand = null;
        rideEntry = null;
        rideFrame = 0;
        ride.Retire();
    }

    private void UpdateDriving(HudCanvas canvas)
    {
        var camera = Scene.Camera;
        if (!Hud.IsVisible(HudElement.ToolInfo) || !pawn.IsValid() || !pawn.Active || pawn.GameObject.IsDestroyed || !(pawn.Health > 0) ||
            !pawn.IsSeated || pawn.IsDriving || pawn.IsDriveHolding || !pawn.Controller.IsValid() ||
            !pawn.Controller.Active || pawn.Controller.Mode is not SitMoveMode mode ||
            !ReferenceEquals(pawn, Player.FindLocalPlayer()) || !ReferenceEquals(pawn.Network.Owner, recipient) ||
            !ReferenceEquals(recipient, Connection.Local) || recipient == null || recipient.Id != recipientId ||
            recipient.SteamId.Value != account || !ReferenceEquals(manager, GameManager.Current) ||
            !camera.IsValid() || !camera.Active || camera.GameObject.IsDestroyed || camera.Scene != Scene ||
            !ReferenceEquals(camera, Scene.Camera) || !ReferenceEquals(Scene.Get<HudLayer>(), canvas.Layer) ||
            !GamePreferences.DrawHud || !DrnFocus.Has || Game.IsOnMenu || Game.IsMainMenuVisible ||
            SpawnMenuHost.IsOpen || Inventory.IsOpen || InputFocus.Current != null || InputFocus.Next != null ||
            Scene.Get<DrnScoreboard>().IsValid() || CityOverlay.ActiveOverlay(Scene) != null ||
            CityOverlay.ReportOpen(Scene) || Input.Suppressed ||
            pawn.GetComponentInParent<ISitTarget>(false) is not BaseChair seat || !seat.IsValid() ||
            !seat.Active || seat.GameObject.IsDestroyed || seat.Scene != Scene || !seat.IsOccupied ||
            !ReferenceEquals(seat.GetOccupant()?.GetComponent<Player>(), pawn))
        {
            ReleaseDriving();
            return;
        }

        var root = seat.GameObject.Root;
        if (!root.IsValid() || root.IsDestroyed || DrnRideVisit.ResolveVehicle(root, seat) is not { } car ||
            !TryDrivingBand(canvas, root, out var free))
        {
            ReleaseDriving();
            return;
        }

        var frame = Application.FrameCount;
        var prior = rideEntry;
        if (prior == null || frame < rideFrame || frame - rideFrame > 1 ||
            !ReferenceEquals(prior.Canvas, canvas) || !ReferenceEquals(prior.Camera, camera) ||
            !ReferenceEquals(prior.Viewer, recipient) || !ReferenceEquals(prior.Pawn, pawn) ||
            !ReferenceEquals(prior.Seat, seat) || !ReferenceEquals(prior.Mode, mode) ||
            !ReferenceEquals(prior.Root, root) || !ReferenceEquals(prior.Car, car) ||
            !ReferenceEquals(prior.DriverSeat, car.Seat))
        {
            ReleaseDriving();
            rideEntry = new RideEntry(canvas, camera, recipient, pawn, seat, mode, root, car, car.Seat);
        }
        else if (offeredRideBand != free)
        {
            // Do not carry a measured face across a resize or a changed notice inset.
            ride.Retire();
        }
        if (!ReferenceEquals(seat,car.Seat))
        {
            if (!Networking.IsActive || recipient is not { IsActive: true } ||
                !CityOverlay.HasLiveRecipient(manager,recipientId) || !DrnRideVisit.PassengerSeat(root,car,seat))
            {
                ReleaseDriving();
                return;
            }
            var entry = rideEntry;
            passengerCurrent ??= () => CurrentPassenger(entry);
            ProbePassenger(entry);
        }
        rideFrame = frame;
        offeredRideBand = free;
        RideOccupied = ride.Update(canvas, pawn, recipient, rideEntry, car, free, passengerCurrent);
    }

    // The visit has a fixed position. Reserve room for its 1.5px measurement tolerance,
    // but publish only the measured face returned by Update.
    internal static Band? RideOffer(float width, float height, float top, bool gauges = false, bool warning = false)
    {
        var canvas = new Band(0, 0, width, height);
        if (DrnRideVisit.Plan(width, height, top, canvas, gauges, warning) is not { } face) return null;
        var free = new Band(face.Left - 1.5f, face.Top - 1.5f, face.Width + 3, face.Height + 3);
        return canvas.Contains(free) ? free : null;
    }

    internal static bool RideClear(Band free, Band used) =>
        float.IsFinite(used.Left) && float.IsFinite(used.Top) && float.IsFinite(used.Width) &&
        float.IsFinite(used.Height) && used.Width > 0 && used.Height > 0 &&
        (used.Left + used.Width <= free.Left || used.Left >= free.Left + free.Width ||
         used.Top + used.Height <= free.Top || used.Top >= free.Top + free.Height);

    private bool TryDrivingBand(HudCanvas canvas, GameObject root, out Band result)
    {
        result = default;
        var screenBox = canvas.Box.Rect;
        var scale = canvas.ScaleFromScreen;
        var height = Notices.Height;
        if (!float.IsFinite(scale) || scale <= 0 || !float.IsFinite(screenBox.Left) ||
            !float.IsFinite(screenBox.Top) || !float.IsFinite(height) || height < 0) return false;
        var width = screenBox.Width * scale;
        var top = (Hud.Margin + height + 8f * Hud.Scale) * scale;
        var wear = DrnVehicleCondition.Of(root);
        var gauges = wear.IsValid() && wear.Active;
        if (RideOffer(width, screenBox.Height * scale, top, gauges, gauges && wear.Limping) is not { } free) return false;

        bool Clear(Panel face, bool across = false)
        {
            if (!face.IsValid() || face.IsDeleting) return false;
            if (!face.IsVisible) return true;
            var rect = face.Box.Rect;
            var used = new Band((rect.Left - screenBox.Left) * scale, (rect.Top - screenBox.Top) * scale,
                rect.Width * scale, rect.Height * scale);
            if (!RideClear(free, used)) return false;
            // Horizontally translated prompts can have different layout and painted X coordinates.
            return !across || RideClear(free, new Band(0, used.Top, width, used.Height));
        }

        bool FacesClear(Panel holder)
        {
            if (!holder.IsValid() || holder.IsDeleting) return false;
            if (!holder.IsVisible) return true;
            if (holder.HasClass("shown") && !holder.HasChildren) return false;
            foreach (var face in holder.Children)
            {
                if (holder is DrnPickups && face.HasClass("feed"))
                {
                    if (!FacesClear(face)) return false;
                }
                else if (!Clear(face, holder is DrnUsePrompt)) return false;
            }
            return true;
        }

        var notices = Notices.Current;
        if (notices.IsValid() && notices.Active && (!notices.Panel.IsValid() || notices.Panel.IsDeleting)) return false;
        if (height > 0 && (!notices.IsValid() || !notices.Active || !notices.Panel.IsValid() ||
            !notices.Panel.IsVisible || !Clear(notices.Panel))) return false;
        if (notices.IsValid() && notices.Active && notices.Panel.IsValid() && notices.Panel.IsVisible &&
            notices.Panel.HasChildren && height <= 0) return false;

        if (!view.Panel.IsValid() || !FacesClear(view.Panel)) return false;
        if (bar != null && (!Attached() || !bar.HasChildren || !FacesClear(bar))) return false;
        foreach (var replies in Scene.GetAllComponents<PrivateReplies>())
        {
            if (!replies.IsValid() || !replies.Active) continue;
            if (replies.CoversEditor || !FacesClear(replies.Panel)) return false;
        }
        foreach (var inbox in Scene.GetAllComponents<StaffInbox>())
            if (inbox.IsValid() && inbox.Active && !FacesClear(inbox.Panel)) return false;

        // A pickup can become eligible before Razor has realized its first occupied row.
        if (pickups.IsValid() && pickups.GuideClearance() > 0)
        {
            var measuredFeed = false;
            foreach (var feed in pickups.Children)
                if (feed.IsValid() && !feed.IsDeleting && feed.IsVisible && feed.HasClass("feed") &&
                    feed.HasChildren && Clear(feed)) measuredFeed = true;
            if (!measuredFeed) return false;
        }
        foreach (var child in canvas.Children)
        {
            if (!child.IsValid() || child.IsDeleting) return false;
            if (!child.IsVisible || child is DrnRideStatus) continue;
            if (child is DrnToolGuide or DrnUsePrompt or DrnOwnerLabel or DrnAmmo or DrnPickups or PickupFeed)
            {
                if (!FacesClear(child)) return false;
            }
            else if (!Clear(child, child.HasClass("drn-downtown-service"))) return false;
        }

        // Painted sections are not panel children. Read existing sections only, without creating any.
        rideRegions.Clear();
        canvas.Section<InventorySection>(false)?.GetCompositeRegions(rideRegions);
        canvas.Section<PressableSection>(false)?.GetCompositeRegions(rideRegions);
        canvas.Section<VehicleDebugSection>(false)?.GetCompositeRegions(rideRegions);
        foreach (var rect in rideRegions)
            if (!RideClear(free, new Band(rect.Left * scale, rect.Top * scale,
                rect.Width * scale, rect.Height * scale))) return false;
        // VitalsSection uses CanvasRect screen coordinates instead of canvas-local pixels.
        rideRegions.Clear();
        canvas.Section<VitalsSection>(false)?.GetCompositeRegions(rideRegions);
        foreach (var rect in rideRegions)
            if (!RideClear(free, new Band((rect.Left - screenBox.Left) * scale,
                (rect.Top - screenBox.Top) * scale, rect.Width * scale, rect.Height * scale))) return false;
        result = free;
        return true;
    }
}
#endif
