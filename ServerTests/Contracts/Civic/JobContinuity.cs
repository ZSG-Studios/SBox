public sealed partial class GameManager
{
    public static void CheckJobContinuity()
    {
        var saved = RealTime.NowDouble;
        foreach (var compiled in new[] { false,true })
        {
            var manager = Current = new GameManager();
            Game.ActiveScene = manager.Scene;
            manager.Scene.Manager = manager;
            manager.ExerciseContinuity(compiled);
        }
        RealTime.NowDouble = saved;
        ResourceLibrary.Mounted = [];
        FileSystem.Data.Remove(JobApprovals.Path);
        FileSystem.Data.Remove(SalaryConfig.Path);
        FileSystem.Data.Remove(SalaryTaxConfig.Path);
        Connection.All.Clear();
    }

    private void ExerciseContinuity(bool compiled)
    {
        var host = new Connection { IsHost = true };
        var actor = new Connection { SteamId = compiled ? 8112 : 8111 };
        Connection.All.Clear();
        Connection.All.Add(actor);
        additionalPlayers[actor] = new Actor { Owner = actor };
        Check(OpenProfile(actor),"continuity profile");
        var catalog = new JobCatalogStartup(Scene);
        const string id = "qa.clerk";
        var resource = new JobResource { JobId = id, DisplayName = "Clerk", SchemaVersion = 1 };
        IDisposable handle = null;
        void Mount()
        {
            ResourceLibrary.Mounted = compiled ? [] : [resource];
            if (compiled && !Rp.Server.TryRegisterJob(new AddonJob(id,"Clerk"),out handle,out var error))
                throw new Exception(error);
        }
        void Refresh(string text = """{"qa.clerk":{"MaxOccupants":1}}""")
        {
            FileSystem.Data[JobApprovals.Path] = text;
            JobCatalogStartup.RefreshCommand(host);
        }
        void Apply()
        {
            Time.NowDouble++;
            Rpc.Caller = actor;
            RequestJob(id);
        }
        bool CurrentJob(string expected) => Rp.Jobs.TryGetCurrent(actor,out var job) && job == expected;
        void Tick()
        {
            RealTime.NowDouble += 60;
            AdvanceSalaries();
        }
        Mount();
        Refresh();
        Apply();
        Check(CurrentJob(id) && Occupancy(id) == 1,"initial approved clerk " + compiled);
        Refresh();
        Refresh("{");
        Check(CurrentJob(id) && Occupancy(id) == 1,"unchanged and rejected refresh preserve employment");
        FileSystem.Data[SalaryConfig.Path] = """{"IntervalSeconds":60,"PayAutomatically":true,"Amounts":{"qa.clerk":25}}""";
        FileSystem.Data[SalaryTaxConfig.Path] = "{}";
        ReloadSalaries(host);
        var start = profiles.Get(actor.Id);
        Tick();
        Tick();
        var paid = profiles.Get(actor.Id);
        Check(paid.Balance == start.Balance + 25,"eligible clerk paid once after stable refresh");
        var prior = handle;
        handle?.Dispose();
        ResourceLibrary.Mounted = [];
        if (!compiled) Refresh("{}");
        Check(!Rp.Jobs.TryGetCurrent(actor,out _),"withdrawal hidden immediately");
        int vetoes = 0;
        Check(Rp.Server.TryRegisterJobRule(Scene,"qa.reentry",0,_ => { vetoes++; return true; },out var veto),
            "job reentry veto installed");
        Mount();
        Refresh();
        prior?.Dispose();
        Check(Rp.Server.TryGetApprovedJob(Scene,id,out _,out _) && !Rp.Jobs.TryGetCurrent(actor,out _)
            && Occupancy(id) == 0,"rapid reapproval cannot resurrect old seat " + compiled);
        Tick();
        Tick();
        Check(ReferenceEquals(paid,profiles.Get(actor.Id)) && vetoes == 0,"withdrawn session cannot earn or auto-apply");
        ReconcileJobs();
        Check(CurrentJob("drn.citizen") && Occupancy(id) == 0,"rapid replacement reconciles to Citizen");
        Apply();
        Check(vetoes == 1 && Occupancy(id) == 0 && CurrentJob("drn.citizen"),"fresh application must pass veto");
        veto.Dispose();
        Apply();
        Check(CurrentJob(id) && Occupancy(id) == 1,"new admission can fill released slot");
        Tick();
        Check(ReferenceEquals(paid,profiles.Get(actor.Id)),"no salary inherited from stale approval");
        Tick();
        Check(profiles.Get(actor.Id).Balance == paid.Balance + 25,"fresh admission earns only after full interval");
        handle?.Dispose();
        CloseProfile(actor);
        catalog.Dispose();
    }
}
