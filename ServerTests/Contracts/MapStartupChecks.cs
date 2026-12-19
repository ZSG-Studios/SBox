global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
global using Sandbox;

// Scope mutable map doubles to the class under test. Reuse Sandbox storage and ISceneStartup.
namespace DarkRPNext
{
    internal static class Application { public static bool IsDedicatedServer; }
    internal static class Game { public static bool IsOnMenu; public static Scene ActiveScene; }
    internal record MapInstance
    {
        public MapInstance(string name) => MapName = name;
        public string MapName { get; set; }
        public bool UseMapFromLaunch { get; init; } = true;
        public bool IsLoaded { get; set; } = true;
        public Scene Scene { get; set; }
        public bool Foreign { get; init; }
        public bool Active { get; set; } = true;
        public bool Destroyed { get; set; }
        public bool IsValid() => !Destroyed;
    }
    internal class GameObjectSystem<T>(Scene scene)
    {
        protected Scene Scene => scene;
        // Tick registration (dedicated host only); kept so a check can run the registered advance.
        public enum Stage { StartUpdate }
        internal readonly List<Action> Ticks = [];
        protected void Listen(Stage stage, int order, Action run, string name) => Ticks.Add(run);
    }
    internal class Scene(MapInstance[] maps)
    {
        public bool IsLoading { get; set; }
        public int Queries;
        public IEnumerable<T> GetAllComponents<T>() { Queries++; return maps.OfType<T>(); }
    }

    public static class MapStartupChecks
    {
        private static int queries;
        private static MapSettingsStartup Start(params MapInstance[] maps)
        {
            var scene = new Scene(maps);
            foreach (var map in maps) map.Scene = map.Foreign ? new Scene([]) : scene;
            ISceneStartup startup = new MapSettingsStartup(scene);
            startup.OnHostInitialize();
            queries += scene.Queries;
            return (MapSettingsStartup)startup;
        }

        private static void Check(bool result, string label)
        {
            if (!result) throw new Exception(label);
            Console.WriteLine("PASS simulated " + label);
        }

        public static void DirectoryRace()
        {
            Application.IsDedicatedServer = true;
            var data = FileSystem.Data;
            const string arrival = """{"DeliveryPay":97}""";
            RpSettings nested = null;
            data.AfterDirectory = () =>
            {
                data.Content = arrival;
                Start(new MapInstance("city.beta"));
                nested = RpConfig.ValidatedSettingsForMap("city.beta");
            };
            Start(new MapInstance("city.alpha"));
            Check(nested?.DeliveryPay == 97 && ReferenceEquals(nested,RpConfig.ValidatedSettingsForMap("city.beta"))
                && data.Content == arrival && data.Writes == 1 && data.Probes == 4,
                "nested directory startup owns operator file and stops older startup before second probe");
        }

        private static void CheckPendingSettings(MapInstance previous, MapInstance ready, string path)
        {
            var data = FileSystem.Data;
            var valid = data.Maps[path];
            foreach (var missing in new string[] { null, "" })
            {
                Start(previous);
                var io = (data.Probes, data.Reads, data.Writes);
                var messages = Log.Messages.Count;
                Check(RpConfig.ValidatedSettingsForMap(previous.MapName)?.DeliveryPay == 81
                    && !RpConfig.SelectMap(missing) && !RpConfig.EnsureLoaded() && !RpConfig.EnsureLoaded()
                    && RpConfig.Current == null && RpConfig.SettingsForMap(previous.MapName) == null
                    && Log.Messages.Count == messages && io == (data.Probes, data.Reads, data.Writes),
                    "absent identity quietly retires previous settings without operator fallback");
            }

            // A delayed startup can supersede an in-flight read before the override probe.
            data.NextRead = RpConfig.DeferMapSelection;
            var reads = data.Reads;
            Check(!RpConfig.SelectMap(previous.MapName) && data.NextRead == null && data.Reads == reads + 1
                && RpConfig.Current == null && !RpConfig.EnsureLoaded() && data.Reads == reads + 1,
                "deferred map blocks stale publication from an older read");

            var warnings = Log.Messages.Count;
            data.Maps[path] = "{";
            var rejected = Start(ready);
            var failedReads = data.Reads;
            var failedMessages = Log.Messages.Count;
            rejected.AdvanceSelection();
            Check(!rejected.ReadyForAdmission() && failedReads == data.Reads && failedMessages == Log.Messages.Count
                && RpConfig.Current == null
                && RpConfig.ValidatedSettingsForMap(ready.MapName) == null
                && Log.Messages.Skip(warnings).All(line => !line.StartsWith("Map settings bound to "))
                && Log.Messages.Skip(warnings).Any(line => line.Contains(path) && line.Contains("Invalid JSON")),
                "real malformed override remains a settings error after waiting");
            data.Maps[path] = valid;
            var writes = data.Writes;
            reads = data.Reads;
            Check(RpConfig.EnsureLoaded() && RpConfig.ValidatedSettingsForMap(ready.MapName)?.DeliveryPay == 93
                && RpConfig.EnsureLoaded() && data.Reads == reads + 2 && data.Writes == writes,
                "corrected base and override load once after a genuine rejection");
        }

