namespace DarkRPNext
{
    using Sandbox;
    using System;
    using System.Linq;
    using System.Text.Json;

    public static class PropertyGroupChecks
    {
        public static void Run(string[] files)
        {
            void Check(bool ok, string name)
            {
                if (!ok) throw new Exception("Property group: " + name);
            }
            var samples = files.Select(text =>
            {
                using var doc = JsonDocument.Parse(text);
                Check(doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal)
                    .SequenceEqual(new[] { "DoorKeys", "GroupId", "MapId", "Title" }), "only four public fields");
                return JsonSerializer.Deserialize<PropertyGroupResource>(text);
            }).ToArray();
            PropertyGroupCatalog Discover(params PropertyGroupResource[] resources)
            {
                ResourceLibrary.Mounted = resources;
                Check(PropertyGroupCatalog.TryDiscover(out var result, out var reason) && reason == null, reason);
                return result;
            }
            string Reject(params PropertyGroupResource[] resources)
            {
                ResourceLibrary.Mounted = resources;
                Check(!PropertyGroupCatalog.TryDiscover(out var result, out var reason)
                    && result == null && !string.IsNullOrWhiteSpace(reason), "reject whole invalid candidate");
                return reason;
            }
            const string map = "drn.old-town";
            const string other = "4100000001";
            const string loft = "clocklane.loft";
            const string studio = "clocklane.studio";
            var catalog = Discover(samples.Reverse().ToArray());
            Check(catalog.Groups.Select(x => x.GroupId).SequenceEqual(new[] {loft, studio})
                && catalog.FindDoor(map, "studio_front")?.GroupId == studio
                && catalog.FindDoor(map, "loft_stair")?.GroupId == loft, "sample discovery and order");
            var keys = samples.SelectMany(group => group.DoorKeys).ToArray();
            Check(catalog.TryBindDoors(map, keys, out var bindings, out _) && bindings.Count == 4
                && catalog.TryBindDoors(map, keys.Reverse(), out var reverse, out _)
                && bindings.SequenceEqual(reverse), "deterministic complete door binding");
            // Server 38ae070 / Addons 70e6092: same rules as the game's door binder. Only a repeated key (or no list, or a
            // non-canonical map ID) rejects; an unmatched marker and a group missing a marker are skipped and listed.
            void DenyBinding(string location, string[] markers, string name)
            {
                Check(!catalog.TryBindDoors(location, markers, out var result, out var skipped, out var error)
                    && result.Count == 0 && skipped.Count == 0 && !string.IsNullOrWhiteSpace(error), name);
            }
            DenyBinding(map, null, "no marker list rejects");
            DenyBinding(map, keys.Append(keys[0]).ToArray(), "a repeated key rejects with nothing bound");
            DenyBinding("Drn.Old-Town", keys, "a non-canonical map ID rejects");
            string[] Skip(string location, string[] markers, int bound)
            {
                Check(catalog.TryBindDoors(location, markers, out var result, out var skipped, out var error)
                    && error == null && result.Count == bound, "skip-and-bind " + bound);
                return skipped.ToArray();
            }
            var missingGroup = catalog.FindDoor(map, keys[0]).GroupId;
            Check(Skip(map, keys.Skip(1).ToArray(), 2).SequenceEqual(new[] { $"{missingGroup} (no marker {keys[0]})" }),
                "a group missing a marker is skipped and named; the other group still binds");
            Check(Skip(map, keys.Append("extra").ToArray(), 4).SequenceEqual(new[] { $"marker extra (no property group on {map})" }),
                "an extra marker is skipped and named; every group still binds");
            Check(Skip(map, keys.Append("bad key").ToArray(), 4).SequenceEqual(new[] { $"marker bad key (no property group on {map})" }),
                "a malformed marker key is skipped, not trusted");
            Check(Skip(other, keys, 0).Length == 4 && Skip(other, keys, 0).All(line => line.StartsWith("marker ") && line.EndsWith($"(no property group on {other})")),
                "markers on a map with no groups are all skipped; nothing binds");
            Check(catalog.TryBindDoors(map, keys.Skip(1).ToArray(), out var partial, out _) && partial.Count == 2,
                "the four-argument overload follows the same rules");
            samples[0].DoorKeys[0] = "changed";
            Check(catalog.Groups[0].DoorKeys.SequenceEqual(new[] {"loft_balcony", "loft_stair"}),
                "immutable sorted key snapshot");

            PropertyGroupResource Group(string id, string location, string key = "front", string title = "Test") =>
                new() { GroupId = id, MapId = location, DoorKeys = new[] {key}, Title = title };
            var a = Group(loft, map);
            var b = Group(studio, "Drn.Old-Town");
            Check(Reject(a,b) == Reject(b,a), "duplicate door rejected deterministically");
            Reject(a, Group(loft, other));
            Reject(Group("Upper.group", map));
            Reject(Group(studio, map, "bad/key"));
            Reject(Group(studio, map, title:"<invalid>"));
            foreach (var bad in new[] {"0", "001", "../map", "con.map", "18446744073709551616"})
                Reject(Group(studio, bad));
            var separate = Discover(a, Group(studio, other));
            Check(separate.FindDoor("Drn.Old-Town", "front")?.GroupId == loft
                && separate.FindDoor(other, "front")?.GroupId == studio, "same key on separate maps");
            var saved = new PropertyGroupReference(map, loft, "front", null);
            foreach (var next in new[] { Discover(), Discover(b), Discover(Group(loft, other)),
                Discover(Group(loft, map, "back"), b) })
                Check(next.Resolve(map, loft, "front") == saved, "unresolved identity survives removal or reassignment");
            Check(Discover(a).Resolve(map, loft, "front").Definition?.GroupId == loft, "restored binding");
        }
    }
}
