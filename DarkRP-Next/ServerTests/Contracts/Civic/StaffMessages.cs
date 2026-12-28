public sealed partial class GameManager
{
    private readonly List<(Connection Target, string Message)> staffInbox = [];
    private readonly List<(Connection Filter,Guid Recipient,Guid Request,int MaxLength,int RemainingMs)> sendLimitReplies = [];
    private void ReceiveStaffSendLimits(Guid recipient,Guid request,int maxLength,int remainingMs) =>
        sendLimitReplies.Add((Rpc.Recipient,recipient,request,maxLength,remainingMs));
    private readonly List<(Connection,Guid,Guid,bool)> draftResults = [];
    private void ReceiveStaffDraftResult(Guid recipient,Guid request,bool accepted) =>
        draftResults.Add((Rpc.Recipient,recipient,request,accepted));
    private Action afterStaffDelivery;
    private void ReceiveStaffMessage(Guid recipient, string text)
    {
        if (Rpc.Recipient?.Id != recipient) throw new Exception("staff filter mismatch");
        staffInbox.Add((Rpc.Recipient, text));
        var callback = afterStaffDelivery;
        afterStaffDelivery = null;
        callback?.Invoke();
    }

    public static void CheckStaffMessages()
    {
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.ExerciseStaffMessages();
    }

    private void ExerciseStaffMessages()
    {
        const long account = 76561198000000021;
        const string both = """{"staff":{"Members":["76561198000000021","76561198000000022"],"Capabilities":["drn.staff.message"]}}""";
        const string one = """{"staff":{"Members":["76561198000000021"],"Capabilities":["drn.staff.message"]}}""";
        const string policy = """{"Enabled":true,"MessageCooldownMilliseconds":2000}""";
        const string secret = "staff-only fixture";
        var host = new Connection { IsHost = true };
        Connection.All.Clear();
        Connection Join(long id)
        {
            var player = new Connection { SteamId = id };
            Connection.All.Add(player);
            if (!OpenProfile(player)) throw new Exception("staff profile");
            return player;
        }
        var a = Join(account);
        var b = Join(account + 1);
        var observer = Join(account + 2);
        var access = new StaffAccess(Scene);
        FileSystem.Data[ModerationRoles.Path] = both;
        void Coverage(string expected)
        {
            var index = Log.Lines.Count;
            var before = (replies.Count,staffInbox.Count,reportReplies.Count,staffMessagesLoaded,LocalStore.Writes.Count);
            var policyBefore = staffMessages.Current;
            var revision = access.AppliedRevision;
            var timers = lastStaffMessage.ToArray();
            StaffAccess.CoverageCommand(observer);
            var dedicated = Application.IsDedicatedServer;
            try
            {
                Application.IsDedicatedServer = false;
                StaffAccess.CoverageCommand(host);
            }
            finally { Application.IsDedicatedServer = dedicated; }
            Check(Log.Lines.Count == index,"coverage requires dedicated operator");
            StaffAccess.CoverageCommand(host);
            Check(Log.Lines.Skip(index).Single() == expected
                && before == (replies.Count,staffInbox.Count,reportReplies.Count,staffMessagesLoaded,LocalStore.Writes.Count)
                && ReferenceEquals(policyBefore,staffMessages.Current) && ReferenceEquals(revision,access.AppliedRevision)
                && lastStaffMessage.SequenceEqual(timers),"anonymous applied coverage without loading policies or messaging players");
        }
        Coverage("Applied staff assignments unavailable.");
        ((ISceneStartup)access).OnHostInitialize();
        const string gaps = "Active staff | Report read + resolve 0 (gap) | Audit 0 (gap) | Messaging ";
        Coverage(gaps + "policy not loaded");
        void Roles(string json)
        {
            FileSystem.Data[ModerationRoles.Path] = json;
            StaffAccess.ReloadCommand(host);
        }
        bool Send(Connection sender, string expected, params Connection[] targets)
        {
            Time.NowDouble += 0.25;
            staffInbox.Clear();
            SendStaffMessage(sender, expected == "invalid" ? "<b>" : secret);
            return Rpc.Recipient == null && staffInbox.Select(x => x.Target).SequenceEqual(targets)
                && staffInbox.All(x => expected == "ok" ? x.Message == $"Staff · {sender.SteamId.Value}\n{secret}"
                    : x.Message.Contains(expected == "invalid" ? "plain" : expected) && !x.Message.Contains(secret));
        }

        void FrenchRefusal(Connection who,string draft,string expected)
        {
            Time.NowDouble += 0.25;
            var prior = lastStaffMessage.ToArray();
            var ordinary = replies.Count;
            staffInbox.Clear();
            SendStaffMessage(who,draft,true);
            Check(staffInbox.Single() == (who,expected) && Rpc.Recipient == null && replies.Count == ordinary
                && lastStaffMessage.SequenceEqual(prior),"French refusal stays private without changing cooldown");
        }

        void Status(Connection caller,bool french,string expected)
        {
            Time.NowDouble += 0.25;
            var timestamps = lastStaffMessage.ToArray();
            var ordinary = replies.Count;
            staffInbox.Clear();
            ShowStaffMessageStatus(caller,french);
            Check(Rpc.Recipient == null && replies.Count == ordinary && lastStaffMessage.SequenceEqual(timestamps)
                && (expected is null ? staffInbox.Count == 0 : staffInbox.Single() == (caller,expected)),
                "staff status is caller-only and leaves accepted message timestamps unchanged");
        }
        string StaffDoctor()
        {
            var applied = staffMessages.Current;
            var snapshot = (staffMessagesLoaded,reviewPolicyRevision,replies.Count,staffInbox.Count,LocalStore.Writes.Count);
            var timers = lastStaffMessage.ToArray();
            var index = Log.Lines.Count;
            RpConfig.DoctorCommand(observer,"staff-messages");
            RpConfig.DoctorCommand(host,"staff-messages");
            Check(ReferenceEquals(applied,staffMessages.Current) && timers.SequenceEqual(lastStaffMessage)
                && snapshot == (staffMessagesLoaded,reviewPolicyRevision,replies.Count,staffInbox.Count,LocalStore.Writes.Count),
                "staff policy doctor never loads, sends or changes applied settings and deadlines");
            return Log.Lines.Skip(index).Single();
        }
        FileSystem.Data.Remove(StaffMessageConfig.Path);
        Check(ActiveStaffMessagePolicy() == null && StaffDoctor().EndsWith("Comparison pending. No loaded staff message policy."),
            "fresh missing staff policy has no active comparison");
        const string enabled = "Staff messaging: enabled | Maximum: 240 characters | Cooldown remaining: ";
        RealTime.NowDouble = 100;
        FileSystem.Data[StaffMessageConfig.Path] = "{";
        Check(StaffDoctor().StartsWith($"Invalid {StaffMessageConfig.Path}.") && !staffMessagesLoaded,
            "invalid preview does not consume first load");
        Check(Send(a, "disabled", a), "bad cold staff policy denies privately");
        CheckAccessRead(a,"Reports | Read: no | Resolve: no | Claim: no | Staff messages: no");
        FrenchRefusal(a,secret,"La messagerie du personnel est désactivée.");
        Status(a,false,"Staff messaging: disabled | Maximum: 240 characters | Cooldown remaining: 0 ms");
        FileSystem.Data[StaffMessageConfig.Path] = policy;
        Check(StaffDoctor().EndsWith("Active to proposed — Enabled False -> True, AllowReviewRequests False -> True, MessageCooldownMilliseconds 3000 -> 2000."),
            "enabled candidate compares effective review permission against loaded defaults");
        ReloadStaffMessages(observer);
        Check(Send(a, "disabled", a), "ordinary player cannot enable staff messaging");
        ReloadStaffMessages(host);
        const long localBase = 90071996842377216;
        var first = Join(localBase + 1);
        var second = Join(localBase + 2);
        foreach (var indexed in new[] { first, second })
        {
            Roles(one.Replace(account.ToString(),indexed.SteamId.Value.ToString()));
            Check(!Rp.Server.HasStaffCapability(indexed,"drn.staff.message")
                && Rp.Server.HasStaffCapability(b,"drn.staff.message") && Send(indexed,"denied",indexed),
                "indexed local staff assignment refused privately, previous roster retained");
        }
        Roles("""{"reader":{"Members":["76561198000000021"],"Capabilities":["drn.reports.read","drn.audit.read"]},"resolver":{"Members":["76561198000000022"],"Capabilities":["drn.reports.resolve","drn.staff.message"]}}""");
        Coverage("Active staff | Report read + resolve 0 (gap) | Audit 1 | Messaging 1");
        Roles("""{"reviewer":{"Members":["76561198000000021"],"Capabilities":["drn.reports.read","drn.reports.resolve","drn.audit.read","drn.staff.message"]}}""");
        Coverage("Active staff | Report read + resolve 1 | Audit 1 | Messaging 1");
        a.IsActive = false;
        try { Coverage(gaps + "0 (gap)"); }
        finally { a.IsActive = true; }
        var position = Connection.All.IndexOf(a);
        Connection.All.Remove(a);
        try { Coverage(gaps + "0 (gap)"); }
        finally { Connection.All.Insert(position,a); }
        Roles(both);
        Coverage(gaps + "2");
        Status(observer,true,"Accès à la messagerie du personnel refusé.");
        FrenchRefusal(observer,secret,"Accès à la messagerie du personnel refusé.");
        const string limits = "Utilisez de 1 à 240 unités UTF-16 de texte brut et attendez 2000 ms entre deux messages.";
        var boundary = new string('x',238) + "\U0001F33F";
        FrenchRefusal(a,boundary+"x",limits);
        Check(Send(observer, "denied", observer), "observer denied privately");
        CheckAccessRead(a,"Signalements | Lecture : non | Résolution : non | Prise en charge : non | Messages au personnel : oui",true);
        Status(a,false,enabled + "0 ms");
        Check(Send(a, "invalid", a), "invalid text never relayed");
        FileSystem.Data[ChatTimeoutConfig.Path] = """{"76561198000000021":"2099-01-01T00:00:00Z"}""";
        Check(chatTimeouts.TryReload(out _) && chatTimeouts.IsTimedOut(account,DateTimeOffset.UtcNow),
            "staff sender has an active public timeout");
        PauseChat(host,"76561198000000021",1);
        Check(chatTimeouts.Resume(account,DateTimeOffset.UtcNow),"dedicated operator can temporarily pause staff");
        PauseChat(host,"76561198000000021",1);
        Check(Send(a, "ok", a, b), "only current staff receive sender identity and text during a public pause");
        ResumeChat(host,"76561198000000021");
        FileSystem.Data.Remove(ChatTimeoutConfig.Path);
        Status(a,true,"Messagerie du personnel : activée | Maximum : 240 unités UTF-16 | Délai restant : 2000 ms");
        Status(b,false,enabled + "0 ms");
        FrenchRefusal(a,secret,limits);
        Time.NowDouble += 0.25;
        staffInbox.Clear();
        SendStaffMessage(b,boundary,true);
        Check(Rpc.Recipient == null && staffInbox.Select(x => x.Target).SequenceEqual([a,b])
            && staffInbox.All(x => x.Message == $"Staff · {b.SteamId.Value}\n{boundary}"),
            "independent sender timestamps and unchanged staff relay at 240 UTF-16 units");
        Check(Send(a, "wait", a), "staff cooldown private");
        Connection.All.Remove(a);
        CloseProfile(a);
        var back = Join(account);
        Check(Send(a, "ok"), "departed staff sender ignored");
        Status(a,false,null);
        RealTime.NowDouble = 101.999;
        Status(back,false,enabled + "1 ms");
        Check(Send(back, "wait", back), "reconnect retains account cooldown");
        FileSystem.Data[StaffMessageConfig.Path] = "{";
        ReloadStaffMessages(host);
        RealTime.NowDouble = 102;
        Status(back,false,enabled + "0 ms");
        Check(Send(back, "ok", b, back), "failed reload preserves exact deadline and new recipient");
        var retainedPolicy = staffMessages.Current;
        FileSystem.Data.Remove(StaffMessageConfig.Path);
        Check(StaffDoctor() == $"Missing {StaffMessageConfig.Path}. Reload would be rejected. Use {{}} to restore defaults.",
            "removed custom policy is not a request to reset");
        ReloadStaffMessages(host);
        Check(ReferenceEquals(retainedPolicy,ActiveStaffMessagePolicy()),"failed missing reload preserves applied instance");
        const string proposedLimits = """{"Enabled":true,"AllowReviewRequests":false,"MaxMessageLength":120,"MessageCooldownMilliseconds":4000}""";
        FileSystem.Data[StaffMessageConfig.Path] = proposedLimits;
        Check(StaffDoctor().EndsWith("Active to proposed — AllowReviewRequests True -> False, MaxMessageLength 240 -> 120, MessageCooldownMilliseconds 2000 -> 4000."),
            "candidate compares with retained custom limits after rejected replacement");
        FileSystem.Data[StaffMessageConfig.Path] = """{"Enabled":true,"MessageCooldownMilliseconds":4000}""";
        ReloadStaffMessages(host);
        Check(StaffDoctor().EndsWith("No effective staff message policy changes."),"successful reload replaces comparison baseline");
        FileSystem.Data[StaffMessageConfig.Path] = proposedLimits;
        Check(StaffDoctor().EndsWith("Active to proposed — AllowReviewRequests True -> False, MaxMessageLength 240 -> 120."),
            "repeated preview uses the new cooldown baseline");
        FileSystem.Data[StaffMessageConfig.Path] = """{"Enabled":true,"MessageCooldownMilliseconds":4000}""";
        RealTime.NowDouble = 104;
        Status(back,false,enabled + "2000 ms");
        Check(Send(back, "wait", back), "new interval uses prior accepted send");
        RealTime.NowDouble = 106;
        afterStaffDelivery = () => Roles(one);
        Check(Send(b, "ok", b), "sender revoked mid-delivery stops remaining sends");
        Check(Send(b, "denied", b), "revoked sender denied on next request");
        Roles(both);
        const string senderOnly = """{"staff":{"Members":["76561198000000022"],"Capabilities":["drn.staff.message"]}}""";
        afterStaffDelivery = () => Roles(senderOnly);
        RealTime.NowDouble = 110;
        Check(Send(b, "ok", b), "recipient revoked mid-delivery excluded");
        Roles(both);
        RealTime.NowDouble = 114;
        var reachedStaffFilter = false;
        afterStaffDelivery = () => Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,back),"second staff filter targets the authorized peer");
            reachedStaffFilter = true;
            Roles(senderOnly);
        };
        try
        {
            Check(Send(b,"ok",b) && reachedStaffFilter && !Rp.Server.HasStaffCapability(back,"drn.staff.message")
                && lastStaffMessage[b.SteamId.Value] == RealTime.NowDouble,
                "grant lost inside recipient filter suppresses peer text while retaining the accepted sender delivery");
        }
        finally { afterStaffDelivery = null; Rpc.OnNextRecipient = null; Roles(both); }
        RealTime.NowDouble += 4;
        Check(Send(b, "ok", b, back), "restored membership on next send");
        const string settings = "darkrp/settings.json";
        var original = FileSystem.Data[settings];
        FileSystem.Data[settings] = """{"Modules":{"Moderation":false}}""";
        RpConfig.ReloadCommand(host);
        RealTime.NowDouble += 4;
        Coverage("Staff coverage disabled. Characters and Moderation must both be enabled.");
        Check(!Rp.Server.HasStaffCapability(b,"drn.staff.message") && Send(b,"ok"),
            "moderation pause hides grants and suppresses private delivery");
        FileSystem.Data[settings] = original;
        RpConfig.ReloadCommand(host);
        Check(Send(b,"ok",b,back), "restored moderation uses existing assignments");
        Check(staffMessages.Current.AllowReviewRequests && !StaffMessagePolicy.Defaults.AllowReviewRequests
            && !StaffMessagePolicy.Parse("""{"AllowReviewRequests":true,"Enabled":false}""").AllowReviewRequests,
            "review requests default on only with staff messaging enabled");
        FileSystem.Data[StaffMessageConfig.Path] = """{"AllowReviewRequests":false,"Enabled":true}""";
        ReloadStaffMessages(host);
        var chatOnly = staffMessages.Current;
        Check(chatOnly.Enabled && !chatOnly.AllowReviewRequests,"explicit opt-out survives subsequent Enabled field");
        foreach (var invalidReview in new[] { """{"AllowReviewRequests":true,"AllowReviewRequests":false}""",
            """{"allowReviewRequests":true}""", """{"AllowReviewRequests":null}""",
            """{"AllowReviewRequests":1}""", """{"AllowReviewRequests":"false"}""" })
        {
            FileSystem.Data[StaffMessageConfig.Path] = invalidReview;
            ReloadStaffMessages(host);
            Check(ReferenceEquals(chatOnly,staffMessages.Current),"invalid review configuration retains chat-only policy");
        }
        RealTime.NowDouble += 4;
        Check(Send(b,"ok",b,back),"review opt-out leaves ordinary staff delivery available");
        CheckAccessSnapshot(b,(false,false,true,false));
        staffInvalidations.Clear();
        FileSystem.Data[StaffMessageConfig.Path] = "{";
        ReloadStaffMessages(host);
        Roles("{");
        Check(staffInvalidations.Count == 0,"rejected message and role policies leave the applied snapshot current");
        Roles(one);
        Check(staffInvalidations.Single() == (b,b.Id),"revocation invalidates a message-only recipient exactly once");
        CheckAccessSnapshot(b,(false,false,false,false));
        Roles(both);
        CheckAccessSnapshot(b,(false,false,true,false));
        staffInvalidations.Clear();
        FileSystem.Data[StaffMessageConfig.Path] = "{}";
        ReloadStaffMessages(host);
        Check(staffInvalidations.Single() == (b,b.Id),"successful policy reset invalidates the prior message-only snapshot");
        CheckAccessSnapshot(b,(false,false,false,false));
        Check(Send(b, "disabled", b), "policy reset disables delivery");
        Coverage(gaps + "disabled");
        void SendLimits(Connection who,int? maximum,int wait,bool french = false)
        {
            var token = Guid.NewGuid();
            var offset = sendLimitReplies.Count;
            var before = (staffInbox.Count,replies.Count,notices.Count,LocalStore.Writes.Count);
            var feedback = reportReplies.Count;
            var timestamps = lastStaffMessage.ToArray();
            Time.NowDouble += 0.25;
            ShowStaffSendLimits(who,Guid.Empty,french);
            ShowStaffSendLimits(who,token,french);
            ShowStaffSendLimits(who,Guid.NewGuid(),french);
            ShowStaffSendLimits(who,Guid.NewGuid(),french);
            Check((maximum == null ? sendLimitReplies.Count == offset :
                sendLimitReplies.Skip(offset).Single() == (who,who.Id,token,maximum.Value,wait))
                && (maximum == null ? reportReplies.Count == feedback :
                    reportReplies.Skip(feedback).SequenceEqual([(who,who.Id,ReportBusyReply,Guid.Empty)]))
                && before == (staffInbox.Count,replies.Count,notices.Count,LocalStore.Writes.Count)
                && Rpc.Recipient == null && lastStaffMessage.SequenceEqual(timestamps),
                "typed send limits are private, throttled and do not spend the message cooldown");
        }
        SendLimits(b,240,-1);
        FileSystem.Data[StaffMessageConfig.Path] = proposedLimits;
        ReloadStaffMessages(host);
        RealTime.NowDouble += 5;
        SendLimits(a,null,0);
        SendLimits(new Connection { Id = b.Id, SteamId = b.SteamId },null,0);
        var limitsAdmission = sessions[b.Id];
        var limitsSuccessor = new Session { Owner = b };
        var limitsOutput = (sendLimitReplies.Count,staffInbox.Count,replies.Count,notices.Count,reportReplies.Count,LocalStore.Writes.Count);
        var limitsClocks = lastStaffMessage.ToArray();
        var limitsSnapshots = staffSnapshotAdmissions.ToArray();
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,b),"send limits select the current staff sender");
            sessions[b.Id] = limitsSuccessor;
        };
        try
        {
            ShowStaffSendLimits(b,Guid.NewGuid(),true);
            Check(ReferenceEquals(sessions[b.Id],limitsSuccessor) && Rpc.Recipient == null
                && limitsOutput == (sendLimitReplies.Count,staffInbox.Count,replies.Count,notices.Count,reportReplies.Count,LocalStore.Writes.Count)
                && lastStaffMessage.SequenceEqual(limitsClocks) && staffSnapshotAdmissions.SequenceEqual(limitsSnapshots),
                "replaced admission receives no limits or registration and spends no message cooldown");
        }
        finally { Rpc.OnNextRecipient = null; sessions[b.Id] = limitsAdmission; }
        SendLimits(b,120,0,true);
        var shortened = new string('x',118) + "\U0001F33F";
        FrenchRefusal(b,shortened+"x","Utilisez de 1 à 120 unités UTF-16 de texte brut et attendez 4000 ms entre deux messages.");
        Time.NowDouble += 0.25;
        staffInbox.Clear();
        SendStaffMessage(b,shortened);
        Check(staffInbox.Select(row => row.Target).SequenceEqual(new[] { b,back }) && Rpc.Recipient == null
            && staffInbox.All(row => row.Message == $"Staff · {b.SteamId.Value}\n{shortened}"),
            "exact shortened UTF-16 boundary sends the original supplementary character");
        var acceptedAt = RealTime.NowDouble;
        RealTime.NowDouble = acceptedAt + 3;
        Rpc.OnNextRecipient = _ => RealTime.NowDouble = acceptedAt + 3.5;
        try { SendLimits(b,120,500); }
        finally { Rpc.OnNextRecipient = null; }
        RealTime.NowDouble = acceptedAt + 3.9995;
        SendLimits(b,120,1);
        RealTime.NowDouble = acceptedAt - 1;
        SendLimits(b,120,-1);
        RealTime.NowDouble = acceptedAt + 4;
        SendLimits(b,120,0);
        staffInbox.Clear();
        Time.NowDouble += 0.25;
        var draftToken = Guid.NewGuid();
        SendStaffDraft(b,secret,false,Guid.Empty);
        SendStaffDraft(new Connection { Id = b.Id, SteamId = b.SteamId },secret,false,draftToken);
        Check(draftResults.Count == 0 && staffInbox.Count == 0,"invalid or retired admission cannot send a draft");
        SendStaffDraft(b,secret,false,draftToken);
        var sentText = $"Staff · {b.SteamId.Value}\n{secret}";
        Check(draftResults.Single() == (b,b.Id,draftToken,true)
            && staffInbox.SequenceEqual(new[] { (b,sentText),(back,sentText) }) && Rpc.Recipient == null,
            "one private acceptance and one message per eligible staff member");
        staffInbox.Clear();
        Time.NowDouble += 0.25;
        var refusedToken = Guid.NewGuid();
        SendStaffDraft(b,secret,true,refusedToken);
        Check(draftResults.Count == 2 && draftResults.Last() == (b,b.Id,refusedToken,false)
            && staffInbox.Single() == (b,"Utilisez de 1 à 120 unités UTF-16 de texte brut et attendez 4000 ms entre deux messages.")
            && Rpc.Recipient == null,"cooldown refusal returns only the new nonce and private guidance without echo");
        staffInvalidations.Clear();
        FileSystem.Data[StaffMessageConfig.Path] = "{}";
        ReloadStaffMessages(host);
        Check(staffInvalidations.Single() == (b,b.Id),"policy reset retires only the current sender's limits");
        Check(!Log.Lines.Concat(replies).Any(line => line.Contains(secret)) && notices.Count == 0,
            "staff text absent from ordinary replies, announcements and logs");
        access.Dispose();
    }
}