        private static void CheckDelayedStartup(MapInstance previous, MapInstance fallback)
        {
            Start(previous);
            var data = FileSystem.Data;
            var io = (data.Probes, data.Reads, data.Writes);
            var messages = Log.Messages.Count;
            var maps = new[] { previous with { }, fallback with { IsLoaded = false } };
            var scene = new Scene(maps) { IsLoading = true };
            foreach (var map in maps) map.Scene = scene;
            var pending = new MapSettingsStartup(scene);
            ((ISceneStartup)pending).OnHostInitialize();
            void Waiting(string reason)
            {
                pending.AdvanceSelection();
                Check(!pending.ReadyForAdmission() && !RpConfig.EnsureLoaded() && RpConfig.Current == null
                    && RpConfig.ValidatedSettingsForMap(previous.MapName) == null
                    && (data.Probes, data.Reads, data.Writes) == io && Log.Messages.Count == messages, reason);
            }
            Waiting("loading scene cannot publish an early map or retain old settings");
            maps[0] = maps[0] with { IsLoaded = false };
            scene.IsLoading = false;
            Waiting("absent loaded launch map remains quiet and closed");
            maps[1] = maps[1] with { IsLoaded = true };
            pending.AdvanceSelection();
            var accepted = RpConfig.ValidatedSettingsForMap(fallback.MapName);
            pending.AdvanceSelection();
            Check(accepted?.DeliveryPay == 93 && pending.ReadyForAdmission() && RpConfig.EnsureLoaded()
                && ReferenceEquals(accepted,RpConfig.Current) && data.Reads == io.Reads + 2 && data.Writes == io.Writes,
                "loaded fallback settles once across updates and admission");
        }

        private static void CheckDowntownBinding()
        {
            const string workshop = "3834411495";
            const string package = "thieves.rpdowntown3t";
            var data = FileSystem.Data;
            data.Maps[$"darkrp/maps/{workshop}.json"] = """{"DeliveryPay":84}""";
            data.Maps[$"darkrp/maps/{package}.json"] = """{"DeliveryPay":96}""";

            foreach (var (loaded, other, pay) in new[] { (workshop, package, 84), (package, workshop, 96) })
            {
                var before = (data.Probes, data.Reads, data.Writes, Log.Messages.Count);
                var retiredMap = new MapInstance(other) { IsLoaded = false };
                var retired = Start(retiredMap);
                // Host initialization can precede component readiness even when the scene is not loading.
                var map = new MapInstance(other) { IsLoaded = false };
                var startup = Start(map);
                retiredMap.IsLoaded = true;
                Check(!map.Scene.IsLoading && !map.IsLoaded && RpConfig.Current == null,
                    "Downtown starts without a loaded launch component " + loaded);
                for (var tick = 0; tick < 120; tick++)
                {
                    retired.AdvanceSelection();
                    startup.AdvanceSelection();
                    if (RpConfig.EnsureLoaded() || RpConfig.Current != null || retired.ReadyForAdmission()
                        || (data.Probes, data.Reads, data.Writes, Log.Messages.Count) != before)
                        throw new Exception($"Premature Downtown selection {loaded} at tick {tick}");
                }
                Check(!startup.ReadyForAdmission(), "Downtown admission remains closed for 120 waiting ticks " + loaded);

                map.MapName = loaded;
                map.IsLoaded = true;
                startup.AdvanceSelection();
                var snapshot = RpConfig.ValidatedSettingsForMap(loaded);
                Check(snapshot?.DeliveryPay == pay && RpConfig.SettingsForMap(other) == null
                    && data.Reads == before.Reads + 2 && data.Writes == before.Writes
                    && startup.ReadyForAdmission() && Log.Messages.Skip(before.Count).SequenceEqual(
                        new[] { $"Map settings bound to {loaded}." }),
                    "Downtown binds only the final component identity and loads one override " + loaded);

                var settled = (data.Probes, data.Reads, data.Writes, Log.Messages.Count);
                for (var tick = 0; tick < 120; tick++)
                {
                    startup.AdvanceSelection();
                    retired.AdvanceSelection();
                    if (!RpConfig.EnsureLoaded() || retired.ReadyForAdmission() || !startup.ReadyForAdmission()
                        || !ReferenceEquals(snapshot, RpConfig.ValidatedSettingsForMap(loaded))
                        || RpConfig.SettingsForMap(other) != null
                        || (data.Probes, data.Reads, data.Writes, Log.Messages.Count) != settled)
                        throw new Exception($"Downtown binding changed for {loaded} at steady tick {tick}");
                }
                Check(ReferenceEquals(snapshot, RpConfig.Current),
                    "120 steady ticks preserve Downtown settings despite superseded startup " + loaded);
            }
        }

