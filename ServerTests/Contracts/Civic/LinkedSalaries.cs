public sealed partial class GameManager
{
    public GameManager() { }
    private GameManager(TestJournal journal) => profiles = new Profiles(journal);

    public static void CheckLinkedSalaries()
    {
        var players = Enumerable.Range(8101,64).Select(i => new Connection { SteamId = i }).ToArray();
        long Account(int i) => players[i].SteamId.Value;
        var disk = new TestJournal { PropertyRoster = () => players.Select(p => p.SteamId.Value.ToString()) };
        var seed = new Profiles(disk);
        foreach (var p in players)
        {
            if (!seed.Open(p.SteamId.Value,p.Id,500)) throw new Exception("linked profile opening");
            for (int i = 0; i < 32; i++)
            {
                var prior = seed.Get(p.Id);
                if (!seed.Commit(p.Id,prior,Rewards.Credit(prior,2,Guid.NewGuid())))
                    throw new Exception("linked salary history");
            }
        }
        var positions = new AccountPosition[players.Length];
        for (int i = 0; i < players.Length; i++)
        {
            int next = (i + 1) % players.Length;
            var receipt = Guid.NewGuid();
            if (!seed.TryTransfer(players[i].Id,players[next].Id,1,receipt)) throw new Exception("salary ring");
            positions[i] = new(Account(i),34,564,receipt);
            if (next == 0) positions[0] = new(Account(0),34,564,receipt);
        }
        foreach (var p in players) seed.Close(p.SteamId.Value,p.Id);
        var reservation = Guid.NewGuid();
        Check(disk.TryVerifyProfileCheckpoint(positions,[],[reservation]),"exact pre-salary linked roster");
        var before = positions.ToArray();
        var clock = RealTime.NowDouble;
        var manager = Current = new GameManager(disk);
        var scene = Game.ActiveScene = manager.Scene;
        scene.Manager = manager;
        var jobs = new JobCatalogStartup(scene);
        FileSystem.Data[JobApprovals.Path] = "{}";
        FileSystem.Data[SalaryConfig.Path] = """{"IntervalSeconds":60,"PayAutomatically":true,"Amounts":{"drn.citizen":101}}""";
        FileSystem.Data[SalaryTaxConfig.Path] = """{"RateBasisPoints":1250}""";
        ((ISceneStartup)jobs).OnHostInitialize();
        var publisher = new SalaryEvents(scene);
        var facts = new List<SalaryPaid>();
        Check(Rp.Server.TryObserveSalaryPayments(scene,"qa.ring",0,paid => {
            facts.Add(paid);
            var now = RealTime.NowDouble;
            RealTime.NowDouble++;
            manager.AdvanceSalaries();
            RealTime.NowDouble = now;
        },out var listener),"observe linked payroll");
        Connection.All.Clear();
        foreach (var player in players)
        {
            Connection.All.Add(player);
            manager.additionalPlayers[player] = new Actor { Owner = player };
            if (!manager.OpenProfile(player)) throw new Exception("salary ring admission");
        }
        void Tick(double now)
        {
            RealTime.NowDouble = now;
            manager.AdvanceSalaries();
        }
        var backup = SnapshotSalaryJournal(disk);
        var baseline = disk.Data.Count;
        Tick(1000);
        Tick(1059.75);
        Tick(1060);
        Check(facts.Count == 0 && disk.Data.Count == baseline,"idle cadence delays first due scan");
        var reads = disk.Reads;
        for (int i = 0; i < players.Length; i++)
        {
            manager.replies.Clear();
            manager.recipients.Clear();
            var now = 1060.75 + i * 0.01;
            Tick(now);
            var after = disk.Reads;
            Tick(now);
            Check(facts.Count == i + 1 && disk.Reads == after && disk.Data.Count == baseline + i + 1
                && manager.recipients.Count == 1 && manager.replies.Count == 1,"one linked credit per update");
            var fact = facts[i];
            int index = Array.FindIndex(players,p => p.SteamId.Value == fact.Account);
            var worker = players[index];
            Check(manager.recipients.Single() == (worker,worker.Id)
                && manager.profiles.Get(worker.Id) is { Balance:653, Sequence:35 } current
                && current.Receipt != reservation && current.Receipt != Guid.Empty
                && fact == new SalaryPaid(Account(index),current.Receipt,"drn.citizen",101,12,89),"linked private receipt");
            positions[index] = new(Account(index),35,653,fact.Receipt);
        }
        Console.WriteLine($"Linked salary ring reads {disk.Reads - reads}");
        foreach (var player in players) manager.CloseProfile(player);
        var cold = SnapshotSalaryJournal(disk);
        CheckSalaryBatches(backup,disk,before,positions,reservation,facts,disk.Reads - reads);
        Check(facts.Select(x => x.Account).Distinct().Count() == players.Length
            && facts.Select(x => x.Receipt).Distinct().Count() == players.Length
            && !cold.TryVerifyProfileCheckpoint(before,[],[reservation])
            && cold.TryVerifyProfileCheckpoint(positions,[],[reservation]),"linked salaries replay exact positions");
        listener.Dispose();
        publisher.Dispose();
        jobs.Dispose();
        Connection.All.Clear();
        FileSystem.Data.Remove(SalaryConfig.Path);
        FileSystem.Data.Remove(SalaryTaxConfig.Path);
        RealTime.NowDouble = clock;
    }
}
