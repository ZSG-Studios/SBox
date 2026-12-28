using DarkRPNext;
using System.Text.Json;
using static DarkRPNext.AcquisitionResult;

static class ProvisioningChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var session = Guid.NewGuid();
        PropertyActor Resolve(Guid who) => who == session ? new(20, false) : default;
        var rows = new Dictionary<string,byte[]>();
        var journal = new TitleRows(Resolve, rows);
        var key = new PropertyKey("drn.old-town", "clocklane.loft");
        var world = new PropertyKey(key.MapId, "clocklane.world");
        var owned = new PropertyKey(key.MapId, "clocklane.studio");
        check(journal.ObserveMissing(key) == null, "provision requires recovery");
        journal.Recover();
        check(journal.ObserveMissing(default) == null && !journal.ProvisionVacant(null!), "invalid vacancy inputs");
        var prior = journal.ObserveMissing(key)!;
        journal.Recover();
        check(!journal.ProvisionVacant(prior), "same empty replay invalidates prior observation");
        var current = journal.ObserveMissing(key)!;
        var separate = new TitleRows(Resolve, rows);
        separate.Recover();
        check(!separate.ProvisionVacant(current) && rows.Count == 0, "observations are journal local");
        check(journal.Initialize(world, null) && !journal.ProvisionVacant(current), "unrelated append invalidates observation");
        check(journal.Initialize(owned, 20) && journal.ObserveMissing(owned) == null
            && journal.ObserveMissing(world) == null && journal.Find(world)!.IsWorld, "world and assigned titles excluded");
        separate.Recover();
        var racing = separate.ObserveMissing(key)!;
        var first = journal.ObserveMissing(key)!;
        var duplicate = journal.ObserveMissing(key)!;
        journal.LoseReply = true;
        try { journal.ProvisionVacant(first); throw new Exception("expected uncertain provisioning"); }
        catch (IOException)
        {
            check(!journal.Ready && journal.Find(key) == null && !journal.ProvisionVacant(duplicate)
                && rows.Count == 3, "unacknowledged vacancy hidden");
        }
        try { separate.ProvisionVacant(racing); throw new Exception("expected create-only collision"); }
        catch (ArgumentException) { check(!separate.Ready && rows.Count == 3, "stale writer cannot replace vacancy"); }
        journal.LoseReply = false;
        journal.Recover();
        var vacant = journal.Find(key)!;
        check(vacant is { Owner:null, IsWorld:false, Revision:1, Grants.Count:0 }
            && journal.CanAcquire(vacant, 20, 2), "recovered initial vacancy is acquirable");
        check(!journal.ProvisionVacant(first) && !journal.ProvisionVacant(duplicate)
            && journal.ObserveMissing(key) == null && !journal.Initialize(key, 20), "cannot replace recovered vacancy");
        var request = new PropertyAcquisition(Guid.NewGuid(), key, 1, 20);
        check(journal.AcquisitionStatus(request) == Missing, "provisioning creates no receipt");
        using var hold = journal.ReserveAcquisition(vacant, 20, 2, session)!;
        check(journal.CommitAcquisition(request, hold, () => 2) == Committed, "v2 acquisition from v3");
        check(journal.Sell(journal.Find(key)!, session) && journal.ObserveMissing(key) == null,
            "subsequent sale cannot be provisioned again");
        var paths = rows.Keys.Order().ToArray();
        int Version(string path)
        {
            using var doc = JsonDocument.Parse(rows[path]);
            return doc.RootElement.GetProperty("Data").GetProperty("Version").GetInt32();
        }
        check(paths.Select(Version).SequenceEqual([1, 1, 3, 2, 1]), "mixed row versions preserve existing encodings");
        var restored = new TitleRows(Resolve, rows);
        restored.Recover();
        check(restored.Find(key) is { Owner:null, IsWorld:false, Revision:3 }
            && restored.CommitAcquisition(request, hold, () => 2) == AlreadyCommitted
            && restored.AcquisitionStatus(request with { VacantRevision = 3 }) == Conflict
            && rows.Count == 5, "historical receipt cannot reacquire after sale");
        var next = restored.ObserveMissing(new(key.MapId, "clocklane.other"))!;
        var canonical = rows[paths[2]];
        rows[paths[2]] = canonical[..^1];
        bool rejected = false;
        try { restored.Recover(); }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { rejected = true; }
        check(rejected && !restored.Ready && restored.Find(owned) == null
            && restored.AcquisitionStatus(request) == Unavailable && !restored.ProvisionVacant(next),
            "damaged v3 hides earlier titles and later receipts");
        rows[paths[2]] = canonical;
        restored.Recover();
        check(!restored.ProvisionVacant(next) && restored.AcquisitionStatus(request) == AlreadyCommitted,
            "restored history recovers receipt but invalidates old observation");
        var fresh = restored.ObserveMissing(next.Key)!;
        var competing = restored.ObserveMissing(next.Key)!;
        check(restored.ProvisionVacant(fresh) && !restored.ProvisionVacant(competing)
            && rows.Count == 6, "one successful provision from competing observations");
    }
}
