public sealed partial class GameManager
{
    private void Apply(Connection who, string request, string expected)
    {
        var before = replies.Count;
        Rpc.Caller = who;
        RequestJob(request);
        Check(replies.Count == before + 1 && replies.Last().EndsWith(" | " + expected, StringComparison.Ordinal)
            && recipients.Last() == (who, who.Id) && Rpc.Recipient == null, "private job reply " + expected);
    }

    private static bool Seats(Scene scene, string id, int expected = 0, int limit = 0) =>
        Rp.Jobs.TryGetOccupancy(scene,id,out var occupied,out var max) == (limit > 0)
        && occupied == expected && max == limit;

    public static void CheckElmbridge(string raw)
    {
        // Pack readers run in a fresh process, independently of the poll fixture.
        FileSystem.Data["darkrp/settings.json"] = "{}";
        foreach (var early in new[] { false, true })
        {
            Current = new GameManager();
            Game.ActiveScene = Current.Scene;
            Current.Scene.Manager = Current;
            Current.ExerciseSeat(System.Text.Json.JsonSerializer.Deserialize<JobResource>(raw), early);
        }
    }

    private void ExerciseSeat(JobResource job, bool early)
    {
        const string id = "elmbridge.archivist", citizen = "drn.citizen";
        const string denied = "Job unavailable. Use rp_job to check openings.";
        const string joined = "Joined Town Archivist. Use rp citizen to leave.";
        var host = new Connection { IsHost = true };
        var rival = new Connection { SteamId = 505 };
        Connection.All.Clear();
        Connection.All.AddRange([owner, rival]);
        additionalPlayers[rival] = new Actor { Owner = rival };
        ResourceLibrary.Mounted = [job];
        var startup = new JobCatalogStartup(Scene);
        var publisher = new JobChangeEvents(Scene);
        var changes = new List<JobChanged>();
        void Review(bool enable)
        {
            FileSystem.Data[JobApprovals.Path] = enable ? """{"elmbridge.archivist":{"MaxOccupants":1}}""" : "{}";
            JobCatalogStartup.RefreshCommand(host);
        }
        Review(true);
        Check(OpenProfile(owner) && OpenProfile(rival), "Elmbridge two applicants");
        Check(Rp.Server.TryObserveJobChanges(Scene,"qa.seat",0,changes.Add,out var audit), "Elmbridge observer");
        var vetoCalls = 0;
        Check(Rp.Server.TryRegisterJobRule(Scene,"qa.veto",0,_ => { vetoCalls++; return true; },out var veto), "Elmbridge veto");
        Check(!Rp.Server.CanEnterJob(Scene,owner,id,out var refusal) && refusal?.RuleId == "qa.veto"
            && vetoCalls == 1 && changes.Count == 0 && Seats(Scene,id,0,1), "occupancy probe invokes one veto without reservation");
        const string settings = "darkrp/settings.json";
        var saved = FileSystem.Data[settings];
        FileSystem.Data[settings] = """{"Modules":{"Jobs":false}}""";
        RpConfig.ReloadCommand(host);
        Check(!Rp.Server.CanEnterJob(Scene,owner,id,out refusal) && refusal == null && vetoCalls == 1
            && changes.Count == 0 && Seats(Scene,id), "disabled occupancy probe skips veto and clears denial");
        FileSystem.Data[settings] = saved;
        RpConfig.ReloadCommand(host);
        Check(Seats(Scene,id,0,1), "empty approved seat readable despite admission veto");
        Check(Seats(null,id) && Seats(new Scene(),id) && Seats(Scene,null) && Seats(Scene,id.ToUpperInvariant())
            && Seats(Scene,citizen) && Seats(Scene,"drn.courier") && Seats(Scene,"elmbridge.absent"),
            "occupancy rejects foreign scene, malformed, built-in and absent jobs with zero outputs");
        var current = Current;
        Current = new GameManager();
        Check(Seats(Scene,id), "occupancy rejects retired manager");
        Current = current;
        Apply(owner,id,denied);
        veto.Dispose();
        Check(vetoCalls == 2 && Rp.Server.CanEnterJob(Scene,owner,id,out refusal) && refusal == null
            && Seats(Scene,id,0,1) && changes.Count == 0, "disposed veto leaves last seat open without reservation");
        Time.NowDouble += 4;
        void ApplyFrench(Connection caller,string requested,string expected)
        {
            Rpc.Caller = caller;
            var before = (replies.Count,changes.Count,LocalStore.Writes.Count);
            ApplyJobLocalized(requested,true);
            var after = (replies.Count,changes.Count,LocalStore.Writes.Count);
            ApplyJobLocalized(requested,true);
            Check(replies.Count == before.Item1 + 1 && replies.Last() == ReplyStatus(caller) + expected
                && recipients.Last() == (caller,caller.Id) && Rpc.Recipient == null
                && after == (replies.Count,changes.Count,LocalStore.Writes.Count),"single private French application " + expected);
        }
        if (early)
        {
            const string unavailable = "Métier indisponible. Utilisez rp_job pour consulter les places disponibles.";
            ApplyFrench(owner,"1",unavailable);
            Time.NowDouble++;
            var index = Connection.All.IndexOf(owner);
            var prior = replies.Count;
            Check(Rp.Server.TryRegisterJobRule(Scene,"qa.turnover",0,_ =>
            {
                Connection.All[index] = new Connection { Id = owner.Id, SteamId = owner.SteamId };
                return false;
            },out var turnover),"application turnover rule");
            try
            {
                using (turnover) ApplyJobLocalized(id,true);
                Check(Connection.All[index] != owner && replies.Count == prior && changes.Count == 0 && Occupancy(id) == 0,
                    "same-ID turnover during admission cannot commit or receive a stale result");
            }
            finally { Connection.All[index] = owner; }
            Time.NowDouble++;
            ApplyFrench(owner,id,"Vous exercez maintenant le métier Town Archivist. Utilisez rp citizen pour le quitter.");
            ApplyFrench(rival,id,unavailable);
            Time.NowDouble += 4;
            ApplyFrench(owner,id,"Vous exercez déjà ce métier.");
        }
        else
        {
            Apply(owner,id,joined);
            Apply(rival,id,denied);
            Time.NowDouble += 4;
            Apply(owner,id,"Already employed here.");
        }
        Time.NowDouble += 4;
        RunRoleplay(owner,"citizen",sessions[owner.Id].Route.Ticket);
        Time.NowDouble += 4;
        Apply(rival,id,joined);
        Apply(owner,id,denied);
        Check(Seats(Scene,id,1,1), "public occupancy reads full seat");
        Check(Rp.Server.TryRegisterJobRule(Scene,"qa.full",0,_ => { vetoCalls++; return true; },out var full),
            "full-seat probe observer");
        Check(!Rp.Server.CanEnterJob(Scene,owner,id,out refusal) && refusal == null && vetoCalls == 2
            && changes.Count == 3 && Seats(Scene,id,1,1), "full occupancy probe skips veto and leaves incumbent untouched");
        full.Dispose();
        if (early)
        {
            Time.NowDouble++;
            RunRoleplay(owner, "watchjob " + id, sessions[owner.Id].Route.Ticket);
            Check(sessions[owner.Id].WatchedApproval != null, "full seat watch captures current approval");
        }
        Review(false);
        Check(Seats(Scene,id), "removed approval hides seat immediately");
        if (early)
        {
            Review(true);
            Check(Seats(Scene,id,0,1), "restoring approval cannot count a retired incumbent");
        }
        Time.NowDouble += 4;
        Apply(rival,id,denied);
        Check(Occupancy(id) == 0 && changes.Count == 3, "withdrawn seat cannot revive before reconciliation");
        RealTime.NowDouble += 2;
        ReconcileJobs();
        if (early) Check(sessions[owner.Id].WatchedJob == null
            && !replies.Any(text => text.Contains("Opening for Town Archivist")),
            "withdrawal and same-ID reapproval do not transfer job watch");
        if (!early) Review(true);
        Time.NowDouble += 4;
        RealTime.NowDouble += 60;
        Apply(rival,id,joined);
        Connection.All.Remove(rival);
        CloseProfile(rival);
        Check(Occupancy(id) == 0 && Seats(Scene,id,0,1) && changes.Count == 5, "disconnect frees seat without a transition");
        Time.NowDouble += 4;
        Apply(owner,id,joined);
        Check(Occupancy(id) == 1 && Rp.Jobs.TryGetCurrent(owner,out var active) && active == id
            && changes.SequenceEqual([new JobChanged(101,citizen,id),new JobChanged(101,id,citizen),
                new JobChanged(505,citizen,id),new JobChanged(505,id,citizen),
                new JobChanged(505,citizen,id),new JobChanged(101,citizen,id)]),
            "Elmbridge exact six transitions, early reapproval " + early);
        if (early) { ExerciseCapacity(host,rival,changes); CloseProfile(owner); }
        else ExerciseWatch(host, rival, id);
        audit.Dispose();
        publisher.Dispose();
        startup.Dispose();
        Check(Seats(Scene,id), "retired job catalog clears occupancy outputs");
        FileSystem.Data.Remove(JobApprovals.Path);
        ResourceLibrary.Mounted = [];
        Connection.All.Clear();
    }

