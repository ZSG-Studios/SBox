#if !SERVER
using System;
using Sandbox;
using Sandbox.Movement;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>One synchronous owner per HUD. The caller owns the seat lifetime and free rectangle.</summary>
internal sealed class DrnRideVisit
{
    internal readonly record struct Band(float Left, float Top, float Width, float Height)
    {
        internal bool Contains(Band b) =>
            float.IsFinite(Left) && float.IsFinite(Top) && float.IsFinite(Width) && float.IsFinite(Height) &&
            Left >= 0 && Top >= 0 && Width > 0 && Height > 0 &&
            b.Left >= Left && b.Top >= Top && b.Left + b.Width <= Left + Width && b.Top + b.Height <= Top + Height;
    }

    internal readonly record struct Assignment(object Entry, object Pawn, object Seat, object Vehicle)
    {
        internal bool Matches(Assignment next) => Entry != null && ReferenceEquals(Entry,next.Entry) &&
            ReferenceEquals(Pawn,next.Pawn) && ReferenceEquals(Seat,next.Seat) && ReferenceEquals(Vehicle,next.Vehicle);
    }

    private DrnRideStatus child;
    private Assignment assignment;
    private Connection recipient;
    private Guid recipientId;
    private long account;
    private GameManager manager;
    private HudLayer layer;
    private CameraComponent camera;
    private GameObject root;
    private VehicleLights lamps;

    // Only call with current references from the HUD update, never from a delayed callback.
    // The return value is a measured visible reservation in canvas units, or null.
    internal Band? Update(Panel canvas, Player pawn, Connection viewer, object entry, Band? free)
    {
        var scene = Game.ActiveScene;
        if (entry == null || free == null || !scene.IsValid() || scene.IsDestroyed || scene.IsLoading ||
            !canvas.IsValid() || canvas.IsDeleting || !canvas.IsVisible ||
            viewer is not { IsActive: true } || viewer.Id == Guid.Empty || viewer.SteamId.Value <= 0 ||
            !ReferenceEquals(Connection.Local,viewer) || !CityOverlay.HasLiveRecipient(GameManager.Current,viewer.Id) ||
            !pawn.IsValid() || !pawn.Active || pawn.GameObject.IsDestroyed || pawn.Scene != scene ||
            !pawn.IsLocalPlayer || !ReferenceEquals(Player.FindLocalPlayer(),pawn) ||
            !ReferenceEquals(pawn.Network.Owner,viewer) || !(pawn.Health > 0) || !pawn.IsSeated ||
            pawn.IsDriving || pawn.IsDriveHolding || !GamePreferences.DrawHud || !Hud.IsVisible(HudElement.ToolInfo) ||
            (pawn.HiddenHud & HudElement.ToolInfo) != 0 || !Networking.IsActive || !DrnFocus.Has ||
            Game.IsOnMenu || Game.IsMainMenuVisible || Inventory.IsOpen || SpawnMenuHost.IsOpen ||
            CityOverlay.ActiveOverlay(scene) != null || CityOverlay.ReportOpen(scene))
            return Hide();

        var hud = scene.Get<HudLayer>();
        var lens = scene.Camera;
        if (!hud.IsValid() || !hud.Active || !ReferenceEquals(hud.Canvas,canvas) ||
            !lens.IsValid() || !lens.Active || pawn.GetComponentInParent<ISitTarget>(false) is not BaseChair seat ||
            !seat.IsValid() || !seat.Active || seat.Scene != scene || seat.GameObject.IsDestroyed || !seat.IsOccupied)
            return Hide();

        var occupant = seat.GetOccupant();
        var vehicleRoot = seat.GameObject.Root;
        if (!occupant.IsValid() || !vehicleRoot.IsValid() || vehicleRoot.IsDestroyed) return Hide();
        FourWheelVehicle car = null;
        foreach (var candidate in vehicleRoot.GetComponentsInChildren<FourWheelVehicle>(true))
        {
            if (!candidate.IsValid() || !ReferenceEquals(candidate.Seat,seat)) continue;
            if (car != null) return Hide();
            car = candidate;
        }
        if (!car.IsValid() || !car.Active || car.Scene != scene || car.GameObject.IsDestroyed ||
            !ReferenceEquals(car.GameObject.Root,vehicleRoot) ||
            !Driver(pawn,occupant.GetComponent<Player>(),seat,car.Seat)) return Hide();

        var scale = canvas.ScaleFromScreen;
        var bounds = canvas.Box.Rect;
        var top = (Hud.Margin + Notices.Height + 8f * Hud.Scale) * scale;
        if (Plan(bounds.Width * scale,bounds.Height * scale,top,free) is not { } expected) return Hide();

        var next = new Assignment(entry,pawn,seat,car);
        var lights = FindLights(vehicleRoot,car);
        if (!assignment.Matches(next) || !ReferenceEquals(recipient,viewer) || recipientId != viewer.Id ||
            account != viewer.SteamId.Value || !ReferenceEquals(manager,GameManager.Current) ||
            !ReferenceEquals(layer,hud) || !ReferenceEquals(camera,lens) || !ReferenceEquals(root,vehicleRoot) ||
            !ReferenceEquals(lamps,lights) || !child.IsValid() || child.IsDeleting ||
            !ReferenceEquals(child.Parent,canvas))
        {
            Retire();
            child = DrnRideStatus.Mount(canvas,pawn,seat,car,DrnRideStatus.LocalRole.Driver,lights);
            if (!child.IsValid()) return null;
            assignment = next;
            recipient = viewer;
            recipientId = viewer.Id;
            account = viewer.SteamId.Value;
            manager = GameManager.Current;
            layer = hud;
            camera = lens;
            root = vehicleRoot;
            lamps = lights;
        }

        if (!child.IsVisible) return null;
        foreach (var face in child.Children)
        {
            if (!face.IsValid() || face.IsDeleting || !face.IsVisible || !face.HasClass("ride")) continue;
            var rect = face.Box.Rect;
            var measured = new Band((rect.Left - bounds.Left) * scale,(rect.Top - bounds.Top) * scale,
                rect.Width * scale,rect.Height * scale);
            return Measure(expected,measured,free.Value);
        }
        return null;
    }

