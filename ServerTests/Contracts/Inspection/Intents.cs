using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using static DarkRPNext.PropertyIntentResult;

public sealed partial class GameManager
{
    private sealed class InterruptedStream(bool partial) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            base.Write(buffer, offset, partial ? count / 2 : count);
            if (partial) throw new IOException("interrupted write");
        }
        public override void Flush()
        {
            base.Flush();
            throw new IOException("lost acknowledgement");
        }
    }

    public static void CheckIntents()
    {
        const string directory = "drn_property/intents/";
        const string first = directory + "0000000001.json";
        const string second = directory + "0000000002.json";
        const string third = directory + "0000000003.json";
        var data = FileSystem.Data;
        var rows = data.Rows;
        var titleBackup = rows.ToDictionary(p => p.Key, p => p.Value.ToArray());
        var request = new PropertyIntent(Guid.NewGuid(), 101, "drn.old-town", "clocklane.loft", 1, 12500);
        var next = request with { TransactionId = Guid.NewGuid(), GroupId = "clocklane.studio" };
        var last = next with { TransactionId = Guid.NewGuid(), MapId = "4100000001" };
        var store = new PropertyIntentStore();

        static bool Fails(Action operation)
        {
            try { operation(); return false; }
            catch (Exception e) when (e is IOException or InvalidOperationException or JsonException) { return true; }
        }
        void Interrupted(PropertyIntent intent, string label)
        {
            Check(Fails(() => store.Record(intent)) && !store.Ready && store.Status(intent) == Unavailable
                && store.Record(intent) == Unavailable && Fails(() => store.Snapshot()), label);
            data.CreateStream = () => new MemoryStream();
            data.FailedReadback = null;
        }

        Check(store.Record(request) == Unavailable && Fails(() => store.Snapshot()), "cold intent journal unavailable");
        store.Recover();
        var boundary = Guid.NewGuid();
        var empty = store.CurrentGeneration;
        var initial = store.Capture(boundary, empty);
        Check(empty.LogicalCount == 0 && initial.Rows.Count == 0, "verified empty generation");
        Check(store.Status(request) == Missing && store.Snapshot().Length == 0, "title rows excluded from intent history");
        foreach (var bad in new[] { request with { TransactionId = Guid.Empty }, request with { Buyer = 0 },
            request with { MapId = "Drn.Old-Town" }, request with { GroupId = "loft" },
            request with { VacantRevision = long.MaxValue }, request with { VacantRevision = 0 }, request with { Price = 0 } })
            Check(store.Record(bad) == Invalid && !rows.ContainsKey(first), "invalid intent rejected before storage");

        data.CreateStream = () =>
        {
            Check(store.CurrentGeneration == null && store.Capture(boundary, empty).Rows == null,
                "busy journal withholds generation and export");
            Check(store.Record(next) == Unavailable && Fails(store.Recover) && Fails(() => store.Snapshot()),
                "writer blocks reentry and partial snapshots");
            throw new IOException("before creation");
        };
        Interrupted(request, "pre-create interruption");
        store.Recover();
        Check(store.Status(request) == Missing && !rows.ContainsKey(first), "missing row after pre-create failure");
        data.CreateStream = () => new InterruptedStream(true);
        Interrupted(request, "partial creation");
        Check(Fails(store.Recover) && !store.Ready && Fails(new PropertyIntentStore().Recover),
            "partial intent rejected on warm and cold replay");
        rows.Remove(first); // Restore the known empty fixture generation.
        store.Recover();
        data.CreateStream = () => new InterruptedStream(false);
        Interrupted(request, "complete row with lost acknowledgement");
        Check(store.CurrentGeneration == null && store.Capture(boundary, empty).Rows == null,
            "uncertain write cannot supply evidence");
        var bytes = rows[first].ToArray();
        store.Recover();
        var firstGeneration = store.CurrentGeneration;
        var saved = store.Capture(boundary, firstGeneration);
        Check(!store.IsCurrent(empty) && store.Capture(boundary, empty).Rows == null && saved.Rows.Single() == request,
            "old generation invalidated after recover");
        Check(store.Record(request) == AlreadyRecorded && store.Snapshot().Single() == request
            && bytes.SequenceEqual(rows[first].ToArray()), "exact recovery and idempotent retry");
        store = new PropertyIntentStore();
        store.Recover();
        foreach (var conflict in new[] { request with { Buyer = 102 }, request with { MapId = "4100000001" },
            request with { GroupId = "clocklane.studio" }, request with { VacantRevision = 2 }, request with { Price = 12501 } })
            Check(store.Record(conflict) == Conflict && store.Status(conflict) == Conflict && !rows.ContainsKey(second),
                "changed historical terms conflict");
        Check(store.Record(request) == AlreadyRecorded && bytes.SequenceEqual(rows[first].ToArray()), "restart keeps original terms");

        data.FailedReadback = second;
        Interrupted(next, "readback interruption");
        var complete = rows[second].ToArray();
        rows.Remove(second);
        var alternate = new PropertyIntentStore();
        alternate.Recover();
        Check(alternate.Record(next with { Price = 11000 }) == Recorded, "alternate generation has valid changed terms");
        Check(Fails(store.Recover) && store.Status(request) == Unavailable, "unexpected uncertain row hides prefix");
        rows[second] = new MemoryStream(complete);
        store.Recover();
        Check(store.Record(next) == AlreadyRecorded && store.Record(last) == Recorded, "readback recovery continues chain");
        var snapshot = store.Snapshot();
        snapshot[0] = default;
        Check(store.Snapshot().ToHashSet().SetEquals([request, next, last]), "independent snapshot includes unmounted map");

        var backup = rows.Where(p => p.Key.StartsWith(directory)).ToDictionary(p => p.Key, p => p.Value.ToArray());
        var manifest = backup.ToDictionary(p => p.Key, p => SHA256.HashData(p.Value));
        bool MatchesManifest() => rows.Keys.Count(p => p.StartsWith(directory)) == manifest.Count
            && manifest.All(p => rows.TryGetValue(p.Key, out var stream) && SHA256.HashData(stream.ToArray()).SequenceEqual(p.Value));
        rows.Remove(third);
        Check(Fails(store.Recover) && !store.Ready, "known tail truncation rejected");
        var cold = new PropertyIntentStore();
        cold.Recover();
        Check(cold.Status(last) == Missing && !MatchesManifest(), "independent manifest detects valid cold rollback");
        rows[third] = new MemoryStream(backup[third]);
        store.Recover();
        var changed = complete.ToArray();
        changed[changed.Length / 2] ^= 1;
        rows[second] = new MemoryStream(changed);
        Check(Fails(() => store.Record(request)) && !store.Ready && Fails(new PropertyIntentStore().Recover),
            "exact retry rechecks middle bytes");
        rows[second] = new MemoryStream(complete);
        rows[directory + "2.json"] = new MemoryStream(complete);
        Check(Fails(new PropertyIntentStore().Recover), "noncanonical filename denied");
        rows.Remove(directory + "2.json");

        // Recompute the final row so a duplicate identity cannot hide behind a broken digest.
        using var previous = JsonDocument.Parse(complete);
        var prior = previous.RootElement.GetProperty("Digest").GetBytesFromBase64();
        byte[] Tail(PropertyIntent intent, int version = 1)
        {
            var body = new { Version = version, Sequence = 3, Previous = prior, Intent = intent };
            return JsonSerializer.SerializeToUtf8Bytes(new { Data = body, Digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(body)) });
        }
        Check(Tail(last).SequenceEqual(backup[third]), "fixture matches canonical chain");
        rows[third] = new MemoryStream(Tail(request));
        Check(Fails(new PropertyIntentStore().Recover), "valid digest cannot authorize duplicate transaction");
        rows[third] = new MemoryStream(Tail(last, 2));
        Check(Fails(new PropertyIntentStore().Recover), "unknown intent version rejected");
        var json = System.Text.Encoding.UTF8.GetString(backup[third]);
        var duplicate = json.Replace("\"Version\":1", "\"Version\":1,\"Version\":1");
        rows[third] = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(duplicate));
        Check(duplicate != json && Fails(new PropertyIntentStore().Recover), "duplicate intent field rejected");
        rows[third] = new MemoryStream(backup[third]);
        store.Recover();
        var current = store.CurrentGeneration;
        Check(current.LogicalCount == 3 && store.Capture(boundary, current).Rows.ToHashSet().SetEquals([request,next,last])
            && saved.Rows.Single() == request && initial.Rows.Count == 0, "complete detached export after recovery");
        Check(!store.IsCurrent(firstGeneration) && store.Capture(boundary, firstGeneration).Rows == null
            && store.Capture(boundary, new PropertyIntentJournal.Generation(3)).Rows == null,
            "foreign or same-count fabricated journal generation denied");
        store.Recover();
        Check(!store.IsCurrent(current) && store.Capture(boundary, current).Rows == null, "same rows new recovery boundary");
        Check(MatchesManifest() && store.Record(last) == AlreadyRecorded && store.Snapshot().Length == 3
            && titleBackup.All(p => rows[p.Key].ToArray().SequenceEqual(p.Value)), "restored intents preserve title bytes");
    }
}
