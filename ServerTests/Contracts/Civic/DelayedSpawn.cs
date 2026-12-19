// Appended to SpawnChecks.cs in the isolated lifecycle assembly.
sealed partial class Connection
{
    internal Guid Id = Guid.NewGuid();
    internal static Connection Find(Guid id) => All.FirstOrDefault(c => c.Id == id);
}
sealed partial class Scene
{
    internal bool IsDestroyed { get; set; }
    internal Global.ISpawnEvents Events = new();
    internal void RunEvent<T>(Action<T> callback) where T : class => callback(Events as T);
}
sealed class UndoProbe
{
    internal int Created, Added;
    internal UndoProbe Create() { Created++; return this; }
    internal string Name;
    internal Dictionary<string,string> NameTokens;
    internal void Add(List<GameObject> objects) => Added += objects.Count;
}
static partial class Global
{
    internal sealed class ISpawnEvents
    {
        internal class SpawnData
        {
            internal ISpawner Spawner;
            internal Transform Transform;
            internal Connection Player;
            internal bool Cancelled { get; set; }
        }
        internal sealed class PostSpawnData : SpawnData { internal List<GameObject> Objects; }
        internal List<PostSpawnData> Posts = [];
        internal void OnSpawn(SpawnData data) { }
        internal void OnPostSpawn(PostSpawnData data) => Posts.Add(data);
    }
}
interface ISpawner
{
    Player Prefab => null;
    string DisplayName => "fixture";
    Task<List<GameObject>> Spawn(Transform transform, Player player);
}
sealed class Deferred : ISpawner
{
    internal TaskCompletionSource<List<GameObject>> Result = new();
    public Task<List<GameObject>> Spawn(Transform transform, Player player) => Result.Task;
}
public sealed partial class DuplicatorSpawner : ISpawner
{
    internal IDisposable InspectSerializedObjects() => null;
    Task<List<GameObject>> ISpawner.Spawn(Transform transform, Player player) => throw new NotSupportedException();
}
sealed class BaseCombatWeapon { }
sealed class PlayerInventory { internal void Pickup(Player prefab, bool equip) => throw new NotSupportedException(); }

internal partial class SpawnChecks
{
    // LINK_ASYNC_SPAWN

    private static void DelayedSpawn()
    {
        foreach (var mode in new[] { "fresh ID", "recycled ID", "same owner respawn" })
        {
            var scene = Game.ActiveScene = new();
            var host = new SpawnChecks();
            GameObject.Hook = _ => { };
            Connection Join(Guid id)
            {
                var c = new Connection { Id = id };
                c.Data = new PlayerData { Owner = c };
                Connection.All.Add(c);
                return c;
            }
            Connection.All.Clear();
            var owner = Join(Guid.NewGuid());
            var previous = host.SpawnPlayer(owner,true);
            var delayed = new Deferred();
            var pending = SpawnAndUndo(delayed,default,previous,true);
            Assert.True(!pending.IsCompleted,"generic spawn did not suspend");
            var current = owner;
            if (mode != "same owner respawn")
            {
                Connection.All.Remove(owner);
                previous.GameObject.Destroy();
                current = Join(mode == "fresh ID" ? Guid.NewGuid() : owner.Id);
                Assert.True(host.Respawn(owner) == null,"departed respawn");
            }
            var player = host.Respawn(current);
            Assert.True(previous != null && previous.GameObject.IsDestroyed && player != null,"replacement fixture");
            delayed.Result.SetResult([new GameObject()]);
            Assert.True(!pending.GetAwaiter().GetResult() && previous.Undo.Created == 0 && player.Undo.Created == 0
                && scene.Events.Posts.Count == 0 && host.FindLivePlayer(current) == player,"stale undo or post " + mode);
            var fresh = new Deferred();
            var retry = SpawnAndUndo(fresh,default,player,true);
            var item = new GameObject();
            fresh.Result.SetResult([item]);
            Assert.True(retry.GetAwaiter().GetResult() && player.Undo.Created == 1 && player.Undo.Added == 1
                && scene.Events.Posts.Single().Player == current && scene.Events.Posts.Single().Objects.Single() == item,
                "fresh undo and post " + mode);
            Console.WriteLine("PASS simulated delayed generic spawn " + mode);
        }
    }
}
