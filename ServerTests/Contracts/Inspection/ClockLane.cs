using CityExamples;

public sealed partial class Scene : GameObject
{
    public Scene() : base(null) { }
}

static partial class Networking { internal static bool IsActive { get; set; } }
public sealed partial class Connection { internal bool CanRefreshObjects => IsHost; }

namespace Sandbox
{
    internal enum NetworkMode { Object, Never }
    internal enum GameObjectFlags { None, NotNetworked }
    public partial class GameObject
    {
        internal bool IsDescendant(GameObject child) => child.IsAncestor(this);
        internal NetworkMode NetworkMode { get; set; }
        internal GameObjectFlags Flags { get; set; }
        internal bool IsNetworkRoot { get; set; }
        internal GameObject Network => this;
        internal Action<Component> OnRefresh { get; set; }
        internal void Refresh(Component item) => OnRefresh(item);
        internal IEnumerable<T> GetComponents<T>(bool disabled) => Components.GetAll<T>();
        internal T AddComponent<T>(bool enabled) where T : Component,new()
        {
            var item = new T { GameObject = this, Enabled = enabled };
            Components.Add(item);
            Scene.Components.Add(item);
            return item;
        }
    }
    public partial class Component
    {
        internal bool Enabled { get => Active; set => Active = value; }
        internal Action OnDestroyed { get; set; }
        internal void Destroy()
        {
            Valid = false;
            Scene.Components.Remove(this);
            GameObject.Components.Remove(this);
            OnDestroyed?.Invoke();
        }
    }
}

public sealed partial class GameManager
{
    private void ExerciseClockLane(Connection host)
    {
        var map = new MapInstance { GameObject = new(Scene), MapName = "drn.old-town" };
        Scene.Components.Add(map);
        var targets = Enumerable.Range(0,4).Select(_ => new GameObject(Scene)
            { Parent = map.GameObject, IsNetworkRoot = true }).ToArray();
        var native = targets.Select(t => t.AddComponent<Sandbox.Mapping.Door>(true)).ToArray();
        var published = new List<Component>();
        var removed = new List<Component>();
        var interrupt = true;
        foreach (var target in targets)
            target.OnRefresh = item =>
            {
                if (!item.Valid) { removed.Add(item); return; }
                published.Add(item);
                if (interrupt && published.Count == 3) throw new System.IO.IOException("interrupted publication");
            };
        Networking.IsActive = true;
        Connection.Local = host;
        bool Attach(out IDisposable lease) => ClockLaneDoors.TryAttachInteractive(Scene,
            targets[0],targets[1],targets[2],targets[3],out lease);
        bool Clean() => targets.All(t => t.Components.Count == 1)
            && native.All(d => d.Valid && d.Active && !d.IsUsable && d.Toggles.Count == 0)
            && !Scene.GetAllComponents<PropertyDoorMarker>().Any() && !Scene.GetAllComponents<PropertyDoorInteraction>().Any();
        Check(!Attach(out var failed) && failed == null && published.Count == 3 && removed.SequenceEqual(published)
            && Clean(),"ClockLane interrupted third publication rolls back all owned parts");
        published.Clear();
        removed.Clear();
        interrupt = false;
        Check(Attach(out var registration) && published.Count == 8 && targets.All(t => t.Components.Count == 3),
            "ClockLane retry publishes four complete pairs");
        native[0].IsLocked = true;
        published[1].OnDestroyed = () => { registration.Dispose(); throw new InvalidOperationException("map teardown"); };
        registration.Dispose();
        registration.Dispose();
        Check(Clean() && removed.SequenceEqual(published),"ClockLane throwing reentrant disposal removes each owned part once");
        published.Clear();
        removed.Clear();
        bool Reinstall(out IDisposable lease) => ClockLaneDoors.TryReattachWithLocks(Scene,
            targets[0],targets[1],targets[2],targets[3],out lease);
        Check(native[0].IsLocked && !Attach(out failed) && failed == null && Clean() && published.Count == 0,
            "ClockLane default reinstall refuses preserved lock");
        native[0].IsProxy = true;
        Check(!Reinstall(out failed) && failed == null && Clean(),"ClockLane locked proxy cannot reinstall");
        native[0].IsProxy = false;
        native[0].State = Sandbox.Mapping.Door.DoorState.Open;
        Check(!Reinstall(out failed) && failed == null && Clean(),"ClockLane open locked door cannot reinstall");
        native[0].State = Sandbox.Mapping.Door.DoorState.Closed;
        Check(Reinstall(out var restored) && published.Count == 8 && native[0].IsLocked && native[0].LockWrites == 1,
            "ClockLane explicit recovery republishes without unlocking");
        restored.Dispose();
        Check(Clean() && removed.SequenceEqual(published) && native[0].IsLocked && native[0].LockWrites == 1,
            "ClockLane recovered disposal preserves native lock");
        foreach (var door in native) door.Destroy();
        Scene.Components.Remove(map);
        Networking.IsActive = false;
        Connection.Local = null;
    }
}