    internal static bool Driver(object pawn, object occupant, object seat, object assigned) =>
        pawn != null && seat != null && ReferenceEquals(pawn,occupant) && ReferenceEquals(seat,assigned);

    private static VehicleLights FindLights(GameObject vehicleRoot, FourWheelVehicle car)
    {
        VehicleLights result = null;
        foreach (var item in vehicleRoot.GetComponentsInChildren<VehicleLights>(true))
        {
            if (!item.IsValid() || !item.Active || item.GameObject.IsDestroyed ||
                !ReferenceEquals(item.Vehicle,car) || !ReferenceEquals(item.GameObject.Root,vehicleRoot)) continue;
            if (result != null) return null;
            result = item;
        }
        return result;
    }

    // Mirror the pinned component's Read geometry. A proposed rectangle is never a reservation.
    internal static Band? Plan(float width, float height, float inset, Band? free)
    {
        if (!float.IsFinite(width) || !float.IsFinite(height) || !float.IsFinite(inset) ||
            width < 720 || height < 360 || free == null) return null;
        var top = MathF.Max(10f,inset);
        if (top + 46 > height * 0.35f) return null;
        var compact = height < 600 || width < 900;
        var size = compact ? 180 : 212;
        var proposed = new Band((int)((width - size) * 0.5f),MathF.Ceiling(top),size,compact ? 30 : 38);
        return free.Value.Contains(proposed) ? proposed : null;
    }

    internal static Band? Measure(Band expected, Band actual, Band free) =>
        actual.Width > 0 && actual.Height > 0 && free.Contains(actual) &&
        MathF.Abs(expected.Left - actual.Left) <= 1.5f && MathF.Abs(expected.Top - actual.Top) <= 1.5f &&
        MathF.Abs(expected.Width - actual.Width) <= 1.5f && MathF.Abs(expected.Height - actual.Height) <= 1.5f
            ? actual : null;

    private Band? Hide()
    {
        Retire();
        return null;
    }

    internal void Retire()
    {
        var old = child;
        child = null;
        assignment = default;
        recipient = null;
        recipientId = Guid.Empty;
        account = 0;
        manager = null;
        layer = null;
        camera = null;
        root = null;
        lamps = null;
        if (old.IsValid() && !old.IsDeleting) old.Retire();
    }
}
#endif
