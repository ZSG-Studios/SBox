using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SpawnFixture;

static class Assert
{
    internal static void True(bool condition, string message) { if (!condition) throw new Exception(message); }
    internal static void NotNull(object value, string message) => True(value != null,message);
}
// As in the engine, a destroyed object is not valid (upstream SpawnAndUndo guards a departed player with player.IsValid()).
static class Validity { internal static bool IsValid(this object value) => value switch { null => false, GameObject go => !go.IsDestroyed, Player p => p.GameObject is { IsDestroyed: false }, _ => true }; }
static class Networking { internal static bool IsHost => true; }
static class Game { internal static Scene ActiveScene = new(); }
sealed partial class Connection
{
    internal static List<Connection> All = [];
    internal (long Value, string Name) SteamId => (123,"QA");
    internal string DisplayName => SteamId.Name;
    internal PlayerData Data;
}
sealed partial class Scene
{
    internal SpawnChecks Manager;
    internal List<object> Items = [];
    internal IEnumerable<T> GetAll<T>() => Items.OfType<T>();
    internal IEnumerable<T> GetAllComponents<T>() => GetAll<T>();
}
record struct Transform(int Position) { internal Transform WithScale(int scale) => this; }
sealed class CloneConfig { internal string Name; internal bool StartEnabled; internal Transform Transform; }
class Actor
{
    internal Connection Owner;
    internal Actor Network => this;
    internal GameObject GameObject = new();
}
sealed class PlayerObserver : Actor { }
sealed class PlayerData : Actor
{
    internal Scene Scene => Game.ActiveScene;
    internal static PlayerData For(Connection owner) => owner.Data;
}
sealed class Player : Actor
{
    internal PlayerData PlayerData;
    internal Scene Scene = Game.ActiveScene;
    internal UndoProbe Undo = new();
    internal static Player FindForConnection(Connection owner) => Game.ActiveScene.GetAll<Player>()
        .FirstOrDefault(p => p.Owner == owner && !p.GameObject.IsDestroyed);
    internal T GetComponent<T>(bool disabled = false) => throw new NotSupportedException();
}
sealed class GameObject
{
    internal static Action<string> Hook;
    internal Transform CreatedAt;
    internal bool IsDestroyed;
    internal GameObject Components => this;
    internal T Get<T>(bool disabled) where T : class => player as T;
    private Player player;
    internal static GameObject Clone(string path, CloneConfig config)
    {
        var candidate = new Player();
        candidate.GameObject.player = candidate;
        candidate.GameObject.CreatedAt = config.Transform;
        Game.ActiveScene.Items.Add(candidate);
        Hook("clone");
        return candidate.GameObject;
    }
    internal bool NetworkSpawn(Connection owner)
    {
        Hook("before network owner");
        player.Owner = owner;
        Hook("after network owner");
        return true;
    }
    internal void Destroy() { IsDestroyed = true; Hook("destroy"); }
}
sealed class PlayerRespawnEvent
{
    internal PlayerData PlayerData;
    internal Transform SpawnLocation;
    internal bool Cancelled { get; set; }
}
static partial class Global
{
    internal sealed class IPlayerEvents
    {
        internal static void Post(Action<IPlayerEvents> action) => action(new());
        internal void OnPlayerRespawning(PlayerRespawnEvent e)
        {
            GameObject.Hook("ordinary");
            Game.ActiveScene.Manager.ApplyJobPlacement(e);
        }
        internal void OnPlayerSpawned(Player player) => GameObject.Hook("global");
    }
}
static class Local
{
    internal sealed class IPlayerEvents
    {
        internal static void PostToGameObject(GameObject go, Action<IPlayerEvents> action) => action(new());
        internal void OnSpawned() => GameObject.Hook("local");
    }
}

internal partial class SpawnChecks
{
    private readonly Scene Scene = Game.ActiveScene;
    private static SpawnChecks Current => Game.ActiveScene?.Manager;
    private SpawnChecks() => Scene.Manager = this;
    private Func<int> placement;
    private Transform FindSpawnLocation() => new(900);

