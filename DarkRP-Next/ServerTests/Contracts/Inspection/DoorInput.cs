using IPressable = Sandbox.Component.IPressable;

static class Input
{
    internal static bool Pressed(string button) => DoorPlayer.Local?.Edge == button;
}

sealed class PlayerController : Component
{
    internal interface IEvents { void FailPressing(); }
    internal bool EnablePressing => true;
    internal string UseButton => "configured-use";
    internal IPressable Hovered { get; set; }
    internal PlayerController EyeTransform => this;
    internal int ForwardRay => 1;
}

public sealed partial class Connection
{
    internal static Connection Local { get; set; }
}

sealed partial class DoorPlayer : PlayerController.IEvents
{
    private Scene Scene => Controller.Scene;
    private GameObject GameObject => Controller.GameObject;
    private Vector3 WorldPosition => default;
    private Actor EyeTransform { get; } = new();
    internal bool IsProxy { get; set; }
    internal object _cachedSeat { get; set; }
    internal bool IsSeated => _cachedSeat is not null;
    internal static DoorPlayer Local { get; set; }
    internal static DoorPlayer FindLocalPlayer() => Local;
    internal bool Active => true;
    internal DoorPlayer Network => this;
    internal Connection Owner { get; set; }
    internal bool IsValid() => true;
    internal PlayerController Controller { get; set; } = new();
    internal string Edge { get; set; }

    // PLAYER_INPUT
}

public sealed partial class GameManager
{
    private void ExerciseDoorInput(PropertyDoorInteraction adapter, Sandbox.Mapping.Door door)
    {
        var parts = adapter.GameObject.Components;
        var player = DoorPlayer.Local = new DoorPlayer { Owner = owner };
        var controller = player.Controller;
        controller.GameObject = new GameObject(Scene);
        controller.Hovered = adapter;
        var events = (PlayerController.IEvents)player;
        foreach (var nativeFirst in new[] { true, false })
        {
            parts.Remove(adapter);
            parts.Insert(nativeFirst ? 1 : 0,adapter);
            var first = adapter.GetComponent<Component.IPressable>();
            var input = new Component.IPressable.Event(controller,controller.EyeTransform.ForwardRay);
            var before = door.Toggles.Count;
            player.Edge = controller.UseButton;
            // Simulate the engine resolving the first pressable on the hovered object.
            if (first.CanPress(input)) first.Press(input);
            else events.FailPressing();
            Check(ReferenceEquals(first,nativeFirst ? door : adapter) && door.Toggles.Count == before + 1,
                "fresh local Use toggles once, native first " + nativeFirst);
            player.Edge = null;
            events.FailPressing();
            player.Edge = controller.UseButton;
            player.IsProxy = true;
            events.FailPressing();
            player.IsProxy = false;
            if (nativeFirst)
            {
                player._cachedSeat = new object();
                events.FailPressing();
                Check(player.IsSeated && door.Toggles.Count == before + 1,
                    "native-first fallback cannot toggle a door while the local player is seated");
                player._cachedSeat = null;
                Scene.Trace.OnHit = () => DoorPlayer.Local = new DoorPlayer();
                events.FailPressing();
                Check(DoorPlayer.Local != player && door.Toggles.Count == before + 1,"local replacement during fallback trace");
                DoorPlayer.Local = player;
                Scene.Trace.OnHit = () => player.Controller = new PlayerController { GameObject = controller.GameObject };
                events.FailPressing();
                Check(player.Controller != controller && door.Toggles.Count == before + 1,"controller replacement during fallback trace");
                player.Controller = controller;
                Scene.Trace.OnHit = () => player.Edge = null;
                events.FailPressing();
                Check(player.Edge == null && door.Toggles.Count == before + 1,"fallback lost Use edge during aim");
                player.Edge = controller.UseButton;
                Scene.Trace.OnHit = () => controller.Hovered = door;
                events.FailPressing();
                Check(controller.Hovered == door && door.Toggles.Count == before + 1,"fallback hover swap during aim");
                Scene.Trace.OnHit = null;
                controller.Hovered = adapter;
            }
            else events.FailPressing();
            Check(door.Toggles.Count == before + 1, "held, proxy and already handled Use never duplicate, native first " + nativeFirst);
        }
        DoorPlayer.Local = null;
        ExerciseDirectPress(adapter,door,controller);
    }
}

public sealed partial class GameManager
{
    private void ExerciseDirectPress(PropertyDoorInteraction host, Sandbox.Mapping.Door door, PlayerController controller)
    {
        var target = host.GameObject;
        var parts = target.Components;
        parts.Remove(host);
        var direct = new DarkRPNext.DoorClient.PropertyDoorInteraction { GameObject = target };
        parts.Insert(0,direct);
        var local = DoorPlayer.Local = new DoorPlayer { Controller = controller, Owner = owner };
        Connection.Local = owner;
        controller.Hovered = direct;
        local.Edge = controller.UseButton;
        var first = direct.GetComponent<IPressable>();
        var input = new IPressable.Event(controller);
        var before = door.Toggles.Count;
        bool Denied() => !first.CanPress(input) && !first.GetTooltip(input).HasValue && !first.Press(input);
        Check(first == direct && first.CanPress(input) && first.GetTooltip(input).HasValue && first.Press(input)
            && door.Toggles.Count == before,"client adapter first accepts exact aim through inert RPC");
        local.Edge = null;
        Check(first.CanPress(input) && first.GetTooltip(input).HasValue && !first.Press(input),
            "client adapter hover alone cannot repeat held Use");
        local.Edge = controller.UseButton;
        controller.Hovered = null;
        Check(!first.Press(input),"client adapter retired hover cannot press");
        controller.Hovered = direct;
        Scene.Trace.OnHit = () => local.Edge = null;
        Check(!first.Press(input) && local.Edge == null,"direct press loses Use edge during aim");
        local.Edge = controller.UseButton;
        Scene.Trace.OnHit = () => controller.Hovered = door;
        Check(!first.Press(input) && controller.Hovered == door,"direct press loses exact hover during aim");
        Scene.Trace.OnHit = null;
        controller.Hovered = direct;
        Check(first.Press(input) && door.Toggles.Count == before,"fresh direct press after hover restoration");
        Scene.Trace.HitPosition = new(111);
        Check(Denied(),"client adapter rejects hover beyond host reach");
        Scene.Trace.HitPosition = new(110);
        Scene.Trace.GameObject = controller.GameObject;
        Check(Denied(),"client adapter cannot redirect stale hover");
        Scene.Trace.GameObject = target;
        local.IsProxy = true;
        Check(Denied(),"client adapter proxy denied");
        local.IsProxy = false;
        Connection.Local = new Connection { Id = owner.Id };
        Check(Denied(),"client adapter stale owner denied");
        Connection.Local = owner;
        Scene.Trace.OnHit = () => local.Controller = new PlayerController { GameObject = controller.GameObject };
        Check(!first.Press(input) && local.Controller != controller,"client adapter controller replacement during trace denied");
        Scene.Trace.OnHit = null;
        Connection.Local = null;
        DoorPlayer.Local = null;
        parts.Remove(direct);
        parts.Insert(0,host);
    }
}

namespace DarkRPNext.DoorClient
{
    // CheckInspection recompiles the adapter in this namespace to exercise its client input path.
    // The host status partial stays in DarkRPNext; these input tests start with an unpublished title.
    public sealed partial class PropertyDoorInteraction
    {
        public string PropertyTitle { get; private set; } = "";
    }
}
