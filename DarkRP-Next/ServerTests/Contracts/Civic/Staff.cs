public sealed partial class GameManager
{
    public static void CheckStaff(string example)
    {
        const string path = ModerationRoles.Path;
        const string read = "drn.reports.read", resolve = "drn.reports.resolve", message = "drn.staff.message";
        const long account = 76561198000000001;
        const string review = """{"reviewer":{"Members":["76561198000000001"],"Capabilities":["drn.reports.read"]}}""";
        const string dispatch = """{"dispatcher":{"Members":["76561198000000001"],"Capabilities":["drn.staff.message"]}}""";
        var scene = Game.ActiveScene = new Scene();
        var access = new StaffAccess(scene);
        var host = new Connection { IsHost = true, SteamId = account + 1 };
        var actor = new Connection { SteamId = account };
        Connection.All.Clear();
        Connection.All.AddRange([host, actor]);
        var data = FileSystem.Data;
        var logStart = Log.Lines.Count;
        bool Has(Connection who, string key) => Rp.Server.HasStaffCapability(who, key);
        void Reload(string json)
        {
            data[path] = json;
            StaffAccess.ReloadCommand(host);
        }

        void AppliedCount(string key,string expected)
        {
            var before = Log.Lines.Count;
            StaffAccess.CheckCapabilityCommand(actor,key);
            Check(Log.Lines.Count == before,"player cannot count staff grants");
            StaffAccess.CheckCapabilityCommand(host,key);
            Check(Log.Lines.Count == before + 1 && Log.Lines.Last() == expected,
                "only the operator sees the exact applied count or anonymous refusal");
        }
        void Applied(string id,string expected)
        {
            var before = Log.Lines.Count;
            StaffAccess.CheckMemberCommand(actor,id);
            Check(Log.Lines.Count == before,"player cannot inspect applied staff assignments");
            StaffAccess.CheckMemberCommand(host,id);
            Check(Log.Lines.Count == before + 1 && Log.Lines.Last() == expected,
                "applied lookup is anonymous and distinct from a file preview");
        }
        data[path] = "{";
        ((ISceneStartup)access).OnHostInitialize();
        Check(!Has(actor, read), "bad first load denies");
        Applied(account.ToString(),"Applied staff assignments unavailable.");
        AppliedCount(read,"Applied staff assignments unavailable.");
        Reload(example);
        Applied(account.ToString(),"No staff capabilities assigned.");
        Applied("0"+account,"Expected one canonical individual SteamID64.");
        AppliedCount(read,"Applied staff assignments for drn.reports.read: 0.");
        foreach (var key in new[] { null, "DRN.REPORTS.READ", read+" ", "drn.*", "drn.unknown" })
            AppliedCount(key,"Expected one exact supported moderation capability.");
        Check(!Has(actor, read) && !Has(host, read), "empty example and no implicit host grant");
        data[path] = review;
        StaffAccess.ReloadCommand(actor);
        Check(!Has(actor, read), "player cannot reload");
        Networking.IsHost = false;
        StaffAccess.ReloadCommand(host);
        Networking.IsHost = true;
        Check(!Has(actor, read), "non-host process cannot reload");
        Application.IsDedicatedServer = false;
        StaffAccess.ReloadCommand(host);
        Application.IsDedicatedServer = true;
        Check(!Has(actor, read), "listen host cannot reload");
        StaffAccess.ReloadCommand(host);
        Check(Has(actor, read) && !Has(host, read) && !Has(actor, resolve) && !Has(actor, message)
            && !Has(actor, "drn.audit.read") && !Has(actor, "drn.*") && !Has(actor, "DRN.REPORTS.READ"),
            "only exact reviewer grant");
        var other = dispatch.Replace("76561198000000001", "76561198000000002");
        foreach (var ordered in new[] { review[..^1] + "," + other[1..], other[..^1] + "," + review[1..] })
        {
            Reload(ordered);
            Check(Has(actor, read) && !Has(actor, message) && Has(host, message) && !Has(host, read),
                "role order does not change independent grants");
        }
        void Preview(string expected)
        {
            var before = Log.Lines.Count;
            StaffAccess.PreviewCommand(actor);
            StaffAccess.PreviewCommand(host);
            Check(Log.Lines.Count == before + 1 && Log.Lines.Last() == expected
                && Has(actor,read) && !Has(actor,message) && Has(host,message) && !Has(host,read),
                "only the operator sees anonymous preview totals and no preview publishes grants");
        }
        data[path] = """{"dispatcher":{"Members":["76561198000000001"],"Capabilities":["drn.staff.message"]},"both":{"Members":["76561198000000003"],"Capabilities":["drn.reports.read","drn.reports.resolve"]}}""";
        const string noPair = " Warning · No account has both report read and resolve permissions for claims and outcomes.";
        const string partialGrant = " Warning · Report resolvers without read access = 1. Closing by ID without an outcome only requires the resolve permission.";
        const string changed = "Moderation preview · File valid. Accounts gaining capabilities = 2 · Accounts losing capabilities = 2. No changes applied.";
        Preview(changed);
        AppliedCount(resolve,"Applied staff assignments for drn.reports.resolve: 0.");
        void Member(string id,string expected)
        {
            var before = Log.Lines.Count;
            StaffAccess.PreviewMemberCommand(actor,id);
            Check(Log.Lines.Count == before,"player cannot preview a member");
            StaffAccess.PreviewMemberCommand(host,id);
            Check(Log.Lines.Count == before + 1 && Log.Lines.Last() == expected
                && Has(actor,read) && !Has(actor,message) && !Has(actor,resolve) && Has(host,message) && !Has(host,read),
                "member preview discloses only the requested differences without publishing them");
        }
        Member(account.ToString(),"Member preview · File valid. Gaining = drn.staff.message · Losing = drn.reports.read. No changes applied.");
        Member("76561198000000003","Member preview · File valid. Gaining = drn.reports.read, drn.reports.resolve · Losing = none. No changes applied.");
        data[path] = data[path].Replace("\"drn.staff.message\"","\"drn.reports.resolve\"");
        Preview(changed + partialGrant);
        data[path] = data[path].Replace("\"drn.reports.read\",\"drn.reports.resolve\"","\"drn.reports.read\"");
        Preview(changed + noPair + partialGrant);
        data.FailedRead = path;
        Member("0"+account,"Expected one canonical individual SteamID64.");
        Applied(account.ToString(),"Applied staff capabilities: drn.reports.read");
        AppliedCount(read,"Applied staff assignments for drn.reports.read: 1.");
        AppliedCount(resolve,"Applied staff assignments for drn.reports.resolve: 0.");
        Applied("76561198000000003","No staff capabilities assigned.");
        Preview("Could not read moderation roles. Previous assignments retained.");
        data.FailedRead = null;
        data.Remove(path);
        Preview("Moderation preview · File absent. Reload would clear all assignments. Accounts gaining capabilities = 0 · Accounts losing capabilities = 2. No changes applied." + noPair);
        Member(account.ToString(),"Member preview · File absent. Reload would clear all assignments. Gaining = none · Losing = drn.reports.read. No changes applied.");
        data[path] = review[..^1] + "," + dispatch[1..];
        Preview("Invalid moderation role file. Check JSON, role names, capabilities and unique account assignments.");
        foreach (var invalid in new[] {
            review[..^1] + "," + dispatch[1..],
            review.Replace("76561198000000001", "76561198000000001\",\"76561198000000001"),
            review.Replace("\"Members\":", "\"Members\":[],\"Members\":"),
            dispatch.Replace(message, "drn.*"),
            dispatch.Replace("76561198000000001", "76561197960265728"),
            dispatch.Replace("\"76561198000000001\"", "76561198000000001")
        })
        {
            Reload(invalid);
            Check(Has(actor, read) && !Has(actor, message) && Log.Lines.Last().StartsWith("Invalid moderation role file."),
                "invalid candidate rejected atomically");
        }
        Reload(dispatch);
        Check(!Has(actor, read) && Has(actor, message), "role move replaces previous grants");
        data.FailedRead = path;
        Reload("{}");
        data.FailedRead = null;
        Check(Has(actor, message) && Log.Lines.Last().Contains("Previous assignments retained"), "read error retains snapshot");
        Applied(account.ToString(),"Applied staff capabilities: drn.staff.message");
        var back = new Connection { SteamId = account };
        Connection.All.Remove(actor);
        Applied(account.ToString(),"Applied staff capabilities: drn.staff.message");
        AppliedCount(message,"Applied staff assignments for drn.staff.message: 1.");
        Connection.All.Add(back);
        Check(!Has(actor, message) && Has(back, message), "stale caller denied after reconnect");
        Check(!Has(new Connection { SteamId = account, Id = back.Id }, message), "current connection object required");
        Reload(example);
        Check(!Has(back, message), "removing member revokes immediately");
        Connection.All.Remove(back);
        Connection.All.Add(actor);
        Check(!Has(actor, message), "removed membership stays revoked on return");
        Reload(review.Replace("76561198000000001","76561198000000001\",\"76561198000000003"));
        data[path] = "{}";
        AppliedCount(read,"Applied staff assignments for drn.reports.read: 2.");
        Check(Has(actor,read) && !Has(host,read),"offline holder counts despite an unapplied empty candidate");
        Reload(review);
        Check(Has(actor, read), "reviewer restored before empty reset");
        Reload("{}");
        Check(!Has(actor, read), "empty object clears roles");
        Reload(review);
        Check(Has(actor, read), "reviewer restored before file removal");
        data.Remove(path);
        StaffAccess.ReloadCommand(host);
        Check(!Has(actor, read), "missing file clears roles");
        Reload(review);
        Game.IsOnMenu = true;
        Reload("{}");
        Check(!Has(actor, read), "menu blocks use");
        Game.IsOnMenu = false;
        Check(Has(actor, read), "menu blocked reload");
        Game.ActiveScene = new Scene();
        Check(!Has(actor, read) && !access.Has(actor, read), "prior scene cannot grant");
        Game.ActiveScene = scene;
        access.Dispose();
        Check(!Has(actor, read) && !access.Has(actor, read), "disposed access denies");
        Check(Log.Lines.Skip(logStart).All(line => !line.Contains(account.ToString()) && !line.Contains("simulated storage error")),
            "redacted staff diagnostics");
    }
}
