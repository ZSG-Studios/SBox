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
        internal int Starts;
        internal void OnSpawn(SpawnData data) { if (SpawnRule.Spawn(data.Player, data.Spawner) is not null || TurretRule.Refuses(data.Player, data.Spawner)) data.Cancelled = true; else Starts++; }
        internal void OnPostSpawn(PostSpawnData data) => Posts.Add(data);
    }
}
// What the rule asks besides the spawn policy. Nobody here holds Blueprint.
enum DrnBuildRefusal { ToolNotApproved, ModelPolicy, TooLarge, ProhibitedPart }
static class DrnTurretAccess
{
    internal static bool Open;
    internal static int Asked;
    internal static bool MayPlace(Connection player) { Asked++; return Open; }
}
static class TurretRule
{
    // LINK_TURRET_RULE
}
static class PrefabParts { internal static T GetComponent<T>(this Player prefab, bool includeDisabled) where T : class => null; }
static class SpawnRule
{
    private static bool HoldsBlueprint(Connection player) => false;
    // LINK_SPAWN_RULE
}
interface ISpawner
{
    string Data => null;
    Player Prefab => null;
    string DisplayName => "fixture";
    Task<List<GameObject>> Spawn(Transform transform, Player player);
}
sealed class PropSpawner : ISpawner
{
    public string Data { get; init; } = Sandbox.ResourceLibrary.Beam;
    public bool IsReady { get; init; } = true;
    internal readonly record struct Box(Sandbox.Vector3 Size);
    internal Box Bounds { get; init; } = new(new(120, 4, 4)); // Listed steel exceeds the decor limit.
    internal TaskCompletionSource<List<GameObject>> Result = new();
    public Task<List<GameObject>> Spawn(Transform transform, Player player) => Result.Task;
}
abstract class BuilderSpawner : ISpawner
{
    public abstract Task<List<GameObject>> Spawn(Transform transform, Player player);
}
sealed class EntitySpawner : ISpawner
{
    public string Data { get; init; } = "entities/sents/chairs/car-seat.sent";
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
            var denied = SpawnAndUndo(new EntitySpawner { Data = "entities/sents/unlisted.sent" },default,previous,true);
            Assert.True(denied.IsCompleted && !denied.GetAwaiter().GetResult() && previous.Undo.Created == 0
                && scene.Events.Posts.Count == 0,"unlisted entity must stop before delayed spawn");
            var chair = SpawnAndUndo(new EntitySpawner(),default,previous,true);
            Assert.True(chair.IsCompleted && !chair.GetAwaiter().GetResult() && previous.Undo.Created == 0
                && scene.Events.Posts.Count == 0,"formerly listed chair must stop before delayed spawn");
            Assert.True(DrnTurretAccess.Asked == 0,"only a turret may ask who may place turrets");
            var barred = SpawnAndUndo(new EntitySpawner { Data = "/Turret\\Kestrel.sent" },default,previous,true);
            Assert.True(barred.IsCompleted && !barred.GetAwaiter().GetResult() && previous.Undo.Created == 0
                && scene.Events.Starts == 0 && DrnTurretAccess.Asked == 1,"a turret without the right must stop, asked and told once");
            DrnTurretAccess.Open = true;
            var turret = SpawnAndUndo(new EntitySpawner { Data = "turret/kestrel.sent" },default,previous,true);
            Assert.True(!turret.IsCompleted && DrnTurretAccess.Asked == 2,"a turret with the right must reach the spawner");
            DrnTurretAccess.Open = false;
            DrnTurretAccess.Asked = scene.Events.Starts = 0;
            var loading = SpawnAndUndo(new PropSpawner { IsReady = false },default,previous,true);
            Assert.True(loading.IsCompleted && !loading.GetAwaiter().GetResult() && previous.Undo.Created == 0
                && scene.Events.Posts.Count == 0,"unready steel must stop before delayed spawn");
            PropSpawner Decor(float x, float y, float z) => new()
            {
                Data = Sandbox.ResourceLibrary.Decor, Bounds = new(new(x, y, z))
            };
            foreach (var invalid in new[] { Decor(513,1,1), Decor(1,513,1), Decor(1,1,513),
                Decor(0,1,1), Decor(1,-1,1), Decor(1,1,0) })
            {
                var refused = SpawnAndUndo(invalid,default,previous,true);
                Assert.True(refused.IsCompleted && !refused.GetAwaiter().GetResult() && previous.Undo.Created == 0
                    && scene.Events.Posts.Count == 0,"invalid decor bounds must stop before delayed spawn");
            }
            var limit = Decor(512,512,512);
            var accepted = SpawnAndUndo(limit,default,previous,true);
            Assert.True(!accepted.IsCompleted && scene.Events.Starts == 1,"decor at the limit must reach the spawner");
            var delayed = new PropSpawner();
            var pending = SpawnAndUndo(delayed,default,previous,true);
            Assert.True(!pending.IsCompleted && scene.Events.Starts == 2,"generic spawn did not suspend");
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
            limit.Result.SetResult([new GameObject()]);
            Assert.True(!accepted.GetAwaiter().GetResult() && scene.Events.Posts.Count == 0
                && previous.Undo.Created == 0 && player.Undo.Created == 0,"stale decor spawn " + mode);
            delayed.Result.SetResult([new GameObject()]);
            Assert.True(!pending.GetAwaiter().GetResult() && previous.Undo.Created == 0 && player.Undo.Created == 0
                && scene.Events.Starts == 2 && scene.Events.Posts.Count == 0 && host.FindLivePlayer(current) == player,"stale undo or post " + mode);
            var fresh = new PropSpawner();
            var retry = SpawnAndUndo(fresh,default,player,true);
            var item = new GameObject();
            fresh.Result.SetResult([item]);
            Assert.True(retry.GetAwaiter().GetResult() && player.Undo.Created == 1 && player.Undo.Added == 1
                && scene.Events.Starts == 3 && scene.Events.Posts.Single().Player == current && scene.Events.Posts.Single().Objects.Single() == item,
                "fresh undo and post " + mode);
            Console.WriteLine("PASS simulated delayed generic spawn " + mode);
        }
    }
}
