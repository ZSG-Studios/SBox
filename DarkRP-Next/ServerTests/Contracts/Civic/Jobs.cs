using System.Text.Json;

public sealed partial class GameManager
{
    public static void CheckJobComparison(string[] assets, string before, string candidate, string[] defined, string report)
    {
        var all = assets.Select(asset => JsonSerializer.Deserialize<JobResource>(asset)).ToArray();
        var ids = all.Select(job => job.JobId).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        var policy = new JobApprovals();
        var rows = JsonSerializer.Deserialize<JsonElement[]>(report);
        bool Load(string json, IEnumerable<JobResource> available)
        {
            FileSystem.Data[JobApprovals.Path] = json;
            if (!AddonJobCatalog.TryBuild(available, ["drn.citizen","drn.courier"], out var jobs, out _))
                throw new Exception("Comparison metadata failed to load");
            return policy.TryReload(jobs.Select(j => (j.Id, j.DisplayName)), out _);
        }

        Check(Load(before, all), "comparison baseline loads with definitions");
        var previous = ids.ToDictionary(id => id, policy.Resolve);
        Check(Load(candidate, all), "comparison candidate loads with definitions");
        var next = ids.ToDictionary(id => id, policy.Resolve);
        Check(rows.Select(row => row.GetProperty("JobId").GetString()).SequenceEqual(ids), "ordered comparison IDs");
        var missing = false;
        foreach (var row in rows)
        {
            var id = row.GetProperty("JobId").GetString();
            var listed = next[id].Status != JobApprovalStatus.Unlisted;
            var orphan = listed && !defined.Contains(id);
            missing |= orphan;
            Check(row.GetProperty("Defined").GetBoolean() == defined.Contains(id)
                && row.GetProperty("Before").GetString() == previous[id].Status.ToString()
                && row.GetProperty("Candidate").GetString() == next[id].Status.ToString()
                && row.GetProperty("BeforeMaxOccupants").Deserialize<int?>() == previous[id].MaxOccupants
                && row.GetProperty("MaxOccupants").Deserialize<int?>() == next[id].MaxOccupants
                && row.GetProperty("Changed").GetBoolean() == (previous[id] != next[id])
                && row.GetProperty("MissingDefinition").GetBoolean() == orphan,
                $"operator comparison matches {id} {previous[id].Status} to {next[id].Status}, missing={orphan}");
        }
        Check(Load(before, all) && Load(candidate, all.Where(job => defined.Contains(job.JobId))) == !missing
            && ids.All(id => policy.Resolve(id) == (missing ? previous[id] : next[id])),
            "comparison predicts atomic reload or retention across all jobs");
        FileSystem.Data.Remove(JobApprovals.Path);
    }

