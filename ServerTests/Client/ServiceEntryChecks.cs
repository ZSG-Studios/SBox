global using InputFocus = Sandbox.UI.InputFocus;
global using TextEntry = Sandbox.UI.TextEntry;
using Sandbox.UI;
using DarkRPNext.Client;

namespace Sandbox.UI
{
    public partial class Panel
    {
        public int ChildrenCount => Descendants.Length;
        protected virtual void OnParametersSet() { }
        internal void ApplyUtilityParameters() => OnParametersSet();
    }
}

// Minimal stand-in for upstream SpawnMenuHost: DarkRP Next code only reads whether it is open and its mode.
internal sealed class SpawnMenuHost
{
    internal Panel Panel { get; } = new();
    internal static bool IsOpen { get; set; }
    internal static object Mode { get; set; }
    internal static object GetActiveMode() => Mode;
}
internal static class Popup
{
    internal static Action DuringClose { get; set; }
    internal static void CloseAll() => DuringClose?.Invoke();
}
public static partial class Input
{
    internal static List<string> Released = [];
    internal static void ReleaseAction(string name) => Released.Add(name);
    internal static void Clear(string name) { if (ControllerAction == name) ControllerAction = null; }
    internal static string UseOrigin = "e";
    internal static Func<string,string> HintOrigin { get; set; }
    internal static string GetButtonOrigin(string name) => name == "Use" ? UseOrigin : HintOrigin?.Invoke(name);
}
public partial class Scene
{
    internal SpawnMenuHost SpawnHost { get; set; }
    internal bool IsLoading { get; set; }
    internal List<MapInstance> Maps = [];
}
internal sealed class MapInstance : Component
{
    internal bool Active = true, UseMapFromLaunch = true, IsLoaded = true;
    internal string MapName = "thieves.rpdowntown3t";
}
internal sealed class PlayerCarry { internal bool IsCarrying { get; set; } }
public sealed partial class Player
{
    internal bool IsSeated { get; set; }
    internal bool IsDriving { get; set; }
    internal PlayerCarry Carry = new();
    internal T GetComponent<T>() where T : class => Carry as T;
}
internal sealed partial class ObserverView { internal Action DuringRay; }
public readonly partial record struct Vector3
{
    public float Dot(Vector3 b) => Dot(this,b);
    public float LengthSquared => Dot(this,this);
}
internal static class ServiceUnits { internal static float InchToMeter(this float units) => units * .0254f; }

// Retired (D-29, Client UI): DowntownServices.CheckServices (the Shop wayfinding point: approach directions in en and fr, the
// passive Use glyph and its key label, Use in reach opening the Shop page, and every blocked case). The Shop is store clerk NPCs
// (Stores a38529c5); Docs/QA/CityHelpRetirement.md. The doubles above stay for the other Client checks.
