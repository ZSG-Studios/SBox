#if !ENGINE
using DarkRPNext;

internal enum NetFlags { HostOnly }
internal static partial class Rpc
{
    internal sealed class BroadcastAttribute : Attribute
    {
        public BroadcastAttribute(NetFlags flags = default) { }
    }
    internal static IDisposable FilterInclude(Connection target) => null;
}
namespace Sandbox
{
    internal static class Json
    {
        internal static string Serialize(object value) => System.Text.Json.JsonSerializer.Serialize(value);
        internal static T Deserialize<T>(string text) => System.Text.Json.JsonSerializer.Deserialize<T>(text);
    }
}
namespace Sandbox.UI
{
    public static partial class Notices { internal static void AddNotice(string icon,string color,string text,int duration) { } }
}
internal static class Sound { internal static void Play(string path) { } }
internal static class LocalizedText { internal static string Resolve(string title,Dictionary<string,string> tokens) => title; }
public static partial class Game
{
    public static class Language
    {
        internal static string GetPhrase(string key, Dictionary<string,string> tokens = null) => key;
    }
}
public partial class Scene
{
    internal Global.IUndoEvents LateUndo;
    internal void RunEvent<T>(Action<T> action)
    {
        if (PropProtection.Get(this) is T protection) action(protection);
        if (LateUndo is T listener) action(listener);
    }
}

internal sealed class UndoChecks : Global.IUndoEvents
{
    private int calls, completed;
    private Action<UndoEvent> change;
    public void OnUndo(UndoEvent e)
    {
        if (e.Cancelled) throw new Exception("fixture should pass initial protection check");
        calls++;
        change(e);
    }
    public void OnUndone(UndoEvent e) => completed++;

    internal static void Run(Connection owner, Connection peer, GameObject body, GameObject anchor,
        string name, Action<bool,string> check)
    {
        var scene = body.Scene;
        var listener = new UndoChecks();
        scene.LateUndo = listener;
        var stack = new UndoSystem(scene).For(owner.SteamId);
        var entry = stack.Create();
        entry.Add(body);
        var foreign = new GameObject(scene,false);
        foreign.SetParent(scene);
        PropProtection.Get(scene).TrackSpawn(foreign,peer);
        void Deny(string reason, Action<UndoEvent> mutation, bool latest)
        {
            var previous = listener.calls;
            listener.change = mutation;
            if (latest) stack.Undo();
            else stack.Undo(entry.Id);
            check(listener.calls == previous + 1 && listener.completed == 0 && stack.Contains(entry)
                && !body.IsDestroyed && !anchor.IsDestroyed && !foreign.IsDestroyed,name + " undo retained after " + reason);
        }
        // The late-listener rechecks (a later listener adding a foreign child or sibling, replacing the scene, the owner
        // leaving) tested a patch in Sandbox's UndoSystem that the Sandbox restore removed; retired.
        Deny("listener cancellation",e => e.Cancelled = true,true);
        listener.change = _ => { };
        stack.Undo(entry.Id);
        check(listener.calls == 2 && listener.completed == 1 && !stack.Contains(entry) && body.IsDestroyed
            && !foreign.IsDestroyed,name + " detached retry consumes one undo");
        scene.LateUndo = null;
        foreign.Destroy();
    }
}
#endif