    public static void CheckJobs(string asset, string approval, string brief, string review)
    {
        Current = new GameManager();
        var scene = Game.ActiveScene = Current.Scene;
        scene.Manager = Current;
        var startup = new JobCatalogStartup(scene);
        var host = new Connection { IsHost = true, SteamId = 0 };
        var actor = new Connection { SteamId = 505 };
        Connection.All.Clear();
        Connection.All.Add(actor);
        var job = JsonSerializer.Deserialize<JobResource>(asset);
        var id = job.JobId;
        const string path = JobApprovals.Path;
        void Refresh() => JobCatalogStartup.RefreshCommand(host);
        bool Approved(string name) => Rp.Server.TryGetApprovedJob(scene, id, out var entry, out var cap)
            && entry == new AddonJob(id, name) && cap == 2;
        bool Allowed(string key, int occupied = 0) => Rp.Server.CanEnterJob(scene, actor, key, occupied, out _);

        ResourceLibrary.Mounted = [job];
        ((ISceneStartup)startup).OnHostInitialize();
        Check(AddonJobCatalog.Current.Single().Id == id && !Allowed(id), "mounted without policy");
        FileSystem.Data[path] = approval;
        JobCatalogStartup.RefreshCommand(actor);
        Check(!Allowed(id), "player refresh ignored");
        Refresh();
        Check(Approved("Dock Clerk") && Allowed(id, 1) && !Allowed(id, 2), "paired trusted name and capacity");
        var approved = Rp.Server.GetApprovedJobs(scene);
        Check(approved.Single().Id == id && Rp.Server.TryGetApprovedJob(scene,approved.Single().Id,out var resolved,out _)
            && resolved == approved.Single(), "approved snapshot round trips through exact lookup");
        Check(Rp.Jobs.GetCanonicalId(JobId.Citizen) == "drn.citizen" && Rp.Jobs.GetCanonicalId(JobId.Courier) == "drn.courier"
            && Rp.Jobs.GetCanonicalId((JobId)999) == null, "canonical built-in job IDs");
        // Run a mount callback after the first valid resource has been consumed.
        IEnumerable<JobResource> DuringScan(Action change)
        {
            yield return job;
            change();
        }
        var first = AddonJobCatalog.Current;
        var other = new Scene();
        var otherCatalog = new JobCatalogStartup(other);
        ResourceLibrary.Mounted = DuringScan(() => Game.ActiveScene = other);
        Check(!AddonJobCatalog.TryRefresh(out var stale) && stale == "Job catalog changed during discovery. Refresh again."
            && ReferenceEquals(first,AddonJobCatalog.Current) && otherCatalog.ActiveJobIds() == null,
            "active scene switch cannot publish into another catalog");
        otherCatalog.Dispose();
        Game.ActiveScene = scene;
        Check(Approved("Dock Clerk") && Allowed(id),"original approvals survive failed refresh");
        var retired = startup;
        ResourceLibrary.Mounted = DuringScan(() => startup = new JobCatalogStartup(scene));
        Check(!AddonJobCatalog.TryDiscover([],out var discarded,out var reason) && discarded.Count == 0
            && reason == stale && ReferenceEquals(first,AddonJobCatalog.Current) && !Allowed(id),
            "same-scene catalog replacement discards candidate without inherited approval");
        retired.Dispose();
        ResourceLibrary.Mounted = [job];
        Refresh();
        Check(Approved("Dock Clerk") && Allowed(id),"replacement can retry after stale disposal");

        IReadOnlyList<AddonJob> newer = null;
        ResourceLibrary.Mounted = DuringScan(() =>
        {
            ResourceLibrary.Mounted = [new JobResource { SchemaVersion = 1, JobId = id, DisplayName = "Day Clerk" }];
            Refresh();
            newer = AddonJobCatalog.Current;
        });
        Check(!AddonJobCatalog.TryRefresh(out reason) && reason == stale && ReferenceEquals(newer,AddonJobCatalog.Current)
            && Approved("Day Clerk") && Allowed(id),"older scan cannot overwrite a newer committed refresh");
        ResourceLibrary.Mounted = [job];
        Refresh();
        Check(Approved("Dock Clerk") && !ReferenceEquals(newer,AddonJobCatalog.Current)
            && newer.Single().DisplayName == "Day Clerk","fresh retry preserves detached snapshot");
        var original = AddonJobCatalog.Current;
        var approvalIdentity = JobCatalogStartup.ApprovalIdentity(scene,id);
        const string sentinel = "qa_private_exception";
        int failures = 0;
        IEnumerable<T> Interrupted<T>(T first)
        {
            yield return first;
            failures++;
            throw new InvalidOperationException(sentinel);
        }
        ResourceLibrary.Mounted = Interrupted(job);
        Check(!AddonJobCatalog.TryDiscover([],out var partialJobs,out var discoveryError)
            && discoveryError == "Job discovery failed." && partialJobs.Count == 0 && failures == 1,
            "partial discovery returns no jobs or private exception");
        Check(!Rp.Server.TryRegisterJob(new AddonJob("qa.partial","Partial"),out var refused,out var registrationError)
            && refused == null && registrationError == "Job registration failed." && CompiledJobs.Find("qa.partial") == null
            && failures == 2, "partial registration leaves no handle or raw error");
        var logs = Log.Lines.Count;
        Refresh();
        Check(failures == 3 && Log.Lines.Count == logs + 1 && !Log.Lines.Last().Contains(sentinel)
            && Log.Lines.Last().EndsWith("Job discovery failed.") && ReferenceEquals(original,AddonJobCatalog.Current)
            && Approved("Dock Clerk") && approvalIdentity != null
            && ReferenceEquals(approvalIdentity,JobCatalogStartup.ApprovalIdentity(scene,id)),
            "partial host discovery keeps metadata and job approvals");
        ResourceLibrary.Mounted = [job];
        Refresh();
        Check(!ReferenceEquals(original,AddonJobCatalog.Current) && original.SequenceEqual(AddonJobCatalog.Current)
            && Approved("Dock Clerk") && Allowed(id,1) && ReferenceEquals(approvalIdentity,JobCatalogStartup.ApprovalIdentity(scene,id)),
            "clean discovery republishes unchanged jobs without retiring approval");
        original = AddonJobCatalog.Current;

        var policy = new JobApprovals();
        Check(policy.TryReload([(id,job.DisplayName)],out _), "job policy baseline");
        var previous = policy.Resolve(id);
        Check(!policy.TryReload(Interrupted((id,"Revised")),out var jobError) && failures == 4
            && jobError.StartsWith("Check discovered addon jobs") && !jobError.Contains(sentinel)
            && previous.MaxOccupants == 2 && policy.Resolve(id) == previous, "job policy retains prior name and capacity");

        var agendas = new JobAgendaApprovals();
        var text = JsonSerializer.Deserialize<JobAgendaResource>(brief).Instructions;
        FileSystem.Data[JobAgendaApprovals.Path] = review;
        Check(agendas.TryReload([(id,text)],out _) && agendas.IsAllowed(id,text), "reviewed agenda baseline");
        Check(!agendas.TryReload(Interrupted((id,text + "!")),out var agendaError) && failures == 5
            && agendaError.StartsWith("Check discovered job agendas") && !agendaError.Contains(sentinel)
            && agendas.IsAllowed(id,text) && !agendas.IsAllowed(id,text + "!"), "partial discovery retains exact reviewed agenda");
        FileSystem.Data.Remove(JobAgendaApprovals.Path);
        void Retain(string label)
        {
            Refresh();
            Check(ReferenceEquals(original, AddonJobCatalog.Current) && Approved("Dock Clerk") && Allowed(id, 1), label);
        }

        job.DisplayName = "Night Clerk";
        FileSystem.Data.Remove(path);
        Retain("missing file retains both snapshots");
        FileSystem.Data[path] = "{";
        Retain("invalid file retains both snapshots");
        FileSystem.Data[path] = approval;
        ResourceLibrary.Mounted = [];
        Retain("missing definition retains both snapshots");
        ResourceLibrary.Mounted = [job, job];
        FileSystem.Data[path] = "{}";
        Retain("duplicate discovery cannot publish pending revocation");
        ResourceLibrary.Mounted = [job];
        FileSystem.Data[path] = """{"harbor.dock_clerk":{"Enabled":false}}""";
        Refresh();
        Check(Rp.Server.GetApprovedJobs(scene).Count == 0 && approved.Single().DisplayName == "Dock Clerk", "approval list detached across revocation");
        Check(AddonJobCatalog.Current.Single().DisplayName == "Night Clerk"
            && startup.Lookup(id).Status == JobApprovalStatus.Disabled
            && !Rp.Server.TryGetApprovedJob(scene, id, out _, out _) && !Allowed(id), "disabled job listed but unavailable");
        ResourceLibrary.Mounted = [];
        FileSystem.Data[path] = approval;
        Refresh();
        Check(startup.Lookup(id).Status == JobApprovalStatus.Disabled && !Allowed(id)
            && AddonJobCatalog.Current.Single().Id == id, "missing job cannot reactivate disabled approval");
        FileSystem.Data[path] = "{}";
        Refresh();
        Check(AddonJobCatalog.Current.Count == 0 && startup.Lookup(id).Status == JobApprovalStatus.Unlisted, "explicit removal");
        ResourceLibrary.Mounted = [job];
        FileSystem.Data[path] = approval;
        Refresh();
        Check(Approved("Night Clerk") && Allowed(id), "paired recovery");

        const string press = "press.proofreader";
        var pack = new CityExamples.PressJobs();
        Check(pack.TryLoad(scene, out _) && !Allowed(press), "compiled job staged only");
        FileSystem.Data[path] = """{"harbor.dock_clerk":{"MaxOccupants":2},"press.proofreader":{"MaxOccupants":1}}""";
        Refresh();
        Check(Allowed(press) && !Allowed(press, 1), "approved single slot");
        FileSystem.Data["darkrp/press-closed.txt"] = "";
        Check(!Rp.Server.CanEnterJob(scene, actor, press, 0, out var denial)
            && denial?.RuleId == "press.maintenance" && Allowed(id), "compiled veto scoped to approved job");
        FileSystem.Data[path] = approval;
        Refresh();
        pack.Dispose();
        Refresh();
        Check(!Allowed(press) && Approved("Night Clerk") && AddonJobCatalog.Current.Single().Id == id, "retire approval then unload");
        Current.ExerciseAdmission(host, actor, id);
        Current.ExerciseSalaries(host, actor, id);
        Current.ExerciseAgendas(host, job, approval, JsonSerializer.Deserialize<JobAgendaResource>(brief), review);
        Current.ExerciseTransitions(host, id, approval);
        startup.Dispose();
        Check(!Allowed(id) && !Rp.Server.TryGetApprovedJob(scene, id, out _, out _), "scene disposal invalidates lookup");
    }
}
