sealed class SpawnPoint : Component
{
    internal static IEnumerable<SpawnPoint> GetAllByPriority(Scene scene) => scene.GetAllComponents<SpawnPoint>();
}

public sealed partial class GameManager
{
    private void ExerciseCustodyPreflight(Connection source, Connection target)
    {
        const string path = CustodyConfig.Path;
        const string policy = """{"DurationSeconds":45}""";
        FileSystem.Data[path] = policy;
        var map = new GameObject(Scene);
        Scene.Components.Add(new MapInstance { GameObject = map, MapName = "qa.port" });
        CustodyPointMarker Place(string id, CustodyPointPurpose purpose, int height)
        {
            var point = new GameObject(Scene) { Parent = map, WorldTransform = new(new(height),new(15),1) };
            var marker = new CustodyPointMarker { GameObject = point, PointId = id, Purpose = purpose };
            Scene.Components.Add(marker);
            return marker;
        }
        var writes = LocalStore.Writes.Count;
        var before = (replies.Count, notices.Count, profiles.Get(source.Id), profiles.Get(target.Id));
        bool Denied() => !TryPrepareCustody(source,target,out var location,out var seconds)
            && location == default && seconds == 0;
        bool Valid() => TryPrepareCustody(source,target,out var location,out var seconds)
            && location == new Transform(new(51),new(15),1) && seconds == 45;
        Check(Denied(), "empty map cannot admit custody");
        var cell = Place("qa.cell",CustodyPointPurpose.Detention,50);
        Check(Denied(), "custody needs release point before admission");
        var exit = Place("qa.exit",CustodyPointPurpose.Release,300);
        Check(Denied(), "custody requires independent public fallback");
        var publicRoot = new GameObject(Scene) { WorldTransform = new(new(600),new(25),1) };
        var spawn = new SpawnPoint { GameObject = publicRoot };
        Scene.Components.Add(spawn);
        bool Missing() => !TryCustodyFallback(out var candidate) && candidate == default;
        Check(Missing() && Denied() && CustodyPointCatalog.TryDiscover(Scene,map,out var rows) && rows.Count == 2,
            "two trusted markers do not authorize an unrelated public spawn");
        publicRoot.Parent = map;
        var pose = publicRoot.WorldTransform;
        publicRoot.WorldTransform = new(new(178),new(25),1);
        Check(Missing(), "public fallback excludes exact detention radius");
        publicRoot.WorldTransform = new(new(-79),new(25),1);
        Check(Missing(), "grounded fallback must still clear detention radius");
        publicRoot.WorldTransform = new(new(300),new(25),1);
        Check(Denied(), "release and fallback need independent grounded positions");
        publicRoot.WorldTransform = pose;
        SpawnPlacement.Occupied.Add(new(601));
        Check(Missing() && Denied(), "occupied fallback blocks custody");
        SpawnPlacement.Occupied.Clear();
        var instance = Scene.GetAllComponents<MapInstance>().Single();
        map.DuringScan = () => instance.MapName = "qa.changed";
        Check(Missing(), "stale map invalidates fallback during discovery");
        map.DuringScan = null;
        instance.MapName = "qa.port";
        Check(TryCustodyFallback(out var fallback) && fallback == new Transform(new(601),new(25),1),
            "trusted public fallback is grounded");
        cell.Active = false;
        Check(Denied(), "release alone cannot admit custody");
        cell.Active = true;
        SpawnPlacement.Occupied.Add(new(301));
        Check(Denied(), "occupied release blocks preflight");
        SpawnPlacement.Occupied.Clear();
        var original = exit.GameObject.WorldTransform;
        exit.GameObject.WorldTransform = new(new(50),new(90),1);
        Check(Denied(), "coincident grounded positions rejected despite distinct headings");
        exit.GameObject.WorldTransform = original;
        Check(Valid(), "three grounded points yield detention pose and policy duration");

        var secondary = Place("qa.zz",CustodyPointPurpose.Detention,850);
        var secondaryRoot = secondary.GameObject;
        int scans = 0;
        map.DuringScan = () =>
        {
            if (++scans == 3) secondary.GameObject = new GameObject(Scene)
                { Parent = map, WorldTransform = secondaryRoot.WorldTransform };
        };
        Check(Denied() && scans >= 3 && secondary.GameObject != secondaryRoot,
            "identical transform on replaced marker owner during custody scan denied");
        secondary.GameObject = secondaryRoot;
        var index = Scene.Components.IndexOf(secondary);
        scans = 0;
        map.DuringScan = () =>
        {
            if (++scans == 3) Scene.Components[index] = new CustodyPointMarker
                { GameObject = secondaryRoot, PointId = secondary.PointId, Purpose = secondary.Purpose };
        };
        Check(Denied() && scans >= 3 && Scene.Components[index] != secondary,
            "identical replacement marker on same root invalidates custody scan");
        Scene.Components[index] = secondary;
        scans = 0;
        map.DuringScan = () =>
        {
            if (++scans == 3) secondaryRoot.WorldTransform = exit.GameObject.WorldTransform;
        };
        Check(Denied() && scans >= 3,"late secondary detention on release blocks custody");
        map.DuringScan = null;
        Scene.Components.Remove(secondary);
        Check(Valid(),"fresh marker set permits custody retry");

        bool Recover(Transform expected) => TryRecoveryDestination(target,out var result) && result == expected;
        bool Pending() => !TryRecoveryDestination(target,out var result) && result == default;
        var release = new Transform(new(301),new(15),1);
        Check(Recover(release), "recovery prefers safe release over public fallback");
        SpawnPlacement.Occupied.Add(new(301));
        Check(Recover(fallback), "occupied release uses safe public spawn");
        SpawnPlacement.Occupied.Add(new(601));
        Check(Pending(), "both exits occupied leaves recovery pending");
        SpawnPlacement.Occupied.Clear();
        exit.Active = false;
        Check(Recover(fallback), "missing release uses public fallback");
        spawn.Active = false;
        Check(Pending(), "no active exit leaves recovery pending");
        spawn.Active = true;
        exit.Active = true;
        exit.GameObject.WorldTransform = new(new(178),new(15),1);
        Check(Recover(fallback), "release clearance excludes raw boundary");
        exit.GameObject.WorldTransform = new(new(-79),new(15),1);
        Check(Recover(fallback), "release clearance excludes grounded boundary");
        exit.GameObject.WorldTransform = original;
        Connection.All.Remove(target);
        Check(Pending(), "disconnected recovery target refused");
        Connection.All.Add(target);
        Check(!TryRecoveryDestination(new Connection { Id = target.Id, SteamId = target.SteamId },out _),
            "same account and GUID cannot substitute another recovery connection");
        var currentSession = sessions[target.Id];
        map.DuringScan = () => sessions[target.Id] = new Session { Owner = target };
        Check(Pending() && sessions[target.Id] != currentSession, "replacement session during recovery refused");
        sessions[target.Id] = currentSession;
        map.DuringScan = () => instance.GameObject = new GameObject(Scene);
        Check(Pending() && instance.GameObject != map, "replacement map root during recovery refused");
        instance.GameObject = map;
        map.DuringScan = null;
        Check(Recover(release), "recovery retries after map and session restoration");
        ExerciseRecovery(target,release.Position);
        void Interrupt(Action change, string reason)
        {
            bool seen = false;
            if (!Rp.Server.TryRegisterCustodyRule(Scene,"qa.preflight",0,request =>
            {
                seen = request.DurationSeconds == 45;
                change();
                return false;
            },out var subscription)) throw new Exception("preflight registration");
            using (subscription) Check(Denied() && seen, reason);
        }
        const string settingsPath = "darkrp/settings.json";
        var priorSettings = FileSystem.Data[settingsPath];
        var host = new Connection { IsHost = true };
        void Reload(string text)
        {
            FileSystem.Data[settingsPath] = text;
            RpConfig.ReloadCommand(host);
        }
        void Cycle()
        {
            Reload("""{"Modules":{"Custody":false}}""");
            Reload(priorSettings);
        }
        Interrupt(Cycle,"custody off and on inside rule retires admission");
        foreach (var change in new[] { "duration", "removed", "malformed", "cycle", "failed settings" })
        {
            var count = 0;
            var previous = RpConfig.Current;
            map.DuringScan = () =>
            {
                if (++count != 6) return;
                switch (change)
                {
                    case "duration": FileSystem.Data[path] = """{"DurationSeconds":46}"""; break;
                    case "removed": FileSystem.Data.Remove(path); break;
                    case "malformed": FileSystem.Data[path] = "{"; break;
                    case "cycle": Cycle(); break;
                    default: Reload("{"); break;
                }
            };
            var expected = change == "failed settings" ? Valid() && ReferenceEquals(previous,RpConfig.Current) : Denied();
            map.DuringScan = null;
            Check(count >= 6 && expected,"custody late policy recheck " + change);
            FileSystem.Data[path] = policy;
            FileSystem.Data[settingsPath] = priorSettings;
            Check(Valid(),"repaired custody policy " + change);
        }
        Interrupt(() => FileSystem.Data[path] = "{}", "policy changed during veto");
        FileSystem.Data[path] = policy;
        Interrupt(() => FileSystem.Data[path] = "{", "invalid replacement cannot reuse prior duration");
        Check(Denied(), "invalid policy blocks subsequent preflight");
        FileSystem.Data[path] = policy;
        Interrupt(() => exit.Active = false, "withdrawn release blocks preflight");
        exit.Active = true;
        foreach (var player in new[] {source,target})
        {
            var session = sessions[player.Id];
            map.DuringScan = () => sessions[player.Id] = new Session { Owner = player };
            Check(Denied() && sessions[player.Id] != session, "session changed while finding both placements");
            sessions[player.Id] = session;
            map.DuringScan = null;
        }
        Check(Valid() && LocalStore.Writes.Count == writes &&
            before == (replies.Count, notices.Count, profiles.Get(source.Id), profiles.Get(target.Id)),
            "preflight retry has no profile writes, replies or announcements");
        FileSystem.Data.Remove(path);
    }
}
