using System.Text.Json;

namespace Sandbox
{
    sealed partial class MemoryData
    {
        internal Action<string> DuringPropertyRead { get; set; }
        partial void OnRead(string path) => DuringPropertyRead?.Invoke(path);
    }
}

public sealed partial class Scene
{
    internal Action DuringMapScan { get; set; }
    partial void BeforeMapScan()
    {
        var callback = DuringMapScan;
        DuringMapScan = null;
        callback?.Invoke();
    }
}

public sealed partial class GameManager
{
    internal static GameManager Current { get; set; }
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS simulated " + label);
    }

    public static void CheckGeneratedGroups(string local, string foreign, string before, string reports)
    {
        const string map = "drn.old-town", id = "oakcourt.loft", path = "darkrp/property-prices/drn.old-town.json";
        var options = new JsonSerializerOptions { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
        var loft = JsonSerializer.Deserialize<PropertyGroupResource>(local,options);
        var annex = JsonSerializer.Deserialize<PropertyGroupResource>(foreign,options);
        Check(loft.MapId == map && loft.Title == "Loft oakcourt" && PropertyGroupCatalog.TryBuild([loft,annex],out var catalog,out _)
            && catalog.FindDoor(map,"entry")?.GroupId == id && catalog.FindDoor(map,"back_gate")?.GroupId == id
            && catalog.FindDoor("4100000001","entry")?.GroupId == "annex.loft", "generated groups allow shared keys across maps");
        var collision = new PropertyGroupResource { MapId = map, GroupId = annex.GroupId, Title = annex.Title, DoorKeys = annex.DoorKeys };
        Check(!PropertyGroupCatalog.TryBuild([loft,collision],out var conflict,out _) && conflict == null,
            "generated door keys cannot overlap on the same map");
        CheckPropertyLabels(loft, annex);
        CheckDirectoryPolicy();
        var prices = new PropertyPrices();
        FileSystem.Data[path] = before;
        Check(prices.TryReload(map,[(map,id)],out _), "generated property baseline");
        foreach (var example in JsonSerializer.Deserialize<JsonElement[]>(reports))
        {
            var mode = example.GetProperty("Mode").GetString();
            var rows = example.GetProperty("Rows");
            var reject = mode != "omitted";
            Check(rows.GetArrayLength() == 2 && rows[0].GetProperty("GroupId").GetString() == annex.GroupId
                && rows[0].GetProperty("Binding").GetString() == (mode == "missing" ? "MissingDefinition" : "MapMismatch")
                && rows[0].GetProperty("Candidate").GetString() == (reject ? "Blocked" : "Omitted")
                && rows[0].GetProperty("BlocksReload").GetBoolean() == reject
                && rows[1].GetProperty("GroupId").GetString() == id && rows[1].GetProperty("MapId").GetString() == map
                && rows[1].GetProperty("Binding").GetString() == "Matched" && rows[1].GetProperty("Price").GetInt32() == 1
                && !rows[1].GetProperty("BlocksReload").GetBoolean(), "group comparison " + mode);
            FileSystem.Data[path] = example.GetProperty("Policy").GetString();
            Check(PropertyGroupCatalog.TryBuild(mode == "missing" ? [loft] : [loft,annex],out var current,out _)
                && prices.TryReload("DRN.OLD-TOWN",current.Groups.Select(g => (g.MapId,g.GroupId)),out _) == !reject
                && prices.TryGetPrice(map,id,out var price) && price == (reject ? 12500 : 1), "group policy retention " + mode);
        }
        FileSystem.Data.Remove(path);
    }

    private void CheckDirectoryPricing(Action refresh, Func<int, bool, string> read, Func<Action, string> request, Func<bool> unpriced, string original)
    {
        const string directory = "darkrp/property-directory/drn.old-town.json";
        const string path = "darkrp/property-prices/drn.old-town.json";
        var prior = ResourceLibrary.Groups;
        var extras = Enumerable.Range(1, 4).Select(i => new PropertyGroupResource {
            MapId = "drn.old-town", GroupId = $"qa.unit{i}", DoorKeys = [$"unit{i}"], Title = $"Unit {i}"
        }).ToArray();
        var doors = extras.Select(g => new PropertyDoorMarker { DoorKey = g.DoorKeys.Single(), GameObject = new(Scene) }).ToArray();
        Scene.Components.AddRange(doors);
        ResourceLibrary.Groups = [..prior, ..extras];
        var order = new[] { "clocklane.studio", "qa.unit2", "clocklane.loft", "qa.unit3", "qa.unit1", "qa.unit4" };
        FileSystem.Data[directory] = JsonSerializer.Serialize(new { Enabled = true, Groups = order });
        var costs = extras.ToDictionary(g => g.GroupId, g => new { Price = g.GroupId == "qa.unit3" ? 51 : 50 });
        costs["clocklane.loft"] = new { Price = 50 };
        FileSystem.Data[path] = JsonSerializer.Serialize(costs);
        refresh();
        Check(read(1, false).StartsWith("Citizen | $500 | Workshop | No listed price\n")
            && read(2, false) == "Citizen | $500 | Unit 1 | Configured price $50\nUnit 4 | Configured price $50",
            "default directory includes unlisted groups before pagination");
        Check(request(() => BrowsePropertyBudget(51)).EndsWith("\nNext page: rp_property_budget 51 2")
            && request(() => BrowsePropertyBudget(51, 1, true)).EndsWith("\nPage suivante : rp_property_budget 51 2 true")
            && request(() => BrowsePropertyBudget(51, 2, true)) == "Citizen | $500 | Unit 4 | Prix configuré : 50 $",
            "budget continuation preserves maximum and language");
        Check(request(() => BrowsePropertyBudget(50, 1, true)) == "Citizen | $500 | Unit 2 | Prix configuré : 50 $\nTour | Prix configuré : 50 $\nUnit 1 | Prix configuré : 50 $\nUnit 4 | Prix configuré : 50 $"
            && request(() => BrowsePropertyBudget(49)) == "Citizen | $500 | No properties on that page."
            && request(() => BrowsePropertyBudget(0)) == "Citizen | $500 | Property directory unavailable.",
            "inclusive ceiling excludes unlisted and higher-priced properties before paging");
        FileSystem.Data[directory] = JsonSerializer.Serialize(new { Enabled = true, PricedOnly = true, Groups = order });
        refresh();
        Check(read(1, false) == "Citizen | $500 | Unit 2 | Configured price $50\nTower | Configured price $50\nUnit 3 | Configured price $51\nUnit 1 | Configured price $50\nNext page: rp_properties 2"
            && read(2, true) == "Citizen | $500 | Unit 4 | Prix configuré : 50 $", "price-only paging skips unlisted first group");
        costs.Remove("clocklane.loft");
        FileSystem.Data[path] = JsonSerializer.Serialize(costs);
        refresh();
        Check(read(1, false) == "Citizen | $500 | Unit 2 | Configured price $50\nUnit 3 | Configured price $51\nUnit 1 | Configured price $50\nUnit 4 | Configured price $50"
            && read(2, false) == "Citizen | $500 | No properties on that page." && unpriced(),
            "removed price pulls next eligible row forward while direct inspection remains available");
        ResourceLibrary.Groups = prior;
        foreach (var marker in doors) Scene.Components.Remove(marker);
        FileSystem.Data[path] = original;
    }

    private static void CheckDirectoryPolicy()
    {
        const string map = "drn.old-town", other = "4100000001";
        const string path = "darkrp/property-directory/drn.old-town.json";
        var config = new PropertyDirectoryConfig();
        var ids = Enumerable.Range(1, 33).Select(i => $"qa.unit{i}").Reverse().ToArray();
        var trusted = ids.Select(id => (map, id)).Append((other, "annex.loft")).ToArray();
        bool Load(bool enabled, params string[] groups)
        {
            FileSystem.Data[path] = JsonSerializer.Serialize(new { Enabled = enabled, Groups = groups });
            return config.TryReload("DRN.OLD-TOWN", trusted, out _);
        }
        Check(config.TryReload(map, trusted, out _) && config.Groups.Count == 0
            && !Load(true) && Load(true, ids[..32]) && config.Groups.SequenceEqual(ids.Take(32)),
            "absent directory off, opt-in requires one to 32 groups in operator order");
        Check(!config.PricedOnly, "directory includes unpriced groups by default");
        FileSystem.Data[path] = """{"Enabled":true,"PricedOnly":true,"Groups":["qa.unit2","qa.unit1"]}""";
        Check(config.TryReload(map, trusted, out _) && config.PricedOnly && config.Groups.SequenceEqual(["qa.unit2", "qa.unit1"]),
            "price filter preserves configured order for live lookup");
        var current = config.Groups;
        FileSystem.Data[path] = """{"Enabled":true,"PricedOnly":"true","Groups":["qa.unit1"]}""";
        Check(!config.TryReload(map, trusted, out _) && config.PricedOnly && ReferenceEquals(config.Groups, current),
            "invalid filter type cannot replace effective policy");
        Check(!Load(true, ids) && !Load(true, ids[0], ids[0]) && !Load(true, "annex.loft") && !Load(true, "qa.unknown")
            && ReferenceEquals(current, config.Groups), "invalid directory size or bindings retain same-map order");
        Check(Load(false, ids[0]) && config.Groups.Count == 0 && !config.PricedOnly && Load(true, ids[0]), "disabled clears directory before re-enable");
        const string next = "darkrp/property-directory/4100000001.json";
        FileSystem.Data[next] = "{";
        Check(!config.TryReload(other, trusted, out _) && config.Groups.Count == 0, "invalid new map cannot inherit prior directory");
        FileSystem.Data.Remove(next);
        FileSystem.Data.Remove(path);
    }

    private static void CheckPropertyLabels(PropertyGroupResource loft, PropertyGroupResource annex)
    {
        var labels = new PropertyLabelsConfig();
        var local = (loft.MapId, loft.GroupId);
        var foreign = (annex.MapId, annex.GroupId);
        var path = $"darkrp/property-labels/{local.MapId}.json";
        var other = $"darkrp/property-labels/{foreign.MapId}.json";
        string Read(bool french) => labels.Get(local.MapId, local.GroupId, french);
        bool Reload(string map) => labels.TryReload(map, [local, foreign], out _);
        Check(Reload(local.MapId) && Read(false) == null, "absent optional property labels are off");
        FileSystem.Data[path] = """{"oakcourt.loft":{"English":"Oak Loft","French":"Loft du Chêne"}}""";
        Check(Reload("DRN.OLD-TOWN") && Read(false) == "Oak Loft" && Read(true) == "Loft du Chêne"
            && labels.Get(local.MapId, "OAKCOURT.LOFT", false) == null && labels.Get(foreign.MapId, local.GroupId, true) == null,
            "normalized map with exact trusted group and language");
        Check(!labels.TryReload(local.MapId, [local, local], out _) && Read(false) == "Oak Loft", "duplicate trusted group rejected");
        FileSystem.Data[path] = """{"oakcourt.loft":{"English":"Changed"},"annex.loft":{"English":"Annex"}}""";
        Check(!Reload(local.MapId) && Read(false) == "Oak Loft", "foreign group rejects entire same-map update");
        FileSystem.Data[other] = "{";
        Check(!Reload(foreign.MapId) && Read(false) == null, "failed new map invalidates prior labels");
        FileSystem.Data[other] = """{"annex.loft":{"English":"Annex"}}""";
        Check(Reload(foreign.MapId) && labels.Get(foreign.MapId, foreign.GroupId, true) == "Annex"
            && !Reload("") && labels.Get(foreign.MapId, foreign.GroupId, true) == null, "numeric map English fallback and invalidation");
        Check(Reload(foreign.MapId), "valid numeric map can be rebound");
        FileSystem.Data.Remove(other);
        Check(Reload(foreign.MapId) && labels.Get(foreign.MapId, foreign.GroupId, false) == null,
            "deleting active label file clears the previous display");
        FileSystem.Data.Remove(path);
    }

    public static void CheckInspection(string loft, string studio, string prices)
    {
        ResourceLibrary.Groups = [JsonSerializer.Deserialize<PropertyGroupResource>(loft),
            JsonSerializer.Deserialize<PropertyGroupResource>(studio)];
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.Exercise(prices);
    }

    private static void CheckMapSelection()
    {
        const string map = "drn.old-town", other = "4100000001";
        const string local = "darkrp/maps/drn.old-town.json", remote = "darkrp/maps/4100000001.json";
        var data = FileSystem.Data;
        data[local] = """{"MaxProperties":3}""";
        foreach (var valid in new[] { false, true })
        {
            data[remote] = valid ? """{"MaxProperties":0}""" : "{";
            bool? selected = null;
            data.DuringPropertyRead = path =>
            {
                if (path != local) return;
                data.DuringPropertyRead = null;
                selected = RpConfig.SelectMap(other);
            };
            Check(!RpConfig.SelectMap(map) && selected == valid && RpConfig.SettingsForMap(map) == null
                && (valid ? RpConfig.SettingsForMap(other)?.MaxProperties == 0 : RpConfig.Current == null),
                "nested selection supersedes outer settings even on failure " + valid);
            Check(RpConfig.SelectMap(map) && RpConfig.SettingsForMap("Drn.Old-Town")?.MaxProperties == 3,
                "fresh selected map retry restores approved cap");
        }
        data.Remove(local);
        data.Remove(remote);
        Check(RpConfig.SelectMap(map), "selected map accepts absent override");

        const string pricePath = "darkrp/property-prices/drn.old-town.json", group = "clocklane.loft";
        var original = data[pricePath];
        var reader = new PropertyPrices();
        var replaced = false;
        IEnumerable<(string,string)> Trusted()
        {
            data[pricePath] = "{}";
            replaced = reader.TryReload(map, [(map,group)], out _);
            yield return (map,group);
        }
        var cost = 0;
        Check(reader.TryReload(map, [(map,group)], out _) && reader.TryGetPrice(map, group, out cost)
            && !reader.TryReload(map, Trusted(), out _) && replaced && !reader.TryGetPrice(map,group,out _),
            "nested same-reader removal wins during trusted group enumeration");
        data[pricePath] = original;
        Check(reader.TryReload(map, [(map,group)], out _) && reader.TryGetPrice(map,group,out var restored) && restored == cost,
            "price retry restores original listing");
    }

    private void Exercise(string prices)
    {
        const string config = "darkrp/settings.json";
        const string path = "darkrp/property-prices/drn.old-town.json";
        const string hint = "Aim directly at a nearby marked property door.";
        const string loft = "Clock Lane Loft (clocklane.loft) | Configured price $12500";
        const string studio = "Lantern Studio (clocklane.studio) | No listed price";
        var host = new Connection { IsHost = true };
        var other = new Connection { SteamId = 76561198000000202 };
        FileSystem.Data[config] = "{}";
        FileSystem.Data[path] = prices;
        Connection.All.AddRange([owner, other]);
        Check(OpenProfile(owner) && OpenProfile(other), "two ready profiles");
        sessions[owner.Id].NextBallotView = double.MaxValue; // Ballot cooldown must not block unrelated commands.
        var writes = LocalStore.Writes.ToArray();
        var original = profiles.Get(owner.Id);
        ExerciseClockLane(host);
        var map = new MapInstance { GameObject = new(Scene), MapName = "Drn.Old-Town" };
        Scene.Components.Add(map);
        Scene.Components.Add(new MapInstance { GameObject = new(Scene), MapName = "decor.map", UseMapFromLaunch = false });
        var markers = ResourceLibrary.Groups.SelectMany(g => g.DoorKeys)
            .ToDictionary(key => key, key => new PropertyDoorMarker { DoorKey = key, GameObject = new(Scene) });
        Scene.Components.AddRange(markers.Values);
        var main = markers["loft_stair"];
        var target = main.GameObject;
        var bindings = new PropertyBindings(Scene);
        void Start() => ((ISceneStartup)bindings).OnHostInitialize();
        void Refresh() => PropertyBindings.RefreshCommand(host);
        bool Missing(GameObject obj) => !bindings.TryResolve(obj, out var binding, out var price)
            && binding == default && price == null;

        string Inspect(GameObject obj, int distance = 110, double elapsed = 1, bool? french = null)
        {
            Scene.Trace.GameObject = obj;
            Scene.Trace.HitPosition = new(distance);
            return ReadProperty(() => {
                if (french is bool language) InspectLocalizedProperty(language);
                else InspectProperty();
            }, elapsed);
        }
        string ReadProperty(Action read, double elapsed = 1)
        {
            Rpc.Caller = owner;
            Time.NowDouble += elapsed;
            recipients.Clear();
            replies.Clear();
            read();
            if (replies.Count == 0) return null;
            if (replies.Count != 1 || recipients.Single() != (owner, owner.Id) || Rpc.Recipient != null)
                throw new Exception("inspection must be filtered to caller only");
            return replies.Single();
        }
        bool Private(GameObject obj, string expected) => Inspect(obj) == "Citizen | $500 | " + expected;

        Game.IsOnMenu = true;
        Start();
        Check(Missing(target), "menu startup does not bind");
        Game.IsOnMenu = false;
        Application.IsDedicatedServer = false;
        Start();
        Check(Inspect(target) == null, "non-dedicated caller ignored");
        Application.IsDedicatedServer = true;
        Check(Missing(target), "non-dedicated startup did not populate bindings");
        main.Active = false;
        Start();
        var studioDoor = markers["studio_front"].GameObject;
        Check(Missing(target) && Missing(markers["loft_balcony"].GameObject) && Private(studioDoor, studio),
            "cold binding skips the entire incomplete loft but leaves the complete studio inspectable");
        main.Active = true;
        var duplicate = new PropertyDoorMarker { DoorKey = main.DoorKey, GameObject = new(Scene) };
        Scene.Components.Add(duplicate);
        Start();
        Check(Missing(target) && Missing(studioDoor), "duplicate key rejects the entire cold binding");
        Scene.Components.Remove(duplicate);
        var balcony = markers["loft_balcony"];
        var previous = balcony.GameObject;
        balcony.GameObject = target;
        Start();
        Check(Missing(target) && Missing(studioDoor), "two keys on one object reject the entire cold binding");
        balcony.GameObject = previous;
        Start();
        Check(Private(target, loft) && Scene.Trace.End.X == 110, "private priced reply at exact trace boundary");
        Check(Inspect(target, elapsed:0.125) == null, "early inspection retry suppressed");
        Check(Private(markers["studio_front"].GameObject, studio), "unpriced group has no leaked price");
        string Directory(int page, bool french = false) => ReadProperty(() => BrowseProperties(page, french));
        const string directory = "darkrp/property-directory/drn.old-town.json";
        const string unavailable = "Citizen | $500 | Property directory unavailable.";
        Check(Directory(1) == unavailable, "directory off until configured");
        FileSystem.Data[directory] = """{"Enabled":true,"Groups":["clocklane.studio","clocklane.loft"]}""";
        const string labels = "darkrp/property-labels/drn.old-town.json";
        FileSystem.Data[labels] = """{"clocklane.studio":{"English":"Workshop"},"clocklane.loft":{"English":"Tower","French":"Tour"}}""";
        Refresh();
        Check(Private(target, loft) && Inspect(target, french:false) == "Citizen | $500 | Tower (clocklane.loft) | Configured price $12500"
            && Inspect(balcony.GameObject, french:true) == "Citizen | $500 | Tour (clocklane.loft) | Prix configuré : 12500 $"
            && Inspect(target, elapsed:0.125) == null, "legacy title and localized doors share exact group, price and cooldown");
        Check(Inspect(markers["studio_front"].GameObject, french:true) == "Citizen | $500 | Workshop (clocklane.studio) | Aucun prix indiqué",
            "French unlisted door uses only its own English fallback");
        Check(Directory(1) == "Citizen | $500 | Workshop | No listed price\nTower | Configured price $12500"
            && Inspect(target, elapsed:0.125) == null
            && Directory(1, true) == "Citizen | $500 | Workshop | Aucun prix indiqué\nTour | Prix configuré : 12500 $"
            && Directory(8) == "Citizen | $500 | No properties on that page." && Directory(9) == unavailable,
            "private directory only shows localized title and price in configured order with shared throttle");
        balcony.Active = false;
        Check(Directory(1) == unavailable, "stale second marker hides whole directory");
        balcony.Active = true;
        CheckDirectoryPricing(Refresh, Directory, action => ReadProperty(action), () => Private(target, "Clock Lane Loft (clocklane.loft) | No listed price"), prices);
        FileSystem.Data.Remove(directory);
        FileSystem.Data[labels] = """{"clocklane.loft":{"English":"Partial"},"unknown.group":{"English":"Other"}}""";
        Refresh();
        Check(Inspect(target, french:true) == "Citizen | $500 | Clock Lane Loft (clocklane.loft) | Prix configuré : 12500 $"
            && Inspect(markers["studio_front"].GameObject, french:false) == "Citizen | $500 | " + studio
            && LocalStore.Writes.SequenceEqual(writes) && profiles.Get(owner.Id) == original,
            "bad label refresh restores authored titles without changing prices or profiles");
        FileSystem.Data.Remove(labels);
        Refresh();
        Check(Private(new GameObject(Scene), hint) && Inspect(target,111).EndsWith(hint), "unmarked obstruction and out-of-range hit");
        Scene.Trace.StartedSolid = true;
        Check(Private(target,hint), "solid start rejected");
        Scene.Trace.StartedSolid = false;
        Scene.Trace.Hit = false;
        Check(Private(target,hint), "trace miss rejected");
        Scene.Trace.Hit = true;
        actor.Health = 0;
        Check(Inspect(target) == null, "inactive player ignored");
        actor.Health = 100;
        Connection.All.Remove(owner);
        Check(Inspect(target) == null, "disconnected caller receives nothing");
        Connection.All.Add(owner);
        main.DoorKey = "changed";
        Check(Missing(target), "changed key invalidates old target");
        main.DoorKey = "loft_stair";
        main.Valid = false;
        Check(Missing(target), "removed marker denied");
        main.Valid = true;
        FileSystem.Data[config] = """{"Modules":{"Property":false}}""";
        RpConfig.ReloadCommand(host);
        Check(Private(target,"Property is disabled.") && Missing(target), "module disables inspection and lookup");
        FileSystem.Data[config] = "{}";
        RpConfig.ReloadCommand(host);
        FileSystem.Data[path] = "{}";
        PropertyBindings.RefreshCommand(other);
        Check(Private(target,loft), "non-host cannot refresh");
        FileSystem.Data[path] = "{";
        Refresh();
        Check(Private(target,loft), "failed same-map refresh retains last valid pair");
        void Rejected(string stage, string reason)
        {
            var count = Log.Lines.Count;
            Refresh();
            Check(Log.Lines.Count == count + 1 && Log.Lines.Last() == $"Property refresh rejected on drn.old-town. {stage}"
                && Private(target,loft), reason + " logs only stage guidance and retains price");
        }
        const string invalid = "Invalid " + path + ". Check JSON, unique group IDs and one positive integer Price or Purchasable false per entry.";
        Rejected(invalid, "malformed JSON");
        FileSystem.Data[path] = """{"private_sentinel":{"Price":1}}""";
        Rejected(invalid, "invalid private group key");
        FileSystem.Data[path] = """{"private.sentinel":{"Purchasable":false}}""";
        Rejected($"Check that every group in {path}, including blocked groups, belongs to this map.", "unknown blocked group");
        FileSystem.Data[path] = prices;
        FileSystem.Data.FailedProbe = path;
        Rejected($"Cannot check {path}. Check server read access.", "failed price file probe");
        FileSystem.Data.FailedProbe = null;
        FileSystem.Data.FailedRead = path;
        Rejected($"Cannot read {path}. Check server read access.", "failed price file read");
        FileSystem.Data.FailedRead = null;
        var unknown = new PropertyDoorMarker { DoorKey = "private_sentinel", GameObject = new(Scene) };
        Scene.Components.Add(unknown);
        var beforeUnknown = Log.Lines.Count;
        Refresh();
        Check(bindings.PurchaseGeneration != null && Missing(unknown.GameObject)
            && Log.Lines.Skip(beforeUnknown).Contains(
                "Property door skipped on drn.old-town: marker private_sentinel (no property group on drn.old-town). Its door is not property until its group is in the catalogue.")
            && !Log.Lines.Skip(beforeUnknown).Any(line => line.StartsWith("Property refresh rejected", StringComparison.Ordinal))
            && Private(target, loft) && Private(studioDoor, studio),
            "refresh skips a unique unknown marker and publishes both valid groups");
        Scene.Components.Remove(unknown);
        Scene.Components.Add(duplicate);
        Rejected("Duplicate property door marker loft_stair on drn.old-town.", "duplicate marker on refresh");
        Scene.Components.Remove(duplicate);
        var groups = ResourceLibrary.Groups;
        ResourceLibrary.Groups = [..groups,groups[0]];
        Rejected("Check mounted property group definitions for invalid or duplicate entries.", "duplicate group");
        ResourceLibrary.Groups = groups;
        FileSystem.Data.Remove(path);
        Refresh();
        Check(Private(target,"Clock Lane Loft (clocklane.loft) | No listed price"), "absent prices clear previous values");
        FileSystem.Data[path] = prices;
        Refresh();
        var nextScene = new Scene();
        var next = new PropertyBindings(nextScene);
        Check(!next.TryResolve(target,out _,out _) && Missing(new GameObject(nextScene)), "bindings never cross scenes");
        var foreign = new MapInstance { MapName = map.MapName, GameObject = new(nextScene) };
        Scene.Components.Add(foreign);
        Refresh();
        Check(Private(target,loft), "foreign launch map cannot mask current binding");
        map.Active = false;
        Refresh();
        Check(Missing(target), "foreign map alone cannot authorize inactive local bindings");
        map.Active = true;
        Scene.Components.Remove(foreign);
        Refresh();
        var localObject = map.GameObject;
        map.GameObject = new(nextScene);
        Check(Missing(target), "same launch component moved to foreign scene loses binding");
        map.GameObject = localObject;
        Refresh();
        Check(Private(target,loft), "restored local launch map rebinds after refresh");
        Scene.Components.Add(new MapInstance { MapName = map.MapName, GameObject = new(Scene) });
        Check(Missing(target), "ambiguous launch map invalidates snapshot");
        Scene.Components.RemoveAt(Scene.Components.Count - 1);
        Check(Missing(target), "ambiguity recovery requires refresh");
        Refresh();
        Check(Private(target,loft), "valid refresh recovers bindings");
        // Labels load after the outer reader has already captured prices.
        FileSystem.Data[labels] = "{}";
        FileSystem.Data.DuringPropertyRead = file =>
        {
            if (file != labels) return;
            FileSystem.Data.DuringPropertyRead = null;
            FileSystem.Data[path] = "{}";
            Refresh();
        };
        Refresh();
        Check(FileSystem.Data.DuringPropertyRead == null && bindings.TryResolve(target,out _,out var removedPrice)
            && removedPrice == null, "nested binding refresh removes price despite older completed price read");
        FileSystem.Data[path] = prices;
        var successor = new MapInstance { GameObject = new(Scene), MapName = map.MapName };
        FileSystem.Data.DuringPropertyRead = file =>
        {
            if (file != labels) return;
            FileSystem.Data.DuringPropertyRead = null;
            Scene.Components.Remove(map);
            Scene.Components.Add(successor);
            FileSystem.Data[path] = """{"clocklane.loft":{"Price":770}}""";
            Refresh();
        };
        Refresh();
        Check(FileSystem.Data.DuringPropertyRead == null && bindings.TryResolve(target,out _,out var newPrice)
            && newPrice == 770, "nested launch map replacement publishes only successor price");
        FileSystem.Data.Remove(labels);
        FileSystem.Data[path] = prices;
        Scene.DuringMapScan = () =>
        {
            Scene.Components.Remove(successor);
            Scene.Components.Add(map);
            Refresh();
        };
        Check(Missing(target) && Scene.DuringMapScan == null && Private(target,loft),
            "stale resolution fails without clearing reentrant replacement");
        Scene.Components.Remove(map);
        var replacement = new MapInstance { GameObject = new(Scene), MapName = map.MapName };
        Scene.Components.Add(replacement);
        Check(Missing(target), "new map instance with same ID cannot inherit old bindings");
        Refresh();
        FileSystem.Data.FailedRead = path;
        replacement.MapName = "4100000001";
        Refresh();
        replacement.MapName = map.MapName;
        Refresh();
        Check(Missing(target), "failed refresh after map change cannot reuse prior price or binding");
        FileSystem.Data.FailedRead = null;
        replacement.MapName = "4100000001";
        Refresh();
        Check(Private(target,hint), "different map with no groups cannot show earlier title or price");
        Check(LocalStore.Writes.SequenceEqual(writes) && ReferenceEquals(original, profiles.Get(owner.Id))
            && FileSystem.Data.Count == 2 && FileSystem.Data.Rows.Count == 0, "inspection writes no settings, titles or profile data");
        replacement.MapName = map.MapName;
        Refresh();
        ExerciseProvisioning(host, main, balcony.GameObject, markers["studio_front"].GameObject);
        ExerciseCancellation();
        ExerciseCancellation(interrupt:true);
        ExerciseCancellation(changeProfile:true);
        ExerciseCancellation(beforeHold:true);
        ExerciseRecoveryLocks(target,markers["studio_front"].GameObject,other);
        ExerciseRecoveryLocks(target,markers["studio_front"].GameObject,other,large:true);
        ExercisePurchaseStart(host,target,balcony.GameObject);
        var ledger = new TestJournal { PropertyRoster = () => ["3201"] };
        Current = new GameManager(Scene,ledger);
        try { Current.ExercisePurchaseStart(host,target,balcony.GameObject,ledger); }
        finally { Current = this; }
        ExerciseGrants(target, balcony.GameObject, other);
        ExerciseVacancies(host, target, balcony.GameObject, markers["studio_front"].GameObject);
    }
}