        public static void Run()
        {
            var data = FileSystem.Data;
            data.Content = """{"DeliveryPay":75}""";
            data.Maps["darkrp/maps/city.alpha.json"] = """{"DeliveryPay":81}""";
            const string bPath = "darkrp/maps/98765.json";
            data.Maps[bPath] = """{"DeliveryPay":92}""";
            var a = new MapInstance("city.alpha");
            var b = new MapInstance("98765");

            Start(a);
            Check(queries == 0 && data.Probes == 0 && RpConfig.Current is null, "client path skipped");
            Application.IsDedicatedServer = true;
            Game.IsOnMenu = true;
            Start(a);
            Check(queries == 0 && data.Probes == 0 && RpConfig.Current is null, "menu skipped");
            Game.IsOnMenu = false;

            data.Content = null;
            const string arrival = """{"DeliveryPay":97}""";
            data.AfterProbe = () => Start(new MapInstance("invalid/path"));
            Start(a);
            Check(data.AfterProbe == null && data.Probes == 1 && data.Writes == 0 && data.Content == null
                && RpConfig.Current == null && !RpConfig.EnsureLoaded() && data.Probes == 1,
                "cached missing probe cannot create defaults after nested invalid selection");
            data.BeforeCreate = () => data.Content = arrival;
            Start(a);
            Check(data.BeforeCreate == null && data.Content == arrival && RpConfig.Current == null,
                "exclusive creation preserves operator file arriving after last probe");
            Start(new MapInstance("city.beta"));
            Check(RpConfig.Current?.DeliveryPay == 97, "fresh startup loads late operator file");
            data.Content = """{"DeliveryPay":75}""";
            Start(a);
            Check(RpConfig.Current?.DeliveryPay == 81, "map A selected");
            Start(a with { IsLoaded = false }, a with { UseMapFromLaunch = false }, b);
            Check(RpConfig.Current?.DeliveryPay == 92, "loaded fallback B beats failed request and scenery");
            var saved = RpConfig.Current;
            data.Maps[bPath] = """{"DeliveryPay":-1}""";
            RpConfig.ReloadCommand(new Connection(true));
            Check(ReferenceEquals(saved, RpConfig.Current), "failed same-map reload retains B");
            Start(a);
            Start(b);
            Check(RpConfig.Current is null && !RpConfig.EnsureLoaded() && RpConfig.Current is null,
                "invalid B cannot inherit A on retry");
            data.Maps[bPath] = """{"DeliveryPay":93}""";
            Check(RpConfig.EnsureLoaded() && RpConfig.Current.DeliveryPay == 93, "corrected B recovers");

            void Reject(string label, params MapInstance[] maps)
            {
                Start(a);
                if (RpConfig.Current?.DeliveryPay != 81) throw new Exception("Missing baseline");
                var reads = data.Reads;
                Start(maps);
                Check(RpConfig.Current is null && !RpConfig.EnsureLoaded() && data.Reads == reads, label);
            }
            CheckPendingSettings(a,b,bPath);
            CheckDelayedStartup(a,b);
            CheckDowntownBinding();
            Reject("missing launch map");
            Reject("only scenery", b with { UseMapFromLaunch = false });
            Reject("unloaded launch map", a with { IsLoaded = false });
            Reject("ambiguous launch maps", a, b);
            Reject("two instances with same name", a, a with { });
            foreach (var (label, invalid) in new[] {
                ("inactive", a with { Active = false }), ("destroyed", a with { Destroyed = true }),
                ("foreign", a with { Foreign = true }) })
            {
                Reject(label + " lone launch map", invalid);
                Start(invalid,b);
                Check(RpConfig.ValidatedSettingsForMap(b.MapName)?.DeliveryPay == 93,
                    label + " launch map cannot mask loaded fallback");
            }
            foreach (var failure in new[] { false, true })
            {
                Start(a);
                var maps = new[] { a };
                data.Fail = failure;
                data.NextRead = () => maps[0] = a with { };
                var displaced = Start(maps);
                data.Fail = false;
                Check(!ReferenceEquals(maps[0], a) && maps[0].Scene == a.Scene && RpConfig.Current == null
                    && !RpConfig.EnsureLoaded(), "same-name instance replacement invalidates even on failed read " + failure);
                displaced.AdvanceSelection();
                Check(displaced.ReadyForAdmission() && RpConfig.ValidatedSettingsForMap(a.MapName)?.DeliveryPay == 81,
                    "next advance admits only the replacement instance " + failure);
            }
            Start(a);
            var retained = RpConfig.Current;
            data.Fail = true;
            Start(a);
            data.Fail = false;
            Check(retained != null && ReferenceEquals(retained,RpConfig.SettingsForMap(a.MapName))
                && RpConfig.ValidatedSettingsForMap(a.MapName) == null, "unchanged map failed read preserves inspection only");
            foreach (var stage in new[] { "base probe", "base read", "override probe" })
            {
                RpSettings current = null;
                int reads = -1, probes = -1;
                void Replace()
                {
                    Start(b);
                    current = RpConfig.ValidatedSettingsForMap(b.MapName);
                    reads = data.Reads;
                    probes = data.Probes;
                }
                if (stage == "base probe") data.AfterProbe = Replace;
                else if (stage == "base read") data.NextRead = Replace;
                else data.NextRead = () => data.AfterProbe = Replace;
                Start(a);
                Check(current?.DeliveryPay == 93 && ReferenceEquals(current,RpConfig.ValidatedSettingsForMap(b.MapName))
                    && data.Reads == reads && data.Probes == probes,
                    "superseded startup performs no further storage calls after " + stage);
            }
            foreach (var successor in new[] { a with { }, b })
            foreach (var malformed in new[] { false, true })
            {
                var prior = new[] { a };
                RpSettings nested = null;
                data.NextRead = () =>
                {
                    prior[0] = successor;
                    Start(successor);
                    nested = RpConfig.ValidatedSettingsForMap(successor.MapName);
                    if (malformed) data.Maps["darkrp/maps/city.alpha.json"] = "{";
                };
                Start(prior);
                data.Maps["darkrp/maps/city.alpha.json"] = """{"DeliveryPay":81}""";
                Check(nested?.DeliveryPay == (successor == b ? 93 : 81)
                    && ReferenceEquals(nested,RpConfig.ValidatedSettingsForMap(successor.MapName)),
                    $"newer startup survives displaced read {successor.MapName}, malformed {malformed}");
            }
            var invalidStartup = Start(new MapInstance("maps/alpha.vmap"));
            var invalidMessages = Log.Messages.Count;
            var invalidProbes = data.Probes;
            invalidStartup.AdvanceSelection();
            Check(!invalidStartup.ReadyForAdmission() && Log.Messages.Count == invalidMessages
                && data.Probes == invalidProbes && RpConfig.Current == null && !RpConfig.EnsureLoaded(),
                "unsupported path remains blocked without repeated startup attempts");
            var successOffset = Log.Messages.Count;
            Start(new MapInstance("City.Other"));
            Check(Log.Messages.Skip(successOffset).SequenceEqual(new[] { "Map settings bound to city.other." }),
                "success reports the normalized map ID once");
            Check(RpConfig.Current?.DeliveryPay == 75, "absent override uses operator settings");
        }
    }
}
