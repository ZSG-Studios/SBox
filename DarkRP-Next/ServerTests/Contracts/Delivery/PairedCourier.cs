using System.IO;
using System.Text.Json;

static partial class JournalBenchmark
{
    internal static TestJournal CourierHistory()
    {
        var source = new Storage { Roster = () => ["1","2"], ReadPaths = new() };
        source.Seed(1024);
        source.LoadMany(1,2);
        if (source.ReadPaths.Count != 3074) throw new Exception("incomplete paired seed");
        var journal = new TestJournal();
        foreach (var (directory, rows) in source.Data)
            foreach (var (name, text) in rows) journal.Data.Add(directory + "/" + name, text);
        return journal;
    }
}

public sealed partial class GameManager
{
    private GameManager() { }
    private GameManager(IProfileStore journal, Scene scene = null)
    {
        if (scene != null) Scene = scene;
        profiles = new Profiles(journal);
        Game.ActiveScene = Scene;
        Scene.Manager = this;
        owner.SteamId = 1;
    }

    public static void CheckPairedCourier()
    {
        var seed = JournalBenchmark.CourierHistory();
        CheckInterruptedAdmission(seed);
        // Retired: CheckWelcome drove the Codex-modified OnActive welcome path in Code/GameLoop/GameManager.cs, which Sandbox Core
        // restored to upstream (54b4c49). Admission now lives in GameManager.SandboxHooks.Server.cs and is pinned by Gameplay Program.cs:178.
        foreach (var mode in new[] { "normal", "peer leaves", "before delivery", "after append", "lost acknowledgement", "observer replaces" })
        {
            var journal = new TestJournal();
            foreach (var row in seed.Data) journal.Data.Add(row.Key,row.Value);
            new GameManager(journal).ExerciseCourier(journal,mode);
        }
    }

    private sealed class InterruptLoad(IProfileStore store, Action interrupt) : IProfileStore
    {
        public Profile Load(long account)
        {
            var profile = store.Load(account);
            interrupt();
            return profile;
        }
        public void Save(Profile profile) => throw new InvalidOperationException("unexpected opening write");
    }

    private static void CheckInterruptedAdmission(TestJournal seed)
    {
        GameManager prior = null, replacement = null;
        prior = new GameManager(new InterruptLoad(seed,() => replacement = new GameManager(seed,prior.Scene)));
        var player = prior.owner;
        Connection.All.Clear();
        Connection.All.Add(player);
        Check(!prior.OpenProfile(player) && replacement != null && Current == replacement
            && prior.Scene == replacement.Scene && !prior.ProfileReady(player) && prior.profiles.Get(player.Id) == null
            && prior.sessions.Count == 0 && prior.replies.Count == 0 && Connection.All.Contains(player),
            "manager replacement during admission retires old profile without reply or kick");
        Check(replacement.OpenProfile(player) && replacement.ProfileReady(player)
            && replacement.profiles.Get(player.Id) is { Balance:1524, Sequence:2048 }
            && replacement.recipients.Single() == (player,player.Id) && !prior.OpenProfile(player)
            && replacement.ProfileReady(player) && seed.Data.Count == 3074,
            "same scene replacement admits once and retired manager stays closed");
    }

