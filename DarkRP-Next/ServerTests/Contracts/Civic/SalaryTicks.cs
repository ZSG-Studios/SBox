public sealed partial class GameManager
{
    public static void CheckSalaryTicks()
    {
        var manager = Current = new GameManager();
        var scene = Game.ActiveScene = manager.Scene;
        scene.Manager = manager;
        var jobs = new JobCatalogStartup(scene);
        var host = new Connection { IsHost = true };
        var time = RealTime.NowDouble;
        Connection.All.Clear();
        ResourceLibrary.Mounted = [];
        FileSystem.Data[JobApprovals.Path] = "{}";
        ((ISceneStartup)jobs).OnHostInitialize();
        manager.ExerciseSalaryTicks(host);
        jobs.Dispose();
        FileSystem.Data.Remove(SalaryConfig.Path);
        FileSystem.Data.Remove(SalaryTaxConfig.Path);
        Connection.All.Clear();
        RealTime.NowDouble = time;
    }

    private void ExerciseSalaryTicks(Connection host)
    {
        const string preview = """{"IntervalSeconds":60,"Amounts":{"drn.citizen":25}}""";
        const string enabled = """{"IntervalSeconds":60,"PayAutomatically":true,"Amounts":{"drn.citizen":25}}""";
        const string tax = """{"RateBasisPoints":1250}""";
        var data = FileSystem.Data;
        Connection Join(long account)
        {
            var player = new Connection { SteamId = account };
            Connection.All.Add(player);
            additionalPlayers[player] = new Actor { Owner = player };
            if (!OpenProfile(player)) throw new Exception("salary profile unavailable");
            return player;
        }
        void Tick(double now)
        {
            RealTime.NowDouble = now;
            replies.Clear();
            recipients.Clear();
            AdvanceSalaries();
        }
        void Reload(string rates, string taxation = tax)
        {
            data[SalaryConfig.Path] = rates;
            data[SalaryTaxConfig.Path] = taxation;
            ReloadSalaries(host);
        }
        var publisher = new SalaryEvents(Scene);
        var facts = new List<SalaryPaid>();
        int faults = 0;
        bool confirmed = true;
        Check(Rp.Server.TryObserveSalaryPayments(Scene,"qa.fault",0,fact =>
        {
            faults++;
            AdvanceSalaries();
            SalaryEvents.Publish(Scene,fact);
            throw new Exception("private_salary_detail");
        },out var fault), "salary fault observer");
        Check(Rp.Server.TryObserveSalaryPayments(Scene,"qa.salary",1,fact =>
        {
            facts.Add(fact);
            var stored = LocalStore.Writes.Last();
            confirmed &= stored.Account == fact.Account && stored.Receipt == fact.Receipt
                && sessions.Keys.Any(id => ReferenceEquals(profiles.Get(id),stored));
        },out var observer), "salary receipt observer");
        var worker = Join(7301);
        var initial = profiles.Get(worker.Id);
        var baseline = LocalStore.Writes.Count;
        data[SalaryConfig.Path] = preview;
        data[SalaryTaxConfig.Path] = tax;
        Tick(1000);
        Tick(1600);
        Check(ReferenceEquals(profiles.Get(worker.Id),initial) && LocalStore.Writes.Count == baseline
            && replies.Count == 0, "omitted automatic salary flag never pays");
        Reload(enabled.Replace("true","false"));
        Tick(1700);
        Tick(1800);
        Check(LocalStore.Writes.Count == baseline && replies.Count == 0, "explicit preview-only disables ticks");
        int posted = 0;
        void Expect(double time, bool paid, string label)
        {
            var prior = profiles.Get(worker.Id);
            var announcements = notices.Count;
            Tick(time);
            var current = profiles.Get(worker.Id);
            if (paid) posted++;
            Check(confirmed && facts.Count == posted && faults == posted
                && (!paid || facts.Last() == new SalaryPaid(current.Account,current.Receipt,"drn.citizen",25,3,22))
                && LocalStore.Writes.Count == baseline + posted && current.Balance == initial.Balance + 22 * posted
                && current.Sequence == initial.Sequence + posted && notices.Count == announcements && Rpc.Recipient == null
                && (paid ? replies.Count == 1 && recipients.Single() == (worker,worker.Id)
                    && replies.Single().EndsWith("Salary received: $22 after $3 tax.")
                    && current.Receipt != Guid.Empty && current.Receipt != prior.Receipt && LocalStore.Writes.Last() == current
                    : replies.Count == 0 && recipients.Count == 0 && ReferenceEquals(prior,current)), label);
        }
        Reload(enabled);
        Expect(1900,false,"opt-in arms only");
        Expect(1959,false,"full interval required");
        Expect(1960,true,"exact deadline pays private rounded net");
        Expect(1960,false,"same tick cannot pay twice");
        Expect(2261,true,"late tick pays once without catch-up");
        Expect(2320,false,"late tick starts fresh interval");
        Expect(2321,true,"late interval exact deadline");
        void Switch(string job)
        {
            Time.NowDouble++;
            RunRoleplay(worker,job,sessions[worker.Id].Route.Ticket);
            Check(Rp.Jobs.TryGetCurrent(worker,out var actual) && actual == "drn." + job, "salary switch to " + job);
        }
        Switch("courier");
        Switch("citizen");
        Expect(2381,false,"away and back between samples interrupts salary");
        Expect(2441,true,"returning employee earns after full interval");
        Reload(enabled);
        Expect(2501,false,"equivalent policy replacement interrupts salary");
        Reload(enabled,"{");
        Expect(2561,true,"rejected pair preserves accrued interval");
        Reload(preview);
        Expect(2621,false,"opt-out prevents due payment");
        Reload(enabled);
        Expect(2681,false,"restoring opt-in cannot collect paused interval");
        Expect(2741,true,"new opted-in interval pays");
        const string settings = "darkrp/settings.json";
        var saved = data[settings];
        double clock = 2741;
        foreach (var module in new[] { "Economy", "Jobs", "Characters" })
        {
            data[settings] = "{\"Modules\":{\"" + module + "\":false}}";
            RpConfig.ReloadCommand(host);
            Expect(clock += 60,false,module + " disabled prevents posting");
            data[settings] = saved;
            RpConfig.ReloadCommand(host);
            Expect(clock += 60,false,module + " restore begins new interval");
            Expect(clock += 60,true,module + " restore permits full interval");
        }
        CloseProfile(worker);
        Connection.All.Remove(worker);
        worker = Join(7301);
        Expect(clock += 60,false,"reconnect cannot inherit due salary");
        Expect(clock += 60,true,"new session receives one interval");
        Expect(clock - 5,false,"clock rollback cancels pending interval");
        Expect(clock += 60,false,"clock recovery re-arms without paying");
        Expect(clock += 60,true,"full interval after clock recovery");
        JobCatalogStartup.RefreshCommand(host);
        Expect(clock += 60,false,"catalog publication resets salary");
        Expect(clock += 60,true,"refreshed catalog permits new interval");
        Check(facts.Select(f => f.Receipt).Distinct().Count() == posted
            && Log.Lines.Count(line => line.Contains("Salary observer qa.fault")) == posted
            && !Log.Lines.Any(line => line.Contains("private_salary_detail")), "salary faults isolated and redacted");
        fault.Dispose();

        var current = profiles.Get(worker.Id);
        var settlement = new SalarySettlement(Accounts);
        bool Refused(Profile expected, double now) =>
            !settlement.TrySettle(current.Account,worker.Id,expected,"drn.citizen",payPreview.Salaries,payPreview.Tax,
                JobCatalogStartup.For(Scene).ActiveJobIds(),true,now,out var credit) && credit == default;
        Check(Refused(current,1) && Refused(current with { },61) && Refused(current,62)
            && ReferenceEquals(current,profiles.Get(worker.Id)), "equal but stale salary profile interrupts accrual");
        Reload(enabled,"""{"RateBasisPoints":10000}""");
        Expect(clock += 1,false,"full tax policy starts fresh");
        Expect(clock += 60,false,"zero net produces no credit or event");
        CloseProfile(worker);
        Connection.All.Remove(worker);
        LocalStore.Writes.Add(new Profile(1,7302,JobId.Citizen,int.MaxValue - 21));
        var rich = Join(7302);
        var richProfile = profiles.Get(rich.Id);
        Reload(enabled);
        Tick(clock += 1);
        var writes = LocalStore.Writes.Count;
        Tick(clock += 60);
        Check(LocalStore.Writes.Count == writes && ReferenceEquals(profiles.Get(rich.Id),richProfile)
            && replies.Count == 0 && facts.Count == posted, "overflow produces no receipt or event");
        CloseProfile(rich);
        Connection.All.Remove(rich);

        worker = Join(7301);
        var peer = Join(7303);
        var beforePair = profiles.Get(worker.Id);
        var beforePeer = profiles.Get(peer.Id);
        Tick(clock += 1);
        writes = LocalStore.Writes.Count;
        Tick(clock += 60);
        var first = ReferenceEquals(profiles.Get(worker.Id),beforePair) ? peer : worker;
        var second = first == worker ? peer : worker;
        bool Delivered(Connection recipient) => replies.Count == 1 && recipients.Single() == (recipient,recipient.Id)
            && facts.Last() == new SalaryPaid(recipient.SteamId.Value,profiles.Get(recipient.Id).Receipt,"drn.citizen",25,3,22);
        Check(LocalStore.Writes.Count == writes + 1 && facts.Count == posted + 1 && Delivered(first)
            && ReferenceEquals(profiles.Get(second.Id),second == worker ? beforePair : beforePeer),
            "two simultaneous salary deadlines select only one session");
        Tick(clock);
        Check(LocalStore.Writes.Count == writes + 1 && replies.Count == 0 && facts.Count == posted + 1,
            "same timestamp cannot drain another salary");
        Tick(clock += 1d / 60);
        Check(LocalStore.Writes.Count == writes + 2 && facts.Count == posted + 2 && Delivered(second)
            && profiles.Get(worker.Id).Balance == beforePair.Balance + 22 && profiles.Get(peer.Id).Balance == beforePeer.Balance + 22
            && facts[^2].Receipt != facts[^1].Receipt,"next distinct frame settles only the waiting peer");
        posted += 2;
        var starting = profiles.Get(worker.Id);
        writes = LocalStore.Writes.Count;
        LocalStore.AfterSave = row =>
        {
            if (row.Account == starting.Account) throw new System.IO.IOException("private_salary_write");
        };
        int peerReplies = 0;
        void ObserveReply()
        {
            if (replies.Count == 0 && recipients.Count == 0) return;
            if (!Delivered(peer)) throw new Exception("unexpected reply for uncertain salary");
            peerReplies++;
        }
        try
        {
            Tick(clock += 61);
            ObserveReply();
            Check(LocalStore.Writes.Count == writes + 1,"ambiguous salary round still bounded to one posting per update");
            Tick(clock += 1d / 60);
            ObserveReply();
        }
        finally { LocalStore.AfterSave = null; }
        var durable = LocalStore.Writes.Last(row => row.Account == starting.Account);
        var other = profiles.Get(peer.Id);
        Check(!Connection.All.Contains(worker) && !sessions.ContainsKey(worker.Id) && profiles.Get(worker.Id) == null
            && durable.Sequence == starting.Sequence + 1 && durable.Balance == starting.Balance + 22
            && LocalStore.Writes.Count == writes + 2 && !Log.Lines.Any(line => line.Contains("private_salary_write")),
            "lost salary acknowledgement evicts only affected profile after durable posting");
        Check(ProfileReady(peer) && other.Sequence == 2 && other.Receipt != durable.Receipt
            && peerReplies == 1
            && confirmed && facts.Count == posted + 1
            && facts.Last() == new SalaryPaid(7303,other.Receipt,"drn.citizen",25,3,22),
            "only confirmed peer receives salary reply and event");
        worker = Join(7301);
        Tick(clock);
        Tick(clock += 1);
        Tick(clock += 58);
        Check(profiles.Get(worker.Id) == durable && LocalStore.Writes.Count == writes + 2
            && replies.Count == 0 && facts.Count == posted + 1, "reload recovers exact receipt without duplicate credit");
        CloseProfile(peer);
        var unreplied = 0;
        Check(Rp.Server.TryObserveSalaryPayments(Scene,"qa.depart",2,paid =>
        {
            unreplied++;
            CloseProfile(worker);
            Connection.All.Remove(worker);
        },out var depart), "salary departure observer");
        Tick(clock += 2);
        Check(unreplied == 1 && confirmed && facts.Count == posted + 2 && replies.Count == 0
            && LocalStore.Writes.Count == writes + 3 && facts.Last().Receipt == LocalStore.Writes.Last().Receipt,
            "departure during publication suppresses stale reply after one durable salary");
        depart.Dispose();
        var last = facts.Last();
        SalaryEvents.Publish(Scene,last with { Net = last.Net + 1 });
        SalaryEvents.Publish(Scene,last with { Receipt = Guid.Empty });
        Check(facts.Count == posted + 2, "invalid arithmetic and missing salary receipt cannot publish");
        observer.Dispose();
        SalaryEvents.Publish(Scene,last);
        Check(facts.Count == posted + 2, "unloaded salary observer stays silent");
        publisher.Dispose();
        Check(!Rp.Server.TryObserveSalaryPayments(Scene,"qa.late",0,facts.Add,out _),
            "disposed salary system rejects new listener");
    }
}
