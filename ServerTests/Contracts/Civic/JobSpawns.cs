// The fixture models height on the same one-dimensional trace used by the delivery suite.
public readonly partial record struct Vector3
{
    internal static Vector3 Up => new(1);
    internal bool IsFinite => float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z);
    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
}
public readonly record struct Rotation(float Angle)
{
    internal bool IsFinite => float.IsFinite(Angle);
    internal float Yaw() => Angle;
    internal static Rotation FromYaw(float angle) => new(angle);
}
public readonly record struct Transform(Vector3 Position, Rotation Rotation, float Scale)
{
    internal bool IsValid => Scale > 0;
}
public sealed partial class Scene : GameObject
{
    public Scene() : base(null) { }
}
namespace Sandbox
{
    public partial class GameObject
    {
        internal Transform WorldTransform;
        internal Action DuringScan;
        private System.Threading.CancellationTokenSource enabled = new();
        public System.Threading.CancellationToken EnabledToken => enabled.Token;
        internal void DisableAndRestore()
        {
            enabled.Cancel();
            enabled.Dispose();
            enabled = new();
        }
        internal bool IsDescendant(GameObject obj) => obj.IsAncestor(this);
        internal IEnumerable<T> GetComponentsInChildren<T>() where T : Component
        {
            DuringScan?.Invoke();
            return Scene.GetAllComponents<T>().Where(item => item.GameObject == this || item.GameObject.IsAncestor(this));
        }
    }
}
sealed partial class Ground
{
    internal bool BlockHull;
    internal Ground WithoutTags(string tag) => tag == "trigger" ? this : throw new Exception("unexpected trace tag");
    internal Vector3 EndPosition => End + Vector3.Up * 32;
    internal Ground LastHull;
    internal int HullChecks;
    internal Ground Box(object hull, Vector3 from, Vector3 to)
    {
        HullChecks++;
        return LastHull = new Ground { Hit = BlockHull };
    }
}
static class SpawnPlacement
{
    internal static readonly HashSet<Vector3> Occupied = [];
    internal static Action DuringClearance;
    internal static bool IsPositionClear(Vector3 feet, object hull)
    {
        var callback = DuringClearance;
        DuringClearance = null;
        callback?.Invoke();
        return !Occupied.Contains(feet);
    }
}

public sealed partial class GameManager
{
    public static Func<bool,Func<int>,int> Place { get; set; }
    private Vector3? _lastSpawnPosition;
    private static readonly object PlayerHull = new();