    // Model the job branch of the Roleplay respawn listener. The delegate runs
    // the real job selection in the Civic assembly.
    internal void ApplyJobPlacement(PlayerRespawnEvent e)
    {
        if (e.Cancelled || placement == null) return;
        var preferred = new Transform(placement());
        if (preferred != default) e.SpawnLocation = preferred;
    }

    internal static int RunPlacement(bool force, Func<int> select)
    {
        var scene = Game.ActiveScene = new();
        var host = new SpawnChecks { placement = select };
        var owner = new Connection();
        owner.Data = new PlayerData { Owner = owner };
        Connection.All = [owner];
        var ordinary = 0;
        GameObject.Hook = point => { if (point == "ordinary") ordinary++; };
        var player = host.SpawnPlayer(owner,force);
        Assert.True(player != null && scene.GetAll<Player>().Count() == 1 && ordinary == (force ? 0 : 1),
            "one clone and correct listener count");
        return player.GameObject.CreatedAt.Position;
    }

    internal static void ReplaceCourier(Guid id, Action retire, Action spawned)
    {
        var scene = Game.ActiveScene = new();
        var host = new SpawnChecks();
        var owner = new Connection { Id = id };
        owner.Data = new PlayerData { Owner = owner };
        Connection.All = [owner];
        GameObject.Hook = _ => { };
        var first = host.SpawnPlayer(owner,true);
        Assert.NotNull(first,"courier before forced replacement");
        var localSpawns = 0;
        GameObject.Hook = point =>
        {
            if (point == "destroy") retire();
            if (point != "local") return;
            // Upstream has no reentry guard. Observe this replacement without starting another from its callback.
            Assert.True(++localSpawns == 1,"one local courier spawn callback");
            spawned();
        };
        try
        {
            var next = host.Respawn(owner);
            Assert.True(localSpawns == 1 && first.GameObject.IsDestroyed && next != null && host.FindLivePlayer(owner) == next
                && scene.GetAll<Player>().Count(p => !p.GameObject.IsDestroyed) == 1,"one replacement courier");
        }
        finally { GameObject.Hook = _ => { }; }
    }

    // PRODUCTION_SPAWN

    internal static void Run()
    {
        var scene = Game.ActiveScene = new();
        var host = new SpawnChecks();
        var owner = new Connection();
        owner.Data = new PlayerData { Owner = owner };
        Connection.All = [owner];
        int Live() => scene.GetAll<Player>().Count(p => !p.GameObject.IsDestroyed);
        // Retired (QA v2, R-52 port): the reentry, failed-callback cleanup and callback-order checks pinned the Codex-era
        // Sandbox guards, gone since Sandbox became pristine upstream (54b4c49f). Upstream SpawnPlayer has no reentry guard,
        // so a spawn listener that calls Respawn or SpawnPlayer recurses; Sandbox Core owns that code. Log: Docs/QA/CityHelpRetirement.md.
        GameObject.Hook = _ => { };
        Assert.True(host.SpawnPlayer(owner.Data,true) != null && Live() == 1,"forced spawn");
        Assert.True(host.SpawnPlayer(owner,true) == null && Live() == 1,"a live player blocks a second spawn");
        Assert.True(host.Respawn(owner) != null && Live() == 1,"respawn replaces the live player once");
        // Retired with them: "manager replaced during destruction" (a Codex Current-manager guard upstream lacks).
        Console.WriteLine("PASS upstream spawn and respawn keep one live player");
        DelayedSpawn();
    }
}
public static class Runner
{
    public static void Check() => SpawnChecks.Run();
    public static void ReplaceCourier(Guid id, Action retire, Action spawned) => SpawnChecks.ReplaceCourier(id,retire,spawned);
    public static int Place(bool force, Func<int> select) => SpawnChecks.RunPlacement(force,select);
}
