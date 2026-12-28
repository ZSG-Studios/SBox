using System.Text.Json;

public sealed partial class GameManager
{
    public static void CheckCharter(string raw, string id, string text, string other, string valid, string mixed)
    {
        var item = JsonSerializer.Deserialize<LawTemplateResource>(raw);
        var ferry = JsonSerializer.Deserialize<LawTemplateResource>(other);
        Check(LawTemplateCatalog.TryBuild([item, ferry], out var catalog, out _)
            && catalog.Single(t => t.Id == id).SuggestedText == text, "generated charter round trip " + text.Length);
        var approvals = new LawTemplateApprovals();
        var definitions = catalog.Select(t => (t.Id, t.SuggestedText));
        FileSystem.Data[LawTemplateApprovals.Path] = mixed;
        Check(!approvals.TryReload(definitions, out _) && !approvals.IsAllowed(id, text), "mixed charter rejects exact row too");
        FileSystem.Data[LawTemplateApprovals.Path] = valid;
        Check(approvals.TryReload(definitions, out _) && approvals.IsAllowed(id, text)
            && !approvals.IsAllowed(ferry.TemplateId, ferry.SuggestedText), "corrected charter approval " + text.Length);
    }

    private readonly List<(Connection,Guid,Guid,string,string,string)> lawChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveLawChoices(Guid recipient,Guid request,string first,string second,string third,bool capture = true) =>
        lawChoices.Add((Rpc.Recipient,recipient,request,first,second,third));

    public static void CheckLaws(string arcade, string ferry, string review, string limits)
    {
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.ExerciseLaws(JsonSerializer.Deserialize<LawTemplateResource>(arcade),
            JsonSerializer.Deserialize<LawTemplateResource>(ferry), review, limits);
    }

