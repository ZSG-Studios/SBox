using DarkRPNext;
using System.Security.Cryptography;
using static DarkRPNext.PropertyJournal.ContinuityMatch;

static class ContinuityChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var rows = new Dictionary<string,byte[]>();
        var session = Guid.NewGuid();
        var journal = new TitleRows(id => id == session ? new PropertyActor(10) : default,rows);
        var key = new PropertyKey("drn.old-town","clocklane.loft");
        // Canonical fixture supplied independently of the journal, including its expected owner.
        var tip = SHA256.HashData("""{"Version":1,"Sequence":1,"Previous":"","MapId":"drn.old-town","GroupId":"clocklane.loft","Revision":1,"Owner":10,"World":false,"Grants":[]}"""u8);
        check(Compare(journal,0,[],true) == null, "cold journal has no continuity");
        journal.Recover();
        check(Compare(journal,0,[]) == null && Compare(journal,0,null,true) == null
            && Compare(journal,0,new byte[32],true) == null && Compare(journal,1,tip) == null,
            "absent evidence and cold truncation denied");
        var empty = Compare(journal,0,[],true)!;
        check(empty.IsCurrent(journal) && journal.Initialize(key,10) && !empty.IsCurrent(journal),
            "explicit empty approval ends on first append");
        check(Compare(journal,1,tip,true) == null && Compare(journal,1,tip[..31]) == null
            && Compare(journal,1,[..tip,0]) == null && Compare(journal,2,tip) == null
            && Compare(journal,1,null) == null, "contradictory and malformed expectations denied");
        var match = Compare(journal,1,tip)!;
        check(match.IsCurrent(journal), "exact external sequence and SHA256 tip");
        var divergent = new TitleRows(_ => default,new());
        divergent.Recover();
        check(divergent.Initialize(key,11) && Compare(divergent,1,tip) == null && !match.IsCurrent(divergent),
            "same sequence and group with different owner rejected");
        var twin = new TitleRows(_ => default,rows);
        twin.Recover();
        check(Compare(twin,1,tip) != null && !match.IsCurrent(twin), "identical histories cannot share observations");
        bool busy = false;
        check(!journal.SetCoOwner(journal.Find(key)!,session,20,PropertyAction.Use,true,() =>
        {
            busy = Compare(journal,1,tip) == null && !match.IsCurrent(journal);
            return false;
        }) && busy && match.IsCurrent(journal), "busy writer cannot compare and aborted write retains generation");
        journal.Recover();
        check(!match.IsCurrent(journal), "identical replay invalidates continuity");
        match = Compare(journal,1,tip)!;
        var file = rows.Keys.Single();
        var valid = rows[file];
        rows[file] = valid[..^1];
        try { journal.Recover(); throw new Exception("expected malformed row failure"); }
        catch (Exception error) when (error is System.Text.Json.JsonException or InvalidOperationException)
        {
            check(!journal.Ready && !match.IsCurrent(journal) && Compare(journal,1,tip) == null,
                "failed replay invalidates observation and hides tip");
        }
        rows[file] = valid;
        journal.Recover();
        match = Compare(journal,1,tip)!;
        check(journal.Initialize(new(key.MapId,"clocklane.studio"),null) && !match.IsCurrent(journal)
            && Compare(journal,1,tip) == null, "extension rejects prior expected history");
    }
}