    private void ExerciseCourier(TestJournal journal, string mode)
    {
        var peer = new Connection { SteamId = 2 };
        Connection.All.Clear();
        Connection.All.AddRange([owner,peer]);
        Check(OpenProfile(owner) && OpenProfile(peer) && profiles.Get(owner.Id) is { Balance:1524, Sequence:2048 }
            && profiles.Get(peer.Id) is { Balance:3572, Sequence:2048 }, "paired courier opening " + mode);
        var facts = new List<DeliveryCompleted>();
        void Leave(Connection player)
        {
            Connection.All.Remove(player);
            CloseProfile(player);
        }
        void Observe(DeliveryCompleted fact)
        {
            facts.Add(fact);
            if (mode != "observer replaces") return;
            Leave(owner);
            Connection.All.Add(new Connection { Id = owner.Id, SteamId = 1 });
        }
        if (!Rp.Server.TryObserveDeliveries(Scene,"qa.paired",0,Observe,out var subscription))
            throw new Exception("paired delivery subscription");
        using var lease = subscription;
        var shift = sessions[owner.Id].Route;
        var opening = Ticket;
        Send("courier");
        var job = Ticket;
        if (mode is "lost acknowledgement" or "observer replaces")
        {
            Sandbox.FileSystem.Data[CourierChallengeConfig.Path] = """{"Enabled":true}""";
            Send("challengestart");
            Sandbox.FileSystem.Data.Remove(CourierChallengeConfig.Path);
            Check(sessions[owner.Id].Challenge != null, "active challenge before " + mode);
        }
        var attempt = sessions[owner.Id].Challenge;
        Send("start");
        var receipt = Ticket;
        var count = replies.Count;
        var writes = 0;
        journal.WriteOverride = (path,text) =>
        {
            journal.Data.Add(path,text);
            writes++;
            if (mode == "peer leaves") Leave(peer);
            if (mode == "after append") Leave(owner);
            if (mode == "lost acknowledgement") throw new IOException("after durable row");
        };
        actor.Position = new(350);
        if (mode == "before delivery") Leave(owner);
        Send("deliver",3,receipt);
        var published = mode is "normal" or "peer leaves" or "observer replaces";
        var acknowledged = mode is "normal" or "peer leaves";
        var paid = mode != "before delivery";
        Check(facts.SequenceEqual(published ? [new DeliveryCompleted(1,receipt,75)] : Array.Empty<DeliveryCompleted>())
            && replies.Count == count + (acknowledged ? 1 : 0)
            && (!acknowledged || recipients.Last() == (owner,owner.Id) && replies.Last().Contains("Delivered! Earned $75"))
            && (mode != "lost acknowledgement" || !Connection.All.Contains(owner) && !ProfileReady(owner)),
            "paired event and private acknowledgement " + mode);
        if (attempt != null)
            Check(attempt.Count == (published ? 1 : 0) && replies.Count == count,
                "challenge never sends a separate or stale reply after " + mode);
        Send("deliver",1,receipt);
        Check(shift.CompletedCount == (published ? 1 : 0) && shift.EarnedTotal == (published ? 75 : 0),
            "paired shift tracks committed event after retry " + mode);
        if (paid)
        {
            using var row = JsonDocument.Parse(journal.Data["drn_profiles/1/2049.json"]);
            Check(row.RootElement.GetProperty("Receipt").GetGuid() == receipt
                && row.RootElement.GetProperty("Credit").GetInt32() == 75, "paired durable ticket " + mode);
        }
        void Summary(Connection caller, int completed, int earned)
        {
            var before = replies.Count;
            var routeTicket = sessions[caller.Id].Route.Ticket;
            var profile = profiles.Get(caller.Id);
            var rows = journal.Data.Count;
            Time.NowDouble++;
            RunRoleplay(caller,"shift",Guid.Empty);
            Check(replies.Count == before + 1 && recipients.Last() == (caller, caller.Id) && Rpc.Recipient == null
                && replies.Last() == ReplyStatus(caller) + $"Courier this session | Deliveries: {completed} | Earned: ${earned}."
                && profile == profiles.Get(caller.Id) && routeTicket == sessions[caller.Id].Route.Ticket
                && journal.Data.Count == rows, $"private shift {completed} deliveries for {caller.SteamId}");
        }
        if (mode == "normal")
        {
            Summary(owner,1,75);
            Summary(peer,0,0);
        }
        if (mode is "normal" or "lost acknowledgement")
        {
            if (mode == "normal") Leave(owner);
            var replacement = new Connection { SteamId = 1, Id = mode == "normal" ? Guid.NewGuid() : owner.Id };
            Connection.All.Add(replacement);
            additionalPlayers[replacement] = new Actor();
            Check(OpenProfile(replacement), "paired reconnect " + mode);
            Summary(replacement,0,0);
            var route = sessions[replacement.Id].Route;
            var tickets = new HashSet<Guid> { opening, job, receipt };
            void Request(string action, Guid sent, bool rotates)
            {
                var before = replies.Count;
                var prior = route.Ticket;
                Time.NowDouble += 3;
                RunRoleplay(replacement,action,sent);
                Check(replies.Count == before + 1 && recipients.Last() == (replacement,replacement.Id)
                    && LastReplyTicket == route.Ticket && (rotates ? tickets.Add(route.Ticket) : prior == route.Ticket),
                    "paired owner ticket " + action + " " + mode);
            }
            Request("status",Guid.Empty,false);
            tickets.Add(route.Ticket);
            Request("courier",job,false);
            Request("courier",route.Ticket,true);
            Request("start",route.Ticket,true);
            Request("cancel",route.Ticket,true);
            Request("start",route.Ticket,true);
            var active = route.Ticket;
            var sent = replies.Count;
            CloseProfile(owner);
            Time.NowDouble += 3;
            Connection.All.Add(owner); // Late roster removal must not make the old object current.
            RunRoleplay(owner,"cancel",active);
            Connection.All.Remove(owner);
            Check(replies.Count == sent && ProfileReady(replacement) && route.Active && route.Ticket == active,
                "stale disconnect and caller leave replacement intact " + mode);
            additionalPlayers[replacement].Position = new(350);
            Request("deliver",receipt,false);
            Check(route.Active && tickets.Count == 8 && !tickets.Contains(Guid.Empty)
                && profiles.Get(replacement.Id) is { Balance:1599, Sequence:2049 } recoveredOwner
                && recoveredOwner.Receipt == receipt && replies.Last().Contains("status changed"),
                "spent receipt cannot consume replacement route " + mode);
        }
        var cold = new TestJournal();
        foreach (var row in journal.Data) cold.Data.Add(row.Key,row.Value);
        var restart = new GameManager(cold);
        Connection.All.Clear();
        Connection.All.AddRange([restart.owner,peer]);
        Check(restart.OpenProfile(restart.owner) && restart.OpenProfile(peer), "paired cold reopen " + mode);
        restart.Send("deliver",1,receipt);
        var recovered = restart.profiles.Get(restart.owner.Id);
        Check(writes == (paid ? 1 : 0) && cold.Data.Count == 3074 + writes
            && recovered.Balance == (paid ? 1599 : 1524) && recovered.Sequence == 2048 + writes
            && (!paid || recovered.Receipt == receipt) && restart.profiles.Get(peer.Id) is { Balance:3572, Sequence:2048 }
            && facts.Count == (published ? 1 : 0), "paired replay and unchanged peer " + mode);
    }
}