    private void ExerciseJobSpawns(Connection host, Connection employee, string job)
    {
        var root = new GameObject(Scene);
        var map = new MapInstance { GameObject = root, MapName = "qa.harbor" };
        Scene.Components.Add(map);
        JobSpawnMarker Add(string role, string point, float x)
        {
            var go = new GameObject(Scene) { Parent = root, WorldTransform = new(new(x),new(45),1) };
            var marker = new JobSpawnMarker { GameObject = go, JobId = role, PointId = point };
            Scene.Components.Add(marker);
            return marker;
        }
        var b = Add(job,"qa.b",200);
        var a = Add(job,"qa.a",100);
        var citizen = Add("drn.citizen","qa.c",300);
        bool Missing() => !TryJobSpawnLocation(employee, out var result) && result == default;
        bool At(float x) => TryJobSpawnLocation(employee,out var location) && location == new Transform(new(x),new(45),1);
        var detached = JobSpawnCandidates(employee);
        Check(detached.Select(p => p.PointId).SequenceEqual(["qa.a","qa.b"]) && At(101)
            && JobSpawnCandidates(owner).Single().PointId == "qa.c", "job points scoped and ordered without player entity");
        _lastSpawnPosition = new(101);
        Check(At(201), "avoid previous job point");
        _lastSpawnPosition = null;
        SpawnPlacement.Occupied.Add(new(101));
        Check(At(201), "occupied job point skipped");
        SpawnPlacement.Occupied.Add(new(201));
        Check(Missing(), "all occupied job points defer to native placement");
        SpawnPlacement.Occupied.Clear();
        Scene.Trace.BlockHull = true;
        Check(Missing(), "obstructed job hull rejected");
        Scene.Trace.BlockHull = false;
        Scene.Trace.Hit = false;
        Check(Missing(), "job point needs ground");
        Scene.Trace.Hit = true;
        Scene.Trace.z = 0.69f;
        Check(Missing(), "steep floor rejected");
        Scene.Trace.z = 0.7f;
        Check(At(101), "inclusive slope threshold");
        Scene.Trace.z = 1;
        citizen.PointId = a.PointId;
        Check(Missing(), "duplicate IDs across jobs reject map");
        citizen.PointId = "qa.c";
        b.GameObject.WorldTransform = new(new(float.NaN),new(0),1);
        Check(Missing() && detached[1].Position == new Vector3(200), "nonfinite point rejected, prior snapshot detached");
        b.Active = false;
        Check(At(101), "inactive point ignored");
        map.IsLoaded = false;
        Check(Missing(), "unloaded spawn map ignored");
        map.IsLoaded = true;
        var other = new MapInstance { GameObject = new GameObject(Scene) };
        Scene.Components.Add(other);
        Check(Missing(), "ambiguous spawn map ignored");
        other.UseMapFromLaunch = false;
        root.DuringScan = () => map.MapName = "qa.replaced";
        Check(Missing(), "map generation changes during discovery");
        var original = sessions[employee.Id];
        root.DuringScan = () => sessions[employee.Id] = new Session { Owner = employee, CustomJob = job };
        Check(Missing(), "session replacement invalidates pending points");
        sessions[employee.Id] = original;
        root.DuringScan = null;
        const string settings = "darkrp/settings.json";
        var saved = FileSystem.Data[settings];
        foreach (var module in new[] { "Jobs", "Characters", "JobSpawns" })
        {
            FileSystem.Data[settings] = "{\"Modules\":{\"" + module + "\":false}}";
            RpConfig.ReloadCommand(host);
            Check(Missing(), module + " pause preserves native spawn path");
        }
        FileSystem.Data[settings] = saved;
        RpConfig.ReloadCommand(host);
        Check(At(101), "restored switches permit current approved role");

        void Invalidate(Action change, string label)
        {
            var invoked = false;
            SpawnPlacement.DuringClearance = () => { invoked = true; change(); };
            try { Check(Missing() && invoked, "final clearance rejects " + label + " with default pose"); }
            finally { SpawnPlacement.DuringClearance = null; }
        }
        var pose = a.GameObject.WorldTransform;
        Invalidate(() => a.GameObject.WorldTransform = new(new(150),new(45),1), "moved job marker");
        a.GameObject.WorldTransform = pose;
        Invalidate(() => sessions[employee.Id] = new Session {
            Owner = employee, CustomJob = job, CustomApproval = original.CustomApproval
        }, "same-owner replacement with identical active job");
        sessions[employee.Id] = original;
        Invalidate(() =>
        {
            FileSystem.Data[settings] = """{"Modules":{"JobSpawns":false}}""";
            RpConfig.ReloadCommand(host);
        }, "disabled JobSpawns");
        FileSystem.Data[settings] = saved;
        RpConfig.ReloadCommand(host);
        var approval = FileSystem.Data[JobApprovals.Path];
        foreach (var force in new[] { false, true })
        {
            var final = force ? 1 : 2;
            void ExpectFallback(Action change, string label)
            {
                var attempts = 0;
                int Select()
                {
                    if (++attempts != final)
                        return TryJobSpawnLocation(employee,out var result) ? (int)result.Position.X : 0;
                    Invalidate(change,label);
                    return 0;
                }
                Check(Place(force,Select) == 900 && attempts == final, $"public fallback after {label}, force={force}");
            }
            void Stable(string label)
            {
                var attempts = 0;
                int Select()
                {
                    attempts++;
                    return TryJobSpawnLocation(employee,out var result) ? (int)result.Position.X : 0;
                }
                SpawnPlacement.DuringClearance = () => { };
                Check(Place(force,Select) == 101 && attempts == final && SpawnPlacement.DuringClearance == null,
                    $"stable clearance retries after {label}, force={force}");
            }
            var slot = Scene.Components.IndexOf(map);
            var replacement = new MapInstance { GameObject = root, MapName = map.MapName };
            ExpectFallback(() => Scene.Components[slot] = replacement, "same-pose map instance replacement");
            Scene.Components[slot] = map;
            Stable("map restoration");

            var newRoot = new GameObject(Scene) { WorldTransform = root.WorldTransform };
            void Attach(GameObject parent)
            {
                map.GameObject = parent;
                a.GameObject.Parent = b.GameObject.Parent = citizen.GameObject.Parent = parent;
            }
            ExpectFallback(() => Attach(newRoot), "same-instance map root replacement");
            Attach(root);
            Stable("root restoration");

            ExpectFallback(() =>
            {
                FileSystem.Data[JobApprovals.Path] = "{}";
                JobCatalogStartup.RefreshCommand(host);
            }, "withdrawn job approval");
            RealTime.NowDouble += 60;
            ReconcileJobs();
            FileSystem.Data[JobApprovals.Path] = approval;
            JobCatalogStartup.RefreshCommand(host);
            Time.NowDouble += 4;
            Apply(employee,job,"Joined Night Clerk. Use rp citizen to leave.");
            Stable("fresh job admission");
        }
    }
}
