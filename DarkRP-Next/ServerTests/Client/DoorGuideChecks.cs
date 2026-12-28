using Sandbox.UI;

internal sealed class PlayerController { public bool Active { get; set; } = true; }
public sealed partial class Player
{
    internal bool Active { get; set; } = true;
    internal PlayerController Controller { get; set; } = new();
    internal Vector3 Facing { get; set; } = new(1,0,0);
    internal Vector3 FacingRight { get; set; } = new(0,-1,0);
    internal readonly record struct EyeRotation(Vector3 Right);
    internal (Vector3 Position,Vector3 Forward,EyeRotation Rotation) EyeTransform =>
        (WorldPosition,Facing,new(FacingRight));
}
internal sealed partial class ObserverView
{
    internal bool Hit { get; set; } = true;
    internal bool StartedSolid { get; set; }
    internal GameObject GameObject { get; set; }
    internal Vector3 HitPosition { get; set; }
    internal ObserverView Ray(Vector3 from, Vector3 to) => this;
    internal ObserverView IgnoreGameObjectHierarchy(GameObject actor) => this;
}
public partial class GameObject
{
    internal GameObject Components => this;
    internal DarkRPNext.PropertyDoorInteraction Interaction { get; set; }
    internal T Get<T>() where T:class => Interaction as T;
}
namespace Sandbox.Mapping
{
    internal sealed class Door
    {
        internal enum DoorState { Closed, Open }
        internal DoorState State { get; set; }
    }
}
namespace DarkRPNext
{
    internal sealed class PropertyDoorMarker { public string DoorKey { get; set; } = "loft_stair"; }
    // Inspection links both real adapter branches. Here capture only guide dispatch.
    internal sealed class PropertyDoorInteraction : Component
    {
        internal bool Active { get; set; } = true;
        internal PropertyDoorMarker Marker { get; } = new();
        internal Sandbox.Mapping.Door Door { get; } = new();
        internal List<bool> Requests { get; } = [];
        internal bool TryResolveHostLockDoor(out Sandbox.Mapping.Door door, out PropertyDoorMarker marker)
        {
            door = Door;
            marker = Marker;
            return true;
        }
        internal void RequestLockState(bool locked) => Requests.Add(locked);
    }
}

namespace DarkRPNext.Client
{
    public partial class DrnMenuShell
    {
        internal static void CheckDoorGuide(Action<bool,string> check)
        {
            var scene = Game.ActiveScene = new();
            GameManager.Current = new();
            Connection.Local = new(912);
            Connection.All = [Connection.Local];
            Player.Local = new() { Owner = Connection.Local };
            var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"DrnMenuShell.razor"));
            foreach (var language in new[] { "en","fr" })
            {
                var phrases = LocaleChecks.Read(language);
                Game.Language = new(phrases) { SelectedCode = language };
                foreach (var key in new[] { "lock","unlock","lockAim","lockHelp","lockSent","refreshDoor","doorSelected" })
                    check(GuideTitle("property." + key,"missing") == phrases["drn.cityguide.property." + key],
                        "localized lock control " + language + "/" + key);
                // Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the old Property topic lock
                // and unlock buttons (AimedLockTarget, RequestDoorLock, RefreshDoorTarget, lockView). Doors lock through Use and the Property page.
            }
            Player.Local = null;
        }
    }
}
