using System.Text.Json;

namespace Sandbox
{
    sealed partial class MemoryData
    {
        internal Action DuringBriefRead { get; set; }
        internal Action DuringNameRead { get; set; }
        internal Action DuringLabelRead { get; set; }
        internal Action DuringSettingsRead { get; set; }
        internal Action<string> DuringVehicleRead { get; set; }
        partial void OnRead(string path)
        {
            DuringVehicleRead?.Invoke(path);
            if (path == CharacterNameConfig.Path)
            {
                var action = DuringNameRead;
                DuringNameRead = null;
                action?.Invoke();
            }
            if (path == "darkrp/settings.json")
            {
                var onSettings = DuringSettingsRead;
                DuringSettingsRead = null;
                onSettings?.Invoke();
            }
            if (path == InventoryLabelsConfig.Path)
            {
                var read = DuringLabelRead;
                DuringLabelRead = null;
                read?.Invoke();
            }
            if (path != JobBriefConfig.Path) return;
            var callback = DuringBriefRead;
            DuringBriefRead = null;
            callback?.Invoke();
        }
    }
}

public sealed partial class GameManager
{
    private readonly List<(Connection Target,Guid Recipient,Guid Request,string Job,int Preset)> tintAnswers = [];
    // Capture at the filtered host boundary, before the client-only broadcast body.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveSuggestedTint(Guid recipient,Guid request,string id,int preset,bool capture = true) =>
        tintAnswers.Add((Rpc.Recipient,recipient,request,id,preset));
    private readonly List<(Connection,Guid,Guid,bool)> reviewedUniformResults = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveReviewedUniformResult(Guid recipient,Guid request,bool accepted,bool capture = true) =>
        reviewedUniformResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,bool)> roleTintResults = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveRoleTintResult(Guid recipient,Guid request,bool accepted,bool capture = true) =>
        roleTintResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,int,bool,int)> savedLookAnswers = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveSavedJobLooks(Guid recipient,Guid request,int slot,bool allowed,int wait,bool capture = true) =>
        savedLookAnswers.Add((Rpc.Recipient,recipient,request,slot,allowed,wait));
    private readonly List<(Connection,Guid,Guid,bool,bool,int)> jobLookAnswers = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveJobLookReadiness(Guid recipient,Guid request,bool matches,bool permitted,int waitMs,bool capture = true) =>
        jobLookAnswers.Add((Rpc.Recipient,recipient,request,matches,permitted,waitMs));
    private readonly List<(Connection Target,Guid Recipient,Guid Request,int Preset)> currentTintAnswers = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveCurrentUniformTint(Guid recipient,Guid request,int preset,bool capture = true) =>
        currentTintAnswers.Add((Rpc.Recipient,recipient,request,preset));

    public static void CheckGeneratedAgenda(string json, string id, string text)
    {
        var brief = JsonSerializer.Deserialize<JobAgendaResource>(json, new JsonSerializerOptions {
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        });
        Check(JobAgendaCatalog.TryBuild([brief], [id], out var entries, out _)
            && entries.Single().JobId == id && entries.Single().Instructions == text,
            "generated brief matches exact job and instructions");
        Check(!JobAgendaCatalog.TryBuild([brief], [], out var absent, out _) && absent.Count == 0
            && !JobAgendaCatalog.TryBuild([brief,brief], [id], out var duplicate, out _) && duplicate.Count == 0,
            "generated agenda requires a known job and unique brief");
    }

    public static void CheckAgendaComparison(string original, string before, string next, string text,
        bool present, bool blocked, string mode)
    {
        var baseline = JsonSerializer.Deserialize<JobAgendaResource>(original);
        var id = baseline.JobId;
        var current = new JobAgendaResource { JobId = id, Instructions = text };
        var policy = new JobAgendaApprovals();
        FileSystem.Data[JobAgendaApprovals.Path] = before;
        Check(policy.TryReload([(id,baseline.Instructions)], out _), "agenda comparison baseline " + mode);
        FileSystem.Data[JobAgendaApprovals.Path] = next;
        Check(JobAgendaCatalog.TryBuild(present ? [current] : [], [id], out var entries, out _)
            && policy.TryReload(entries.Select(e => (e.JobId, e.Instructions)), out _) == !blocked
            && policy.IsAllowed(id,baseline.Instructions) == (blocked || mode == "ExactMatch")
            && (!present || policy.IsAllowed(id,text) == (mode == "ExactMatch")),
            "agenda review comparison and exact retained wording " + mode);
        FileSystem.Data.Remove(JobAgendaApprovals.Path);
    }

    private void ExerciseAgendas(Connection host, JobResource job, string approval, JobAgendaResource brief, string review)
    {
        const string none = "No approved agenda for your current job.";
        const string unavailable = "Job agendas unavailable.";
        var expected = $"Agenda ({brief.JobId}): {brief.Instructions}";
        var peer = new Connection { SteamId = 507 };
        Connection.All.Add(peer);
        if (!OpenProfile(peer)) throw new Exception("agenda observer profile");
        var data = FileSystem.Data;
        const string path = JobAgendaApprovals.Path;
        void Jobs(string text)
        {
            data[JobApprovals.Path] = text;
            JobCatalogStartup.RefreshCommand(host);
        }
        void Reload(string text)
        {
            data[path] = text;
            ReloadJobAgendas(host);
        }
        bool Read(Connection actor, string result, double advance = 0.25, bool? french = null)
        {
            var writes = LocalStore.Writes.Count;
            var broadcasts = notices.Count;
            var before = profiles.Get(actor.Id);
            Time.NowDouble += advance;
            Rpc.Caller = actor;
            replies.Clear();
            recipients.Clear();
            if (french.HasValue) ReadLocalizedJobAgenda(french.Value);
            else ReadJobAgenda();
            if (Rpc.Recipient != null || notices.Count != broadcasts || LocalStore.Writes.Count != writes
                || !ReferenceEquals(before,profiles.Get(actor.Id))) throw new Exception("agenda changed profile or broadcast");
            return result == null ? replies.Count == 0 && recipients.Count == 0
                : replies.Count == 1 && recipients.Single() == (actor,actor.Id)
                    && replies.Single().EndsWith(" | " + result,StringComparison.Ordinal);
        }

        ResourceLibrary.Mounted = [job,brief];
        Jobs(approval);
        Time.NowDouble++;
        Rpc.Caller = owner;
        RequestJob(job.JobId);
        Check(Rp.Jobs.TryGetCurrent(owner,out var id) && id == brief.JobId, "agenda follows admitted Harbor job");
        data.Remove(path);
        Check(Read(owner,none), "unreviewed agenda hidden");
        data[path] = review;
        ReloadJobAgendas(peer);
        Check(Read(owner,none), "player cannot approve agenda");
        ReloadJobAgendas(host);
        Check(Read(owner,expected) && Read(peer,none,0), "reviewed wording private to current role");
        Check(Read(owner,null,0) && Read(owner,expected), "agenda cooldown boundary");
        var reviews = new JobAgendaApprovals();
        bool Accept() => reviews.TryReload([(id, brief.Instructions)], out _);
        const string translatedAgenda = "Accueillir les équipages au quai.";
        string Bilingual(string translation) => JsonSerializer.Serialize(new Dictionary<string,object> {
            [id] = new { brief.Instructions, FrenchInstructions = translation }
        });
        Check(Accept() && reviews.GetApprovedText(id, brief.Instructions, true) == brief.Instructions,
            "legacy agenda French fallback");
        data[path] = Bilingual(translatedAgenda);
        Check(Accept() && reviews.GetApprovedText(id, brief.Instructions, true) == translatedAgenda
            && reviews.GetApprovedText(id, brief.Instructions, false) == brief.Instructions
            && reviews.GetApprovedText("harbor.other", brief.Instructions, true) == null
            && reviews.GetApprovedText(id, brief.Instructions + "!", true) == null,
            "French agenda requires exact role and reviewed source");
        data[path] = Bilingual("Invalid  gap");
        Check(!Accept() && reviews.GetApprovedText(id, brief.Instructions, true) == translatedAgenda,
            "invalid French agenda replacement retains approved pair");
        const string noFrench = "Aucune consigne approuvée pour votre métier actuel.";
        Check(Read(owner, $"Consignes ({id}) — {brief.Instructions}", french:true), "localized agenda fallback to reviewed English");
        Reload(Bilingual(translatedAgenda));
        Check(Read(owner, $"Consignes ({id}) — {translatedAgenda}", french:true)
            && Read(peer, noFrench, french:true) && Read(owner, expected, french:false) && Read(owner, expected),
            "localized agenda private to current holder and legacy English unchanged");
        const string publicText = "Meet arriving crews.";
        data[JobBriefConfig.Path] = JsonSerializer.Serialize(new Dictionary<string,string> { [id] = publicText });
        CheckBrief(peer, id, $"Night Clerk (1/2) — {publicText}");
        CheckBrief(peer, id, $"Night Clerk (1/2) — {publicText}", true);
        const string frenchText = "Accueillir les équipages.";
        data[JobBriefConfig.Path] = JsonSerializer.Serialize(new Dictionary<string,object> {
            [id] = new { English = publicText, French = frenchText }
        });
        CheckBrief(peer, id, $"Night Clerk (1/2) — {publicText}", false);
        CheckBrief(peer, id, $"Night Clerk (1/2) — {frenchText}", true);
        CheckBrief(owner, id, $"Night Clerk (1/2) — {frenchText}", true);
        Check(Rp.Jobs.TryGetCurrent(owner, out var selected) && selected == id && Read(peer,none) && Read(owner,expected),
            "public job brief preserves selected job and cannot confer or replace a private agenda");
        data[JobBriefConfig.Path] = """{"harbor.dock_clerk":"Malformed","unknown.role":"Not approved"}""";
        CheckBrief(peer, id, "Night Clerk (1/2)", true);
        CheckBrief(peer, "unknown.role", "Métier indisponible.", true);
        data[JobBriefConfig.Path] = JsonSerializer.Serialize(new Dictionary<string,string> { [id] = publicText });
        void Interrupted(Action change, bool french = false)
        {
            Time.NowDouble++;
            Rpc.Caller = peer;
            var count = replies.Count;
            data.DuringBriefRead = change;
            if (french) ReadLocalizedJobBrief(id, true);
            else ReadJobBrief(id);
            Check(data.DuringBriefRead == null && replies.Count == count, "job brief discards retired read");
        }
        var alias = new Connection { Id = peer.Id, SteamId = peer.SteamId };
        Interrupted(() => { Connection.All.Remove(peer); Connection.All.Add(alias); });
        Connection.All.Remove(alias);
        Connection.All.Add(peer);
        CheckBrief(peer, id, $"Night Clerk (1/2) — {publicText}");
        data[JobBriefConfig.Path] = JsonSerializer.Serialize(new Dictionary<string,object> {
            [id] = new { English = publicText, French = frenchText, SuggestedTint = 12 }
        });
        CheckBrief(peer, id, $"Night Clerk (1/2) — {publicText}\nOptional uniform tint: plum (light)");
        void Suggestion(string jobId,int? expectedTint,bool french = false,Guid? nonce = null)
        {
            var request = nonce ?? Guid.NewGuid();
            var currentPeer = sessions[peer.Id];
            var profile = Accounts.Get(peer.Id);
            var beforeTint = (currentPeer.CustomJob,currentPeer.Route.Ticket,currentPeer.NextAppearance,
                actor.ClothingPreset,LocalStore.Writes.Count,replies.Count,notices.Count);
            Time.NowDouble++;
            Rpc.Caller = peer;
            tintAnswers.Clear();
            RequestSuggestedTint(jobId,request,french);
            Check(Rpc.Recipient == null && (expectedTint is int preset
                ? tintAnswers.Single() == (peer,peer.Id,request,jobId,preset) : tintAnswers.Count == 0)
                && ReferenceEquals(currentPeer,sessions[peer.Id]) && ReferenceEquals(profile,Accounts.Get(peer.Id))
                && beforeTint == (currentPeer.CustomJob,currentPeer.Route.Ticket,currentPeer.NextAppearance,
                    actor.ClothingPreset,LocalStore.Writes.Count,replies.Count,notices.Count),
                "exact private suggestion without changing role, clothing or accounting " + jobId);
        }
        Suggestion(id,null,nonce:Guid.Empty);
        Suggestion("bad id",null);
        Suggestion("unknown.role",0);
        Suggestion(id,12,true);
        Interrupted(() => Jobs("""{"harbor.dock_clerk":{"MaxOccupants":3}}"""), true);
        CheckBrief(peer, id, $"Night Clerk (1/3) — {frenchText}\nTeinte facultative de l’uniforme : plum (légère)", true);
        data.DuringBriefRead = () => Jobs(approval);
        Suggestion(id,0);
        Check(data.DuringBriefRead == null,"approval replaced during private tint lookup");
        Jobs("""{"harbor.dock_clerk":{"MaxOccupants":3}}""");
        Suggestion(id,12);
        void WithoutPlum(Action check,bool duringRead = false)
        {
            const string settingsFile = "darkrp/settings.json";
            var prior = data[settingsFile];
            try
            {
                void Disable()
                {
                    data[settingsFile] = """{"DisabledClothingHues":["plum"]}""";
                    RpConfig.ReloadCommand(host);
                }
                if (duringRead) data.DuringBriefRead = Disable;
                else Disable();
                check();
                Check(data.DuringBriefRead == null && !RpConfig.Current.AllowsClothingHue(8)
                    && !RpConfig.Current.AllowsClothingHue(12) && RpConfig.Current.AllowsClothingHue(9),
                    "settings reload blocks both strengths of plum while preserving amber");
            }
            finally
            {
                data.DuringBriefRead = null;
                data[settingsFile] = prior;
                RpConfig.ReloadCommand(host);
            }
        }
        var uniformSession = sessions[owner.Id];
        var uniformBefore = (actor.Owner,actor.ClothingPreset,uniformSession.CustomJob,uniformSession.CustomApproval);
        var priorDeadline = uniformSession.NextAppearance;
        var uniformClock = RealTime.NowDouble;
        const string changedUniform = "Uniform unavailable or changed. Check the suggestion again.";
        void Equip(string job,int tint,string feedback,int applied = 0,int? worn = null,int? reviewed = null,bool french = false,bool typed = false)
        {
            var before = (actor.ClothingPreset,uniformSession.NextAppearance);
            var effects = (LocalStore.Writes.Count,notices.Count,uniformSession.Route.Ticket,currentTintAnswers.Count);
            var count = replies.Count;
            Time.NowDouble++;
            if (typed)
            {
                var request = Guid.NewGuid();
                var offset = reviewedUniformResults.Count;
                ApplyUniformCore(owner,job,tint,reviewed.Value,french,request);
                Check(reviewedUniformResults.Skip(offset).Single() == (owner,owner.Id,request,applied != 0)
                    && Rpc.Recipient == null,"reviewed uniform result follows current suggestion and worn tint");
            }
            else if (reviewed.HasValue) ApplyReviewedUniform(owner,job,tint,reviewed.Value,french);
            else if (worn.HasValue) ApplyRoleTint(owner,job,worn.Value,tint,false);
            else ApplyCurrentUniform(owner,job,tint,false);
            Check(replies.Count == count + 1 && replies.Last().StartsWith(ReplyStatus(owner) + feedback)
                && recipients.Last() == (owner,owner.Id) && Rpc.Recipient == null
                && effects == (LocalStore.Writes.Count,notices.Count,uniformSession.Route.Ticket,currentTintAnswers.Count)
                && (applied == 0 ? before == (actor.ClothingPreset,uniformSession.NextAppearance)
                    : actor.ClothingPreset == applied && uniformSession.NextAppearance ==
                        RealTime.NowDouble + RpConfig.Current.AppearanceCooldownMilliseconds / 1000d),
                "only a current uniform or reviewed role look can change the caller's outfit and deadline " + feedback);
        }
        void LookReady(string job,int tint,bool? matches,bool permitted = true,int wait = 0,Connection caller = null)
        {
            var before = (actor.ClothingPreset,uniformSession.NextAppearance,uniformSession.CustomJob,uniformSession.CustomApproval,
                LocalStore.Writes.Count,replies.Count,notices.Count,uniformSession.Route.Ticket);
            var nonce = Guid.NewGuid();
            Time.NowDouble++;
            Rpc.Caller = caller ?? owner;
            jobLookAnswers.Clear();
            try
            {
                FetchJobLookReadiness(job,tint,Guid.Empty);
                FetchJobLookReadiness(job,tint,nonce);
                FetchJobLookReadiness(job,tint,Guid.NewGuid());
            }
            finally { Rpc.Caller = owner; }
            Check((matches.HasValue ? jobLookAnswers.Single() == (owner,owner.Id,nonce,matches.Value,permitted,wait)
                : jobLookAnswers.Count == 0) && Rpc.Recipient == null
                && before == (actor.ClothingPreset,uniformSession.NextAppearance,uniformSession.CustomJob,uniformSession.CustomApproval,
                    LocalStore.Writes.Count,replies.Count,notices.Count,uniformSession.Route.Ticket),
                "private job look readiness checks role and palette independently without changing role, route or appearance");
        }
        void CompareLooks(string first,int firstTint,string second,int secondTint,int? slot,bool allowed,int wait = 0)
        {
            var before = (actor.ClothingPreset,uniformSession.NextAppearance,uniformSession.CustomJob,uniformSession.CustomApproval,
                LocalStore.Writes.Count,replies.Count,notices.Count,uniformSession.Route.Ticket,jobLookAnswers.Count);
            var nonce = Guid.NewGuid();
            var offset = savedLookAnswers.Count;
            Time.NowDouble++;
            Rpc.Caller = owner;
            FetchSavedJobLooks(first,firstTint,second,secondTint,Guid.Empty);
            FetchSavedJobLooks(first,firstTint,second,secondTint,nonce);
            FetchSavedJobLooks(first,firstTint,second,secondTint,Guid.NewGuid());
            Check((slot.HasValue ? savedLookAnswers.Skip(offset).Single() == (owner,owner.Id,nonce,slot.Value,allowed,wait)
                : savedLookAnswers.Count == offset) && Rpc.Recipient == null
                && before == (actor.ClothingPreset,uniformSession.NextAppearance,uniformSession.CustomJob,uniformSession.CustomApproval,
                    LocalStore.Writes.Count,replies.Count,notices.Count,uniformSession.Route.Ticket,jobLookAnswers.Count),
                "one private saved look match without applying, switching jobs or touching the route");
        }
        void CurrentTint(int? expected,bool french = false)
        {
            var request = Guid.NewGuid();
            var before = (actor.ClothingPreset,uniformSession.NextAppearance,LocalStore.Writes.Count,
                replies.Count,notices.Count,tintAnswers.Count,uniformSession.Route.Ticket);
            Rpc.Caller = owner;
            Time.NowDouble++;
            currentTintAnswers.Clear();
            RequestCurrentUniformTint(request,french);
            Check(Rpc.Recipient == null && (expected is int preset
                    ? currentTintAnswers.Single() == (owner,owner.Id,request,preset) : currentTintAnswers.Count == 0)
                && before == (actor.ClothingPreset,uniformSession.NextAppearance,LocalStore.Writes.Count,
                    replies.Count,notices.Count,tintAnswers.Count,uniformSession.Route.Ticket),
                "typed current uniform replies only to the current admission without changing appearance or route");
        }
        void UniformCard(bool french,string role,string expected,bool retireRole = false)
        {
            var before = (actor.ClothingPreset,actor.TintWrites,uniformSession.NextAppearance,uniformSession.Route.Ticket,
                replies.Count,notices.Count,LocalStore.Writes.Count,characterSnapshots.Count);
            Time.NowDouble++;
            Rpc.Caller = owner;
            cards.Clear();
            if (retireRole) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner) && uniformSession.CustomJob != null,"card selects the current job holder");
                uniformSession.ClearCustomJob();
            };
            try
            {
                ReadMyCharacterCard(french);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && (retireRole ? cards.Count == 0 && uniformSession.CustomJob == null
                        : cards.Count == 1 && ReferenceEquals(cards[0].Target,owner) && cards[0].Recipient == owner.Id
                            && cards[0].Message.EndsWith((french ? "Métier : " : "Job: ") + role + "\n" + expected,StringComparison.Ordinal))
                    && before == (actor.ClothingPreset,actor.TintWrites,uniformSession.NextAppearance,uniformSession.Route.Ticket,
                        replies.Count,notices.Count,LocalStore.Writes.Count,characterSnapshots.Count),
                    "private character card checks the current suggestion without changing tint or sending a second reply");
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                if (retireRole) (uniformSession.CustomJob,uniformSession.CustomApproval) = (uniformBefore.CustomJob,uniformBefore.CustomApproval);
            }
        }
        void Uniform(bool french,string expectedStatus,int? capturedTint = null)
        {
            var before = (actor.ClothingPreset,uniformSession.NextAppearance,LocalStore.Writes.Count,notices.Count,tintAnswers.Count);
            var count = replies.Count;
            Rpc.Caller = owner;
            Time.NowDouble++;
            if (capturedTint is int tint)
            {
                var source = RpConfig.Current;
                var startup = JobCatalogStartup.For(Scene);
                var catalog = AddonJobCatalog.Current;
                var capturedApproval = JobCatalogStartup.ApprovalIdentity(Scene,id);
                ReplyCurrentUniform(owner,uniformSession,id,tint,french,() =>
                    ReferenceEquals(source,RpConfig.Current) && ReferenceEquals(startup,JobCatalogStartup.For(Scene))
                    && ReferenceEquals(catalog,AddonJobCatalog.Current) && capturedApproval != null
                    && ReferenceEquals(capturedApproval,JobCatalogStartup.ApprovalIdentity(Scene,id))
                    && DarkRPNext.Api.Rp.Jobs.TryGetCurrent(owner,out var role) && role == id);
            }
            else ReadCurrentJobUniform(french);
            Check(replies.Count == count+1 && replies.Last() == ReplyStatus(owner) + expectedStatus
                && recipients.Last() == (owner,owner.Id) && Rpc.Recipient == null
                && before == (actor.ClothingPreset,uniformSession.NextAppearance,LocalStore.Writes.Count,notices.Count,tintAnswers.Count),
                "private comparison does not equip or issue a suggestion " + expectedStatus);
        }
        try
        {
            actor.Owner = owner;
            actor.ClothingPreset = 8;
            RealTime.NowDouble = Math.Max(uniformClock,priorDeadline);
            const string staleLook = "Check your current job and outfit again before changing tint.";
            LookReady(id,12,true);
            LookReady(id,4,null);
            LookReady(id,12,null,caller:new Connection { Id = owner.Id, SteamId = owner.SteamId });
            WithoutPlum(() => LookReady(id,12,true,false));
            CompareLooks(id,12,"drn.citizen",1,1,true);
            CompareLooks("drn.citizen",1,id,12,2,true);
            CompareLooks("drn.citizen",1,"drn.courier",2,0,false);
            CompareLooks(id,12,id,1,null,false);
            WithoutPlum(() => CompareLooks("drn.citizen",1,id,12,2,false));
            Equip("drn.citizen",9,staleLook,worn:8);
            Equip(id,9,staleLook,worn:12);
            WithoutPlum(() => Equip(id,12,"This clothing color is disabled.",worn:8));
            Equip(id,9,"Clothing tint applied.",9,worn:8);
            LookReady(id,12,true,wait:RpConfig.Current.AppearanceCooldownMilliseconds);
            CompareLooks(id,12,"drn.citizen",1,1,true,RpConfig.Current.AppearanceCooldownMilliseconds);
            Equip(id,8,"Wait before changing your clothing tint again.",worn:9);
            void RequestedTint(string expectedJob,int worn,int chosen,bool accepted)
            {
                var token = Guid.NewGuid();
                var before = (actor.ClothingPreset,uniformSession.NextAppearance);
                var offset = roleTintResults.Count;
                Time.NowDouble++;
                ApplyRequestedRoleTint(owner,expectedJob,worn,chosen,false,token);
                Check(roleTintResults.Skip(offset).Single() == (owner,owner.Id,token,accepted) && Rpc.Recipient == null
                    && (accepted ? actor.ClothingPreset == chosen && uniformSession.NextAppearance ==
                        RealTime.NowDouble + RpConfig.Current.AppearanceCooldownMilliseconds / 1000d
                        : before == (actor.ClothingPreset,uniformSession.NextAppearance)),
                    "private role tint result reflects actual outfit and cooldown");
            }
            RequestedTint(id,9,8,false);
            RealTime.NowDouble = uniformSession.NextAppearance;
            RequestedTint("drn.citizen",9,8,false);
            RequestedTint(id,9,8,true);
            RequestedTint(id,9,8,false);
            RealTime.NowDouble = uniformSession.NextAppearance;
            RequestedTint(id,8,9,true);
            RealTime.NowDouble = uniformSession.NextAppearance;
            Equip(id,12,"Your outfit changed. Preview the uniform again.",reviewed:8);
            Equip("drn.citizen",12,changedUniform,reviewed:9);
            var beforeIntervention = uniformSession.NextAppearance;
            var beforeInterventionReplies = replies.Count;
            data.DuringBriefRead = () => actor.ClothingPreset = 8;
            Time.NowDouble++;
            ApplyReviewedUniform(owner,id,12,9,true);
            Check(data.DuringBriefRead == null && actor.ClothingPreset == 8 && uniformSession.NextAppearance == beforeIntervention
                && replies.Skip(beforeInterventionReplies).Single() == ReplyStatus(owner) + "Votre tenue a changé. Vérifiez à nouveau l’aperçu de l’uniforme."
                && recipients.Last() == (owner,owner.Id) && Rpc.Recipient == null,"intervening outfit wins over reviewed uniform");
            Equip(id,9,changedUniform,reviewed:8,typed:true);
            Equip(id,12,"Clothing tint applied.",12,reviewed:8,typed:true);
            void RetireTintReceipt(bool uniform,int worn,int chosen,bool applied)
            {
                RealTime.NowDouble = uniformSession.NextAppearance;
                Time.NowDouble++;
                var deadline = applied ? RealTime.NowDouble + RpConfig.Current.AppearanceCooldownMilliseconds / 1000d
                    : uniformSession.NextAppearance;
                var expectedPreset = applied ? chosen : actor.ClothingPreset;
                var writes = actor.TintWrites;
                var messages = replies.Count;
                var results = (roleTintResults.Count,reviewedUniformResults.Count);
                var request = Guid.NewGuid();
                var retired = false;
                // The first private filter carries text. Only the subsequent typed receipt loses its owner.
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,owner) && actor.ClothingPreset == expectedPreset,
                        "tint decision precedes private feedback");
                    Rpc.OnNextRecipient = receiver =>
                    {
                        Check(ReferenceEquals(receiver,owner) && replies.Count == messages+1,
                            "typed receipt follows the original private feedback");
                        retired = true;
                        actor.Owner = new Connection { Id = owner.Id, SteamId = owner.SteamId };
                    };
                };
                try
                {
                    if (uniform) ApplyUniformCore(owner,id,chosen,worn,false,request);
                    else ApplyRequestedRoleTint(owner,id,worn,chosen,false,request);
                    Check(retired && Rpc.Recipient == null && results == (roleTintResults.Count,reviewedUniformResults.Count)
                        && replies.Count == messages+1 && recipients.Last() == (owner,owner.Id)
                        && actor.TintWrites == writes + (applied ? 1 : 0) && actor.ClothingPreset == expectedPreset
                        && uniformSession.NextAppearance == deadline,
                        "replaced pawn owner receives no receipt or repeat application, uniform " + uniform + " applied " + applied);
                }
                finally { Rpc.OnNextRecipient = null; actor.Owner = owner; }
            }
            RetireTintReceipt(false,8,9,false);
            RetireTintReceipt(false,12,9,true);
            RetireTintReceipt(true,8,12,false);
            RetireTintReceipt(true,9,12,true);
            RealTime.NowDouble = uniformSession.NextAppearance;
            actor.ClothingPreset = 9;
            Equip("drn.citizen",12,changedUniform);
            Equip(id,9,changedUniform);
            data.DuringBriefRead = uniformSession.ClearCustomJob;
            Equip(id,12,changedUniform);
            Check(data.DuringBriefRead == null && uniformSession.CustomJob == null,"role departure cancels the reviewed uniform");
            (uniformSession.CustomJob,uniformSession.CustomApproval) = (uniformBefore.CustomJob,uniformBefore.CustomApproval);
            Equip(id,12,"Clothing tint applied.",12);
            UniformCard(false,id,null,retireRole:true);
            UniformCard(false,id,"Clothing tint: plum (light)\nSuggested uniform: plum (light) (worn)");
            var comparisonState = (actor.ClothingPreset,actor.TintWrites,uniformSession.NextAppearance,uniformSession.Route.Ticket,
                replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count);
            Time.NowDouble++;
            Rpc.Caller = owner;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner) && uniformSession.CustomJob != null,
                    "uniform comparison targets the current role holder");
                uniformSession.ClearCustomJob();
            };
            try
            {
                ReadCurrentJobUniform(false);
                Check(uniformSession.CustomJob == null && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && comparisonState == (actor.ClothingPreset,actor.TintWrites,uniformSession.NextAppearance,uniformSession.Route.Ticket,
                        replies.Count,recipients.Count,notices.Count,LocalStore.Writes.Count),
                    "role departure at comparison delivery suppresses stale uniform text without equipping");
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                (uniformSession.CustomJob,uniformSession.CustomApproval) = (uniformBefore.CustomJob,uniformBefore.CustomApproval);
            }
            Uniform(false,"Your tint matches the suggested uniform.");
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner),"current uniform targets the original wearer");
                sessions[owner.Id] = new Session { Owner = owner };
            };
            try
            {
                CurrentTint(null,true);
                Check(Rpc.OnNextRecipient == null && !ReferenceEquals(sessions[owner.Id],uniformSession),
                    "same-owner readmission cannot receive an earlier uniform suggestion");
            }
            finally { Rpc.OnNextRecipient = null; sessions[owner.Id] = uniformSession; }
            CurrentTint(12,true);
            var originalBrief = data[JobBriefConfig.Path];
            try
            {
                Equip(id,12,"Clothing tint unchanged.");
                data[JobBriefConfig.Path] = JsonSerializer.Serialize(new Dictionary<string,object> {
                    [id] = new { English = publicText, French = frenchText, SuggestedTint = 9 }
                });
                Equip(id,12,changedUniform);
                Equip(id,9,"Wait before changing your clothing tint again.");
                RealTime.NowDouble = uniformSession.NextAppearance;
                Equip(id,9,"Clothing tint applied.",9);
                data[JobBriefConfig.Path] = originalBrief;
                RealTime.NowDouble = uniformSession.NextAppearance;
                WithoutPlum(() => Equip(id,12,changedUniform));
                Equip(id,12,"Clothing tint applied.",12);
                WithoutPlum(() =>
                {
                    foreach (var preset in new[] { 8,12,9 })
                    {
                        data[JobBriefConfig.Path] = JsonSerializer.Serialize(new Dictionary<string,object> {
                            [id] = new { English = publicText, French = frenchText, SuggestedTint = preset }
                        });
                        var allowed = preset == 9;
                        CheckBrief(peer,id,$"Night Clerk (1/3) — {publicText}" + (allowed ? "\nOptional uniform tint: amber (full)" : ""));
                        CheckBrief(peer,id,$"Night Clerk (1/3) — {frenchText}" + (allowed ? "\nTeinte facultative de l’uniforme : amber (pleine intensité)" : ""),true);
                        Suggestion(id,allowed ? preset : 0);
                        CurrentTint(allowed ? preset : 0,true);
                        if (!allowed)
                        {
                            Uniform(false,"Uniform unavailable.");
                            // The brief already filters disabled hues. Exercise the final check on a previously captured suggestion.
                            if (preset == 8)
                            {
                                Uniform(false,"The suggested tint is currently unavailable.",preset);
                                Uniform(true,"La teinte suggérée est actuellement indisponible.",preset);
                            }
                            else Uniform(false,"Your tint matches the suggested uniform.",preset);
                        }
                        else Uniform(false,"Current tint: plum (light) (#12) | Suggested tint: amber (#9). Change your tint manually to match the suggested uniform.");
                    }
                });
            }
            finally { data[JobBriefConfig.Path] = originalBrief; }
            WithoutPlum(() => CurrentTint(0),duringRead:true);
            CurrentTint(12);
            data.DuringBriefRead = () => owner.IsActive = false;
            try { CurrentTint(null); }
            finally { owner.IsActive = true; }
            Check(data.DuringBriefRead == null,"typed uniform rechecks active caller after reading the brief");
            data.DuringBriefRead = uniformSession.ClearCustomJob;
            CurrentTint(0);
            Check(data.DuringBriefRead == null && uniformSession.CustomJob == null,"departed role cannot supply its uniform");
            (uniformSession.CustomJob,uniformSession.CustomApproval) = (uniformBefore.CustomJob,uniformBefore.CustomApproval);
            actor.ClothingPreset = 0;
            Uniform(false,"Current tint: original (#0) | Suggested tint: plum (light) (#12). Change your tint manually to match the suggested uniform.");
            actor.ClothingPreset = 8;
            UniformCard(true,id,"Teinte des vêtements : prune\nUniforme suggéré : prune (légère) (non porté, disponible)");
            Uniform(true,"Teinte actuelle : prune (#8) | Teinte suggérée : prune (légère) (#12). Pour correspondre à l’uniforme suggéré, changez de teinte manuellement.");
            data.DuringBriefRead = uniformSession.ClearCustomJob;
            Uniform(false,"Uniform unavailable.");
            Check(data.DuringBriefRead == null && uniformSession.CustomJob == null,"job left during uniform read");
            var previousBuiltin = data.FileExists(BuiltinJobConfig.Path) ? data[BuiltinJobConfig.Path] : null;
            try
            {
                data[BuiltinJobConfig.Path] = """{"CitizenTint":12,"CourierTint":3}""";
                ReloadBuiltinJobs(host);
                Suggestion("drn.citizen",12,true);
                WithoutPlum(() =>
                {
                    Suggestion("drn.citizen",0);
                    CurrentTint(0);
                    UniformCard(false,"drn.citizen","Clothing tint: plum — This tint is no longer available. You can restore the original tint.\nSuggested uniform: plum (light) (not worn, unavailable)");
                    UniformCard(true,"drn.citizen","Teinte des vêtements : prune — Cette teinte n’est plus disponible. Vous pouvez rétablir la teinte d’origine.\nUniforme suggéré : prune (légère) (non porté, indisponible)");
                });
                Suggestion("drn.courier",0);
                Check(Rp.Jobs.TryGetCurrent(owner,out var currentRole) && currentRole == "drn.citizen",
                    "leaving optional role exposes current Citizen uniform only");
                RealTime.NowDouble = uniformSession.NextAppearance;
                LookReady(id,12,false);
                LookReady("drn.citizen",12,true);
                Uniform(false,"Current tint: plum (#8) | Suggested tint: plum (light) (#12). Change your tint manually to match the suggested uniform.");
                CurrentTint(12);
                actor.ClothingPreset = 12;
                Uniform(true,"Votre teinte correspond à l’uniforme suggéré.");
                UniformCard(true,"drn.citizen","Teinte des vêtements : prune (légère)\nUniforme suggéré : prune (légère) (porté)");
                WithoutPlum(() => UniformCard(false,"drn.citizen",
                    "Clothing tint: plum (light) — This tint is no longer available. You can restore the original tint.\nSuggested uniform: plum (light) (worn)"));
                actor.Owner = peer;
                Uniform(false,"Uniform unavailable.");
                actor.Owner = owner;
                data[BuiltinJobConfig.Path] = "{}";
                ReloadBuiltinJobs(host);
                UniformCard(false,"drn.citizen","Clothing tint: plum (light)");
                Uniform(false,"Uniform unavailable.");
                RealTime.NowDouble = uniformSession.NextAppearance;
                actor.ClothingPreset = 8;
                Equip("drn.citizen",12,changedUniform);
                Suggestion("drn.citizen",0);
                CurrentTint(0,true);
            }
            finally
            {
                data[BuiltinJobConfig.Path] = previousBuiltin ?? "{}";
                ReloadBuiltinJobs(host);
                if (previousBuiltin == null) data.Remove(BuiltinJobConfig.Path);
            }
        }
        finally
        {
            data.DuringBriefRead = null;
            RealTime.NowDouble = uniformClock;
            uniformSession.NextAppearance = priorDeadline;
            (actor.Owner,actor.ClothingPreset,uniformSession.CustomJob,uniformSession.CustomApproval) = uniformBefore;
        }
        const string appearancePath = "darkrp/settings.json";
        var previousAppearance = data[appearancePath];
        try
        {
            foreach (var toggle in new[] { "Appearance", "ExtendedTints" })
            {
                data[appearancePath] = "{\"Modules\":{\"" + toggle + "\":false}}";
                RpConfig.ReloadCommand(host);
                CheckBrief(peer, id, $"Night Clerk (1/3) — {frenchText}", true);
                Suggestion(id,0);
            }
        }
        finally
        {
            data[appearancePath] = previousAppearance;
            RpConfig.ReloadCommand(host);
        }
        Check(Rp.Jobs.TryGetCurrent(owner, out selected) && selected == id && Occupancy(id) == 1,
            "localized brief approval replacement preserves current clerk only");
        data.FailedRead = JobBriefConfig.Path;
        CheckBrief(peer, id, "Night Clerk (1/3)");
        data.FailedRead = null;
        data[JobBriefConfig.Path] = JsonSerializer.Serialize(new Dictionary<string,string> { [id] = "Welcome crews." });
        CheckBrief(peer, id, "Night Clerk (1/3) — Welcome crews.");
        Suggestion(id,0);
        data.Remove(JobBriefConfig.Path);
        Jobs(approval);
        var edited = new JobAgendaResource { JobId = id, Instructions = brief.Instructions.TrimEnd('.') + "!" };
        ResourceLibrary.Mounted = [job,edited];
        Check(Read(owner,none) && Read(owner,noFrench,french:true), "punctuation change invalidates exact review immediately");
        ReloadJobAgendas(host);
        Check(Read(owner,none), "old review cannot authorize edited mount");
        ResourceLibrary.Mounted = [job,brief];
        Check(Read(owner,expected), "failed refresh preserves original wording only");
        ResourceLibrary.Mounted = [job,brief,edited];
        Check(Read(owner,unavailable), "duplicate job agenda fails discovery");
        ResourceLibrary.Mounted = [job];
        Check(Read(owner,none), "agenda unload leaves no cached instructions");
        ReloadJobAgendas(host);
        ResourceLibrary.Mounted = [job,brief];
        Check(Read(owner,expected), "missing reference reload retained last reviewed pair");
        Reload("{}");
        Check(Read(owner,none), "explicit empty review revokes");
        Reload(review);
        var stale = new Connection { Id = owner.Id, SteamId = owner.SteamId };
        Check(Read(stale,null), "stale connection object cannot read agenda");
        Game.ActiveScene = new Scene();
        Check(Read(owner,null) && Read(owner,null,french:true), "previous scene cannot display localized agenda");
        Game.ActiveScene = Scene;
        data[JobBriefConfig.Path] = JsonSerializer.Serialize(new Dictionary<string,object> {
            [id] = new { English = publicText, SuggestedTint = 12 }
        });
        try
        {
            Suggestion(id,12);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,peer),"optional tint targets the requesting observer");
                Jobs("{}");
            };
            Suggestion(id,null);
            Check(Rpc.OnNextRecipient == null && JobCatalogStartup.ApprovalIdentity(Scene,id) == null,
                "withdrawal during delivery suppresses the approved tint without substituting zero");
            Suggestion(id,0);
        }
        finally { Rpc.OnNextRecipient = null; data.Remove(JobBriefConfig.Path); }
        Check(Read(owner,null) && Read(owner,null,french:true) && Read(peer,unavailable)
            && Read(peer,"Consignes indisponibles.",french:true), "withdrawn job excludes prior holder and breaks dangling reference");
        ResourceLibrary.Mounted = [brief];
        Jobs("{}");
        Check(Read(peer,unavailable), "unloaded job pack cannot satisfy remaining agenda");
        ResourceLibrary.Mounted = [];
        RealTime.NowDouble++;
        ReconcileJobs();
        Check(Read(owner,none) && Read(peer,none), "removing orphan restores discovery without old text");
        Connection.All.Remove(peer);
        CloseProfile(peer);
        Check(Read(peer,null), "departed agenda reader ignored");
        data.Remove(path);
        ResourceLibrary.Mounted = [job];
        Jobs("{}");
    }
}
