using System.Text.Json;

static class RealTime { internal static double NowDouble = 100; }

namespace Sandbox
{
    static class ResourceLibrary
    {
        internal static IEnumerable<GameResource> Mounted = [];
        internal static IEnumerable<T> GetAll<T>() => Mounted.OfType<T>();
    }
}

public sealed partial class GameManager
{
    internal static GameManager Current { get; set; }
    private readonly List<(Connection Filter, Guid Recipient, Guid Poll, string Question, string Labels, double Remaining)> views = [];
    private void ReceiveBallotView(Guid recipient, Guid id, string question, string labels, double remaining)
        => views.Add((Rpc.Recipient, recipient, id, question, labels, remaining));
    private readonly List<string> notices = [];
    private void CityNotice(string text, DarkRPNext.Client.DrnNotifyKind kind = default) => notices.Add(text);

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS simulated " + label);
    }

    public static void CheckGeneratedPoll(string raw, string other, string valid, string reordered)
    {
        var item = JsonSerializer.Deserialize<CivicProposalResource>(raw);
        var willow = JsonSerializer.Deserialize<CivicProposalResource>(other);
        Check(CivicProposalCatalog.TryBuild([item, willow], out var catalog, out _)
            && catalog.Single(p => p.Id == "maplepark.garden").Labels.SequenceEqual(["Zinnia","Été","Apple"]),
            "generated poll preserves authored order");
        var reviews = new ProposalApprovals();
        var discovered = catalog.Select(p => (p.Id,p.Question,p.Labels));
        bool Allowed(CivicProposal p) => reviews.IsAllowed(p.Id,p.Question,p.Labels);
        FileSystem.Data[ProposalApprovals.Path] = reordered;
        Check(!reviews.TryReload(discovered,out _) && !catalog.Any(Allowed), "reordered poll blocks both initial reviews");
        FileSystem.Data[ProposalApprovals.Path] = valid;
        Check(reviews.TryReload(discovered,out _) && catalog.All(Allowed), "exact ordered retry approves both proposals");
        FileSystem.Data[ProposalApprovals.Path] = reordered;
        Check(!reviews.TryReload(discovered,out _) && catalog.All(Allowed), "reordered poll retains last valid pair");
        FileSystem.Data.Remove(ProposalApprovals.Path);
    }

    private static void CheckReminderPolicy()
    {
        const string path = BallotReminderConfig.Path;
        var policy = new BallotReminderConfig();
        bool Load(string seconds)
        {
            FileSystem.Data[path] = "{\"SecondsBeforeClose\":" + seconds + "}";
            return policy.TryReload(out _);
        }
        Check(policy.TryReload(out _) && policy.SecondsBeforeClose == 0 && Load("5") && policy.SecondsBeforeClose == 5
            && Load("60") && policy.SecondsBeforeClose == 60, "advisory reminders default off with inclusive five and sixty second boundaries");
        foreach (var bad in new[] { "-1", "1", "4", "61", "5.5", "\"5\"", "5,\"SecondsBeforeClose\":6" })
            Check(!Load(bad) && policy.SecondsBeforeClose == 60, "invalid reminder retains prior lead " + bad);
        Check(Load("0") && policy.SecondsBeforeClose == 0 && Load("10"), "explicit zero disables reminders");
        Check(!policy.ShowTurnout && policy.RecentResultsLimit == 1, "reminders alone retain only latest result without turnout");
        FileSystem.Data[path] = """{"RecentResultsLimit":5,"ShowTurnout":true,"SecondsBeforeClose":5}""";
        Check(policy.TryReload(out _) && policy.RecentResultsLimit == 5, "maximum advisory history");
        foreach (var bad in new[] { "0", "6", "2.5", "\"3\"", "1,\"RecentResultsLimit\":2" })
        {
            FileSystem.Data[path] = "{\"RecentResultsLimit\":" + bad + "}";
            Check(!policy.TryReload(out _) && policy.RecentResultsLimit == 5 && policy.ShowTurnout && policy.SecondsBeforeClose == 5,
                "bad history limit retains whole reminder policy " + bad);
        }
        FileSystem.Data[path] = """{"ShowTurnout":true}""";
        Check(policy.TryReload(out _) && policy.ShowTurnout && policy.SecondsBeforeClose == 0, "turnout opt-in does not enable reminders");
        FileSystem.Data[path] = """{"SecondsBeforeClose":5,"ShowTurnout":1}""";
        Check(!policy.TryReload(out _) && policy.ShowTurnout && policy.SecondsBeforeClose == 0,
            "nonboolean turnout rejects the entire candidate");
        FileSystem.Data.Remove(path);
        Check(policy.TryReload(out _) && policy.RecentResultsLimit == 1 && !policy.ShowTurnout && policy.SecondsBeforeClose == 0, "removing reminder policy clears prior lead");
    }

    public static void CheckPolls(string asset, string approval)
    {
        CheckReminderPolicy();
        FileSystem.Data[BallotReminderConfig.Path] = """{"SecondsBeforeClose":5,"ShowTurnout":true,"RecentResultsLimit":2}""";
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.Scene.Manager = Current;
        Time.NowDouble = 10;
        Current.ExercisePoll(JsonSerializer.Deserialize<CivicProposalResource>(asset), approval);
        FileSystem.Data.Remove(BallotReminderConfig.Path);
    }

    private string ProposalReply(Connection caller, Action request)
    {
        var before = replies.Count;
        var sent = recipients.Count;
        Time.NowDouble++;
        Rpc.Caller = caller;
        request();
        if (replies.Count == before && recipients.Count == sent) return null;
        if (replies.Count != before + 1 || recipients.Count != sent + 1 || recipients.Last() != (caller, caller.Id)
            || Rpc.Recipient != null || !replies.Last().StartsWith(ReplyStatus(caller), StringComparison.Ordinal))
            throw new Exception("wrong private proposal scope");
        return replies.Last()[ReplyStatus(caller).Length..];
    }

    private void CheckProposalDirectory(Connection host, Connection other, CivicProposalResource item, string approval)
    {
        const string settings = "darkrp/settings.json";
        var prior = FileSystem.Data[settings];
        string Read(int page = 1, bool french = false) => ProposalReply(owner, () => BrowseProposals(page, french));
        Check(Read() == "Proposal directory disabled.", "advisory proposal browsing off by default");
        FileSystem.Data[settings] = """{"ShowProposalDirectory":true}""";
        RpConfig.ReloadCommand(host);
        CivicProposalResource Row(string id, string question) => new() { ProposalId = id, Question = question, Labels = ["Yes","No"] };
        var first = Row("qa.alpha", "Add trees?");
        var second = Row("qa.charlie", "Add benches?");
        var last = Row("qa.delta", "Add paths?");
        var hidden = Row("qa.bravo", "Unreviewed?");
        FileSystem.Data[ProposalApprovals.Path] = JsonSerializer.Serialize(new[] {first,second,last}
            .ToDictionary(row => row.ProposalId, row => new { row.Question, row.Labels }));
        ResourceLibrary.Mounted = [last,second,hidden,first];
        var directoryAdmission = sessions[owner.Id];
        var directorySettings = RpConfig.Current;
        try
        {
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner),"directory page selects its requester");
                sessions[owner.Id] = new Session { Owner = owner };
            };
            Check(Read() == null && !ReferenceEquals(directoryAdmission,sessions[owner.Id]) && Rpc.Recipient == null,
                "same-caller replacement cannot receive an earlier directory page");
            sessions[owner.Id] = directoryAdmission;
            Rpc.OnNextRecipient = _ => RpConfig.ReloadCommand(host);
            Check(Read(2,true) == null && !ReferenceEquals(directorySettings,RpConfig.Current)
                && RpConfig.Current.ShowProposalDirectory && Rpc.Recipient == null,
                "identical enabled settings republished during delivery retire the old French directory page");
        }
        finally { Rpc.OnNextRecipient = null; sessions[owner.Id] = directoryAdmission; }
        Check(Read() == "Advisory proposals — page 1\nqa.alpha — Add trees?\nYes | No\nqa.charlie — Add benches?\nYes | No\nNext page: rp_proposals 2"
            && Read(2, true) == "Propositions consultatives — page 2\nqa.delta — Add paths?\nYes | No"
            && Read(0) == "Invalid page." && Read(10000,true) == "Page invalide.", "proposal approvals filter before ordinal private pages");
        Array.Reverse(last.Labels);
        Check(Read() == "Proposals unavailable.", "reordered later choices suppress earlier page");
        Array.Reverse(last.Labels);
        ResourceLibrary.Mounted = [first,second,Row(last.ProposalId, "Changed?")];
        Check(Read() == "Proposals unavailable.", "reworded proposal needs fresh approval");
        IEnumerable<GameResource> Leave()
        {
            yield return first;
            Connection.All.Remove(owner);
            yield return second;
            yield return last;
        }
        ResourceLibrary.Mounted = Leave();
        Check(Read() == null && !Connection.All.Contains(owner), "caller departure during discovery suppresses reply");
        Connection.All.Add(owner);
        ResourceLibrary.Mounted = [first,second,last];
        Check(Read(2) == "Advisory proposals — page 2\nqa.delta — Add paths?\nYes | No" && poll == null
            && proposal == null && views.Count == 0 && notices.Count == 0, "fresh directory read never creates a ballot or announces");
        CheckPetitions(host, other, first, second);
        FileSystem.Data[settings] = prior;
        RpConfig.ReloadCommand(host);
        ResourceLibrary.Mounted = [item];
        FileSystem.Data[ProposalApprovals.Path] = approval;
    }

    private void CheckPetitions(Connection host, Connection other, CivicProposalResource first, CivicProposalResource second)
    {
        const string settings = "darkrp/settings.json";
        const string enabled = """{"ShowProposalDirectory":true,"ProposalSupportTarget":2}""";
        const string review = "Read this petition again before supporting it.";
        const string alpha = "qa.alpha — Add trees?\nYes | No\n";
        const string benches = "qa.charlie — Add benches?\nYes | No\n";
        string Read(Connection player, string id, bool french = false) => ProposalReply(player, () => ReadPetition(id, french));
        string Sign(Connection player, string id, bool french = false) => ProposalReply(player, () => SupportPetition(id, french));
        void Configure(string json)
        {
            FileSystem.Data[settings] = json;
            RpConfig.ReloadCommand(host);
        }
        void Approve() => FileSystem.Data[ProposalApprovals.Path] = JsonSerializer.Serialize(new[] {first,second}
            .ToDictionary(row => row.ProposalId, row => new { row.Question, row.Labels }));
        var one = first.ProposalId;
        var two = second.ProposalId;
        var state = sessions[owner.Id];
        var writes = LocalStore.Writes.Count;
        ResourceLibrary.Mounted = [first,second];
        Approve();
        Check(Read(owner, one) == "Petitions disabled.", "directory alone cannot enable petitions");
        Configure("""{"ProposalSupportTarget":2}""");
        Check(Read(owner, one) == "Petitions disabled.", "target alone cannot enable petitions");
        Configure(enabled);
        Check(Sign(owner, one) == review && Read(owner, one) == alpha + "Support: 0/2"
            && Sign(owner, two) == review && Sign(owner, one) == review && state.PetitionSigned == null,
            "support requires a matching single-use review");
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner) && state.PendingPetitionRead?.Id == one && state.PetitionRead == null,
                "a petition in delivery is not yet available to sign");
            sessions[owner.Id] = new Session { Owner = owner };
        };
        try
        {
            Check(Read(owner,one) == null && !ReferenceEquals(sessions[owner.Id],state) && state.PetitionRead == null
                && state.PendingPetitionRead == null && sessions[owner.Id].PetitionRead == null,
                "undelivered petition leaves neither admission a usable review");
        }
        finally { Rpc.OnNextRecipient = null; sessions[owner.Id] = state; }
        Check(Sign(owner,one) == review && state.PetitionSigned == null,"restored caller cannot sign an unseen petition");
        Read(owner, one);
        Array.Reverse(first.Labels);
        Approve();
        Check(Sign(owner, one) == review && state.PetitionSigned == null, "newly approved reordered choices invalidate old read");
        Array.Reverse(first.Labels);
        Approve();
        PetitionSnapshot newerReview = null;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner),"superseded review targets the same signer");
            Time.NowDouble++;
            ReadPetition(one,false);
            newerReview = state.PetitionRead;
        };
        try
        {
            Check(Read(owner,two,true) == alpha + "Support: 0/2" && newerReview?.Id == one
                && ReferenceEquals(state.PetitionRead,newerReview) && state.PendingPetitionRead == null && state.PetitionSigned == null,
                "only the newer nested review is delivered and remains available for deliberate support");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(Sign(owner, one, true) == alpha + "Soutiens : 1/2 — Vous soutenez cette pétition."
            && Sign(owner, one) == review && Read(other, one) == alpha + "Support: 1/2"
            && Sign(other, one) == alpha + "Support: 2/2 — You support this petition."
            && poll == null && notices.Count == 0, "two private supporters reach target without names or ballot");
        string Mine(bool french = false) => ProposalReply(owner, () => ReadMyPetition(french));
        var ownSupport = state.PetitionSigned;
        var peerState = sessions[other.Id];
        var peerSupport = peerState.PetitionSigned;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner) && peerSupport?.Id == one,"own count selects the signer at two supporters");
            peerState.PetitionSigned = null;
        };
        try
        {
            Check(Mine() == null && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && peerState.PetitionSigned == null && ReferenceEquals(state.PetitionSigned,ownSupport),
                "losing peer support at delivery retires only the stale count");
            Check(Mine(true) == "qa.alpha — Soutiens : 1/2" && ReferenceEquals(state.PetitionSigned,ownSupport),
                "fresh private read reflects the lower count without replacing the caller's signature");
        }
        finally { Rpc.OnNextRecipient = null; peerState.PetitionSigned = peerSupport; }
        Check(Read(owner, two) == benches + "Support: 0/2" && state.PetitionSigned?.Id == one
            && Mine() == "qa.alpha — Support: 2/2" && Mine(true) == "qa.alpha — Soutiens : 2/2"
            && state.PetitionRead?.Id == two
            && Sign(owner, two) == benches + "Support: 1/2 — You support this petition."
            && Read(other, one) == alpha + "Support: 1/2 — You support this petition.",
            "only explicit support moves one signature between questions");
        ResourceLibrary.Mounted = [];
        Check(ProposalReply(owner, () => WithdrawPetition(true)) == "Aucun soutien actif." && state.PetitionSigned == null,
            "owner can withdraw even after retirement");
        ResourceLibrary.Mounted = [first,second];
        Check(LocalStore.Writes.Count == writes && poll == null && proposal == null && views.Count == 0 && notices.Count == 0,
            "petition requests cannot open or vote in ballots or write profiles");
        CloseProfile(other);
        Check(OpenProfile(other) && sessions[other.Id].PetitionRead == null && sessions[other.Id].PetitionSigned == null
            && Read(owner, one) == alpha + "Support: 0/2", "support and pending review do not survive rejoin");
        var signingReview = state.PetitionRead;
        var beforeSigning = LocalStore.Writes.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner) && signingReview?.Id == one && state.PetitionRead == null
                && ReferenceEquals(state.PetitionSigned,signingReview),"support commits before the signature confirmation");
            // Only the peer's unrelated review may deliver text after the catalog revision changes.
            ReadPetition(two,false);
        };
        try
        {
            Check(ProposalReply(other,() => HandlePetition(owner,PetitionAction.Support,one,true)) == benches + "Support: 0/2"
                && Rpc.OnNextRecipient == null && sessions[other.Id].PetitionRead?.Id == two
                && state.PetitionRead == null && ReferenceEquals(state.PetitionSigned,signingReview),
                "a peer review supersedes the confirmation without rolling back the committed signature");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(Sign(owner,one) == review && Mine() == "qa.alpha — Support: 1/2"
            && ReferenceEquals(state.PetitionSigned,signingReview) && LocalStore.Writes.Count == beforeSigning
            && poll == null && notices.Count == 0,"retry requires a new review and private support remains counted exactly once");
        var changed = new CivicProposalResource { ProposalId = one, Question = "Replant trees?", Labels = first.Labels };
        ResourceLibrary.Mounted = [changed,second];
        FileSystem.Data[ProposalApprovals.Path] = JsonSerializer.Serialize(new[] {changed,second}
            .ToDictionary(row => row.ProposalId, row => new { row.Question, row.Labels }));
        Check(Mine() == "No active petition support." && state.PetitionSigned == null, "reapproved new wording retires own signature");
        Read(owner, two);
        Sign(owner, two);
        Check(Mine() == "qa.charlie — Support: 1/2", "current signature before settings change");
        Configure("""{"ShowProposalDirectory":true,"ProposalSupportTarget":3}""");
        Check(Mine(true) == "Aucun soutien actif." && state.PetitionSigned == null && poll == null && notices.Count == 0,
            "new settings invalidate old support without ballot effects");
    }

    private void ExercisePoll(CivicProposalResource item, string approval)
    {
        var host = new Connection { IsHost = true, SteamId = 0 };
        var other = new Connection { SteamId = 202 };
        var late = new Connection { SteamId = 303 };
        const string path = ProposalApprovals.Path;
        const string config = "darkrp/settings.json";
        FileSystem.Data[config] = """{"VoteDurationSeconds":20,"VoteQuorumPercent":75}""";
        ResourceLibrary.Mounted = [item];
        FileSystem.Data[path] = approval;
        void Reject(string reason, Connection caller = null, string id = null)
        {
            OpenPoll(caller ?? host, id ?? item.ProposalId);
            Check(poll == null && notices.Count == 0, reason);
        }

        Reject("no ready profiles");
        Connection.All.AddRange([owner, other, late]);
        Check(OpenProfile(owner) && OpenProfile(other), "two ready accounts");
        CheckProposalDirectory(host, other, item, approval);
        Reject("player cannot open", owner);
        Application.IsDedicatedServer = false;
        Reject("non-dedicated");
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        Reject("not host");
        Networking.IsHost = true;
        Reject("unknown ID", id: "willowquay.unknown");
        FileSystem.Data.Remove(path);
        Reject("no policy");
        FileSystem.Data[path] = "{";
        Reject("invalid policy");
        FileSystem.Data[path] = "{}";
        Reject("explicit revocation");
        FileSystem.Data[path] = approval;
        ResourceLibrary.Mounted = [];
        Reject("missing mount");
        ResourceLibrary.Mounted = [item, item];
        Reject("duplicate definition");
        ResourceLibrary.Mounted = [item];
        Array.Reverse(item.Labels);
        Reject("reordered labels require reapproval");
        Array.Reverse(item.Labels);
        var duplicate = new Connection { SteamId = owner.SteamId };
        Connection.All.Add(duplicate);
        Check(!OpenProfile(duplicate), "duplicate account cannot obtain second profile");
        Connection.All.Add(owner); // Repeated enumeration must not increase quorum.
        OpenPoll(host, item.ProposalId);
        Check(poll != null && notices.SequenceEqual([$"Poll open for 20s. Vote from the City page. {item.Question}"]),
            "approved host opening");
        var active = poll;
        OpenPoll(host, item.ProposalId);
        Check(active == poll && notices.Count == 1, "second open cannot replace ballot");
        Check(poll.EligibleCount == 2 && poll.MinimumTurnout == 2 && poll.ClosesAt == 120,
            "distinct ready accounts with rounded quorum and real deadline");
        Connection.All.Remove(owner);
        Connection.All.Remove(duplicate);
        var code = active.Id.ToString("N");
        var labels = item.Labels.ToArray();
        Array.Reverse(item.Labels);
        void Request(Connection caller, string token, int choice, string expected)
        {
            Rpc.Caller = caller;
            Time.NowDouble += 0.25;
            var before = replies.Count;
            Vote(token, choice);
            Check(replies.Count == before + 1 && recipients.Last() == (caller, caller.Id)
                && replies.Last().EndsWith(" | " + expected, StringComparison.Ordinal) && Rpc.Recipient == null,
                "private reply " + expected);
        }

        string Reminder(Connection caller, bool enabled = true, bool french = false)
            => ProposalReply(caller, () => SetPollReminder(enabled, french));
        const string on = "Poll reminder on for the final 5 seconds.";
        string Turnout(bool french = false) => ProposalReply(other, () => ReadPollTurnout(french));
        Check(Turnout() == "Turnout: 0/2 — minimum required: 2." && sessions[other.Id].ReminderSettings == null,
            "turnout shows only aggregate and quorum without subscribing");
        sessions[owner.Id].ReminderFrench = true;
        Check(Reminder(owner) == on && sessions[owner.Id].ReminderFrench && !sessions[owner.Id].PollReminderFrench
            && Reminder(other, true, true) == "Rappel activé pour les 5 dernières secondes."
            && !sessions[other.Id].ReminderFrench && sessions[other.Id].PollReminderFrench,
            "English and French poll subscriptions independent of opposite Needs languages");
        Request(owner, "", 0, $"{item.Question} 1. Shaded benches | 2. A drinking fountain | 3. More bike racks | 4. Keep the path as it is | rp_vote {code} <number>");
        SendBallotView(owner);
        SendBallotView(owner);
        Check(views.Single() == (owner, owner.Id, active.Id, item.Question, string.Join("\n", labels), 20d)
            && Rpc.Recipient == null, "private ordered view and immediate retry suppressed");
        RealTime.NowDouble += 0.5;
        SendBallotView(owner);
        Check(views.Count == 2 && views.Last().Remaining == 19.5, "remaining time at view cooldown boundary");
        Request(owner, "bad", 1, "Use rp_vote for the current ballot code.");
        Request(owner, code, 5, "Select a listed choice number.");
        Request(owner, code, 2, "Vote recorded.");
        var count = replies.Count;
        Vote(code, 1);
        Check(replies.Count == count && active.Turnout == 1, "immediate replay suppressed");
        Check(OpenProfile(late), "late profile ready");
        Request(late, code, 2, "Only players present when voting opened may vote.");
        Check(Reminder(late) == "Poll reminder unavailable.", "late account cannot subscribe");
        Check(Turnout(true) == "Participation : 1/2 — minimum requis : 2." && sessions[other.Id].ReminderPoll == active.Id
            && sessions[other.Id].PollReminderFrench && active.Turnout == 1 && notices.Count == 1,
            "private French turnout hides choice and preserves reminder");
        AdvancePoll();
        Check(sessions[owner.Id].ReminderSettings == null && sessions[owner.Id].ReminderFrench,
            "vote clears reminder without changing Needs language");
        Connection.All.Remove(owner);
        CloseProfile(owner);
        count = replies.Count;
        Rpc.Caller = owner;
        Vote(code, 3);
        SendBallotView(owner);
        Check(replies.Count == count && views.Count == 2, "closed session gets no private reply");
        var back = new Connection { SteamId = owner.SteamId };
        Connection.All.Add(back);
        Check(OpenProfile(back), "same account reconnected");
        Request(back, code, 1, "You have already voted.");
        RealTime.NowDouble = 114.999;
        count = replies.Count;
        AdvancePoll();
        Check(replies.Count == count, "no early reminder");
        RealTime.NowDouble = 115;
        AdvancePoll();
        AdvancePoll();
        Check(replies.Count == count + 1 && recipients.Last() == (other,other.Id) && Rpc.Recipient == null
            && replies.Last() == ReplyStatus(other) + "Rappel : le sondage consultatif se termine bientôt. Votez depuis la page Ville."
            && Reminder(other) == "Poll reminder already sent.", "one private alert at lead boundary and no rearming");
        RealTime.NowDouble = 119.999;
        Request(other, code, 2, "Vote recorded.");
        Check(notices.Count == 1 && active.Totals.SequenceEqual([0, 2, 0, 0]), "no live tally notification");
        const string empty = "No recent poll result.";
        void ReadResult(Connection caller, string expected)
        {
            var before = (poll, poll?.Turnout, notices.Count, views.Count);
            var sent = replies.Count;
            Rpc.Caller = caller;
            Time.NowDouble++;
            ReadPollResult();
            ReadPollResult();
            Check(before == (poll, poll?.Turnout, notices.Count, views.Count) && Rpc.Recipient == null
                && (expected == null ? replies.Count == sent : replies.Count == sent + 1
                    && recipients.Last() == (caller, caller.Id) && replies.Last().EndsWith(" | " + expected, StringComparison.Ordinal)),
                "private throttled poll result " + (expected ?? "suppressed"));
        }
        ReadResult(back, empty);
        RealTime.NowDouble = 120;
        Check(Turnout() == "Poll turnout unavailable." && notices.Count == 1, "deadline hides turnout even before closure sweep");
        ReadResult(back, empty);
        Request(other, code, 1, "No active poll.");
        AdvancePoll();
        AdvancePoll();
        Check(notices.Count == 2 && notices.Last() == $"Poll closed (2/2). {item.Question} — A drinking fountain"
            && poll == null && active.TakeResult(active.Id) == null, "one aggregate with frozen wording");
        Array.Reverse(item.Labels);
        OpenPoll(host, item.ProposalId);
        ReadResult(owner, null);
        ReadResult(late, notices[^2]);
        string Recent(int index, bool french = false) => ProposalReply(other, () => ReadRecentPoll(index, french));
        Check(Recent(1) == notices[^2] && Recent(2) == empty && poll.Turnout == 0 && poll.Id != active.Id,
            "reading advisory history leaves current ballot intact");
        Request(back, code, 1, "That ballot is no longer available.");
        Check(poll.Id != active.Id && poll.Turnout == 0, "old code cannot affect next ballot");
        Check(ProposalReply(other, () => ReadPollReminder(false)) == "Poll reminder off." && Reminder(other) == on,
            "replacement poll starts unsubscribed and permits a new reminder");
        var reminderOwner = sessions[other.Id];
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other) && reminderOwner.ReminderPoll == poll.Id
                && reminderOwner.ReminderSettings != null,"reminder status targets the subscribed voter");
            CancelReminder(reminderOwner);
        };
        try
        {
            Check(ProposalReply(other,() => ReadPollReminder(false)) == null && Rpc.OnNextRecipient == null
                && Rpc.Recipient == null && reminderOwner.ReminderSettings == null && reminderOwner.ReminderPoll == Guid.Empty
                && poll.Turnout == 0,"cancellation during status delivery suppresses the obsolete on message without rearming");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(ProposalReply(other,() => ReadPollReminder(true)) == "Rappel désactivé."
            && Reminder(other) == on,"fresh status reflects cancellation and only an explicit choice resubscribes");
        var reminderBallot = poll;
        var beforeRenewal = replies.Count;
        var priorRevision = reminderOwner.PollReminderRevision;
        Rpc.OnNextRecipient = viewer =>
        {
            var originalSettings = reminderOwner.ReminderSettings;
            Check(ReferenceEquals(viewer,other) && reminderOwner.ReminderPoll == reminderBallot.Id
                && ReferenceEquals(originalSettings,RpConfig.Current) && !reminderOwner.PollReminderFrench,
                "English subscription is committed before the confirmation filter");
            CancelReminder(reminderOwner);
            Time.NowDouble++;
            SetPollReminder(true,false);
            Check(replies.Count == beforeRenewal + 1 && reminderOwner.ReminderPoll == reminderBallot.Id
                && ReferenceEquals(reminderOwner.ReminderSettings,originalSettings) && !reminderOwner.PollReminderFrench,
                "identical replacement confirms inside the original filter on the same ballot and settings");
        };
        try
        {
            Check(Reminder(other) == on && Rpc.OnNextRecipient == null && ReferenceEquals(poll,reminderBallot)
                && reminderOwner.PollReminderRevision == priorRevision + 2 && poll.Turnout == 0,
                "only the newer of two identical reminder enrollments delivers a receipt");
        }
        finally { Rpc.OnNextRecipient = null; }
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other) && reminderOwner.ReminderSettings == null
                && reminderOwner.ReminderPoll == Guid.Empty,"reminder opt-out commits before confirmation");
            Time.NowDouble++;
            SetPollReminder(true,true);
        };
        try
        {
            Check(Reminder(other,false) == "Rappel activé pour les 5 dernières secondes."
                && Rpc.OnNextRecipient == null && ReferenceEquals(poll,reminderBallot) && poll.Turnout == 0
                && reminderOwner.ReminderPoll == poll.Id && ReferenceEquals(reminderOwner.ReminderSettings,RpConfig.Current)
                && reminderOwner.PollReminderFrench,
                "only the newer French subscription is confirmed and the stale off response cannot cancel it");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(ProposalReply(other,() => ReadPollReminder(false)) == on && reminderOwner.PollReminderFrench
            && Reminder(other, false) == "Poll reminder off." && Reminder(late) == on,
            "fresh status preserves reminder language and deliberate opt-out still succeeds");
        CloseProfile(late);
        Check(OpenProfile(late) && sessions[late.Id].ReminderSettings == null, "rejoin loses subscription");
        var voteAdmission = sessions[back.Id];
        var voteSuccessor = new Session { Owner = back };
        var acceptedCode = poll.Id.ToString("N");
        var voteOutput = (notices.Count,views.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,back) && ReferenceEquals(sessions[back.Id],voteAdmission)
                && poll.Turnout == 1,"vote commits before private confirmation");
            sessions[back.Id] = voteSuccessor;
        };
        try
        {
            Check(ProposalReply(back,() => Vote(acceptedCode,1)) == null && Rpc.OnNextRecipient == null
                && Rpc.Recipient == null && ReferenceEquals(sessions[back.Id],voteSuccessor)
                && ReferenceEquals(poll,reminderBallot) && poll.Turnout == 1 && voteOutput == (notices.Count,views.Count),
                "successor receives no retired vote receipt and the accepted ballot remains counted");
            Request(back,acceptedCode,2,"You have already voted.");
            Check(poll.Turnout == 1,"same-account retry cannot cast another vote after admission turnover");
        }
        finally { Rpc.OnNextRecipient = null; sessions[back.Id] = voteAdmission; }
        count = replies.Count;
        RealTime.NowDouble = 135;
        AdvancePoll();
        Check(replies.Count == count, "cancelled and disconnected recipients silent at second deadline");
        RealTime.NowDouble = 140;
        AdvancePoll();
        Check(notices.Count == 4 && notices.Last() == $"Poll closed (1/3). {item.Question} — Quorum not reached",
            "idle host tick closes without quorum");
        Check(Recent(1, true) == $"Sondage terminé (1/3). {item.Question} — Quorum non atteint"
            && Recent(2, true) == $"Sondage terminé (2/2). {item.Question} — A drinking fountain"
            && Recent(3) == empty && Recent(0) == empty && Recent(6) == empty, "newest first with original winning wording");
        RealTime.NowDouble = 419.999;
        Check(Recent(2) == notices[1], "older advisory visible before individual expiry");
        var beforeResultExpiry = (views.Count,notices.Count,poll,proposal);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other),"recent result targets the requesting voter");
            RealTime.NowDouble = 420;
        };
        try
        {
            Check(Recent(2,true) == null && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && beforeResultExpiry == (views.Count,notices.Count,poll,proposal),
                "older French result expires at delivery without a stale answer or replacement message");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(Recent(2) == empty && Recent(1) == notices.Last(), "older expiry leaves later advisory intact");
        RealTime.NowDouble = 439.999;
        ReadResult(other, notices.Last());
        RealTime.NowDouble = 440;
        ReadResult(other, empty);
        var original = FileSystem.Data[config];
        FileSystem.Data[config] = """{"VoteResultSeconds":0}""";
        RpConfig.ReloadCommand(host);
        OpenPoll(host, item.ProposalId);
        Check(Reminder(other) == on, "pending subscription before skipped deadline");
        count = replies.Count;
        RealTime.NowDouble = poll.ClosesAt;
        AdvancePoll();
        Check(replies.Count == count && sessions[other.Id].ReminderSettings == null, "closure retires overdue reminder silently");
        Check(poll == null && Turnout(true) == "Participation indisponible." && notices.Last().StartsWith("Poll closed (0/3)."), "zero retention still announces closure");
        ReadResult(other, empty);
        FileSystem.Data[config] = original;
        RpConfig.ReloadCommand(host);
        foreach (var module in new[] { "Voting", "Characters" })
        {
            OpenPoll(host, item.ProposalId);
            var pending = poll.Id;
            var announcements = notices.Count;
            var settings = FileSystem.Data[config];
            FileSystem.Data[config] = JsonSerializer.Serialize(new { Modules = new Dictionary<string,bool> { [module] = false } });
            RpConfig.ReloadCommand(host);
            AdvancePoll();
            OpenPoll(host, item.ProposalId);
            count = replies.Count;
            Rpc.Caller = other;
            Time.NowDouble++;
            Vote();
            ReadResult(other, null);
            SendBallotView(other);
            Check(poll == null && proposal == null && notices.Count == announcements && replies.Count == count
                && views.Count == 2, module + " shutdown cancels silently and blocks commands");
            FileSystem.Data[config] = settings;
            RpConfig.ReloadCommand(host);
            OpenPoll(host, item.ProposalId);
            ReadResult(other, empty);
            Check(poll.Id != pending && poll.Turnout == 0, module + " recovery releases slot");
            RealTime.NowDouble += 20;
            AdvancePoll();
        }
        Check(Recent(1) == notices.Last() && Recent(2) == empty, "disable and re-enable discard earlier results");
        RpConfig.ReloadCommand(host);
        Check(Recent(1) == empty, "replacing settings invalidates retained history");
        // Use the first two of the three history entries to cross both view delivery boundaries.
        OpenPoll(host, item.ProposalId);
        var closingBallot = poll;
        var viewOffset = views.Count;
        var replyOffset = replies.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other),"ballot selected the current voter");
            RealTime.NowDouble = closingBallot.ClosesAt;
            AdvancePoll();
        };
        try
        {
            SendBallotView(other);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && closingBallot.Closed
                && closingBallot.Turnout == 0 && poll == null && proposal == null
                && views.Count == viewOffset && replies.Count == replyOffset,
                "closure at delivery sends neither a retired ballot nor a fallback");
            Rpc.OnNextRecipient = _ => OpenPoll(host,item.ProposalId);
            SendBallotView(other);
            SendBallotView(other);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && poll != null && poll.Id != closingBallot.Id
                && views.Count == viewOffset && replies.Count == replyOffset,
                "opening during empty feedback suppresses stale text and retains the view cooldown");
            RealTime.NowDouble += 0.5;
            Rpc.OnNextRecipient = _ => RealTime.NowDouble += 0.25;
            SendBallotView(other);
            Check(views.Skip(viewOffset).Single() == (other,other.Id,poll.Id,item.Question,string.Join("\n",labels),19.25d)
                && poll.Turnout == 0 && replies.Count == replyOffset && Rpc.Recipient == null,
                "fresh view at cooldown sends the new ballot once with time remaining at delivery");
        }
        finally { Rpc.OnNextRecipient = null; }
        var turnoutBallot = poll;
        var turnoutNotices = notices.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other) && ReferenceEquals(poll,turnoutBallot),
                "turnout targets the current voter before closure");
            RealTime.NowDouble = turnoutBallot.ClosesAt;
            AdvancePoll();
        };
        try
        {
            Check(Turnout(true) == null && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && turnoutBallot.Closed && turnoutBallot.Turnout == 0 && poll == null
                && notices.Count == turnoutNotices + 1 && views.Count == viewOffset + 1,
                "closure during private turnout sends neither the old aggregate nor a fallback");
        }
        finally { Rpc.OnNextRecipient = null; }
        OpenPoll(host,item.ProposalId);
        Check(poll.Id != turnoutBallot.Id && Turnout() == "Turnout: 0/3 — minimum required: 3."
            && poll.Turnout == 0 && notices.Count == turnoutNotices + 2 && views.Count == viewOffset + 1,
            "fresh request returns only the replacement poll aggregate without voting or opening a view");
        var textPoll = poll;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other) && ReferenceEquals(poll,textPoll),"vote text selects the current voter");
            RealTime.NowDouble = textPoll.ClosesAt;
            AdvancePoll();
        };
        try
        {
            Check(ProposalReply(other,() => Vote("",0)) == null && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && textPoll.Closed && textPoll.Turnout == 0 && poll == null && proposal == null,
                "closing during the text read suppresses the retired poll code and options");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(ProposalReply(other,() => Vote("",0)) == "No active poll.",
            "stable absence privately confirms that no ballot is open");
        var beforeOpening = notices.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other) && poll == null && proposal == null,
                "no-poll hint selects the voter before the replacement opens");
            OpenPoll(host,item.ProposalId);
        };
        try
        {
            Check(ProposalReply(other,() => Vote("",0)) == null && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && poll != null && proposal != null && poll.Turnout == 0 && notices.Count == beforeOpening + 1
                && views.Count == viewOffset + 1,
                "opening during delivery suppresses stale absence without voting or opening a ballot view");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(poll.Id != textPoll.Id && ProposalReply(other,() => Vote("",0)) ==
            $"{item.Question} 1. Shaded benches | 2. A drinking fountain | 3. More bike racks | 4. Keep the path as it is | rp_vote {poll.Id:N} <number>"
            && poll.Turnout == 0 && views.Count == viewOffset + 1,
            "fresh text read privately returns only the replacement code and ordered choices without casting a vote");
        Check(Reminder(other) == on && Reminder(late) == on,"two eligible voters subscribe on the same poll");
        RealTime.NowDouble = poll.ClosesAt - 5;
        var dueOutput = replies.Count;
        var dueRecipients = recipients.Count;
        Connection rotatedVoter = null;
        Session originalVoter = null;
        Rpc.OnNextRecipient = viewer =>
        {
            Check((ReferenceEquals(viewer,other) || ReferenceEquals(viewer,late))
                && sessions[viewer.Id].ReminderSettings == null && sessions[viewer.Id].ReminderPoll == poll.Id,
                "first due reminder is consumed before its recipient filter");
            rotatedVoter = viewer;
            originalVoter = sessions[viewer.Id];
            sessions[viewer.Id] = new Session { Owner = viewer };
            AdvanceReminders();
        };
        try
        {
            AdvancePoll();
            AdvancePoll();
            var peer = ReferenceEquals(rotatedVoter,other) ? late : other;
            Check(rotatedVoter != null && Rpc.Recipient == null && sessions[rotatedVoter.Id].ReminderPoll == Guid.Empty
                && recipients.Skip(dueRecipients).Single() == (peer,peer.Id)
                && replies.Skip(dueOutput).Single() == ReplyStatus(peer) + "Reminder: the advisory poll closes soon. Vote from the City page."
                && sessions[peer.Id].ReminderSettings == null && sessions[peer.Id].ReminderPoll == poll.Id && poll.Turnout == 0,
                "admission turnover silences only the first voter and nested and repeated ticks deliver exactly one peer alert");
        }
        finally
        {
            Rpc.OnNextRecipient = null;
            if (rotatedVoter != null) sessions[rotatedVoter.Id] = originalVoter;
        }
        RealTime.NowDouble = poll.ClosesAt;
        AdvancePoll();
        Check(Recent(1) == notices.Last() && Recent(2) == notices[^3] && Recent(3) == empty, "two-result cap evicts oldest");
        RealTime.NowDouble--;
        Check(Recent(1) == empty && Recent(2) == empty, "clock rollback invalidates entire history");
    }
}