    private void ExerciseLaws(LawTemplateResource arcade, LawTemplateResource ferry, string review, string limits)
    {
        const string approvals = LawTemplateApprovals.Path;
        const string policy = LawConfig.Path;
        var host = new Connection { IsHost = true };
        var peer = new Connection { SteamId = 903 };
        var data = FileSystem.Data;
        Connection.All.Clear();
        Connection.All.AddRange([owner, peer]);
        ResourceLibrary.Mounted = [ferry, arcade];
        RealTime.NowDouble = 100;
        data[policy] = limits;

        Check(LawPolicy.Defaults.AnnounceEnactment && LawPolicy.Parse("{}").AnnounceEnactment
            && JsonSerializer.Deserialize<JsonElement>(limits).GetProperty("AnnounceEnactment").GetBoolean(),
            "law example and omitted announcement setting match default");
        string Read(Connection caller, int page = 1, double elapsed = 0.25)
        {
            Time.NowDouble += elapsed;
            Rpc.Caller = caller;
            return CaptureRead(caller, () => BrowseLaws(page));
        }
        string Lookup(Connection caller, string id, double elapsed = 0.25)
        {
            Time.NowDouble += elapsed;
            Rpc.Caller = caller;
            return CaptureRead(caller, () => ReadLawById(id));
        }
        void Choices(Connection caller,int page,string first = "",string second = "",string third = "")
        {
            var before = (replies.Count,notices.Count,lastEnactment);
            var enacted = activeLaws.ToArray();
            var offset = lawChoices.Count;
            var nonce = Guid.NewGuid();
            Rpc.Caller = caller;
            Time.NowDouble += 0.25;
            ReadLawChoices(1,Guid.Empty);
            ReadLawChoices(0,nonce);
            ReadLawChoices(10000,nonce);
            ReadLawChoices(page,nonce);
            ReadLawChoices(page,Guid.NewGuid());
            Check((first == null ? lawChoices.Count == offset :
                lawChoices.Skip(offset).Single() == (caller,caller.Id,nonce,first,second,third))
                && before == (replies.Count,notices.Count,lastEnactment) && activeLaws.SequenceEqual(enacted)
                && Rpc.Recipient == null,"current reader receives only enacted law IDs with empty padding");
        }
        void PreviewLaw(string id,string expected,Connection caller = null)
        {
            var offset = Log.Lines.Count;
            var current = lawLimits.Current;
            var before = (lastEnactment,notices.Count,replies.Count);
            var enacted = activeLaws.ToArray();
            CheckLaw(caller ?? host,id);
            Check((expected == null ? Log.Lines.Count == offset : Log.Lines.Skip(offset).Single().StartsWith(expected,StringComparison.Ordinal))
                && ReferenceEquals(current,lawLimits.Current) && before == (lastEnactment,notices.Count,replies.Count)
                && activeLaws.SequenceEqual(enacted),"operator law preview leaves policy and enactments unchanged " + id);
        }
        void Reject(string label, string id = null, Connection caller = null)
        {
            var prior = activeLaws.ToArray();
            var count = notices.Count;
            var last = lastEnactment;
            EnactLaw(caller ?? host, id ?? arcade.TemplateId);
            Check(activeLaws.SequenceEqual(prior) && notices.Count == count && lastEnactment == last, label);
        }
        void Approve(params LawTemplateResource[] items) =>
            data[approvals] = JsonSerializer.Serialize(items.ToDictionary(i => i.TemplateId, i => new { i.SuggestedText }));

        Check(Read(owner) == null && OpenProfile(owner) && OpenProfile(peer), "law read requires ready caller");
        Check(Read(owner) == "No active laws.", "mount alone cannot enact");
        Reject("no law approval");
        data[approvals] = review;
        Reject("player cannot enact", caller: owner);
        Application.IsDedicatedServer = false;
        Reject("dedicated laws only");
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        Reject("law mutation requires host process");
        Networking.IsHost = true;
        Game.IsOnMenu = true;
        Reject("no enactment from menu");
        Game.IsOnMenu = false;
        data["darkrp/settings.json"] = """{"Modules":{"Characters":false}}""";
        RpConfig.ReloadCommand(host);
        Reject("characters gate blocks enactment");
        Choices(owner,1,null);
        Check(Read(owner) == null, "characters gate blocks private law reads");
        data["darkrp/settings.json"] = "{}";
        RpConfig.ReloadCommand(host);
        data[approvals] = "{";
        Reject("invalid law approval file");
        data[approvals] = review;
        Reject("unapproved template", ferry.TemplateId);
        Reject("exact law ID required", arcade.TemplateId.ToUpperInvariant());
        ResourceLibrary.Mounted = [arcade, arcade];
        Reject("duplicate template blocks discovery");
        var edited = new LawTemplateResource { TemplateId = arcade.TemplateId, SuggestedText = arcade.SuggestedText + "!" };
        ResourceLibrary.Mounted = [edited, ferry];
        PreviewLaw(arcade.TemplateId,"Law unavailable. Cannot load " + approvals + ". SuggestedText changed for " + arcade.TemplateId);
        Reject("punctuation change requires approval");
        ResourceLibrary.Mounted = [arcade, ferry];
        data[policy] = """{"MaxTextLength":5}""";
        Reject("approved wording exceeds text limit");
        data[policy] = limits;
        data["darkrp/settings.json"] = """{"Modules":{"Law":false}}""";
        RpConfig.ReloadCommand(host);
        Reject("law pause blocks otherwise eligible enactment");
        data["darkrp/settings.json"] = "{}";
        RpConfig.ReloadCommand(host);
        EnactLaw(host, arcade.TemplateId);
        Check(notices.Single() == $"New law|{arcade.TemplateId}: {arcade.SuggestedText}"
            && activeLaws.Single().SuggestedText == arcade.SuggestedText, "one enactment announcement");
        Check(Read(owner) == $"Law 1/1 ({arcade.TemplateId})\n{arcade.SuggestedText}"
            && Read(owner, elapsed: 0) == null && Read(peer, 0) == "Use rp_laws 1 through 1.", "private law and per-caller throttle");
        data["darkrp/settings.json"] = """{"Modules":{"Law":false}}""";
        RpConfig.ReloadCommand(host);
        RepealLaw(host, arcade.TemplateId);
        Check(Read(owner) == null && Lookup(owner, arcade.TemplateId) == null && SnapshotLaws().Length == 0 && activeLaws.Count == 1 && notices.Count == 1,
            "law pause hides current laws and blocks repeal without deleting state");
        data["darkrp/settings.json"] = "{}";
        RpConfig.ReloadCommand(host);
        Check(SnapshotLaws().Single().Id == arcade.TemplateId && Read(owner).EndsWith(arcade.SuggestedText),
            "reenabled law API and command recover the same law");
        Approve(arcade, ferry);
        RealTime.NowDouble = 159.999;
        PreviewLaw(ferry.TemplateId,"Wait for the law cooldown.");
        Reject("law cooldown before boundary", ferry.TemplateId);
        RealTime.NowDouble = 160;
        PreviewLaw(ferry.TemplateId,null,peer);
        PreviewLaw(ferry.TemplateId,"Law eligible now. No law enacted. rp_law_enact checks eligibility again.");
        Approve(arcade);
        Reject("enactment rechecks approval withdrawn after successful preview",ferry.TemplateId);
        Approve(arcade,ferry);
        data.Remove(policy);
        PreviewLaw(ferry.TemplateId,"Law unavailable. Cannot load " + policy + ". Missing law policy file.");
        data[policy] = limits;
        Reject("already enacted ID");
        var copy = new LawTemplateResource { TemplateId = "reedport.copy", SuggestedText = arcade.SuggestedText };
        ResourceLibrary.Mounted = [copy, arcade, ferry];
        Approve(copy, arcade, ferry);
        PreviewLaw(copy.TemplateId,"Law already active or active law limit reached.");
        Reject("same wording under another ID", copy.TemplateId);
        data[policy] = """{"MaxActiveLaws":1}""";
        PreviewLaw(ferry.TemplateId,"Law already active or active law limit reached.");
        Reject("active law capacity", ferry.TemplateId);
        data[policy] = """{"MaxActiveLaws":2,"MaxTextLength":0}""";
        PreviewLaw(ferry.TemplateId,"Law unavailable. Cannot load " + policy + ".");
        Reject("invalid partial policy blocks enactment", ferry.TemplateId);
        data[policy] = limits;
        EnactLaw(host, ferry.TemplateId);
        Check(notices.Count == 2 && Read(peer, 2) == $"Law 2/2 ({ferry.TemplateId})\n{ferry.SuggestedText}",
            "cooldown boundary and enactment order");
        Check(Lookup(peer, ferry.TemplateId, 0) == null
            && Lookup(owner, ferry.TemplateId, 0) == $"Law 2/2 ({ferry.TemplateId})\n{ferry.SuggestedText}"
            && Read(owner, elapsed: 0) == null && Lookup(peer, arcade.TemplateId.ToUpperInvariant()) == "Law is not active.",
            "exact law and page share a per-reader cooldown in both directions");
        ResourceLibrary.Mounted = [edited];
        Check(Read(owner) == $"Law 1/2 ({arcade.TemplateId})\n{arcade.SuggestedText}", "active text frozen after edit");
        ResourceLibrary.Mounted = [];
        data[approvals] = "{}";
        RepealLaw(owner, arcade.TemplateId);
        Check(activeLaws.Count == 2 && notices.Count == 2, "player cannot repeal after unload");
        RepealLaw(host, arcade.TemplateId);
        Check(notices.Last() == $"Law repealed|{arcade.TemplateId}: {arcade.SuggestedText}"
            && Read(owner) == $"Law 1/1 ({ferry.TemplateId})\n{ferry.SuggestedText}", "host repeal after unload compacts pages");
        RepealLaw(host, arcade.TemplateId);
        Check(Lookup(owner, arcade.TemplateId) == "Law is not active."
            && Lookup(peer, ferry.TemplateId) == $"Law 1/1 ({ferry.TemplateId})\n{ferry.SuggestedText}",
            "repealed ID never resolves to renumbered law after unload");
        Check(notices.Count == 3 && activeLaws.Count == 1, "duplicate repeal ignored");
        RepealLaw(host, ferry.TemplateId);
        Check(Read(peer) == "No active laws." && notices.Count == 4, "last unloaded law removed");
        ResourceLibrary.Mounted = [arcade, ferry];
        Approve(arcade, ferry);
        RealTime.NowDouble += 60;
        data[policy] = """{"AnnounceEnactment":"false"}""";
        Reject("announcement setting requires boolean");
        data[policy] = """{"AnnounceEnactment":false}""";
        EnactLaw(host, arcade.TemplateId);
        var expected = $"Law 1/1 ({arcade.TemplateId})\n{arcade.SuggestedText}";
        Check(notices.Count == 4 && Read(owner) == expected && Lookup(peer, arcade.TemplateId) == expected,
            "quiet enactment preserves page and exact private lookup");
        Reject("quiet enactment still starts cooldown", ferry.TemplateId);
        RepealLaw(host, arcade.TemplateId);
        Check(notices.Count == 5 && notices.Last() == $"Law repealed|{arcade.TemplateId}: {arcade.SuggestedText}"
            && Lookup(peer, arcade.TemplateId) == "Law is not active.", "quiet enactment preserves public repeal");
        data[policy] = limits;
        string Index(int page)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = peer;
            return CaptureRead(peer, () => BrowseLawIndex(page));
        }
        void OperatorPage(Action<Connection,int> list,int page,params string[] expected)
        {
            var offset = Log.Lines.Count;
            var state = (lastEnactment,notices.Count,replies.Count,lawLimits.Current);
            var snapshot = activeLaws.ToArray();
            list(peer,page);
            Check(Log.Lines.Count == offset,"remote law list stays silent");
            list(host,page);
            Check(Log.Lines.Skip(offset).SequenceEqual(expected) && state == (lastEnactment,notices.Count,replies.Count,lawLimits.Current)
                && activeLaws.SequenceEqual(snapshot),"operator law list preserves active state " + page);
        }
        OperatorPage(ListActiveLaws,1,"No active laws.");
        Check(Index(1) == "No active laws.", "empty law index");
        Choices(peer,1);
        var laws = new[] { "z", "y", "x", "w", "v" }.Select(key => new LawTemplateResource
            { TemplateId = "reedport." + key, SuggestedText = "Keep path " + key + " open." }).ToArray();
        ResourceLibrary.Mounted = laws;
        Approve(laws);
        foreach (var law in laws)
        {
            RealTime.NowDouble += 60;
            EnactLaw(host, law.TemplateId);
        }
        var announcements = notices.Count;
        var lawOrder = activeLaws.ToArray();
        void RetireLawText(Func<string> read, Action change, string scenario)
        {
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,peer),"law text targets the requesting player");
                change();
            };
            try
            {
                Check(read() == null && Rpc.OnNextRecipient == null && notices.Count == announcements,
                    "suppress obsolete private law text " + scenario);
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                activeLaws.Clear();
                activeLaws.AddRange(lawOrder);
            }
        }
        RetireLawText(() => Index(1),() => activeLaws.Reverse(0,2),"reordered first page");
        RetireLawText(() => Index(2),() => activeLaws.RemoveAt(0),"earlier repeal");
        activeLaws.Clear();
        RetireLawText(() => Index(1),() => activeLaws.Add(lawOrder[0]),"empty list filled");
        activeLaws.RemoveAt(4);
        RetireLawText(() => Index(2),() => activeLaws.Add(lawOrder[4]),"page becomes available");
        activeLaws.RemoveAt(4);
        RetireLawText(() => Lookup(peer,lawOrder[4].Id),() => activeLaws.Add(lawOrder[4]),"missing ID enacted");
        var lawAdmission = sessions[peer.Id];
        var lawRoute = lawAdmission.Route;
        var lawTicket = lawRoute.Ticket;
        var priorLawReads = readerCalls.Count;
        RetireLawText(() => Read(peer),() => activeLaws[0] = new LawTemplate(laws[0]),"same-ID replacement during detail");
        RetireLawText(() => Lookup(peer,lawOrder[0].Id),lawRoute.Cancel,"same route rotates ticket");
        Check(ReferenceEquals(lawAdmission.Route,lawRoute) && lawRoute.Ticket != lawTicket,"retire only the delivery ticket");
        try
        {
            RetireLawText(() => Lookup(peer,lawOrder[0].Id),() => sessions[peer.Id] = new Session { Owner = peer },
                "same player replaces admission");
        }
        finally { sessions[peer.Id] = lawAdmission; }
        Check(readerCalls.Count == priorLawReads && Lookup(peer,lawOrder[0].Id) == "Law 1/5 (reedport.z)\nKeep path z open."
            && readerCalls.Count == priorLawReads + 1 && readerCalls.Last().Ticket == lawRoute.Ticket,
            "fresh exact detail delivers once on the current ticket after retired reads");
        Check(Index(1) == "Law index 1/2: 1. reedport.z, 2. reedport.y, 3. reedport.x, 4. reedport.w. Next: rp_law_index 2."
            && Lookup(peer, "reedport.v", 0) == null && Index(2) == "Law index 2/2: 5. reedport.v."
            && Index(int.MaxValue) == "Use rp_law_index 1 through 2." && notices.Count == announcements,
            "private law index lists four IDs in enactment order and one final row");
        data["darkrp/settings.json"] = """{"Modules":{"Law":false}}""";
        RpConfig.ReloadCommand(host);
        Check(Index(1) == null, "disabled law index suppressed");
        Choices(peer,1,null);
        data["darkrp/settings.json"] = "{}";
        RpConfig.ReloadCommand(host);
        Choices(peer,1,"reedport.z","reedport.y","reedport.x");
        Check(Lookup(peer,"reedport.z",0) == null,"law choices share exact lookup cooldown");
        Choices(peer,2,"reedport.w","reedport.v");
        Choices(peer,3);
        Choices(new Connection { Id = peer.Id, SteamId = peer.SteamId },1,null);
        RepealLaw(host, "reedport.z");
        Choices(peer,1,"reedport.y","reedport.x","reedport.w");
        Choices(peer,2,"reedport.v");
        Check(Index(2) == "Use rp_law_index 1 through 1."
            && Index(1) == "Law index 1/1: 1. reedport.y, 2. reedport.x, 3. reedport.w, 4. reedport.v."
            && Lookup(peer, "reedport.z") == "Law is not active."
            && Lookup(peer, "reedport.v") == "Law 4/4 (reedport.v)\nKeep path v open.",
            "law index and exact lookup agree after earlier repeal");
        var extras = "acebd".Select(key => new LawTemplateResource
            { TemplateId = "reedport." + key, SuggestedText = "Keep path " + key + " open." }).ToArray();
        var approved = laws.Skip(1).Concat(extras).ToArray();
        ResourceLibrary.Mounted = approved.Append(laws[0]);
        Approve();
        OperatorPage(ListLawTemplates,1,"No approved law templates.");
        Approve(approved);
        const string templateHeader = "Approved law templates · 9 total · Page ";
        const string templateHint = "/2 · Check eligibility with rp_law_check <id>.";
        OperatorPage(ListLawTemplates,1,[templateHeader+"1"+templateHint,
            .. "abcde".Select(key => $"reedport.{key} · Not enacted"),
            .. "vwx".Select(key => $"reedport.{key} · Enacted")]);
        OperatorPage(ListLawTemplates,2,templateHeader+"2"+templateHint,"reedport.y · Enacted");
        OperatorPage(ListLawTemplates,0,"Choose a law template page from 1 to 2.");
        var selectedSettings = RpConfig.Current;
        IEnumerable<LawTemplateResource> LoseLawSettings()
        {
            typeof(RpConfig).GetProperty(nameof(RpConfig.Current)).SetValue(null,null);
            foreach (var row in approved) yield return row;
        }
        ResourceLibrary.Mounted = LoseLawSettings();
        try
        {
            OperatorPage(ListLawTemplates,1);
            Check(RpConfig.Current == null,"settings retired during template discovery");
        }
        finally { typeof(RpConfig).GetProperty(nameof(RpConfig.Current)).SetValue(null,selectedSettings); }
        var revised = new LawTemplateResource { TemplateId = "reedport.y", SuggestedText = "Updated wording." };
        ResourceLibrary.Mounted = approved.Skip(1).Append(revised);
        OperatorPage(ListLawTemplates,1,"Law templates unavailable. Check mounted templates and exact wording approvals.");
        Approve(approved.Skip(1).Append(revised).ToArray());
        OperatorPage(ListLawTemplates,2,templateHeader+"2"+templateHint,"reedport.y · Enacted with different wording");
        foreach (var extra in extras)
        {
            RealTime.NowDouble += 60;
            EnactLaw(host,extra.TemplateId);
        }
        var discoveries = 0;
        IEnumerable<LawTemplateResource> NoMounts()
        {
            discoveries++;
            yield break;
        }
        ResourceLibrary.Mounted = NoMounts();
        data.Remove(approvals);
        data["darkrp/settings.json"] = """{"Modules":{"Characters":false}}""";
        RpConfig.ReloadCommand(host);
        OperatorPage(ListActiveLaws,2,"Active laws · 9 total · Page 2/2 · Repeal with rp_law_repeal <id>.","reedport.d · rp_laws 9");
        OperatorPage(ListActiveLaws,3,"Choose an active law page from 1 to 2.");
        RepealLaw(host,"reedport.y");
        OperatorPage(ListActiveLaws,1,["Active laws · 8 total · Page 1/1 · Repeal with rp_law_repeal <id>.",
            .. "xwvacebd".Select((key,index) => $"reedport.{key} · rp_laws {index+1}")]);
        data["darkrp/settings.json"] = """{"Modules":{"Law":false}}""";
        RpConfig.ReloadCommand(host);
        OperatorPage(ListActiveLaws,1);
        Check(discoveries == 0,"active orphan listing and repeal never discover templates");
        data["darkrp/settings.json"] = "{}";
        RpConfig.ReloadCommand(host);
        ResourceLibrary.Mounted = laws;
        Approve(laws);
        Connection.All.Remove(peer);
        Choices(peer,1,null);
        Check(Read(peer) == null && Lookup(peer, ferry.TemplateId) == null, "departed reader receives nothing");
    }
}