    private void ExerciseWatch(Connection host, Connection watcher, string id)
    {
        var bystander = new Connection { SteamId = 509 };
        Connection.All.AddRange([watcher, bystander]);
        Check(OpenProfile(watcher) && OpenProfile(bystander), "watcher and bystander admitted");
        var session = sessions[watcher.Id];
        void Send(string action)
        {
            Time.NowDouble++;
            RunRoleplay(watcher, action, session.Route.Ticket);
        }
        Send("courier");
        Send("start");
        var profile = Accounts.Get(watcher.Id);
        var ticket = session.Route.Ticket;
        Check(session.Route.Active && profile.Job == JobId.Courier && Seats(Scene,id,1,1), "working Courier sees full role");
        var calls = 0;
        Check(Rp.Server.TryRegisterJobRule(Scene, "qa.watch", 0, _ => { calls++; return true; }, out var rule),
            "watch admission observer registered");
        FileSystem.Data[JobSwitchConfig.Path] = """{"WatchSeconds":10,"MaxWatchSeconds":15}""";
        ReloadJobSwitches(host);
        const string watching = "Watching Town Archivist for 10s. No seat reserved.";
        void Command(string action, string expected)
        {
            var before = replies.Count;
            Send(action);
            Check(replies.Count == before + 1 && replies.Last() == ReplyStatus(watcher) + expected
                && recipients.Last() == (watcher, watcher.Id) && Rpc.Recipient == null, "private job watch " + expected);
        }
        var writes = LocalStore.Writes.Count;
        var broadcasts = notices.Count;
        const string excludeCurrent = """{"WatchSeconds":10,"MaxWatchSeconds":15,"DisabledWatchJobs":["elmbridge.archivist"]}""";
        const string excludeOther = """{"WatchSeconds":10,"MaxWatchSeconds":15,"DisabledWatchJobs":["harbor.dock_clerk"]}""";
        void Exclude(string policy)
        {
            FileSystem.Data[JobSwitchConfig.Path] = policy;
            ReloadJobSwitches(host);
        }
        Command("watchjob " + id, watching);
        Exclude(excludeCurrent);
        Command("watchoptions " + id, $"Job alerts disabled for {id}.");
        Command("jobwatch", "No job alert set.");
        Command("watchjob " + id, "Job alerts unavailable.");
        Command("timedwatch 1 " + id, "Job alerts unavailable.");
        Check(session.WatchedJob == null && Seats(Scene,id,1,1), "selective watch exclusion retires prior alert without changing occupancy");
        Exclude(excludeOther);
        Command("watchjob " + id, watching);
        Exclude(excludeCurrent);
        var silent = replies.Count;
        RealTime.NowDouble++;
        ReconcileJobs();
        Check(replies.Count == silent && session.WatchedJob == null, "selectively excluded watch retires silently during reconciliation");
        Exclude(excludeOther);
        void TimedAlert(string jobId,int seconds,bool french,string text)
        {
            Time.NowDouble++;
            Rpc.Caller = watcher;
            var before = replies.Count;
            RequestTimedJobWatch(jobId,seconds,french);
            Check(replies.Count == before + 1 && replies.Last() == ReplyStatus(watcher) + text
                && recipients.Last() == (watcher,watcher.Id) && Rpc.Recipient == null && LastReplyTicket == ticket,
                "private localized timed watch " + text);
        }
        TimedAlert(id,15,true,"Alerte pour Town Archivist pendant 15 s. Aucune place réservée.");
        var localizedApproval = session.WatchedApproval;
        var localizedDeadline = session.WatchDeadline;
        TimedAlert(id,0,true,"Choisissez une durée de 1 à 3 600 secondes.");
        TimedAlert(id,3601,false,"Choose a duration from 1 to 3600 seconds.");
        TimedAlert(id,16,true,"Alertes de métier indisponibles.");
        TimedAlert(id + " ",1,false,"Job alerts unavailable.");
        Check(localizedApproval != null && ReferenceEquals(localizedApproval,session.WatchedApproval)
            && session.WatchedJob == id && session.WatchDeadline == localizedDeadline && localizedDeadline == RealTime.NowDouble + 15,
            "invalid durations, host maximum and malformed ID leave prior subscription intact");
        var customDeadline = RealTime.NowDouble + 15;
        Command("timedwatch 15 " + id, "Watching Town Archivist for 15s. No seat reserved.");
        var approvalAtStart = session.WatchedApproval;
        RealTime.NowDouble += 2;
        Command("watchoptions " + id, $"Job alerts for {id}: default 10s, maximum 15s.");
        Command("watchoptions missing.job", "Job alerts unavailable.");
        Check(session.WatchedJob == id && session.WatchDeadline == customDeadline
            && ReferenceEquals(session.WatchedApproval, approvalAtStart) && session.Route.Ticket == ticket
            && Seats(Scene,id,1,1), "watchoptions preserves active watch, route and seats");
        foreach (var invalid in new[] { "0", "01", "-1", "3601" })
            Command($"timedwatch {invalid} {id}", "Use timedwatch <seconds> <job ID>.");
        Command("timedwatch 16 " + id, "Job alerts unavailable.");
        Command("watchjob harbor.dock_clerk", "Job alerts unavailable.");
        Command("timedwatch 1 harbor.dock_clerk", "Job alerts unavailable.");
        Command("timedwatch 1 missing.job", "Job alerts unavailable.");
        Check(session.WatchedJob == id && ReferenceEquals(session.WatchedApproval, approvalAtStart)
            && session.WatchDeadline == customDeadline, "invalid timedwatch requests preserve live deadline and approval");
        RealTime.NowDouble = customDeadline - 0.125;
        Command("jobwatch", $"Watching {id}. 1s remaining.");
        var watchMessages = replies.Count;
        Rpc.Caller = watcher;
        Time.NowDouble++;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,watcher),"localized countdown selects the watcher");
            RealTime.NowDouble = customDeadline;
        };
        try
        {
            RequestJobWatch("status","",true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && replies.Skip(watchMessages).Single() == ReplyStatus(watcher) + "Aucune alerte de métier."
                && recipients.Last() == (watcher,watcher.Id) && session.WatchDeadline == customDeadline
                && ReferenceEquals(session.WatchedApproval,approvalAtStart) && session.Route.Ticket == ticket,
                "delivery at expiry reports no watch without clearing or renewing the stored alert");
        }
        finally { Rpc.OnNextRecipient = null; }
        Command("jobwatch", "No job alert set.");
        Check(session.WatchedJob == null && session.WatchDeadline == 0, "timedwatch expires at chosen duration");
        Command("timedwatch 1 " + id, "Watching Town Archivist for 1s. No seat reserved.");
        Command("unwatchjob", "Job alert cancelled.");
        FileSystem.Data[JobSwitchConfig.Path] = """{"WatchSeconds":10,"MaxWatchSeconds":0}""";
        ReloadJobSwitches(host);
        Command("watchoptions " + id, $"Job alerts for {id}: default 10s, custom duration disabled.");
        Command("timedwatch 1 " + id, "Job alerts unavailable.");
        Command("watchjob " + id, watching);
        var original = session.WatchedApproval;
        var deadline = session.WatchDeadline;
        Command("watchjob missing.job", "Job alerts unavailable.");
        Check(original != null && ReferenceEquals(original, session.WatchedApproval) && session.WatchDeadline == deadline,
            "invalid replacement keeps original job watch");
        Command("unwatchjob", "Job alert cancelled.");
        Command("unwatchjob", "No job alert set.");
        Command("watchjob " + id, watching);
        var expires = session.WatchDeadline;
        RealTime.NowDouble = expires - 0.125;
        Command("jobwatch", $"Watching {id}. 1s remaining.");
        Check(session.WatchDeadline == expires, "job watch status keeps original deadline");
        RealTime.NowDouble = expires;
        Command("jobwatch", "No job alert set.");
        ReconcileJobs();
        Check(session.WatchedJob == null && session.WatchedApproval == null && session.WatchDeadline == 0,
            "job watch expires exactly at deadline");
        Command("watchjob " + id, watching);
        FileSystem.Data[JobSwitchConfig.Path] = """{"WatchSeconds":0,"MaxWatchSeconds":15}""";
        ReloadJobSwitches(host);
        RealTime.NowDouble++;
        ReconcileJobs();
        Command("watchjob " + id, "Job alerts unavailable.");
        Command("timedwatch 1 " + id, "Job alerts unavailable.");
        Check(session.WatchedJob == null, "disabled policy retires job watch and refuses new alerts");
        FileSystem.Data[JobSwitchConfig.Path] = """{"WatchSeconds":10}""";
        ReloadJobSwitches(host);
        FileSystem.Data[BuiltinJobConfig.Path] = """{"CourierLimit":1,"CourierWatchSeconds":20,"CourierTint":3}""";
        ReloadBuiltinJobs(host);
        Alert("courierwatch");
        var courierReader = sessions[bystander.Id];
        var courierExpiry = courierReader.CourierWatchUntil;
        var courierIdentity = courierReader.CourierWatchIdentity;
        var courierOutput = replies.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,bystander),"Courier watch reader selected");
            Alert("courierwatch");
        };
        try
        {
            Alert("courierwatchstatus fr");
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && courierIdentity != null
                && !ReferenceEquals(courierIdentity,courierReader.CourierWatchIdentity)
                && courierReader.CourierWatchUntil == courierExpiry
                && replies.Skip(courierOutput).Single() == ReplyStatus(bystander) + "Watching Courier for 20s. No seat reserved."
                && recipients.Last() == (bystander,bystander.Id),"same-deadline replacement retires the old Courier status");
        }
        finally { Rpc.OnNextRecipient = null; }
        courierIdentity = courierReader.CourierWatchIdentity;
        courierOutput = replies.Count;
        Rpc.OnNextRecipient = _ => RealTime.NowDouble = courierExpiry;
        try
        {
            Alert("courierwatchstatus fr");
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && replies.Skip(courierOutput).Single() == ReplyStatus(bystander) + "Aucune alerte de livraison."
                && recipients.Last() == (bystander,bystander.Id) && courierReader.CourierWatchUntil == courierExpiry
                && ReferenceEquals(courierIdentity,courierReader.CourierWatchIdentity),
                "delivery at expiry reports no Courier watch without pruning or renewing it");
        }
        finally { Rpc.OnNextRecipient = null; }
        Alert("watchjob " + id);
        Check(sessions[bystander.Id].WatchedJob == id, "second watcher registered before rejoin");
        var courierActor = additionalPlayers[watcher];
        var previousTint = courierActor.ClothingPreset;
        var priorAppearance = session.NextAppearance;
        courierActor.ClothingPreset = 3;
        Time.NowDouble++;
        Rpc.Caller = watcher;
        var beforeUniform = replies.Count;
        ReadCurrentJobUniform(false);
        Check(replies.Count == beforeUniform + 1 && replies.Last() == ReplyStatus(watcher) + "Your tint matches the suggested uniform."
            && recipients.Last() == (watcher,watcher.Id) && courierActor.ClothingPreset == 3
            && priorAppearance == session.NextAppearance && session.Route.Ticket == ticket && LocalStore.Writes.Count == writes,
            "working Courier can compare the uniform without applying or changing route");
        courierActor.ClothingPreset = previousTint;
        void Alert(string action)
        {
            Time.NowDouble++;
            RunRoleplay(bystander, action, Guid.Empty);
        }
        var optional = sessions[bystander.Id];
        var optionalDeadline = optional.WatchDeadline;
        Alert("courierwatch");
        Check(optional.CourierWatchUntil == RealTime.NowDouble + 20, "Courier alert alongside optional watch");
        Alert("courierunwatch");
        Check(optional.CourierWatchUntil == 0 && optional.WatchedJob == id && optional.WatchDeadline == optionalDeadline,
            "Courier alert cancellation preserves optional job watch");
        Alert("courierwatch fr");
        Command("watchjob " + id, watching);
        var firstDeadline = session.WatchDeadline;
        var otherDeadline = sessions[bystander.Id].WatchDeadline;
        Command("jobwatch", $"Watching {id}. 10s remaining.");
        Time.NowDouble++;
        Check(CaptureRead(bystander, () => RunRoleplay(bystander, "jobwatch", Guid.Empty)) == $"Watching {id}. 10s remaining."
            && session.WatchDeadline == firstDeadline && sessions[bystander.Id].WatchDeadline == otherDeadline,
            "both watchers privately read status without renewing either deadline");
        Connection.All.Remove(bystander);
        CloseProfile(bystander);
        bystander = new Connection { Id = bystander.Id, SteamId = bystander.SteamId };
        Connection.All.Add(bystander);
        Check(optional.CourierWatchUntil > RealTime.NowDouble && OpenProfile(bystander)
            && sessions[bystander.Id] is { WatchedJob:null, CourierWatchUntil:0 }, "same-ID rejoin inherits neither watch");
        Alert("courierwatch fr");
        var candidate = sessions[bystander.Id];
        var candidateTicket = candidate.Route.Ticket;
        var candidateProfile = Accounts.Get(bystander.Id);
        Check(candidate.CourierWatchFrench && candidate.CourierWatchUntil > RealTime.NowDouble, "fresh French Courier alert");
        void FrenchWatch(string action,string expected)
        {
            Time.NowDouble++;
            Rpc.Caller = bystander;
            var before = replies.Count;
            RequestJobWatch(action,action is "start" or "options" ? id : "",true);
            Check(replies.Count == before + 1 && replies.Last() == ReplyStatus(bystander) + expected
                && recipients.Last() == (bystander,bystander.Id) && Rpc.Recipient == null,"French job watch " + action);
        }
        const string frenchStart = "Alerte pour Town Archivist pendant 10 s. Aucune place réservée.";
        FrenchWatch("options",$"Alertes pour {id} : 10 s par défaut, maximum 10 s.");
        FrenchWatch("start",frenchStart);
        FrenchWatch("stop","Alerte de métier annulée.");
        FrenchWatch("status","Aucune alerte de métier.");
        Alert("watchjob " + id);
        var legacyApproval = candidate.WatchedApproval;
        FrenchWatch("start",frenchStart);
        Check(legacyApproval != null && !ReferenceEquals(legacyApproval,candidate.WatchedApproval)
            && candidate.CourierWatchFrench,"French replacement preserves independent Courier alert");
        var beforeWatchRead = (replies.Count,recipients.Count);
        var priorWatch = candidate.WatchedApproval;
        var priorWatchDeadline = candidate.WatchDeadline;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,bystander),"watch status selects the original admission");
            Time.NowDouble++;
            RequestJobWatch("start",id,true);
        };
        try
        {
            Time.NowDouble++;
            Rpc.Caller = bystander;
            RequestJobWatch("status","",true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && (replies.Count,recipients.Count) == (beforeWatchRead.Item1+1,beforeWatchRead.Item2+1)
                && replies.Last() == ReplyStatus(bystander) + frenchStart && recipients.Last() == (bystander,bystander.Id)
                && candidate.WatchDeadline == priorWatchDeadline && !ReferenceEquals(priorWatch,candidate.WatchedApproval),
                "same job and deadline replacement delivers only its own start confirmation");
        }
        finally { Rpc.OnNextRecipient = null; }
        var currentWatch = candidate.WatchedApproval;
        FrenchWatch("status",$"Alerte pour {id}. Il reste 10 s.");
        Check(ReferenceEquals(currentWatch,candidate.WatchedApproval) && candidate.WatchDeadline == priorWatchDeadline
            && candidate.Route.Ticket == candidateTicket && ReferenceEquals(candidateProfile,Accounts.Get(bystander.Id)),
            "fresh status never replaces, renews or applies the watched job");
        Alert("jobwatch");
        Check(session.WatchedJob == id && session.WatchDeadline == firstDeadline, "other watcher rejoin preserves first alert");
        var count = replies.Count;
        RealTime.NowDouble++;
        ReconcileJobs();
        Check(replies.Count == count && session.WatchedJob == id, "full job watch remains silent");
        Command("jobwatch", $"Watching {id}. 9s remaining.");
        count = replies.Count;
        var recipientOffset = recipients.Count;
        Guid firstTicket = default;
        onEventReply = () => firstTicket = LastReplyTicket;
        Connection.All.Remove(owner);
        CloseProfile(owner);
        RealTime.NowDouble++;
        ReconcileJobs();
        RealTime.NowDouble++;
        ReconcileJobs();
        var alerts = replies.Skip(count).Zip(recipients.Skip(recipientOffset),(text,target) => (text,target))
            .Zip(new[] { firstTicket,LastReplyTicket },(row,route) => (row.text,row.target,route)).ToArray();
        Check(replies.Count == count + 2 && alerts.Contains((ReplyStatus(watcher) + $"Opening for Town Archivist ({id}). No seat reserved.",
                (watcher,watcher.Id),ticket)) && alerts.Contains((ReplyStatus(bystander) + $"Une place est libre pour Town Archivist ({id}). Aucune place réservée.",
                (bystander,bystander.Id),candidateTicket)) && session.WatchedJob == null && candidate.WatchedJob == null
            && notices.Count == broadcasts,"one private opening per watcher in the enrollment language despite English status read");
        Command("jobwatch", "No job alert set.");
        Check(Seats(Scene,id,0,1) && calls == 0 && ReferenceEquals(profile,Accounts.Get(watcher.Id))
            && session.CustomJob == null && session.Route.Active && session.Route.Ticket == ticket && LocalStore.Writes.Count == writes,
            "job watch preserves live Courier route without admission, reservation or write");
        rule.Dispose();
        CloseProfile(watcher);
        count = replies.Count;
        RealTime.NowDouble++;
        ReconcileJobs();
        RealTime.NowDouble++;
        ReconcileJobs();
        Check(replies.Count == count + 1 && recipients.Last() == (bystander, bystander.Id)
            && replies.Last() == ReplyStatus(bystander) + "Une place de livreur est libre. Aucune place réservée."
            && candidate.CourierWatchUntil == 0 && !candidate.CourierWatchFrench && candidate.Route.Ticket == candidateTicket
            && CourierOccupancy() == 0 && ReferenceEquals(candidateProfile, Accounts.Get(bystander.Id))
            && LocalStore.Writes.Count == writes && notices.Count == broadcasts, "Courier alert once without enrollment or writes");
        FileSystem.Data.Remove(BuiltinJobConfig.Path);
        CloseProfile(bystander);
        FileSystem.Data.Remove(JobSwitchConfig.Path);
    }

    // Continue from the final handoff to 101 so the first of eight transitions is already recorded.
    private void ExerciseCapacity(Connection host, Connection rival, List<JobChanged> changes)
    {
        var offset = changes.Count - 1;
        const string id = "elmbridge.archivist", citizen = "drn.citizen";
        const string denied = "Job unavailable. Use rp_job to check openings.";
        const string joined = "Joined Town Archivist. Use rp citizen to leave.";
        var third = new Connection { SteamId = 606 };
        Connection.All.AddRange([rival,third]);
        additionalPlayers[third] = new Actor { Owner = third };
        Check(OpenProfile(rival) && OpenProfile(third), "capacity applicants ready");
        void Refresh(int cap)
        {
            FileSystem.Data[JobApprovals.Path] = cap == 0 ? "{" : $$$"""{"elmbridge.archivist":{"MaxOccupants":{{{cap}}} }}""";
            JobCatalogStartup.RefreshCommand(host);
            Time.NowDouble += 4;
        }
        void Leave(Connection player)
        {
            Time.NowDouble += 4;
            RunRoleplay(player,"citizen",sessions[player.Id].Route.Ticket);
            Time.NowDouble += 4;
        }
        void OverCap()
        {
            Refresh(1);
            for (var i = 0; i < 2; i++) { RealTime.NowDouble += 2; ReconcileJobs(); }
            Check(Occupancy(id) == 2 && Seats(Scene,id,2,1) && sessions[owner.Id].ActiveCustomJob == id && sessions[rival.Id].ActiveCustomJob == id,
                "lower cap retains both incumbents");
            Apply(third,"1","Town Archivist (2/1) — rp_job elmbridge.archivist");
            Time.NowDouble += 4;
            Apply(third,id,denied);
        }
        RealTime.NowDouble += 60;
        Refresh(2);
        Apply(rival,id,joined);
        OverCap();
        Leave(owner);
        Check(Seats(Scene,id,1,1), "remaining occupant fills reduced cap");
        Apply(third,id,denied);
        Leave(rival);
        Apply(third,id,joined);
        Apply(owner,id,denied);
        Refresh(2);
        Check(Rp.Server.TryRegisterJobRule(Scene,"qa.reduce",0,_ => { Refresh(1); return false; },out var rule),
            "lower capacity during admission");
        Apply(rival,id,denied);
        rule.Dispose();
        Apply(owner,id,denied);
        Check(Occupancy(id) == 1 && sessions[third.Id].ActiveCustomJob == id, "callback reduction protects sole incumbent");
        Leave(third);
        RealTime.NowDouble += 60;
        Apply(rival,id,joined);
        Apply(owner,id,denied);
        Refresh(2);
        Apply(owner,id,joined);
        OverCap();
        Refresh(0);
        Check(Seats(Scene,id,2,1), "public occupancy preserves excess after malformed refresh");
        Apply(third,"1","Town Archivist (2/1) — rp_job elmbridge.archivist");
        Refresh(2);
        Apply(third,id,denied);
        Check(Occupancy(id) == 2 && changes.Skip(offset).SequenceEqual([
            new JobChanged(101,citizen,id),new JobChanged(505,citizen,id),new JobChanged(101,id,citizen),
            new JobChanged(505,id,citizen),new JobChanged(606,citizen,id),new JobChanged(606,id,citizen),
            new JobChanged(505,citizen,id),new JobChanged(101,citizen,id)]), "Elmbridge capacity exact eight events");
        CheckJobPages(host,id);
        Check(changes.Count == offset + 8, "opening pages publish no job transitions");
        CloseProfile(third);
        CloseProfile(rival);
    }

    private readonly List<(Connection Target,Guid Recipient,Guid Request,int Page,string Payload)> jobChoiceReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveJobChoices(Guid recipient,Guid request,int page,string payload,bool capture = true) =>
        jobChoiceReplies.Add((Rpc.Recipient,recipient,request,page,payload));

    private void CheckJobPages(Connection host, string incumbent)
    {
        var original = ResourceLibrary.Mounted;
        var extras = new[] { "alpha", "bravo", "charlie", "delta" }.Select(name =>
            new JobResource { SchemaVersion = 1, JobId = "city." + name, DisplayName = name }).ToArray();
        ResourceLibrary.Mounted = original.Concat(extras.Reverse()).ToArray();
        var rules = extras.ToDictionary(j => j.JobId, _ => new { MaxOccupants = 3 });
        string Row(JobResource j) => $"{j.DisplayName} (0/3) — rp_job {j.JobId}";
        var four = string.Join("\n",extras.Select(Row));
        var three = string.Join("\n",extras.Skip(1).Select(Row));
        const string empty = "No optional jobs on this page.";
        const string next = "\nNext page: rp_job 2";
        const string over = "Town Archivist (2/1) — rp_job elmbridge.archivist";
        void Refresh()
        {
            FileSystem.Data[JobApprovals.Path] = System.Text.Json.JsonSerializer.Serialize(rules);
            JobCatalogStartup.RefreshCommand(host);
        }
        void Openings(int page, string expected, bool french = false)
        {
            Rpc.Caller = owner;
            Time.NowDouble++;
            var before = replies.Count;
            if (french) BrowseOpenJobsLocalized(page,true);
            else BrowseOpenJobs(page);
            RequestJob("1");
            Check(replies.Count == before + 1 && replies.Last() == ReplyStatus(owner) + expected
                && recipients.Last() == (owner, owner.Id) && Rpc.Recipient == null,
                "private openings page shares browse throttle " + page);
        }
        var tail = new[] { "echo", "foxtrot" }.Select(name =>
            new JobResource { SchemaVersion = 1, JobId = "town." + name, DisplayName = name }).ToArray();
        var catalog = ResourceLibrary.Mounted;
        ResourceLibrary.Mounted = catalog.Concat(tail).ToArray();
        rules.Remove(extras[0].JobId);
        foreach (var job in tail) rules[job.JobId] = new { MaxOccupants = 3 };
        rules[incumbent] = new { MaxOccupants = 2 };
        Refresh();
        var writes = LocalStore.Writes.Count;
        Openings(1, three + "\n" + Row(tail[0]) + "\nNext page: rp_open_jobs 2");
        Openings(2, Row(tail[1]));
        Openings(3, "No open optional jobs on this page.");
        Openings(1, three + "\n" + Row(tail[0]) + "\nPage suivante : rp_open_jobs 2",true);
        Openings(2, Row(tail[1]),true);
        Openings(3, "Aucun métier optionnel avec une place libre sur cette page.",true);
        Check(Seats(Scene,incumbent,2,2) && sessions[owner.Id].ActiveCustomJob == incumbent
            && JobPage(1,false).Contains("Town Archivist (2/2)") && LocalStore.Writes.Count == writes,
            "exact-full job filtered before paging without changing ordinary list or incumbent");
        ResourceLibrary.Mounted = catalog;
        foreach (var job in tail) rules.Remove(job.JobId);
        rules[extras[0].JobId] = new { MaxOccupants = 3 };
        rules[incumbent] = new { MaxOccupants = 1 };
        Refresh();
        Openings(1, four);
        Openings(1, four,true);
        void CatalogRead(int page,string expected)
        {
            var current = sessions[owner.Id];
            var prior = (current.CustomJob,current.Route.Ticket,notices.Count,LocalStore.Writes.Count);
            var output = replies.Count;
            var targets = recipients.Count;
            Time.NowDouble++;
            Rpc.Caller = owner;
            BrowseJobsLocalized(page,true);
            Check(replies.Skip(output).Single() == ReplyStatus(owner) + expected
                && recipients.Skip(targets).Single() == (owner,owner.Id) && Rpc.Recipient == null
                && ReferenceEquals(sessions[owner.Id],current) && Seats(Scene,incumbent,2,1)
                && prior == (current.CustomJob,current.Route.Ticket,notices.Count,LocalStore.Writes.Count),
                "French catalog reads include full roles without applying or reserving a seat");
        }
        CatalogRead(1,four + "\nPage suivante : rp_job 2");
        CatalogRead(2,over);
        CatalogRead(3,"Aucun métier optionnel sur cette page.");
        CatalogRead(0,"Page invalide. Utilisez rp_job 1.");
        var data = FileSystem.Data;
        const string settingsPath = "darkrp/settings.json";
        var previousSettings = data[settingsPath];
        var previousBriefs = data.FileExists(JobBriefConfig.Path) ? data[JobBriefConfig.Path] : null;
        void Choices(int page,string expected,bool french = false,Guid? nonce = null,bool openings = false)
        {
            var request = nonce ?? Guid.NewGuid();
            var prior = (replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count);
            var current = sessions[owner.Id];
            var profile = Accounts.Get(owner.Id);
            var state = (current.CustomJob,current.Route.Active,current.Route.Ticket);
            jobChoiceReplies.Clear();
            Rpc.Caller = owner;
            Time.NowDouble++;
            if (openings) FetchOpenJobChoices(page,request,french);
            else FetchJobChoices(page,request,french);
            Check(Rpc.Recipient == null && (expected == null ? jobChoiceReplies.Count == 0
                : jobChoiceReplies.Single() == (owner,owner.Id,request,page,expected))
                && prior == (replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count)
                && ReferenceEquals(current,sessions[owner.Id]) && ReferenceEquals(profile,Accounts.Get(owner.Id))
                && state == (current.CustomJob,current.Route.Active,current.Route.Ticket),
                "private optional job choices preserve admission and route on page " + page);
        }
        try
        {
            data[JobBriefConfig.Path] = """{"city.alpha":{"English":"Should not appear","PickerLabel":"Port","FrenchPickerLabel":"Quai"},"city.bravo":{"English":"Staff","PickerLabel":"Desk"},"city.charlie":"Legacy"}""";
            const string firstChoices = "city.alpha\tPort\ncity.bravo\tDesk\ncity.charlie\tcharlie";
            Choices(1,firstChoices);
            Choices(1,"city.alpha\tQuai\ncity.bravo\tDesk\ncity.charlie\tcharlie",true);
            Choices(2,"city.delta\tdelta\nelmbridge.archivist\tTown Archivist");
            ResourceLibrary.Mounted = catalog.Concat(tail).ToArray();
            foreach (var job in tail) rules[job.JobId] = new { MaxOccupants = 3 };
            rules[incumbent] = new { MaxOccupants = 2 };
            Refresh();
            const string openRows = "city.delta\tdelta\ntown.echo\techo\ntown.foxtrot\tfoxtrot";
            Choices(2,openRows,openings:true);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner),"open choices selected the current reader before withdrawal");
                rules.Remove(extras[0].JobId);
                Refresh();
            };
            try
            {
                Choices(2,null,openings:true);
                Check(Rpc.OnNextRecipient == null && Seats(Scene,extras[0].JobId),
                    "losing an earlier approval during delivery suppresses the shifted page without an empty substitute");
            }
            finally { Rpc.OnNextRecipient = null; }
            Choices(2,"town.echo\techo\ntown.foxtrot\tfoxtrot",openings:true);
            rules[extras[0].JobId] = new { MaxOccupants = 3 };
            Refresh();
            Choices(2,openRows,openings:true);
            Choices(3,"",openings:true);
            rules[incumbent] = new { MaxOccupants = 3 };
            Refresh();
            Choices(2,"city.delta\tdelta\nelmbridge.archivist\tTown Archivist\ntown.echo\techo",openings:true);
            data.DuringBriefRead = () => { rules[incumbent] = new { MaxOccupants = 2 }; Refresh(); };
            Choices(2,"",openings:true);
            Check(data.DuringBriefRead == null && Seats(Scene,incumbent,2,2),"late loss of last seat retires openings without admission");
            Choices(2,openRows,openings:true);
            ResourceLibrary.Mounted = catalog;
            foreach (var job in tail) rules.Remove(job.JobId);
            rules[incumbent] = new { MaxOccupants = 1 };
            Refresh();
            Choices(3,"");
            Choices(9999,"");
            var validLabels = data[JobBriefConfig.Path];
            data[JobBriefConfig.Path] = """{"city.alpha":{"English":"Bad","FrenchPickerLabel":"No base"}}""";
            Choices(1,"city.alpha\talpha\ncity.bravo\tbravo\ncity.charlie\tcharlie",true);
            data[JobBriefConfig.Path] = validLabels;
            var slot = Connection.All.IndexOf(owner);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner),"empty choices target the original admission");
                Connection.All[slot] = new Connection { Id = owner.Id, SteamId = owner.SteamId };
            };
            try
            {
                Choices(3,null);
                Check(Rpc.OnNextRecipient == null && !ReferenceEquals(Connection.Find(owner.Id),owner),
                    "a replacement connection cannot inherit even an empty picker page");
            }
            finally { Rpc.OnNextRecipient = null; Connection.All[slot] = owner; }
            Choices(3,"");
            data.DuringBriefRead = () => Connection.All[slot] = new Connection { Id = owner.Id, SteamId = owner.SteamId };
            try { Choices(1,null); }
            finally { Connection.All[slot] = owner; }
            Choices(1,null,nonce:Guid.Empty);
            Choices(0,null);
            Choices(10000,null);
            data.DuringBriefRead = () => { rules.Remove(extras[0].JobId); Refresh(); };
            Choices(1,"");
            Check(data.DuringBriefRead == null,"withdrawal during picker lookup cannot return retired labels");
            rules[extras[0].JobId] = new { MaxOccupants = 3 };
            Refresh();
            Choices(1,firstChoices);
            data[settingsPath] = """{"Modules":{"Jobs":false}}""";
            RpConfig.ReloadCommand(host);
            Choices(1,"");
        }
        finally
        {
            data.DuringBriefRead = null;
            if (previousBriefs == null) data.Remove(JobBriefConfig.Path);
            else data[JobBriefConfig.Path] = previousBriefs;
            data[settingsPath] = previousSettings;
            RpConfig.ReloadCommand(host);
        }
        Check(JobPage(1,false) == four + next && JobPage(2,false) == over && JobPage(3,false) == empty
            && Seats(Scene,incumbent,2,1) && extras.All(j => Seats(Scene,j.JobId,0,3)),
            "five approved jobs keep concentrated excess on second page");
        rules.Remove(extras[0].JobId);
        Refresh();
        Check(JobPage(1,false) == three + "\n" + over && JobPage(2,false) == empty && Seats(Scene,incumbent,2,1)
            && Seats(Scene,extras[0].JobId), "four approved jobs shift excess to first page without continuation");
        rules[extras[0].JobId] = new { MaxOccupants = 3 };
        rules.Remove(incumbent);
        Refresh();
        Check(JobPage(1,false) == four && JobPage(2,false) == empty && Seats(Scene,incumbent),
            "withdrawal immediately removes occupied row from both views");
        rules[incumbent] = new { MaxOccupants = 1 };
        Refresh();
        Check(JobPage(1,false) == four + next && JobPage(2,false) == "Town Archivist (0/1) — rp_job elmbridge.archivist"
            && Seats(Scene,incumbent,0,1), "reapproval cannot restore retired seats before reconciliation");
        ResourceLibrary.Mounted = original;
    }

    private void CheckBrief(Connection actor, string id, string expected, bool? french = null)
    {
        var session = sessions[actor.Id];
        var profile = Accounts.Get(actor.Id);
        var state = (session.CustomJob, session.Route.Active, session.Route.Ticket, LocalStore.Writes.Count, notices.Count);
        var count = replies.Count;
        Time.NowDouble++;
        Rpc.Caller = actor;
        if (french.HasValue) ReadLocalizedJobBrief(id, french.Value);
        else ReadJobBrief(id);
        ReadJobBrief(id);
        Check(replies.Count == count + 1 && replies.Last() == ReplyStatus(actor) + expected
            && recipients.Last() == (actor, actor.Id) && Rpc.Recipient == null && LastReplyTicket == session.Route.Ticket
            && ReferenceEquals(profile, Accounts.Get(actor.Id)) && sessions[actor.Id] == session
            && state == (session.CustomJob, session.Route.Active, session.Route.Ticket, LocalStore.Writes.Count, notices.Count),
            "private read-only job brief " + expected);
    }

    private void ExerciseAdmission(Connection host, Connection rival, string id)
    {
        Connection.All.Add(owner);
        additionalPlayers[rival] = new Actor();
        Check(OpenProfile(owner) && OpenProfile(rival), "two job applicants ready");
        bool Reads(Connection actor, string expected = null) =>
            Rp.Jobs.TryGetCurrent(actor, out var actual) == (expected != null) && actual == expected;
        Check(Reads(owner, "drn.citizen") && Reads(rival, "drn.citizen"), "canonical current citizen");
        Check(Reads(null) && Reads(new Connection { Id = owner.Id, SteamId = owner.SteamId }),
            "null and stale job actors refused");
        Application.IsDedicatedServer = false;
        Check(Reads(owner) && Seats(Scene,id), "job and seat queries limited to dedicated server");
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        Check(Reads(owner) && Seats(Scene,id), "job and seat queries require host");
        Networking.IsHost = true;
        Game.ActiveScene = new Scene();
        Check(Reads(owner), "previous scene job hidden");
        Game.ActiveScene = Scene;
        const string settings = "darkrp/settings.json";
        var saved = FileSystem.Data[settings];
        foreach (var module in new[] { "Characters", "Jobs" })
        {
            FileSystem.Data[settings] = "{\"Modules\":{\"" + module + "\":false}}";
            RpConfig.ReloadCommand(host);
            Check(Reads(owner) && Seats(Scene,id), module + " disabled hides current job and occupancy");
            Check(!Rp.Jobs.IsBuiltInAvailable(Scene,JobId.Citizen) && !Rp.Jobs.IsBuiltInAvailable(Scene,JobId.Courier),
                module + " disabled hides both built-ins from availability queries");
        }
        FileSystem.Data[settings] = saved;
        RpConfig.ReloadCommand(host);
        var first = sessions[owner.Id];
        var second = sessions[rival.Id];
        const string single = """{"harbor.dock_clerk":{"MaxOccupants":1}}""";
        void Reload(string json)
        {
            FileSystem.Data[JobApprovals.Path] = json;
            JobCatalogStartup.RefreshCommand(host);
        }
        void BuiltIn(string action)
        {
            Time.NowDouble++;
            RunRoleplay(owner, action, first.Route.Ticket);
        }
        const string denied = "Job unavailable. Use rp_job to check openings.";
        const string joined = "Joined Night Clerk. Use rp citizen to leave.";
        Reload(single);
        BuiltIn("courier");
        Check(Reads(owner, "drn.courier"), "canonical courier after change");
        BuiltIn("start");
        var ticket = first.Route.Ticket;
        var balance = profiles.Get(owner.Id).Balance;
        Check(first.Route.Active && profiles.Get(owner.Id).Job == JobId.Courier, "working courier");
        Time.NowDouble++;
        Apply(rival, "1", "Night Clerk (0/1) — rp_job harbor.dock_clerk");
        Time.NowDouble++;
        // Both calls run on the same host tick. The first callback also tries nested admission.
        int callbacks = 0;
        Check(Rp.Server.TryRegisterJobRule(Scene, "qa.nested", 0, context =>
        {
            callbacks++;
            Rpc.Caller = rival;
            try { RequestJob(id); }
            finally { Rpc.Caller = owner; }
            return false;
        }, out var nested), "nested rule registered");
        CheckBrief(owner, id, "Night Clerk (0/1)");
        CheckBrief(owner, "harbor.missing", "Job unavailable.");
        Check(callbacks == 0 && Occupancy(id) == 0 && Reads(owner, "drn.courier"),
            "job brief never evaluates the admission rule or reserves a seat");
        Time.NowDouble++;
        Apply(owner, id, joined);
        Apply(rival, id, denied);
        nested.Dispose();
        Check(callbacks == 1 && first.CustomJob == id && second.CustomJob == null && Occupancy(id) == 1,
            "one last slot despite nested callback");
        Check(!first.Route.Active && profiles.Get(owner.Id).Job == JobId.Citizen
            && LocalStore.Writes.Last().Job == JobId.Citizen, "optional job exits courier and cancels route");
        Time.NowDouble += 4;
        RunRoleplay(owner, "deliver", ticket);
        Check(profiles.Get(owner.Id).Balance == balance, "old ticket cannot pay after departure");
        Time.NowDouble++;
        Apply(owner, id, "Already employed here.");
        BuiltIn("citizen");
        Check(Occupancy(id) == 0 && first.CustomJob == null, "citizen frees slot");
        Time.NowDouble++;
        Apply(rival, id, joined);
        Apply(owner, id, denied);
        Check(second.CustomJob == id && first.CustomJob == null, "reverse arrival order");
        Check(Reads(rival, id) && Reads(owner, "drn.citizen"), "optional employment is session specific");
        ExerciseJobSpawns(host, rival, id);
        Reload("{");
        ReconcileJobs();
        Check(second.CustomJob == id, "failed policy reload keeps employment");
        Check(Reads(rival, id), "failed approval reload retains current job");
        Reload("{}");
        Check(JobSpawnCandidates(rival).Count == 0, "withdrawn approval hides spawn before reconciliation");
        Scene.Components.Clear();
        Check(Reads(rival) && second.CustomJob == id, "withdrawn job hidden before reconciliation");
        RealTime.NowDouble += 1;
        ReconcileJobs();
        Check(Reads(rival, "drn.citizen"), "reconciled fallback is citizen");
        Check(second.CustomJob == null && Occupancy(id) == 0, "revoked approval expires on reconcile");
        const string compiled = "qa.editor";
        const string both = """{"harbor.dock_clerk":{"MaxOccupants":1},"qa.editor":{"MaxOccupants":1}}""";
        IDisposable Register()
        {
            if (!Rp.Server.TryRegisterJob(new AddonJob(compiled,"Editor"),out var token,out var error))
                throw new Exception(error);
            return token;
        }
        bool Withdrawn() => Seats(Scene,compiled) && !Rp.Server.TryGetApprovedJob(Scene,compiled,out _,out _)
            && !Rp.Server.GetApprovedJobs(Scene).Any(j => j.Id == compiled)
            && !JobCatalogStartup.For(Scene).ActiveJobIds().Contains(compiled)
            && !Rp.Server.CanEnterJob(Scene,rival,compiled,0,out _)
            && Rp.Server.TryGetApprovedJob(Scene,id,out _,out _);
        var original = Register();
        Reload(both);
        Time.NowDouble++;
        Apply(rival,compiled,"Joined Editor. Use rp citizen to leave.");
        original.Dispose();
        Check(Withdrawn() && Reads(rival) && second.CustomJob == compiled,
            "disposal hides compiled job immediately without withdrawing mounted job");
        var replacement = Register();
        Reload("{");
        Check(Withdrawn(), "replacement cannot inherit approval after rejected refresh");
        Time.NowDouble++;
        Apply(owner,compiled,denied);
        RealTime.NowDouble += 1;
        ReconcileJobs();
        Check(Reads(rival,"drn.citizen") && Occupancy(compiled) == 0, "retired registration reconciles to Citizen");
        Reload(both);
        original.Dispose();
        Check(Rp.Server.CanEnterJob(Scene,rival,compiled,0,out _) && CompiledJobs.Find(compiled) == replacement,
            "approved replacement survives stale disposal");
        Check(Rp.Server.TryRegisterJobRule(Scene,"qa.retire",0,_ =>
        {
            replacement.Dispose();
            return false;
        },out var retire), "register withdrawal during admission");
        Time.NowDouble++;
        using (retire) Apply(rival,compiled,denied);
        Check(Withdrawn() && Occupancy(compiled) == 0 && Reads(rival,"drn.citizen"),
            "withdrawal inside rule blocks admission without refresh");
        const string press = "press.proofreader", archive = "archive.sorter";
        const string closed = "darkrp/press-closed.txt";
        const string sorted = "Joined Archive Sorter. Use rp citizen to leave.";
        using (var proofreaders = new CityExamples.PressJobs())
        using (var sorters = new CityExamples.ArchiveJobs())
        {
            Check(proofreaders.TryLoad(Scene,out _) && sorters.TryLoad(out _), "load both compiled job examples");
            Reload("""{"harbor.dock_clerk":{"MaxOccupants":1},"press.proofreader":{"MaxOccupants":1},"archive.sorter":{"MaxOccupants":2}}""");
            var identity = JobCatalogStartup.ApprovalIdentity(Scene,archive);
            FileSystem.Data[closed] = "";
            Time.NowDouble += 4;
            Apply(owner,press,denied);
            Apply(rival,archive,sorted);
            Check(Occupancy(press) == 0 && Reads(owner,"drn.citizen") && Reads(rival,archive),
                "maintenance veto with empty Press leaves Archive admission open");
            FileSystem.Data.Remove(closed);
            Time.NowDouble += 4;
            Apply(owner,press,"Joined Proofreader. Use rp citizen to leave.");
            Apply(rival,press,denied);
            Check(Reads(owner,press) && Reads(rival,archive), "full Press cannot displace Archive occupant");
            proofreaders.Dispose();
            Check(Reads(owner) && Occupancy(press) == 0 && Reads(rival,archive) && Occupancy(archive) == 1,
                "abrupt Press disposal hides only Proofreader");
            Reload("""{"harbor.dock_clerk":{"MaxOccupants":1},"archive.sorter":{"MaxOccupants":2}}""");
            RealTime.NowDouble += 2;
            ReconcileJobs();
            Check(Reads(owner,"drn.citizen") && Reads(rival,archive) && identity != null
                && ReferenceEquals(identity,JobCatalogStartup.ApprovalIdentity(Scene,archive)),
                "Archive approval survives Press removal and reconciliation");
            Time.NowDouble += 4;
            Apply(owner,archive,sorted);
            Check(Reads(owner,archive) && Reads(rival,archive) && Occupancy(archive) == 2,
                "former Proofreader fills remaining Archive seat");
            Reload(single);
            RealTime.NowDouble += 2;
            ReconcileJobs();
            Check(Reads(owner,"drn.citizen") && Reads(rival,"drn.citizen"), "retire Archive before unloading");
        }
        var previousPlayer = additionalPlayers[rival];
        Check(Rp.Server.TryRegisterJobRule(Scene,"qa.replace",0,_ =>
        {
            additionalPlayers[rival] = new Actor { Owner = rival };
            return false;
        },out var replacePlayer), "register player replacement during veto");
        Time.NowDouble++;
        using (replacePlayer) Apply(rival,id,denied);
        Check(additionalPlayers[rival] != previousPlayer && Reads(rival,"drn.citizen") && Occupancy(id) == 0,
            "changed player during admission cannot take mounted slot");
        additionalPlayers[rival] = previousPlayer;
        Reload(single);
        Time.NowDouble++;
        Check(Rp.Server.TryRegisterJobRule(Scene, "qa.refresh", 0, _ =>
        {
            Reload(single);
            return false;
        }, out var refresh), "refresh rule registered");
        Apply(owner, id, denied);
        refresh.Dispose();
        Check(first.CustomJob == null && Occupancy(id) == 0, "changed snapshot invalidates admission");
        Time.NowDouble++;
        Check(Rp.Server.TryRegisterJobRule(Scene, "qa.disconnect", 0, _ =>
        {
            Connection.All.Remove(rival);
            CloseProfile(rival);
            return false;
        }, out var disconnect), "disconnect rule registered");
        var count = replies.Count;
        Rpc.Caller = rival;
        RequestJob(id);
        disconnect.Dispose();
        Check(Reads(rival), "departed job actor refused");
        Check(replies.Count == count && !sessions.ContainsKey(rival.Id) && Occupancy(id) == 0, "disconnect cannot commit");
        Apply(owner, id, joined);
        BuiltIn("courier");
        Check(first.CustomJob == null && profiles.Get(owner.Id).Job == JobId.Courier, "courier frees optional job");
    }
}
