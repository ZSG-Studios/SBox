internal static class ObserverChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var local = Connection.Local = new(101);
        var remote = new Connection(102);
        var manager = GameManager.Current = new();
        var proxy = new PlayerObserver { IsProxy = true };
        proxy.Network.Owner = remote;
        proxy.EnableObserver();
        Time.Now = 3.5f;
        var owner = new PlayerObserver();
        owner.Network.Owner = local;
        owner.EnableObserver();

        void Frame(float now, string action, int expected, string label)
        {
            Time.Now = now;
            Input.ControllerAction = action;
            proxy.UpdateObserver();
            owner.UpdateObserver();
            check(manager.Respawns == expected, label);
        }
        Frame(4.125f, null, 0, "older proxy timeout cannot respawn younger local");
        Frame(4.375f, "attack1", 0, "input before local delay ignored on both observers");
        Frame(4.5f, "jump", 1, "exact local delay sends once");
        Frame(5, "attack1", 1, "veto leaves observer waiting");
        Frame(5.5f, "attack1", 2, "fresh input retries after delay");
        Frame(9.5f, null, 2, "four seconds is not past timeout");
        Frame(9.625f, null, 3, "local idle timeout sends once");
        owner.IsProxy = true;
        Frame(14, "jump", 3, "proxy with matching owner ignored");
        owner.IsProxy = false;
        Frame(14, null, 4, "current owner can retry");
        Connection.Local = null;
        GameManager.Current = null;
        Time.Now = 0;
    }

    internal static float Clamp(this float value, float min, float max) => Math.Clamp(value,min,max);
    internal static float LerpTo(this float value, float end, float step) => throw new NotSupportedException();
}

public sealed partial class GameManager
{
    internal int Respawns;
    internal void RequestRespawn() => Respawns++;
}
public partial class Component
{
    internal bool IsProxy;
    internal ObserverNetwork Network { get; } = new();
    internal void EnableObserver() => OnEnabled();
    internal void UpdateObserver() => OnUpdate();
    protected virtual void OnEnabled() { }
    protected virtual void OnUpdate() { }
    protected virtual void OnPreRender() { }
    internal ObserverView Components => throw new NotSupportedException();
}
internal sealed class ObserverNetwork { public Connection Owner { get; set; } }
internal static class Time { internal static float Now; internal static float Delta => throw new NotSupportedException(); }
internal readonly record struct TimeSince(float Start)
{
    public static implicit operator TimeSince(float seconds) => new(Time.Now - seconds);
    public static implicit operator float(TimeSince elapsed) => Time.Now - elapsed.Start;
}

// Compile the untouched camera code. No render or physics pass runs in this fixture.
internal sealed class DeathCameraTarget : Component { public Connection Connection { get; set; } public float Created { get; set; } }
public partial class Scene
{
    internal ObserverView Camera { get; } = new();
    internal ObserverView Trace { get; } = new();
}
public static partial class Input { internal static Angles AnalogLook => throw new NotSupportedException(); }
internal struct Angles
{
    public float pitch, roll;
    public Vector3 Forward => throw new NotSupportedException();
    public static Angles operator +(Angles a, Angles b) => throw new NotSupportedException();
}
public readonly partial record struct Vector3
{
    public static Vector3 Up => new(0,0,1);
    public static Vector3 operator *(Vector3 v, float n) => new(v.X*n,v.Y*n,v.Z*n);
    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
}
internal sealed class SkinnedModelRenderer
{
    public bool TryGetBoneTransform(string name, out ObserverView view) => throw new NotSupportedException();
}
internal sealed partial class ObserverView
{
    public Angles WorldRotation { get; set; }
    public Vector3 WorldPosition, Position;
    public Vector3 EndPosition => throw new NotSupportedException();
    public bool TryGet(out SkinnedModelRenderer renderer) => throw new NotSupportedException();
    public ObserverView FromTo(Vector3 a, Vector3 b) => throw new NotSupportedException();
    public ObserverView Radius(float radius) => throw new NotSupportedException();
    public ObserverView WithoutTags(params string[] tags) => this;
    public ObserverView Run() { var action = DuringRay; DuringRay = null; action?.Invoke(); return this; }
}
