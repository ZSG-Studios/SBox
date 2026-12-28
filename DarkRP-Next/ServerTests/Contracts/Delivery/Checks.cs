static class Game { internal static bool IsOnMenu { get; set; } internal static Scene ActiveScene { get; set; } }
public sealed partial class Scene { internal bool IsDestroyed { get; set; } }

public sealed partial class GameManager
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS simulated " + label);
    }

    private static GameManager Current => Game.ActiveScene?.Manager;
    private Guid Ticket => sessions[owner.Id].Route.Ticket;
    private void Send(string action, double elapsed = 1, Guid? ticket = null)
    {
        Time.NowDouble += elapsed;
        RunRoleplay(owner, action, ticket ?? Ticket);
    }

    private readonly List<(Connection Filter, Guid Recipient, Guid Ticket, long Revision, Vector3 Point)> guides = new();
    private void ReceiveCourierGuide(Guid id, Guid ticket, long revision, Vector3 point) =>
        guides.Add((Rpc.Recipient, id, ticket, revision, point));

    public static void CheckCourierGuides()
    {
        foreach (var show in new[] { true, false })
        {
            if (show) Sandbox.FileSystem.Data.Remove(CourierGuideConfig.Path);
            else Sandbox.FileSystem.Data[CourierGuideConfig.Path] = """{"ShowDestination":false}""";
            var store = new TestJournal();
            var manager = new GameManager(store);
            Connection.All.Clear();
            Connection.All.AddRange([manager.owner, new Connection { SteamId = 2 }]);
            manager.CheckGuideRoute(show, store);
        }
        Sandbox.FileSystem.Data.Remove(CourierGuideConfig.Path);
        Connection.All.Clear();
    }

    private void CheckGuideRoute(bool show, TestJournal store)
    {
        Check(OpenProfile(owner), "courier guide profile");
        sessions[owner.Id].NextGesture = double.MaxValue; // Unrelated social cooldown must not block routing.
        var rows = store.Data.Count;
        Send("courier");
        Send("start");
        var ticket = Ticket;
        Send("status");
        Check(sessions[owner.Id].Route.Active && LastReplyTicket == ticket && (show
            ? guides.Single() == (owner, owner.Id, ticket, 1L, Scene.Trace.HitPosition)
            : guides.Count == 0), "courier guide publication follows display policy " + show);
        Send("cancel");
        ClearRetiredCourierGuides();
        Check(!sessions[owner.Id].Route.Active && Ticket != ticket && store.Data.Count == rows && (show
            ? guides.Count == 2 && guides.Last() == (owner, owner.Id, Guid.Empty, 2L, default(Vector3))
            : guides.Count == 0), "courier cancel clears only a published guide " + show);
        if (show) CheckConditionalReply();
        CloseProfile(owner);
    }

    private void CheckConditionalReply()
    {
        var original = sessions[owner.Id];
        var changed = new Session { Owner = owner };
        var route = original.Route;
        var before = (replies.Count,recipients.Count,guides.Count);
        var validations = 0;
        bool Validate()
        {
            Check(Rpc.Recipient == owner,"reply validator runs within the private filter");
            validations++;
            return true;
        }
        try
        {
            ReplyIfCurrent(owner,"refused",() => false);
            Rpc.OnNextRecipient = _ => sessions[owner.Id] = changed;
            ReplyIfCurrent(owner,"former admission",Validate);
            Check(validations == 0 && ReferenceEquals(sessions[owner.Id],changed),"retired admission skips validator");
            sessions[owner.Id] = original;
            var priorTicket = route.Ticket;
            Rpc.OnNextRecipient = _ => route.Cancel();
            ReplyIfCurrent(owner,"former ticket",Validate);
            Check(validations == 0 && Ticket != priorTicket,"same route rotating its ticket suppresses the old reply");
            ReplyIfCurrent(owner,"during validation",() => { Validate(); route.Cancel(); return true; });
            ReplyIfCurrent(owner,"replaced during validation",() => { Validate(); sessions[owner.Id] = changed; return true; });
            Check(validations == 2 && Rpc.Recipient == null && before == (replies.Count,recipients.Count,guides.Count),
                "post-validation ticket and admission checks suppress both reply and guide");
            sessions[owner.Id] = original;
            Check(changed.Route.Start(changed.Route.Ticket,Accounts.Get(owner.Id),Scene.Trace.HitPosition,400,Time.NowDouble),
                "replacement admission has an unpublished route");
            var renders = 0;
            ReplyDeferredIfCurrent(owner,() => { renders++; return null; },() => true);
            ReplyDeferredIfCurrent(owner,() =>
            {
                Check(Rpc.Recipient == owner,"deferred text renders inside the private filter");
                renders++;
                route.Cancel();
                return "former ticket";
            },() => true);
            ReplyDeferredIfCurrent(owner,() => { renders++; sessions[owner.Id] = changed; return "former admission"; },() => true);
            Check(renders == 3 && Rpc.Recipient == null && before == (replies.Count,recipients.Count,guides.Count),
                "null text and turnover inside rendering suppress the reply and guide");
            sessions[owner.Id] = original;
            var accepted = Ticket;
            welcome = () => sessions[owner.Id] = changed;
            ReplyIfCurrent(owner,"current",Validate);
            Check(validations == 3 && replies.Count == before.Item1+1 && replies.Last().EndsWith(" | current")
                && recipients.Skip(before.Item2).Single() == (owner,owner.Id) && LastReplyTicket == accepted
                && ReferenceEquals(sessions[owner.Id],changed) && guides.Count == before.Item3
                && changed.ShownRoute == Guid.Empty && Rpc.Recipient == null,
                "one accepted reply never publishes the replacement admission's guide");
        }
        finally { Rpc.OnNextRecipient = null; welcome = null; sessions[owner.Id] = original; }
    }

    public static void CheckCourierChallenge()
    {
        var store = new TestJournal();
        new GameManager(store).CheckChallenge(store);
        foreach (var show in new[] { true, false })
        {
            var journal = new TestJournal();
            new GameManager(journal).CheckChallengeReceipts(journal, show);
        }
        foreach (var target in new[] { 10, 11 })
        {
            var journal = new TestJournal();
            new GameManager(journal).CheckImpossibleChallenge(journal, target);
        }
    }

    private void CheckChallengeReceipts(TestJournal store, bool show)
    {
        Connection.All.AddRange([owner, new Connection { SteamId = 2 }]);
        Sandbox.FileSystem.Data[CourierChallengeConfig.Path] = show
            ? """{"Enabled":true,"TargetDeliveries":2}"""
            : """{"Enabled":true,"TargetDeliveries":2,"ShowChallengeProgress":false}""";
        Check(OpenProfile(owner), "challenge receipt profile");
        Send("courier");
        Send("challengestart fr");
        Send("challenge");
        var balance = profiles.Get(owner.Id).Balance;
        var rows = store.Data.Count;
        var suffixes = new[] { "\nDéfi de livraison 1/2", "\nDéfi de livraison 2/2 — Réussi.", "" };
        foreach (var suffix in suffixes)
        {
            actor.Position = default;
            Send("start");
            var receipt = Ticket;
            var before = replies.Count;
            actor.Position = new(350);
            Send("deliver", 3);
            Check(replies.Count == before + 1 && recipients.Last() == (owner,owner.Id) && Rpc.Recipient == null
                && LastReplyTicket == Ticket && Ticket != receipt
                && replies.Last() == ReplyStatus(owner) + "Delivered! Earned $75." + (show ? suffix : ""),
                "one private delivery receipt with progress setting " + show);
            Send("deliver", ticket:receipt);
            balance += 75;
            rows++;
            Check(store.Data.Count == rows && profiles.Get(owner.Id).Balance == balance
                && profiles.Get(owner.Id).Receipt == receipt && !replies.Last().Contains("Défi"),
                "receipt replay cannot repeat progress or pay");
        }
        Send("challenge fr");
        Check(replies.Last() == ReplyStatus(owner) + "Défi de livraison 2/2 — Réussi.",
            "private status retains completion independently of receipt preference");
        CloseProfile(owner);
        Connection.All.Clear();
        Sandbox.FileSystem.Data.Remove(CourierChallengeConfig.Path);
    }

    private void CheckImpossibleChallenge(TestJournal store, int target)
    {
        Connection.All.Add(owner);
        Sandbox.FileSystem.Data[CourierChallengeConfig.Path] = $$"""{"Enabled":true,"TargetDeliveries":{{target}},"DurationSeconds":30}""";
        Check(OpenProfile(owner), "infeasible challenge profile");
        Send("courier");
        var balance = profiles.Get(owner.Id).Balance;
        var rows = store.Data.Count;
        var ticket = Ticket;
        Send("challengestart");
        Check(replies.Last() == ReplyStatus(owner) + "Courier challenge unavailable." && Ticket == ticket
            && sessions[owner.Id] is { Challenge:null, NextChallengeStart:0 }
            && !Rp.CourierChallenges.TryGetRules(Scene, out var n, out var d, out var wait) && (n,d,wait) == (0,0,0),
            "challenge rejected for " + target + " trips in 30s");
        Send("start");
        actor.Position = new(350);
        Send("deliver", 3);
        Check(store.Data.Count == rows + 1 && profiles.Get(owner.Id).Balance == balance + 75
            && sessions[owner.Id].Route is { CompletedCount:1, EarnedTotal:75 },
            "infeasible challenge leaves normal delivery intact");
        CloseProfile(owner);
        Connection.All.Clear();
        Sandbox.FileSystem.Data.Remove(CourierChallengeConfig.Path);
    }

    private void CheckChallenge(TestJournal store)
    {
        const string path = CourierChallengeConfig.Path;
        Connection.All.Clear();
        Connection.All.AddRange([owner, new Connection { SteamId = 2 }]);
        Check(OpenProfile(owner), "challenge profile ready");
        Send("courier");
        var balance = profiles.Get(owner.Id).Balance;
        var rows = store.Data.Count;
        string Request(string action)
        {
            var ticket = Ticket;
            var before = replies.Count;
            var writes = store.Data.Count;
            Send(action);
            if (replies.Count != before + 1 || recipients.Last() != (owner, owner.Id) || Rpc.Recipient != null
                || LastReplyTicket != ticket || Ticket != ticket || store.Data.Count != writes)
                throw new Exception("challenge request changed route, storage or audience: " + action);
            return replies.Last()[ReplyStatus(owner).Length..];
        }
        Sandbox.FileSystem.Data[path] = """{"Enabled":true,"DurationSeconds":30,"TargetDeliveries":1,"MinimumSecondsBetweenStarts":6}""";
        bool Hidden(Scene scene) => !Rp.CourierChallenges.TryGetRules(scene, out var n, out var d, out var wait)
            && (n,d,wait) == (0,0,0);
        Application.IsDedicatedServer = false;
        Check(Hidden(Scene), "challenge rules unavailable on listen host");
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        Check(Hidden(Scene), "challenge rules unavailable on peer");
        Networking.IsHost = true;
        Check(Hidden(new Scene()) && Rp.CourierChallenges.TryGetRules(Scene, out var n, out var d, out var delay)
            && (n,d,delay) == (1,30,6) && sessions[owner.Id].Challenge == null && store.Data.Count == rows,
            "challenge rules read only in current dedicated scene");
        Send("start");
        Check(Request("challengestart") == "Finish your current delivery first.", "challenge cannot count a preexisting route");
        Send("cancel");
        Check(Request("challengestart") == "Courier challenge 0/1 — 30s remaining. Next start in 6s.", "challenge starts with no delivery");
        Send("start");
        Check(Request("challengecancel") == "Courier challenge 0/1 — Cancelled. Next start in 4s." && sessions[owner.Id].Route.Active, "challenge cancellation preserves route");
        Send("cancel");
        Check(Request("challengestart fr").EndsWith("Annulé. Prochain départ dans 2 s."),
            "challenge cancellation and refused start preserve wait");
        Time.NowDouble++;
        foreach (var elapsed in new[] { 29.5, 30.0 })
        {
            actor.Position = default;
            Check(Request("challengestart").Contains("30s remaining."), "challenge accepted at or beyond retry boundary");
            var start = Time.NowDouble;
            Send("start");
            var receipt = Ticket;
            Check(Request("challenge fr") == "Défi de livraison 0/1 — 28 s restantes. Prochain départ dans 4 s.", "private French challenge status");
            actor.Position = new(350);
            Send("deliver", 0.75);
            Check(replies.Last() == ReplyStatus(owner) + "No payment. Wait 2 more seconds."
                && sessions[owner.Id].Challenge.Count == 0 && store.Data.Count == rows && Ticket == receipt,
                "early unpaid delivery gives no challenge progress");
            Send("deliver", start + elapsed - Time.NowDouble);
            var suffix = elapsed < 30 ? "\nCourier challenge 1/1 — Complete." : "";
            Check(replies.Last() == ReplyStatus(owner) + "Delivered! Earned $75." + suffix,
                "only timely delivery appends one completion in start language");
            Send("deliver", ticket:receipt);
            var result = Request("challenge");
            rows++;
            balance += 75;
            Check(result == (elapsed < 30 ? "Courier challenge 1/1 — Complete." : "Courier challenge 0/1 — Time expired.") && store.Data.Count == rows
                && profiles.Get(owner.Id).Balance == balance, "challenge duplicate and deadline " + elapsed);
        }
        var stale = sessions[owner.Id].Route;
        CloseProfile(owner);
        Check(OpenProfile(owner), "challenge profile reopened");
        Send("courier");
        Request("challengestart");
        CountChallengeDelivery(owner, stale, Time.NowDouble);
        Check(sessions[owner.Id].Challenge is { Count:0, LastDelivery:0 } && store.Data.Count == rows,
            "fresh challenge rejects previous session's paid route");
        Sandbox.FileSystem.Data.Remove(path);
        CloseProfile(owner);
        Connection.All.Clear();
    }

    public static void RunChecks() => new GameManager().Exercise();

    private void Exercise()
    {
        Game.ActiveScene = Scene;
        Scene.Manager = this;
        Connection.All.Add(owner);
        Check(OpenProfile(owner), "open profile");
        sessions[owner.Id].NextBallotView = double.MaxValue; // Ballot cooldown must not block unrelated commands.
        var seen = new List<(DeliveryCompleted Fact, Profile Stored, Profile Active, int Replies)>();
        void Observe(DeliveryCompleted fact) =>
            seen.Add((fact, LocalStore.Writes.Last(), profiles.Get(owner.Id), replies.Count));

        Application.IsDedicatedServer = false;
        Check(!Rp.Server.TryObserveDeliveries(Scene, "qa.audit", 10, Observe, out var denied)
            && denied is null, "non-dedicated subscription rejected");
        Application.IsDedicatedServer = true;
        Check(!Rp.Server.TryObserveDeliveries(new Scene(), "qa.audit", 10, Observe, out _),
            "missing scene manager rejected");
        Check(Rp.Server.TryObserveDeliveries(Scene, "qa.audit", 10, Observe, out var lease),
            "public server subscription");
        using var subscription = lease;
        Check(!Rp.Server.TryObserveDeliveries(Scene, "qa.audit", 0, Observe, out var duplicate)
            && duplicate is null, "duplicate rejected");

        var shift = sessions[owner.Id].Route;
        var example = new DeliveryExample();
        Check(example.Bind(Scene) && example.Bind(Scene), "documentation example rebinds");
        Send("courier");
        var beforeChallenge = Ticket;
        Send("challengestart");
        Check(replies.Last() == ReplyStatus(owner) + "Courier challenge unavailable." && Ticket == beforeChallenge
            && !shift.Active && recipients.Last() == (owner, owner.Id), "disabled challenge leaves ordinary pickup available");
        Send("start");
        Check(seen.Count == 0 && LocalStore.Writes.Count == 1 && shift is { CompletedCount: 0, EarnedTotal: 0 },
            "job and pickup do not publish or change shift totals");
        var receipt = Ticket;
        var previousReplies = replies.Count;
        actor.Position = new(350);
        Send("deliver", 3);
        Check(seen.Count == 1 && seen[0].Fact == new DeliveryCompleted(101, receipt, 75),
            "one immutable event matches the delivery ticket");
        var item = seen.Single();
        Check(item.Stored is {Balance:575, Sequence:1} && item.Stored.Receipt == receipt
            && item.Stored == item.Active && LocalStore.Writes.Count == 2,
            "observer sees both saved and committed profile");
        Check(item.Replies == previousReplies && replies.Last() == ReplyStatus(owner) + "Delivered! Earned $75.",
            "publication precedes success reply");
        Check(guides.Count == 2 && guides[0].Ticket == receipt && guides[0].Recipient == owner.Id
            && guides[1] == (owner, owner.Id, Guid.Empty, 2L, default(Vector3)),
            "paid delivery retires the published destination");

        const string notice = "Delivery credited for 75";
        Check(example.Count == 1 && !Log.Lines.Contains(notice), "rebound example counts once without logging payment");
        example.Unbind();

        void Unchanged(string label)
        {
            Check(LocalStore.Writes.Count == 2 && profiles.Get(owner.Id) == item.Stored
                && seen.Count == 1 && shift is { CompletedCount: 1, EarnedTotal: 75 }, label);
        }
        Send("deliver", ticket:receipt);
        Send("deliver");
        Unchanged("replay and fresh retry after payment");
        actor.Position = new(0);
        Send("start");
        Send("cancel");
        Unchanged("cancel preserves first shift credit");
        Send("start");
        var second = Ticket;
        Check(second != receipt && sessions[owner.Id].Route.Active, "new route uses new ticket");
        actor.Position = new(350);
        Send("deliver", 1);
        Unchanged("early attempt");
        Send("deliver", 3, receipt);
        Unchanged("old ticket during active route");
        actor.Position = new(0);
        Send("deliver");
        Unchanged("out of reach");
        actor.Position = new(350);
        Scene.Trace.HitPosition = new(300);
        Send("deliver");
        Unchanged("wrong drop");
        Scene.Trace.HitPosition = new(400);

        int failures = 0;
        Check(Rp.Server.TryObserveDeliveries(Scene, "qa.fault", -1, fact =>
        {
            failures++;
            throw new InvalidOperationException("simulated observer failure");
        }, out var fault), "register failing listener before audit");
        Send("deliver");
        var paid = profiles.Get(owner.Id);
        Check(failures == 1 && Log.Lines.Count(line => line.Contains("qa.fault")) == 1
            && seen.Count == 2 && seen.Last().Fact == new DeliveryCompleted(101, second, 75),
            "failed observer logged once and next listener runs");
        Check(LocalStore.Writes.Count == 3 && LocalStore.Writes.Last() == paid
            && paid is {Balance:650, Sequence:2} && paid.Receipt == second
            && replies.Last().Contains("Delivered!"), "observer failure preserves one credit and success reply");
        Send("deliver", ticket:second);
        Send("deliver");
        Check(seen.Count == 2 && failures == 1 && profiles.Get(owner.Id) == paid
            && LocalStore.Writes.Count == 3 && shift is { CompletedCount: 2, EarnedTotal: 150 },
            "observer fault and retries do not repay or duplicate shift totals");
        Check(example.Count == 1 && !Log.Lines.Contains(notice), "unbound example neither counts nor logs later credits");
        fault.Dispose();

        actor.Position = new(0);
        Send("start");
        var failedTicket = Ticket;
        actor.Position = new(350);
        LocalStore.FailSave = true;
        Send("deliver", 3);
        LocalStore.FailSave = false;
        Check(!Connection.All.Contains(owner) && profiles.Get(owner.Id) is null
            && LocalStore.Writes.Count == 3 && seen.Count == 2
            && shift is { CompletedCount: 2, EarnedTotal: 150 }
            && Log.Lines.Contains("simulated save failure"), "failed commit never publishes or increases shift earnings");
        Connection.All.Add(owner);
        Check(OpenProfile(owner), "reopen saved state");
        Send("deliver", ticket:failedTicket);
        Send("deliver", ticket:second);
        Check(profiles.Get(owner.Id).Balance == 650 && LocalStore.Writes.Count == 3
            && seen.Count == 2 && sessions[owner.Id].Route is { CompletedCount: 0, EarnedTotal: 0 },
            "reconnect and stale retries preserve committed balance but reset shift");
        subscription.Dispose();
        actor.Position = new(0);
        Send("courier");
        Send("start");
        actor.Position = new(350);
        Send("deliver", 3);
        Check(LocalStore.Writes.Count == 4 && profiles.Get(owner.Id).Balance == 725
            && seen.Count == 2 && failures == 1, "disposed listeners stay silent on later credit");
    }
}

