public sealed partial class GameManager
{
    private readonly List<(Connection Filter, Guid Recipient, Guid Request, Guid Report, string Message, bool Withdraw)> progressProof = [];
    private void ReceiveOwnReportProgress(Guid recipient, Guid request, Guid reportId, string message, bool canWithdraw) =>
        progressProof.Add((Rpc.Recipient, recipient, request, reportId, message, canWithdraw));

    private void CheckPrivateProgress(Connection reporter, Connection other, Guid reportId)
    {
        progressProof.Clear();
        var baseline = (reports.Count, reportHistory.Count, reportReplies.Count, replies.Count, LocalStore.Writes.Count, ownReceiptState);
        var code = reportId.ToString("N");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        Time.NowDouble += 1;
        ShowOwnReportProgress(reporter, code, false, first);
        ShowOwnReportProgress(reporter, code, true, second);
        Check(progressProof.Count == 2 && Rpc.Recipient == null
            && progressProof[0] == (reporter, reporter.Id, first, reportId, "Your report is open.", true)
            && progressProof[1] == (reporter, reporter.Id, second, reportId, "Votre signalement est ouvert.", true),
            "same receipt echoes distinct requests with private text and withdrawal in each result");

        var original = sessions[reporter.Id];
        var replacement = new Session { Owner = reporter };
        Time.NowDouble += 1;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer, reporter), "progress enters the original reporter filter");
            sessions[reporter.Id] = replacement;
        };
        try
        {
            ShowOwnReportProgress(reporter, code, false, Guid.NewGuid());
            Check(ReferenceEquals(sessions[reporter.Id], replacement) && Rpc.Recipient == null && progressProof.Count == 2,
                "replacement admission receives no progress after filter entry");
        }
        finally { Rpc.OnNextRecipient = null; sessions[reporter.Id] = original; }

        var missing = Guid.NewGuid();
        var unknownRequest = Guid.NewGuid();
        var foreignRequest = Guid.NewGuid();
        Time.NowDouble += 1;
        ShowOwnReportProgress(reporter, missing.ToString("N"), false, unknownRequest);
        ShowOwnReportProgress(other, code, false, foreignRequest);
        Check(progressProof.Count == 4 && Rpc.Recipient == null
            && progressProof[2] == (reporter, reporter.Id, unknownRequest, missing, "Report status unavailable.", false)
            && progressProof[3] == (other, other.Id, foreignRequest, reportId, "Report status unavailable.", false),
            "missing and foreign receipts echo only the requested identifiers with identical private refusals");

        Time.NowDouble += 1;
        for (var i = 0; i < ReadBurst; i++)
            Check(TakeReadBudget(reporter), "prime the real read budget");
        var retry = Guid.NewGuid();
        ShowOwnReportProgress(reporter, code, false, retry);
        ShowOwnReportProgress(reporter, code, false, Guid.NewGuid());
        Check(progressProof.Count == 5 && Rpc.Recipient == null
            && progressProof[4] == (reporter, reporter.Id, retry, reportId, ReportBusyReply, false),
            "one private correlated busy response per window without a withdrawal flag");
        Time.NowDouble += 0.25;
        ShowOwnReportProgress(reporter, code, false, retry);
        Check(progressProof.Count == 6 && Rpc.Recipient == null
            && progressProof[5] == (reporter, reporter.Id, retry, reportId, "Your report is open.", true),
            "paced retry of the same request returns the live receipt");
        Check(baseline == (reports.Count, reportHistory.Count, reportReplies.Count, replies.Count, LocalStore.Writes.Count, ownReceiptState),
            "typed progress does not mutate reports, storage or legacy replies");

        // The caller restores time, read budgets and busy windows after this fixture.
        void ExhaustProgressReads()
        {
            Time.NowDouble += 1;
            for (var i = 0; i < ReadBurst; i++)
                Check(TakeReadBudget(reporter), "exhaust the reporter budget in a fresh busy window");
        }
        var legacyStart = reportReplies.Count;
        var priorReceipt = ownReceiptState;
        var priorMarker = lastReportReplyWasProgress;
        try
        {
            ExhaustProgressReads();
            SendReporterOptions(reporter, Guid.NewGuid());
            Check(reportReplies.Count == legacyStart + 1 && !lastReportReplyWasProgress
                && reportReplies.Last() == (reporter,reporter.Id,ReportBusyReply,Guid.Empty) && Rpc.Recipient == null,
                "unrelated busy remains an ordinary private reply");

            ExhaustProgressReads();
            ShowOwnReportProgress(reporter, code, false);
            ShowOwnReportProgress(reporter, code, false);
            Check(reportReplies.Count == legacyStart + 2 && lastReportReplyWasProgress
                && reportReplies.Last() == (reporter,reporter.Id,ReportBusyReply,Guid.Empty)
                && ownReceiptState == (reporter,reporter.Id,Guid.Empty,false)
                && progressProof.Count == 6 && Rpc.Recipient == null,
                "legacy progress busy is marked once per window with no receipt, withdrawal or typed reply");

            ExhaustProgressReads();
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer, reporter), "legacy busy enters the original caller filter");
                sessions[reporter.Id] = replacement;
            };
            ShowOwnReportProgress(reporter, code, false);
            Check(ReferenceEquals(sessions[reporter.Id], replacement) && Rpc.Recipient == null
                && reportReplies.Count == legacyStart + 2 && progressProof.Count == 6,
                "legacy busy suppressed when admission changes inside the private filter");
        }
        finally
        {
            Rpc.OnNextRecipient = null;
            sessions[reporter.Id] = original;
            reportReplies.RemoveRange(legacyStart, reportReplies.Count - legacyStart);
            ownReceiptState = priorReceipt;
            lastReportReplyWasProgress = priorMarker;
        }
    }

    private readonly List<(Connection Filter, Guid Recipient, string Text, Guid ReportId)> reportReplies = [];
    private readonly List<(Connection,Guid,Guid,string,string,string,string)> historyChoices = [];
    private void ReceiveHistoryChoices(Guid recipient,Guid request,string first,string second,string third,string fourth) =>
        historyChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));
    private readonly List<(Connection,Guid,Guid,int,string)> ownTargetSummaries = [];
    private void ReceiveOwnTargetSummary(Guid recipient,Guid request,int count,string latest) =>
        ownTargetSummaries.Add((Rpc.Recipient,recipient,request,count,latest));
    private readonly List<(Connection,Guid,Guid,bool,int,int)> ownRooms = [];
    private void ReceiveOwnReportRoom(Guid recipient,Guid request,bool enabled,int slots,int waitSeconds) =>
        ownRooms.Add((Rpc.Recipient,recipient,request,enabled,slots,waitSeconds));
    private readonly List<(Connection,Guid,Guid,int)> claimWindows = [];
    private void ReceiveClaimWindow(Guid recipient,Guid request,int seconds) =>
        claimWindows.Add((Rpc.Recipient,recipient,request,seconds));
    private readonly List<(Connection,Guid,Guid,int,int,int,int)> claimRooms = [];
    private void ReceiveClaimRoom(Guid recipient,Guid request,int count,int limit,int lifetime,int soonest) =>
        claimRooms.Add((Rpc.Recipient,recipient,request,count,limit,lifetime,soonest));
    private readonly List<(Connection Filter,Guid Recipient)> detailInvalidations = [];
    private Action<Guid> duringDetailInvalidation;
    private void ReceivePendingDetailsInvalidated(Guid recipient)
    {
        detailInvalidations.Add((Rpc.Recipient,recipient));
        duringDetailInvalidation?.Invoke(recipient);
    }
    private readonly List<(Connection Filter,Guid Recipient,Guid Request,int Seconds)> reviewPauseReplies = [];
    private void ReceiveReviewPause(Guid recipient,Guid request,int seconds) =>
        reviewPauseReplies.Add((Rpc.Recipient,recipient,request,seconds));
    private readonly List<(Connection Filter,Guid Recipient)> staffInvalidations = [];
    private void ReceiveStaffChoicesInvalidated(Guid recipient) => staffInvalidations.Add((Rpc.Recipient,recipient));
    private readonly List<(bool,Connection,Guid,Guid,string,string,string)> staffChoices = [];
    private readonly List<(Connection,Guid,Guid,string,string,string)> pendingAcknowledgments = [];
    private void ReceiveUnacknowledgedClaims(Guid recipient,Guid request,string first,string second,string third) =>
        pendingAcknowledgments.Add((Rpc.Recipient,recipient,request,first,second,third));
    private void ReceiveMyClaimChoices(Guid recipient,Guid request,string first,string second,string third) =>
        staffChoices.Add((true,Rpc.Recipient,recipient,request,first,second,third));
    private void ReceiveUnclaimedChoices(Guid recipient,Guid request,string first,string second,string third) =>
        staffChoices.Add((false,Rpc.Recipient,recipient,request,first,second,third));

    private readonly List<(Connection,Guid,Guid,string,string,string)> reviewChoices = [];
    private readonly List<(Connection Filter,Guid Recipient,Guid Request,Guid Token,int Count)> dismissalReviews = [];
    private readonly List<(Connection Filter,Guid Recipient,Guid Request,Guid Token,int Count)> cancellationReviews = [];
    private readonly List<(Connection Filter,Guid Recipient,Guid Request,Guid Token,int Count)> releaseReviews = [];
    private void ReceiveClaimRelease(Guid recipient,Guid request,Guid token,int count) =>
        releaseReviews.Add((Rpc.Recipient,recipient,request,token,count));
    private void ReceiveReviewCancellation(Guid recipient,Guid request,Guid token,int count) =>
        cancellationReviews.Add((Rpc.Recipient,recipient,request,token,count));
    private void ReceiveReviewDismissal(Guid recipient,Guid request,Guid token,int count) =>
        dismissalReviews.Add((Rpc.Recipient,recipient,request,token,count));
    private void ReceiveReviewRequestChoices(Guid recipient,Guid request,string first,string second,string third) =>
        reviewChoices.Add((Rpc.Recipient,recipient,request,first,second,third));

    private readonly List<(Connection,Guid,Guid,string)> oldestHelpChoices = [];
    private void ReceiveOldestHelpChoice(Guid recipient,Guid request,string id) =>
        oldestHelpChoices.Add((Rpc.Recipient,recipient,request,id));
    private readonly List<(Connection,Guid,Guid,string,string,string)> helpQueueChoices = [];
    private void ReceiveHelpQueueChoices(Guid recipient,Guid request,string first,string second,string third) =>
        helpQueueChoices.Add((Rpc.Recipient,recipient,request,first,second,third));
    private readonly List<(Connection,Guid,Guid,int,int)> ownReportCounts = [];
    private void ReceiveOwnReportCounts(Guid recipient,Guid request,int unclaimed,int claimed) =>
        ownReportCounts.Add((Rpc.Recipient,recipient,request,unclaimed,claimed));
    private readonly List<(Connection,Guid,Guid,string,string,string)> ownChoices = [];
    private void ReceiveOwnReportChoices(Guid recipient,Guid request,string first,string second,string third) =>
        ownChoices.Add((Rpc.Recipient,recipient,request,first,second,third));
    private readonly List<(Connection Filter,Guid Recipient,Guid Request,string Topic)> ownGuidanceReplies = [];
    private void ReceiveOwnGuidance(Guid recipient,Guid request,string topic) =>
        ownGuidanceReplies.Add((Rpc.Recipient,recipient,request,topic));
    private readonly List<(Connection Filter,Guid Recipient,string Text)> guidanceReplies = [];
    private readonly List<(Connection,Guid,Guid,bool)> noteResults = [];
    private void ReceiveClarificationDraftResult(Guid recipient,Guid request,bool accepted) =>
        noteResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,int)> reviewBatchResults = [];
    private readonly List<(Connection,Guid,Guid,int)> reviewDispatches = [];
    private void ReceiveReviewDispatch(Guid recipient,Guid request,int invitations) =>
        reviewDispatches.Add((Rpc.Recipient,recipient,request,invitations));
    private readonly List<(Connection,Guid,Guid,bool,int)> reviewReadiness = [];
    private void ReceiveReviewReadiness(Guid recipient,Guid request,bool available,int waitMs) =>
        reviewReadiness.Add((Rpc.Recipient,recipient,request,available,waitMs));
    private readonly List<(Connection,Guid,Guid,int)> cancellationResults = [];
    private void ReceiveReviewCancellationResult(Guid recipient,Guid request,int stopped) =>
        cancellationResults.Add((Rpc.Recipient,recipient,request,stopped));
    private void ReceiveReviewBatchResult(Guid recipient,Guid request,int changed) =>
        reviewBatchResults.Add((Rpc.Recipient,recipient,request,changed));
    private readonly List<(Connection,Guid,Guid,int)> releaseResults = [];
    private void ReceiveClaimReleaseResult(Guid recipient,Guid request,int released) =>
        releaseResults.Add((Rpc.Recipient,recipient,request,released));
    private readonly List<(Connection,Guid,Guid,bool)> helpResults = [];
    private void ReceiveReportHelpResult(Guid recipient,Guid request,bool accepted) =>
        helpResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,bool)> detailsResults = [];
    private void ReceiveReportDetailsResult(Guid recipient,Guid request,bool accepted) =>
        detailsResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,bool)> resolutionResults = [];
    private void ReceiveReportResolutionResult(Guid recipient,Guid request,bool accepted) =>
        resolutionResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,bool)> claimChangeResults = [];
    private void ReceiveReportClaimResult(Guid recipient,Guid request,bool accepted) =>
        claimChangeResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,bool)> withdrawalResults = [];
    private void ReceiveReportWithdrawalResult(Guid recipient,Guid request,bool accepted) =>
        withdrawalResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,bool)> reportDraftResults = [];
    private void ReceiveReportDraftResult(Guid recipient,Guid request,bool accepted) =>
        reportDraftResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,string)> claimGuidanceReplies = [];
    private void ReceiveClaimGuidance(Guid recipient,Guid request,string topic) =>
        claimGuidanceReplies.Add((Rpc.Recipient,recipient,request,topic));
    private readonly List<(Connection,Guid,Guid,bool)> acknowledgmentResults = [];
    private void ReceiveReportAcknowledgmentResult(Guid recipient,Guid request,bool recorded) =>
        acknowledgmentResults.Add((Rpc.Recipient,recipient,request,recorded));
    private readonly List<(Connection,Guid,Guid,bool)> guidanceResults = [];
    private void ReceiveReportGuidanceResult(Guid recipient,Guid request,bool recorded) =>
        guidanceResults.Add((Rpc.Recipient,recipient,request,recorded));
    private void ReceiveReportGuidance(Guid recipient,string direction) =>
        guidanceReplies.Add((Rpc.Recipient,recipient,direction));
    private Action afterReportReply;
    private (Connection Filter, Guid Recipient, Guid OwnId, bool CanWithdraw) ownReceiptState;
    private bool lastReportReplyWasProgress;
    private void ReceiveReportReply(Guid recipient, string message, Guid reportId = default, Guid ownId = default, bool canWithdraw = false, bool ownProgress = false)
    {
        ownReceiptState = (Rpc.Recipient,recipient,ownId,canWithdraw);
        lastReportReplyWasProgress = ownProgress;
        reportReplies.Add((Rpc.Recipient, recipient, message, reportId));
        var callback = afterReportReply;
        afterReportReply = null;
        callback?.Invoke();
    }

    private static void CheckReportPolicyStatus()
    {
        var policy = new ReportConfig();
        var console = new Connection { IsHost = true };
        var data = FileSystem.Data;
        var scene = Game.ActiveScene;
        var hadFile = data.TryGetValue(ReportConfig.Path,out var prior);
        var probe = data.FailedProbe;
        var read = data.FailedRead;
        const string standardAdmission = "\nReport admission — Enabled = True, CooldownSeconds = 30, PerReporter = 3, Capacity = 128.";
        string StatusLine(string prefix = "Report policy reload (")
        {
            var start = Log.Lines.Count;
            var snapshot = policy.Current;
            var priorRead = data.FailedRead;
            data.FailedProbe = data.FailedRead = ReportConfig.Path;
            try
            {
                RpConfig.StatusCommand(new Connection());
                Check(Log.Lines.Count == start,"report settings status stays host only");
                RpConfig.StatusCommand(console);
                Check(ReferenceEquals(snapshot,policy.Current),"status preserves the accepted report policy");
                return Log.Lines.Skip(start).Single().Split('\n').SingleOrDefault(line => line.StartsWith(prefix));
            }
            finally { data.FailedProbe = probe; data.FailedRead = priorRead; }
        }
        void PreviewReport(string expected)
        {
            var before = StatusLine();
            var snapshot = policy.Current;
            var start = Log.Lines.Count;
            RpConfig.DoctorCommand(new Connection(),"reports");
            Check(Log.Lines.Count == start,"nonhost cannot preview report policy");
            RpConfig.DoctorCommand(console,"reports");
            Check(Log.Lines.Skip(start).Single() == expected && ReferenceEquals(snapshot,policy.Current)
                && StatusLine() == before,"report doctor preserves active policy and last reload outcome " + expected);
        }
        try
        {
            Game.ActiveScene = new Scene();
            data.Remove(ReportConfig.Path);
            PreviewReport($"Missing {ReportConfig.Path}. Defaults would apply — ShowMyReports = True, AllowHelpUpdates = True, AllowWithdrawal = True" + standardAdmission);
            data[ReportConfig.Path] = """{"AllowWithdrawal":0}""";
            Check(!policy.TryReload(out _) && StatusLine() ==
                "Report policy reload (rejected, retained defaults) — ShowMyReports = True, AllowHelpUpdates = True, AllowWithdrawal = True",
                "first invalid report edit identifies default fallback");
            data[ReportConfig.Path] = """{"AllowWithdrawal":false}""";
            Check(policy.TryReload(out _) && StatusLine() ==
                "Report policy reload (loaded) — ShowMyReports = True, AllowHelpUpdates = True, AllowWithdrawal = False",
                "accepted report status distinguishes help from withdrawal");
            var accepted = policy.Current;
            data.Remove(ReportConfig.Path);
            PreviewReport($"Missing {ReportConfig.Path}. Reload would be rejected. Use {{}} to restore defaults.");
            data[ReportConfig.Path] = """{"AllowWithdrawal":true}""";
            PreviewReport("Report policy dry run valid, not applied — ShowMyReports = True, AllowHelpUpdates = True, AllowWithdrawal = True" + standardAdmission);
            const string blockedActions = " Help updates, withdrawal, clarifications and staff guidance are unavailable.";
            const string hiddenLookup = " Personal lookup is hidden.";
            const string stopped = " New submissions are disabled. Existing cases remain open.";
            const string disabledAdmission = "Report admission — Enabled = False, CooldownSeconds = 42, PerReporter = 2, Capacity = 17.";
            data[ReportConfig.Path] = """{"Enabled":false,"CooldownSeconds":42,"PerReporter":2,"Capacity":17}""";
            PreviewReport("Report policy dry run valid, not applied — ShowMyReports = True, AllowHelpUpdates = False, AllowWithdrawal = False\n"
                + disabledAdmission + stopped + blockedActions + "\nTighter report policy — Enabled True -> False.");
            data[ReportConfig.Path] = """{"ShowMyReports":false,"OneOpenPerTarget":true}""";
            PreviewReport("Report policy dry run valid, not applied — ShowMyReports = False, AllowHelpUpdates = False, AllowWithdrawal = False, OneOpenPerTarget = True"
                + standardAdmission + hiddenLookup + blockedActions
                + "\nDuplicate reports are refused without a new receipt. Authorized staff can check the existing case with rp_reports."
                + "\nTighter report policy — ShowMyReports True -> False.");
            data.FailedRead = ReportConfig.Path;
            try { PreviewReport($"Cannot read {ReportConfig.Path}. No changes applied."); }
            finally { data.FailedRead = read; }
            foreach (var malformed in new[] { """{"AllowWithdrawal":true,"AllowWithdrawal":false}""",
                """{"Capacity":2,"PerReporter":3}""", """{"AllowWithdrawal":"true"}""" })
            {
                data[ReportConfig.Path] = malformed;
                PreviewReport($"Invalid {ReportConfig.Path}. Check JSON syntax, duplicate fields, names, types and limits. No changes applied.");
            }
            data[ReportConfig.Path] = """{"AllowWithdrawal":"true"}""";
            Check(!policy.TryReload(out _) && ReferenceEquals(accepted,policy.Current) && StatusLine() ==
                "Report policy reload (rejected, retained previous policy) — ShowMyReports = True, AllowHelpUpdates = True, AllowWithdrawal = False",
                "rejected edit describes the previous effective settings");
            data[ReportConfig.Path] = """{"ShowMyReports":false}""";
            Check(policy.TryReload(out _) && StatusLine() ==
                "Report policy reload (loaded) — ShowMyReports = False, AllowHelpUpdates = False, AllowWithdrawal = False",
                "hidden personal reports gate both author actions");
            data[ReportConfig.Path] = """{"Enabled":false,"ShowMyReports":false,"CooldownSeconds":42,"PerReporter":2,"Capacity":17}""";
            var disabledLine = disabledAdmission + stopped + hiddenLookup + blockedActions;
            Check(policy.TryReload(out _) && StatusLine("Report admission —") == disabledLine,"combined restrictions appear once in order");
            data[ReportConfig.Path] = "{";
            Check(!policy.TryReload(out _) && StatusLine("Report admission —") == disabledLine,
                "invalid edit retains active admission limits and restrictions");
            const string defaultPreview = "Report policy dry run valid, not applied — ShowMyReports = True, AllowHelpUpdates = True, AllowWithdrawal = True";
            const string timedPreview = defaultPreview + ", AllowClaimRenewal = False (opt-in off)";
            const string retainedClaims = ". Existing claims keep their assignments and deadlines.";
            data[ReportConfig.Path] = """{"ClaimLifetimeSeconds":300,"MaxClaimsPerStaff":2}""";
            PreviewReport(timedPreview + standardAdmission
                + "\nNew staff claims — ClaimLifetimeSeconds = 300 seconds, MaxClaimsPerStaff = 2" + retainedClaims
                + "\nTighter report policy — MaxClaimsPerStaff 0 -> 2, New claims become timed (ClaimLifetimeSeconds 0 -> 300).");
            Check(policy.TryReload(out _) && StatusLine("New staff claims") == null,
                "claim preview does not change the applied status format");
            data[ReportConfig.Path] = """{"ClaimLifetimeSeconds":60}""";
            PreviewReport(timedPreview + standardAdmission
                + "\nNew staff claims — ClaimLifetimeSeconds = 60 seconds, MaxClaimsPerStaff = 0 (unlimited)" + retainedClaims
                + "\nTighter report policy — ClaimLifetimeSeconds 300 -> 60.");
            data[ReportConfig.Path] = """{"MaxClaimsPerStaff":1}""";
            PreviewReport(defaultPreview + standardAdmission
                + "\nNew staff claims — ClaimLifetimeSeconds = 0 (no expiry), MaxClaimsPerStaff = 1" + retainedClaims
                + "\nTighter report policy — MaxClaimsPerStaff 2 -> 1.");
            data[ReportConfig.Path] = """{"MaxClaimsPerStaff":3,"ClaimLifetimeSeconds":600}""";
            PreviewReport(timedPreview + standardAdmission
                + "\nNew staff claims — ClaimLifetimeSeconds = 600 seconds, MaxClaimsPerStaff = 3" + retainedClaims);
            data[ReportConfig.Path] = "{}";
            PreviewReport(defaultPreview + standardAdmission);
            Game.ActiveScene = new Scene();
            Check(StatusLine() == null,"another scene cannot inherit report reload status");
        }
        finally
        {
            Game.ActiveScene = scene;
            if (hadFile) data[ReportConfig.Path] = prior;
            else data.Remove(ReportConfig.Path);
        }
    }

    public static void CheckReports()
    {
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.ExerciseReports();
        CheckReportPolicyStatus();
        Check(new GameManager().reports.Count == 0, "reports do not cross scene lifetimes");
        var policy = new ReportConfig();
        Check(policy.Current.AllowClarifications,"clarifications default on");
        FileSystem.Data[ReportConfig.Path] = """{"AllowClarifications":false}""";
        Check(policy.TryReload(out _) && !policy.Current.AllowClarifications,"explicit clarification opt-out");
        var noDetails = policy.Current;
        foreach (var badDetails in new[] { """{"AllowClarifications":0}""", """{"AllowClarifications":"false"}""",
            """{"AllowClarifications":null}""", """{"AllowClarifications":false,"AllowClarifications":true}""" })
        {
            FileSystem.Data[ReportConfig.Path] = badDetails;
            Check(!policy.TryReload(out _) && ReferenceEquals(noDetails,policy.Current),"invalid clarification policy retains opt-out");
        }
        Check(!policy.Current.OneOpenPerTarget,"one open report per target defaults off");
        FileSystem.Data[ReportConfig.Path] = """{"Enabled":false,"OneOpenPerTarget":true}""";
        Check(policy.TryReload(out _) && !policy.Current.OneOpenPerTarget,"disabled reporting gates the pair limit");
        FileSystem.Data[ReportConfig.Path] = """{"OneOpenPerTarget":true}""";
        Check(policy.TryReload(out _) && policy.Current.OneOpenPerTarget,"report pair limit opt-in");
        var limitedPolicy = policy.Current;
        foreach (var invalidPair in new[] { """{"OneOpenPerTarget":1}""", """{"OneOpenPerTarget":"true"}""",
            """{"OneOpenPerTarget":true,"OneOpenPerTarget":false}""" })
        {
            FileSystem.Data[ReportConfig.Path] = invalidPair;
            Check(!policy.TryReload(out _) && ReferenceEquals(policy.Current,limitedPolicy),"bad reload retains pair limit");
        }
        Check(!policy.Current.AllowClaimRenewal,"staff renewal defaults off");
        Check(policy.Current.AllowWithdrawal,"withdrawal defaults on with visible reports");
        foreach (var source in new[] { """{"AllowWithdrawal":false}""", """{"Enabled":false,"AllowWithdrawal":true}""",
            """{"ShowMyReports":false,"AllowWithdrawal":true}""" })
        {
            FileSystem.Data[ReportConfig.Path] = source;
            Check(policy.TryReload(out _) && !policy.Current.AllowWithdrawal,"withdrawal requires enabled personal reports");
        }
        FileSystem.Data[ReportConfig.Path] = "{}";
        Check(policy.TryReload(out _),"restore report defaults after withdrawal opt-outs");
        Check(policy.Current.ShowMyReports && policy.Current.AllowStaffQueueAlerts, "default policy permits personal reads and voluntary staff subscriptions");
        Check(policy.Current.AllowStaffGuidance && policy.Current.AllowHelpUpdates,"guidance and help updates default on under visible reporting");
        foreach (var source in new[] { """{"AllowStaffGuidance":true,"Enabled":false}""",
            """{"ShowMyReports":false,"AllowStaffGuidance":true}""", """{"AllowStaffGuidance":false}""" })
        {
            FileSystem.Data[ReportConfig.Path] = source;
            Check(policy.TryReload(out _) && !policy.Current.AllowStaffGuidance,"guidance depends on enabled personal reports");
        }
        FileSystem.Data[ReportConfig.Path] = """{"ShowReportWait":false,"AllowStaffQueueAlerts":false}""";
        Check(policy.TryReload(out _) && policy.Current.AllowStaffGuidance && policy.Current.AllowHelpUpdates,
            "wait display and queue opt-in are independent of guidance and help updates");
        FileSystem.Data[ReportConfig.Path] = """{"AllowStaffGuidance":false,"AllowHelpUpdates":true}""";
        Check(policy.TryReload(out _) && policy.Current.AllowHelpUpdates,"help updates do not require staff guidance");
        FileSystem.Data[ReportConfig.Path] = """{"ShowMyReports":false,"AllowStaffQueueAlerts":false,"PerReporter":7}""";
        Check(policy.TryReload(out _) && policy.Current is { Enabled:true, ShowMyReports:false, AllowStaffQueueAlerts:false, PerReporter:7 },
            "personal report opt-out keeps admissions enabled");
        FileSystem.Data[ReportConfig.Path] = """{"AllowWithdrawal":false,"AllowStaffQueueAlerts":false,"PerReporter":7}""";
        Check(policy.TryReload(out _) && policy.Current.ShowMyReports && !policy.Current.AllowWithdrawal,
            "withdrawal can be disabled independently of personal reads");
        var accepted = policy.Current;
        foreach (var invalid in new[] { """{"ShowMyReports":1}""", """{"ShowMyReports":true,"ShowMyReports":false}""",
            """{"AllowStaffQueueAlerts":1}""", """{"AllowStaffQueueAlerts":"true"}""", """{"AllowStaffQueueAlerts":null}""",
            """{"AllowStaffQueueAlerts":false,"AllowStaffQueueAlerts":true}""",
            """{"AllowWithdrawal":null}""", """{"AllowWithdrawal":"false"}""", """{"AllowWithdrawal":1}""",
            """{"allowWithdrawal":true}""", """{"AllowWithdrawal":true,"AllowWithdrawal":false}""",
            """{"AllowHelpUpdates":null}""", """{"AllowHelpUpdates":"false"}""", """{"AllowHelpUpdates":1}""",
            """{"allowHelpUpdates":true}""", """{"AllowHelpUpdates":true,"AllowHelpUpdates":false}""",
            """{"AllowStaffGuidance":null}""", """{"AllowStaffGuidance":"true"}""", """{"AllowStaffGuidance":1}""",
            """{"allowStaffGuidance":true}""", """{"AllowStaffGuidance":true,"AllowStaffGuidance":false}""" })
        {
            FileSystem.Data[ReportConfig.Path] = invalid;
            Check(!policy.TryReload(out _) && policy.Current == accepted, "invalid report flags retain the prior opt-outs and limits");
        }
        FileSystem.Data[ReportConfig.Path] = "{}";
        Check(policy.TryReload(out _) && policy.Current is { ClaimLifetimeSeconds:0, MaxClaimsPerStaff:0, AllowWithdrawal:true },
            "omission gives unlimited concurrent claims without expiry");
        void ClaimLimit(string field,Func<ReportPolicy,int> read,int[] valid,string[] invalidTokens)
        {
            var prefix = "{\"" + field + "\":";
            foreach (var value in valid)
            {
                FileSystem.Data[ReportConfig.Path] = prefix + value + "}";
                Check(policy.TryReload(out _) && read(policy.Current) == value,"valid " + field + " " + value);
            }
            var priorPolicy = policy.Current;
            foreach (var token in invalidTokens)
            {
                FileSystem.Data[ReportConfig.Path] = prefix + token + "}";
                Check(!policy.TryReload(out _) && ReferenceEquals(policy.Current,priorPolicy),
                    "invalid " + field + " retains the previous policy");
            }
        }
        ClaimLimit("ClaimLifetimeSeconds",p => p.ClaimLifetimeSeconds,[0,86400,60],
            ["-1","1","59","86401","60.5","\"60\"","true","null","60,\"ClaimLifetimeSeconds\":0"]);
        ClaimLimit("MaxClaimsPerStaff",p => p.MaxClaimsPerStaff,[0,1024,1],
            ["-1","1025","1.5","\"1\"","false","null","1,\"MaxClaimsPerStaff\":0"]);
        FileSystem.Data[ReportConfig.Path] = "{}";
        foreach (var gated in new[] { """{"ClaimLifetimeSeconds":60}""", """{"AllowClaimRenewal":true}""",
            """{"ClaimLifetimeSeconds":0,"AllowClaimRenewal":true}""",
            """{"Enabled":false,"ClaimLifetimeSeconds":60,"AllowClaimRenewal":true}""",
            """{"ClaimLifetimeSeconds":60,"AllowClaimRenewal":false}""" })
        {
            FileSystem.Data[ReportConfig.Path] = gated;
            Check(policy.TryReload(out _) && !policy.Current.AllowClaimRenewal,"renewal requires opt-in, enabled reporting and a timed claim policy");
        }
        FileSystem.Data[ReportConfig.Path] = """{"ShowMyReports":false,"ClaimLifetimeSeconds":60,"AllowClaimRenewal":true}""";
        Check(policy.TryReload(out _) && policy.Current.AllowClaimRenewal,"staff renewal does not require personal report visibility");
        var renewablePolicy = policy.Current;
        foreach (var invalid in new[] { """{"AllowClaimRenewal":1}""", """{"AllowClaimRenewal":"true"}""",
            """{"AllowClaimRenewal":null}""", """{"allowClaimRenewal":true}""", """{"AllowClaimRenewal":true,"AllowClaimRenewal":false}""" })
        {
            FileSystem.Data[ReportConfig.Path] = invalid;
            Check(!policy.TryReload(out _) && ReferenceEquals(policy.Current,renewablePolicy),"invalid renewal policy retains the verified instance");
        }
        FileSystem.Data[ReportConfig.Path] = "{}";
        Check(policy.TryReload(out _) && !policy.Current.AllowClaimRenewal,"omission removes renewal on a valid reload");
        var queue = new SessionReports();
        var accounts = new Dictionary<Guid,long>();
        var target = Guid.NewGuid();
        accounts[target] = 900;
        ReportStatus File(long account, double now)
        {
            var caller = Guid.NewGuid();
            accounts[caller] = account;
            return queue.Submit(caller, target, "example", now, id => accounts.GetValueOrDefault(id), out _);
        }
        Check(Enumerable.Range(1, 128).All(i => File(i, 0) == ReportStatus.Accepted)
            && File(129, 0) == ReportStatus.Full && queue.Count == 128, "bounded report queue");
        Check(queue.Resolve(queue.AtPage(1).Id) && File(129, 29) == ReportStatus.Full
            && File(129, 30) == ReportStatus.Accepted, "cooldown capacity retained after resolution");
    }

    private readonly List<(Connection,Guid,Guid,bool,bool,bool,bool,bool)> reporterOptions = [];
    private void ReceiveReporterOptions(Guid recipient,Guid request,bool enabled,bool lookup,bool help,bool clarify,bool withdraw) =>
        reporterOptions.Add((Rpc.Recipient,recipient,request,enabled,lookup,help,clarify,withdraw));

    private readonly List<(Connection,Guid,Guid,int,int,int,int)> queueSnapshots = [];
    private void ReceiveQueueSnapshot(Guid recipient,Guid request,int open,int unclaimed,int unclaimedHelp,int oldestSeconds) =>
        queueSnapshots.Add((Rpc.Recipient,recipient,request,open,unclaimed,unclaimedHelp,oldestSeconds));

    private readonly List<(Connection,Guid,Guid,int,int,int)> staffAlertSnapshots = [];
    private void ReceiveStaffAlertSnapshot(Guid recipient,Guid request,int queue,int answers,int reviewSeconds) =>
        staffAlertSnapshots.Add((Rpc.Recipient,recipient,request,queue,answers,reviewSeconds));
    private readonly List<(Connection,Guid,Guid,bool,bool,bool)> resolutionStatuses = [];
    private void ReceiveResolutionStatus(Guid recipient,Guid request,bool allowed,bool enrolled,bool french) =>
        resolutionStatuses.Add((Rpc.Recipient,recipient,request,allowed,enrolled,french));
    private readonly List<(Connection,Guid,Guid,bool)> resolutionPreferences = [];
    private void ReceiveResolutionPreference(Guid recipient,Guid request,bool enabled) =>
        resolutionPreferences.Add((Rpc.Recipient,recipient,request,enabled));

    private readonly List<(Connection,Guid,Guid,int,int,int,int)> resolutionCounts = [];
    private void ReceiveResolutionCounts(Guid recipient,Guid request,int handled,int duplicate,int noAction,int unspecified) =>
        resolutionCounts.Add((Rpc.Recipient,recipient,request,handled,duplicate,noAction,unspecified));

    private readonly List<(Connection,Guid,Guid,int,int,int,int)> auditCounts = [];
    private void ReceiveStaffAuditCounts(Guid recipient,Guid request,int claims,int releases,int resolutions,int withdrawn) =>
        auditCounts.Add((Rpc.Recipient,recipient,request,claims,releases,resolutions,withdrawn));

    private readonly List<(Connection,Guid,Guid,bool,bool,bool,bool)> accessSnapshots = [];
    private void ReceiveStaffAccessSnapshot(Guid recipient,Guid request,bool read,bool resolve,bool message,bool audit) =>
        accessSnapshots.Add((Rpc.Recipient,recipient,request,read,resolve,message,audit));

    private void CheckAccessSnapshot(Connection caller,(bool Read,bool Resolve,bool Message,bool Audit)? expected,bool replaceAdmission = false)
    {
        var nonce = Guid.NewGuid();
        var repeat = Guid.NewGuid();
        var before = (replies.Count,recipients.Count,reportReplies.Count,staffInbox.Count,notices.Count,LocalStore.Writes.Count);
        var timestamps = lastStaffMessage.ToArray();
        var audit = reportHistory.ToArray();
        var cases = Enumerable.Range(1,reports.Count).Select(i => reports.AtPage(i)).ToArray();
        var claims = cases.Select(row => row.Claim).ToArray();
        accessSnapshots.Clear();
        Time.NowDouble += 0.25;
        if (replaceAdmission)
        {
            var original = sessions[caller.Id];
            var successor = new Session { Owner = caller };
            var registrations = staffSnapshotAdmissions.ToArray();
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,caller),"staff access selects the requesting reviewer");
                sessions[caller.Id] = successor;
            };
            try
            {
                ShowMyStaffAccess(caller,false,nonce);
                Check(ReferenceEquals(sessions[caller.Id],successor) && staffSnapshotAdmissions.SequenceEqual(registrations),
                    "retired access read does not register the replacement admission");
            }
            finally { Rpc.OnNextRecipient = null; sessions[caller.Id] = original; }
        }
        else
        {
            ShowMyStaffAccess(caller,false,nonce);
            ShowMyStaffAccess(caller,false,repeat);
        }
        Check((expected is { } grants
                ? accessSnapshots.SequenceEqual(new[] { nonce,repeat }.Select(request =>
                    (caller,caller.Id,request,grants.Read,grants.Resolve,grants.Message,grants.Audit)))
                : accessSnapshots.Count == 0)
            && Rpc.Recipient == null && lastStaffMessage.SequenceEqual(timestamps)
            && before == (replies.Count,recipients.Count,reportReplies.Count,staffInbox.Count,notices.Count,LocalStore.Writes.Count)
            && reportHistory.SequenceEqual(audit) && reports.Count == cases.Length
            && cases.Select((row,i) => ReferenceEquals(row,reports.AtPage(i+1)) && ReferenceEquals(row.Claim,claims[i])).All(ok => ok),
            "one private effective access snapshot without case changes, messages or cooldown spending");
    }

    private void CheckAccessRead(Connection caller,string expected,bool french = false)
    {
        var roster = sessions.ToArray();
        var history = reportHistory.Count;
        var queue = Enumerable.Range(1,reports.Count).Select(i => reports.AtPage(i)).ToArray();
        var claims = queue.Select(r => r.Claim).ToArray();
        var prior = replies.Count;
        var delivery = recipients.Count;
        var reportsBefore = reportReplies.Count;
        var staffBefore = staffInbox.Count;
        Time.NowDouble += 0.25;
        ShowMyStaffAccess(caller,french);
        ShowMyStaffAccess(caller,french);
        Check(Rpc.Recipient == null && reportReplies.Count == reportsBefore && staffInbox.Count == staffBefore
            && (expected == null ? replies.Count == prior && recipients.Count == delivery
                : recipients.Skip(delivery).SequenceEqual(Enumerable.Repeat((caller,caller.Id),2))
                    && replies.Skip(prior).SequenceEqual(Enumerable.Repeat(ReplyStatus(caller) + expected,2)))
            && sessions.SequenceEqual(roster) && reportHistory.Count == history && reports.Count == queue.Length
            && queue.Select((r,i) => ReferenceEquals(r,reports.AtPage(i+1)) && ReferenceEquals(r.Claim,claims[i])).All(ok => ok),
            "one private current access reply per request without changing roster, queue, claims or action history");
    }

    private void ExerciseReports()
    {
        const string roles = """{"readers":{"Members":["76561198000000003"],"Capabilities":["drn.reports.read"]},"resolvers":{"Members":["76561198000000004"],"Capabilities":["drn.reports.resolve"]}}""";
        const string denied = "Report access denied.";
        var host = new Connection { IsHost = true };
        Connection.All.Clear();
        int welcomes = 0;
        Connection Join(long account, Guid? reused = null)
        {
            var person = new Connection { SteamId = account, Id = reused ?? Guid.NewGuid() };
            Connection.All.Add(person);
            if (!OpenProfile(person)) throw new Exception("report fixture profile");
            welcomes++;
            return person;
        }
        void Leave(Connection person)
        {
            Connection.All.Remove(person);
            CloseProfile(person);
        }
        var author = Join(76561198000000001);
        var target = Join(76561198000000002);
        var reader = Join(76561198000000003);
        var resolver = Join(76561198000000004);
        var targetId = target.SteamId.Value.ToString();
        var access = new StaffAccess(Scene);
        FileSystem.Data[ModerationRoles.Path] = roles;
        ((ISceneStartup)access).OnHostInitialize();

        var personalReads = 0;
        void Access(Connection caller,string expected,bool french = false)
        {
            CheckAccessRead(caller,expected,french);
            if (expected != null) personalReads += 2;
        }
        Access(reader,"Reports | Read: yes | Resolve: no | Claim: no | Staff messages: no");
        Access(resolver,"Reports | Read: no | Resolve: yes | Claim: no | Staff messages: no");
        string Own(Connection caller, string command = "myreports")
        {
            Time.NowDouble += 0.25;
            var before = replies.Count;
            var privateBefore = reportReplies.Count;
            var open = reports.Count;
            var ticket = sessions[caller.Id].Route.Ticket;
            RunRoleplay(caller, command, Guid.Empty);
            if (replies.Count != before + 1 || recipients.Last() != (caller, caller.Id) || Rpc.Recipient != null
                || reportReplies.Count != privateBefore || reports.Count != open || sessions[caller.Id].Route.Ticket != ticket
                || !replies.Last().StartsWith(ReplyStatus(caller), StringComparison.Ordinal))
                throw new Exception("expected one private report status without queue or route changes");
            personalReads++;
            return replies.Last()[ReplyStatus(caller).Length..];
        }

        var reason = "private-fixture-" + new string('x', 224);
        RealTime.NowDouble = 100;
        string Call(Connection caller, Action operation, Guid expectedSelection = default,Connection selectionOwner = null)
        {
            Time.NowDouble += 0.25;
            var before = reportReplies.Count;
            operation();
            if (Rpc.Recipient != null || reportReplies.Count != before + 1 ||
                reportReplies.Last().Filter != caller || reportReplies.Last().Recipient != caller.Id)
                throw new Exception("expected one filtered report reply");
            var reply = reportReplies.Last();
            if (reply.ReportId != expectedSelection || (expectedSelection != Guid.Empty && caller != (selectionOwner ?? reader)))
                throw new Exception("Only the expected authorized recipient may receive the exact report selection");
            return reply.Text;
        }
        string File(string text, string account = null) =>
            Call(author, () => SubmitReport(author, account ?? targetId, text));
        string Read(Connection who, int page = 1) => Call(who, () => ReadReportPage(who, page));
        string ReadGranted(int page = 1) => Call(reader, () => ReadReportPage(reader,page), reports.AtPage(page).Id);
        string Summary(Connection who,bool french = false) => Call(who, () => ReadReportSummary(who,french));
        string Lookup(Connection who,string code,Guid selected = default) =>
            Call(who, () => ReadExactReport(who,code), selected);
        string Resolve(Connection who, string code) => Call(who, () => CloseReport(who, code));
        void Reload(string json)
        {
            FileSystem.Data[ModerationRoles.Path] = json;
            StaffAccess.ReloadCommand(host);
        }
        Check(Read(author) == denied && Resolve(target, "") == denied, "empty queue does not reveal count");
        Check(Summary(reader) == "Open reports: 0" && Summary(reader,true) == "Signalements ouverts : 0"
            && reports.OldestAgeSeconds(RealTime.NowDouble) == null, "empty private summary omits age");
        Check(Own(author) == "My open reports: 0/3", "personal report view starts empty");
        void OwnRoom(Connection who,bool enabled,int slots,int wait)
        {
            Time.NowDouble += 0.25;
            var token = Guid.NewGuid();
            var before = (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count);
            ownRooms.Clear();
            var secondToken = Guid.NewGuid();
            ShowMyReportCapacity(who,true,token);
            ShowMyReportCapacity(who,false,secondToken);
            Check(ownRooms.SequenceEqual([(who,who.Id,token,enabled,slots,wait),(who,who.Id,secondToken,enabled,slots,wait)]) && Rpc.Recipient == null
                && before == (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count),
                "each capacity request receives its own private snapshot without text, reservation or history change");
        }
        void Options(Connection who,(bool Enabled,bool Lookup,bool Help,bool Clarify,bool Withdraw)? expected,bool exhaustBudget = false)
        {
            var before = (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count,LocalStore.Writes.Count);
            var requests = Enumerable.Range(0,exhaustBudget ? ReadBurst : 2).Select(_ => Guid.NewGuid()).ToArray();
            var feedback = reportReplies.Count;
            reporterOptions.Clear();
            Time.NowDouble += exhaustBudget ? 1 : 0.25;
            SendReporterOptions(who,Guid.Empty);
            foreach (var request in requests) SendReporterOptions(who,request);
            if (exhaustBudget)
            {
                SendReporterOptions(who,Guid.NewGuid());
                SendReporterOptions(who,Guid.NewGuid());
                Check(reportReplies.Skip(feedback).SequenceEqual([(who,who.Id,ReportBusyReply,Guid.Empty)]),
                    "reporter options overflow sends one private busy reply");
                Time.NowDouble += 1;
            }
            Check((expected is { } flags ? reporterOptions.SequenceEqual(requests.Select(request =>
                (who,who.Id,request,flags.Enabled,flags.Lookup,flags.Help,flags.Clarify,flags.Withdraw))) : reporterOptions.Count == 0)
                && Rpc.Recipient == null && before == (reports.Count,reportHistory.Count,
                    reportReplies.Count - (exhaustBudget ? 1 : 0),replies.Count,LocalStore.Writes.Count),
                "each admitted reporter options request gets its own private policy snapshot without case or receipt changes");
        }
        Options(author,(true,true,true,true,true),exhaustBudget:true);
        Options(new Connection { Id = author.Id, SteamId = author.SteamId },null);
        OwnRoom(author,true,3,0);
        foreach (var invalid in new[] { " ", "a\nb", "<b>", "\uD800", "a\u202Eb", reason + "x" })
            Check(File(invalid).StartsWith("Check the other") && reports.Count == 0, "invalid report reason rejected");
        Check(File(reason, author.SteamId.Value.ToString()).StartsWith("Check the other"), "cannot report self");
        Connection.All.Remove(target);
        Check(File(reason).StartsWith("Check the other"), "departed target refused");
        Connection.All.Add(target);
        string FileFr(string text) => Call(author,() => SubmitReport(author,targetId,text,true));
        Check(FileFr(" ") == "Vérifiez le SteamID64 de l’autre joueur connecté et saisissez de 1 à 240 caractères en texte brut."
            && reports.Count == 0,"French validation has no receipt");
        var draftNonce = Guid.NewGuid();
        var priorFeedback = reportReplies.Count;
        SendReportDraft(new Connection { Id = author.Id, SteamId = author.SteamId },targetId,reason,false,draftNonce);
        SendReportDraft(author,targetId,reason,false,Guid.Empty);
        Check(reportDraftResults.Count == 0 && reportReplies.Count == priorFeedback && reports.Count == 0,
            "retired report author and empty draft token get no feedback or case");
        var receipt = Call(author,() => SendReportDraft(author,targetId,reason,false,draftNonce));
        Check(reportDraftResults.Single() == (author,author.Id,draftNonce,true),"only the current author receives one matching acceptance");
        var id = reports.AtPage(1).Id.ToString("N");
        Check(reason.Length == 240 && receipt == $"Report received. ID {id}" && reports.Count == 1, "private receipt without reason");
        var count = reportReplies.Count;
        SubmitReport(author, targetId, reason);
        Check(reportReplies.Count == count + 1 && reportReplies.Last() == (author,author.Id,ReportBusyReply,Guid.Empty)
            && reports.Count == 1, "immediate request throttled with one private busy reply");
        var refusedDraft = Guid.NewGuid();
        SendReportDraft(author,targetId,reason,true,refusedDraft);
        Check(reportDraftResults.Count == 2 && reportDraftResults.Last() == (author,author.Id,refusedDraft,false)
            && Rpc.Recipient == null && reportReplies.Count == count + 1 && reports.Count == 1 && reports.AtPage(1).Id.ToString("N") == id,
            "throttled draft is privately refused without a second receipt or case");
        RealTime.NowDouble = 105.25;
        Check(Own(author) == "My open reports: 1/3 Wait remaining: 25s."
            && Own(target) == "My open reports: 0/3", "personal report wait rounds up for only the reporter");
        OwnRoom(author,true,2,25);
        var roomAdmission = sessions[author.Id];
        var roomOutput = (reportReplies.Count,replies.Count,ownRooms.Count,ownReceiptState);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,author),"plain report capacity selects the author");
            sessions[author.Id] = new Session { Owner = author };
        };
        try
        {
            ShowMyReportCapacity(author,true);
            Check(!ReferenceEquals(sessions[author.Id],roomAdmission) && Rpc.Recipient == null
                && roomOutput == (reportReplies.Count,replies.Count,ownRooms.Count,ownReceiptState),
                "replacement admission receives neither stale personal slots nor a typed substitute");
        }
        finally { Rpc.OnNextRecipient = null; sessions[author.Id] = roomAdmission; }
        Check(Call(author,() => ShowMyReportCapacity(author,false)) ==
                "Personal report slots remaining: 2 | Submission cooldown: 25s | No place reserved."
            && reports.Count == 1 && reports.AtPage(1).Id.ToString("N") == id && ownRooms.Count == roomOutput.Item3,
            "fresh plain capacity preserves the open receipt and remaining wait without a reservation");
        count += 2; // One busy reply and the fresh capacity reply.
        OwnRoom(target,true,3,0);
        FileSystem.Data[ReportConfig.Path] = """{"Enabled":false}""";
        ReloadReportPolicy(host);
        Options(author,(false,true,false,false,false));
        FileSystem.Data[ReportConfig.Path] = """{"ShowMyReports":false}""";
        ReloadReportPolicy(host);
        Options(author,(true,false,false,false,false));
        FileSystem.Data[ReportConfig.Path] = """{"AllowHelpUpdates":false,"AllowWithdrawal":false}""";
        ReloadReportPolicy(host);
        Options(author,(true,true,false,true,false));
        FileSystem.Data[ReportConfig.Path] = "{";
        ReloadReportPolicy(host);
        Options(author,(true,true,false,true,false));
        OwnRoom(author,true,2,25);
        FileSystem.Data[ReportConfig.Path] = """{"ShowReportWait":false,"CooldownSeconds":1}""";
        ReloadReportPolicy(host);
        OwnRoom(author,true,2,-1);
        Check(Own(author) == "My open reports: 1/3", "personal report wait can be hidden without hiding count");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        const string settings = "darkrp/settings.json";
        var saved = FileSystem.Data[settings];
        FileSystem.Data[settings] = """{"Modules":{"Moderation":false}}""";
        RpConfig.ReloadCommand(host);
        Time.NowDouble++;
        Access(reader,null);
        CheckAccessSnapshot(reader,null);
        Check(Own(author, "myreports fr") == "Signalements indisponibles.", "moderation pause hides private report status");
        SubmitReport(target, author.SteamId.Value.ToString(), "second report");
        ReadReportPage(reader, 1);
        CloseReport(resolver, id);
        Check(reportReplies.Count == count && reports.Count == 1 && reports.AtPage(1).Id.ToString("N") == id,
            "moderation pause blocks independent submission, read and resolution without losing the record");
        FileSystem.Data[settings] = saved;
        RpConfig.ReloadCommand(host);
        var firstRecord = $"Open report 1 of 1\nID {id}\nFrom {author.SteamId}  •  About {targetId}\nReason: {reason}";
        Check(ReadGranted() == firstRecord,
            "reader receives exact private record");
        Check(Summary(resolver) == denied && Summary(author,true) == "Accès aux signalements refusé."
            && Lookup(resolver,id) == denied && Lookup(target,id[..8]) == denied,
            "resolution alone and malformed lookup cannot disclose queue details");
        Check(reports.AtPage(1).SubmittedAt == 100 && Summary(reader) == "Open reports: 1 | Oldest: 5s"
            && Summary(reader,true) == "Signalements ouverts : 1 | Le plus ancien date de 5 s.",
            "private summary floors elapsed time without personal details or selection");
        var beforeLookup = reportReplies.Count;
        ReadExactReport(reader,id);
        Check(reportReplies.Count == beforeLookup + 1 && reportReplies.Last() == (reader,reader.Id,firstRecord,reports.AtPage(1).Id)
            && Lookup(reader,id[..8]) == "No matching open report.",
            "a second lookup within the read budget selects only the exact report");
        Check(Read(reader, 0) == "No open report on that page." && Read(reader, 2) == "No open report on that page.", "page bounds");
        Check(Read(resolver) == denied && Resolve(reader, id) == denied && Read(target) == denied, "separate read and resolve");
        const string dual = """{"admins":{"Members":["76561198000000003","76561198000000004"],"Capabilities":["drn.reports.read","drn.reports.resolve"]}}""";
        string Claim(Connection who,bool release = false) => Call(who,() => ChangeReportClaim(who,id,release));
        string History(Connection who,int page = 1,bool french = false) =>
            Call(who,() => ReadReportHistoryPage(who,page,french));
        string LatestReceipt(Connection who,bool french = false) =>
            Call(who,() => ShowLatestOwnReport(who,french));
        string Receipts(Connection who,int page = 1,bool french = false) =>
            Call(who,() => ShowOwnOpenReports(who,page,french));
        string Closed(Connection who,int page = 1,bool french = false) =>
            Call(who,() => ShowOwnClosedReports(who,page,french));
        const string noClosed = "No retained receipts for your resolved reports.";
        string Progress(Connection who,string code,bool french = false) =>
            Call(who,() => ShowOwnReportProgress(who,code,french));
        const string unavailable = "Report status unavailable.";
        const string openStatus = "Your report is open.";
        var currentReport = reports.AtPage(1);
        Check(Progress(author,id) == openStatus && Progress(author,id,true) == "Votre signalement est ouvert."
            && ownReceiptState == (author,author.Id,currentReport.Id,true),
            "own receipt returns only private open status");
        var progressReplies = reportReplies.Count;
        ShowOwnReportProgress(author,id,false);
        Check(reportReplies.Count == progressReplies + 1 && reportReplies.Last() == (author,author.Id,openStatus,Guid.Empty),
            "a repeated progress lookup remains private within the read budget");
        var progressClock = Time.NowDouble;
        var progressBudget = readBudgets.ToArray();
        var progressBusy = reportBusyReplied.ToArray();
        try { CheckPrivateProgress(author,target,currentReport.Id); }
        finally
        {
            Time.NowDouble = progressClock;
            readBudgets.Clear();
            foreach (var entry in progressBudget) readBudgets.Add(entry.Key,entry.Value);
            reportBusyReplied.Clear();
            foreach (var entry in progressBusy) reportBusyReplied.Add(entry.Key,entry.Value);
        }
        void StaffChoices(string first,bool mine = false,bool? answered = null,SessionReport row = null)
        {
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var before = (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count);
            row ??= currentReport;
            var claim = row.Claim;
            staffChoices.Clear();
            if (mine) SendMyClaimChoices(reader,1,false,false,request,answered);
            else SendUnclaimedChoices(reader,1,false,false,request);
            Check(staffChoices.Single() == (mine,reader,reader.Id,request,first,"","") && Rpc.Recipient == null
                && ReferenceEquals(claim,row.Claim)
                && before == (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count),
                "private staff picker respects assignment without claiming or renewing");
        }
        StaffChoices(id);
        var unclaimed = ReadGranted();
        Check(Claim(reader) == denied && Claim(resolver) == denied, "claim requires both grants");
        Check(History(reader) == denied && History(resolver) == denied && reportHistory.Count == 0,
            "single grants cannot read history or create actions");
        var beforeReload = (reportReplies.Count,replies.Count,staffChoices.Count,ownChoices.Count,reportHistory.Count);
        staffInvalidations.Clear();
        Reload("{");
        Check(staffInvalidations.Count == 0 && access.Has(reader,"drn.reports.read"),
            "rejected staff reload keeps the applied reader and sends no invalidation");
        Reload(dual);
        Check(staffInvalidations.Single() == (reader,reader.Id) && Rpc.Recipient == null
            && beforeReload == (reportReplies.Count,replies.Count,staffChoices.Count,ownChoices.Count,reportHistory.Count),
            "successful reload invalidates only prior readers without report details or newly granted recipients");
        string ReviewedClaim(Connection reviewer,bool release,bool? accepted)
        {
            var request = Guid.NewGuid();
            var offset = claimChangeResults.Count;
            var text = Call(reviewer,() => ConfirmReportClaimChange(reviewer,id,release,false,request));
            Check(accepted.HasValue ? claimChangeResults.Skip(offset).Single() == (reviewer,reviewer.Id,request,accepted.Value)
                : claimChangeResults.Count == offset,"only current authorized staff receive their exact claim result");
            return text;
        }
        Check(ReviewedClaim(reader,false,true) == "Report claimed." && ReviewedClaim(reader,false,false) == "Already claimed by you."
            && ReviewedClaim(resolver,false,false) == "Report already claimed." && ReviewedClaim(resolver,true,false) == "Report already claimed."
            && ReadGranted() == unclaimed.Replace("1 of 1\n","1 of 1 | Claimed by you\n"),
            "one claimant, idempotent repeat and no competing release");
        StaffChoices("");
        StaffChoices(id,mine:true);
        Access(reader,"Signalements | Lecture : oui | Résolution : oui | Prise en charge : oui | Messages au personnel : non",true);
        CheckAccessSnapshot(reader,null,replaceAdmission:true);
        CheckAccessSnapshot(reader,(true,true,false,false));
        Check(Progress(author,id) == "Your report is being reviewed."
            && Progress(author,id,true) == "Votre signalement est en cours d’examen."
            && ownReceiptState == (author,author.Id,currentReport.Id,false)
            && Progress(target,id) == unavailable && ownReceiptState == (target,target.Id,Guid.Empty,false)
            && Progress(reader,id) == unavailable
            && Progress(author,Guid.NewGuid().ToString("N")) == unavailable && Progress(author,id[..8]) == unavailable
            && lastReportReplyWasProgress && ownReceiptState.OwnId == Guid.Empty
            && reportHistory.Count == 1 && reports.AtPage(1) == currentReport,
            "only reporter sees review status, foreign, missing and malformed lookups are indistinguishable");
        Check(ReviewedClaim(reader,true,true) == "Report claim released." && Progress(author,id) == openStatus
            && ReviewedClaim(reader,true,false) == "Report not claimed."
            && Claim(resolver) == "Report claimed."
            && Lookup(reader,id,currentReport.Id) == unclaimed.Replace("1 of 1\n","1 of 1 | Already claimed\n"),
            "private claim status omits staff identity and explicit release allows takeover");
        Check(History(reader) == $"Report history 1/1\nClaimed | {id} | 0s ago\nReleased | {id} | 0s ago\nClaimed | {id} | 0s ago"
            && reportHistory.Count == 3 && History(target) == denied,
            "history excludes duplicate, competing and unauthorized attempts, identities and reason");
        staffInvalidations.Clear();
        Reload(roles);
        Check(staffInvalidations.Count == 2 && staffInvalidations.Contains((reader,reader.Id))
            && staffInvalidations.Contains((resolver,resolver.Id)) && Rpc.Recipient == null,
            "both retained and revoked readers receive one private invalidation");
        Check(ReviewedClaim(resolver,true,null) == denied && currentReport.Claim == null && Progress(author,id) == openStatus && ReadGranted() == unclaimed,
            "loss of read authority clears claim before next read");
        CheckAccessSnapshot(reader,(true,false,false,false));
        CheckAccessSnapshot(resolver,(false,true,false,false));
        Reload(dual);
        const string detail = "Quai 2 • #drn.report.close {0}";
        const string refused = "Could not add clarification.";
        string Clarify(Connection who,string code,string text,bool french = false) =>
            Call(who,() => SubmitReportClarification(who,code,text,french));
        Check(Clarify(target,id,detail) == refused && Clarify(author,id[..8],detail) == refused
            && Clarify(author,id,"<b>") == refused && currentReport.Clarification == null,
            "foreign account, incomplete receipt and invalid text cannot take the single clarification");
        Check(Clarify(author,id,detail,true) == "Précision ajoutée à votre signalement."
            && Clarify(author,id,"replacement") == refused && Clarify(target,id,"other") == refused
            && currentReport.Clarification == detail && currentReport.Reason == reason
            && reports.Count == 1 && reportHistory.Count == 3,"one clarification preserves original reason and history");
        Check(Lookup(reader,id,currentReport.Id) == unclaimed + "\nClarification: " + detail
            && Call(reader,() => ReadExactReport(reader,id,true),currentReport.Id).EndsWith("\nPrécision : " + detail)
            && ReadGranted() == unclaimed && Lookup(target,id) == denied && Progress(author,id) == openStatus
            && !History(reader).Contains(detail),"only exact authorized review reveals the literal clarification");
        void RetireReviewer(string expectedText)
        {
            var originalReviewer = sessions[reader.Id];
            var successor = new Session { Owner = reader };
            afterReportReply = () => Rpc.OnNextRecipient = recipient =>
            {
                Check(ReferenceEquals(recipient,reader),"claim outcome enters the original reviewer filter");
                sessions[reader.Id] = successor;
            };
            try
            {
                Check(ReviewedClaim(reader,false,null) == expectedText && ReferenceEquals(sessions[reader.Id],successor)
                    && ReferenceEquals(currentReport.Claim?.Admission,originalReviewer),
                    "replaced admission receives neither a successful nor refused claim outcome");
            }
            finally
            {
                sessions[reader.Id] = originalReviewer;
                Rpc.OnNextRecipient = null;
                afterReportReply = null;
            }
        }
        RetireReviewer("Report claimed.");
        RetireReviewer("Already claimed by you.");
        Check(reportHistory.Count == 4,"stale reviewer results do not repeat the committed claim");
        Reload(roles);
        Reload(dual);
        Check(currentReport.Claim == null && Claim(reader,true) == "Report not claimed.",
            "revoke then restore resolve permission before the next read cannot revive the claim");
        Check(Claim(reader) == "Report claimed.", "claim before same-ID readmission");
        var admission = sessions[reader.Id];
        Reload(dual);
        Reload("{");
        Check(ReferenceEquals(currentReport.Claim?.Admission,admission),
            "unchanged grants and rejected role edits preserve the original claimant");
        var former = reader;
        Leave(reader);
        Check(currentReport.Claim == null && !sessions.ContainsKey(former.Id) && Progress(author,id) == openStatus,
            "CloseProfile releases the departing staff claim before another read");
        reader = Join(former.SteamId.Value,former.Id);
        Access(former,null,true);
        CheckAccessSnapshot(former,null);
        Access(reader,"Reports | Read: yes | Resolve: yes | Claim: yes | Staff messages: no");
        Check(Claim(reader,true) == "Report not claimed." && ReadGranted() == unclaimed,
            "replacement admission cannot inherit claim even with identical account and GUID");
        Check(Claim(reader) == "Report claimed.", "new admission can claim explicitly");
        CloseProfile(former);
        Check(ReferenceEquals(currentReport.Claim?.Admission,sessions[reader.Id]) && ProfileReady(reader),
            "stale close cannot clear a replacement admission or its claim");
        Reload("{}");
        Access(reader,"Reports | Read: no | Resolve: no | Claim: no | Staff messages: no");
        staffChoices.Clear();
        var priorClaim = currentReport.Claim;
        var priorHistory = reportHistory.Count;
        Check(Call(reader,() => SendUnclaimedChoices(reader,1,false,false,Guid.NewGuid())) == denied
            && Call(reader,() => SendMyClaimChoices(reader,1,false,false,Guid.NewGuid())) == denied
            && staffChoices.Count == 0 && ReferenceEquals(priorClaim,currentReport.Claim)
            && reportHistory.Count == priorHistory,"revoked staff picker has no IDs or claim side effects");
        Check(Read(reader) == denied && Resolve(resolver, id) == denied && reports.Count == 1, "both grants revoked on next request");
        Leave(reader);
        reader = Join(reader.SteamId.Value);
        Check(Read(reader) == denied, "reconnect cannot restore revoked reader");
        Reload(roles);
        Reload("{");
        Check(ReadGranted().EndsWith(reason), "failed reload retains previous reader");
        Reload(roles.Replace("""["drn.reports.read"]""", """["drn.reports.read","drn.reports.resolve"]"""));
        Check(Claim(reader) == "Report claimed." && currentReport.Claim != null,
            "open report remains claimed before independent resolution");
        Check(Resolve(resolver, "bad") == "No matching open report."
            && Call(resolver,() => ReviewedResolution(id,"generic",true)) == "Report resolved.",
            "the exact generic resolution still returns success with resolve-only authority");
        Check(currentReport.Claim == null && reports.Count == 0, "resolve-only staff closes another claimant's report");
        Check(Clarify(author,id,detail) == refused && Lookup(reader,id) == "No matching open report.",
            "resolved report cannot be amended or redisplayed");
        Check(Progress(author,id) == $"Your report has been resolved. ID {id}"
            && Progress(author,id,true) == $"Votre signalement a été résolu. ID {id}"
            && Progress(reader,id) == unavailable && Progress(target,id,true) == "Statut du signalement indisponible."
            && Progress(author,id[..8]) == unavailable && Progress(author,Guid.Empty.ToString("N")) == unavailable,
            "only the exact retained author receipt reveals a generic closure without alerts");
        var frenchClaim = $"Prise en charge | {id} | il y a 0 s";
        string Filtered(int page,string filter,bool french = false) =>
            Call(reader,() => ReadFilteredReportHistoryPage(reader,page,filter,french));
        var beforeHistoryFilter = reportHistory.ToArray();
        Check(Filtered(1,"claimed",true) == "Historique des signalements 1/2 — Prise en charge\n" + string.Join("\n",Enumerable.Repeat(frenchClaim,4))
            && Filtered(2,"claimed") == $"Report history 2/2 — Claimed\nClaimed | {id} | 0s ago\nClaimed | {id} | 0s ago"
            && Filtered(1,"released") == $"Report history 1/1 — Released\nReleased | {id} | 0s ago"
            && Filtered(1,"resolved",true) == $"Historique des signalements 1/1 — Résolution\nRésolution | {id} | il y a 0 s"
            && Filtered(1,"withdrawn") == "No report actions on this page. — Withdrawn by author",
            "equal-time history filters before four-row paging without case details");
        Check(Filtered(0,"claimed") == "Invalid history filter or page." && Filtered(17,"released",true) == "Filtre ou page invalide."
            && Filtered(1,null) == "Invalid history filter or page." && Filtered(1,"Claimed") == "Invalid history filter or page."
            && reportHistory.SequenceEqual(beforeHistoryFilter),"invalid history scope or page cannot fall back to unfiltered history");
        Check(reportHistory.Count == 8
            && History(reader,1,true) == $"Historique des signalements 1/2\nRésolution | {id} | il y a 0 s\n{frenchClaim}\n{frenchClaim}\n{frenchClaim}"
            && History(reader,2,true) == $"Historique des signalements 2/2\n{frenchClaim}\n{frenchClaim}\nPrise en charge annulée | {id} | il y a 0 s\n{frenchClaim}"
            && History(reader,3) == "No report actions on this page." && reportHistory.Count == 8,
            "successful explicit actions only, newest first, no implicit releases or leaked report data");
        Reload(roles);
        Check(Filtered(1,"claimed") == denied && reportHistory.SequenceEqual(beforeHistoryFilter),
            "history filters require current resolve permission even after a successful read");
        Check(Closed(author) == $"My resolved reports 1/1\n{id}" && Closed(reader) == noClosed,
            "only the author can read the retained receipt, even when another caller is staff");
        var old = author;
        Leave(old);
        author = Join(old.SteamId.Value);
        Check(Closed(author,1,true) == $"Mes signalements résolus 1/1\n{id}",
            "returning account retains its own resolved receipt");

        count = reportReplies.Count;
        Time.NowDouble++;
        var priorReplies = replies.Count;
        RunRoleplay(old, "myreports", Guid.Empty);
        Check(replies.Count == priorReplies, "departed reporter cannot request a private count");
        ownRooms.Clear();
        ShowMyReportCapacity(old,true,Guid.NewGuid());
        Check(ownRooms.Count == 0,"departed reporter cannot query the returning account's capacity");
        ShowLatestOwnReport(old,true);
        ShowOwnOpenReports(old,1,false);
        ShowOwnReportProgress(old,id,false);
        SubmitReport(old, targetId, reason);
        Check(reportReplies.Count == count && reports.Count == 0, "stale reporter ignored");
        RealTime.NowDouble = 129;
        OwnRoom(author,true,3,1);
        Check(Own(author, "myreports fr") == "Mes signalements ouverts : 0/3 Délai restant : 1 s.",
            "personal report wait survives resolution, policy changes and reconnect");
        Check(File(reason) == "Wait 30 seconds between reports." && FileFr(reason) == "Attendez 30 secondes entre deux signalements.",
            "resolution and reconnect retain cooldown in both languages");
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,author),"capacity deadline sampled in the author's filter");
            RealTime.NowDouble = 130;
        };
        try
        {
            OwnRoom(author,true,3,0);
            Check(Rpc.OnNextRecipient == null && RealTime.NowDouble == 130,"capacity reports zero at the delivery deadline");
        }
        finally { Rpc.OnNextRecipient = null; }
        for (var i = 1; i <= 3; i++)
        {
            RealTime.NowDouble = 100 + 30 * i;
            if (i == 1) Check(Own(author) == "My open reports: 0/3", "personal report wait expires at exact deadline");
            Check(File(reason).StartsWith("Report received.") && reports.Count == i, "exact cooldown boundary");
        }
        RealTime.NowDouble += 30;
        Check(File(reason) == "Report limit reached. Try again later."
            && FileFr(reason) == "Limite de signalements atteinte. Réessayez plus tard.", "per-account open report limit");
        FileSystem.Data[ReportConfig.Path] = """{"PerReporter":7}""";
        ReloadReportPolicy(host);
        Check(Own(author) == "My open reports: 3/7" && Own(author, "myreports fr") == "Mes signalements ouverts : 3/7"
            && Own(target) == "My open reports: 0/7" && Own(reader) == "My open reports: 0/7",
            "personal report status uses configured limit and excludes other reporters even for staff");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        Check(Resolve(resolver, id) == "No matching open report." && reports.Count == 3, "old ID cannot resolve replacement");
        FileSystem.Data["darkrp/settings.json"] = """{"Modules":{"Characters":false}}""";
        RpConfig.ReloadCommand(host);
        count = reportReplies.Count;
        Time.NowDouble++;
        ReadReportPage(reader, 1);
        CloseReport(resolver, reports.AtPage(1).Id.ToString("N"));
        Check(reportReplies.Count == count && reports.Count == 3, "disabled characters blocks staff actions");
        FileSystem.Data["darkrp/settings.json"] = "{}";
        RpConfig.ReloadCommand(host);
        var acceptedClock = RealTime.NowDouble;
        RealTime.NowDouble = 219; // After the oldest submission, before the last admission attempt.
        Check(Summary(reader) == "Open reports: 3 | Age unavailable."
            && Summary(reader,true) == "Signalements ouverts : 3 | Ancienneté indisponible."
            && reports.OldestAgeSeconds(double.NaN) == null && reports.OldestAgeSeconds(double.PositiveInfinity) == null,
            "reversed and nonfinite clocks cannot publish a misleading report age");
        RealTime.NowDouble = acceptedClock;
        var removed = reports.AtPage(1).Id.ToString("N");
        var shifted = reports.AtPage(2).Id;
        var lastReceipt = reports.AtPage(3).Id;
        Check(LatestReceipt(author) == $"Your latest open report | ID {lastReceipt:N} | Open"
            && LatestReceipt(reader) == "You have no open reports.",
            "only the author's newest open receipt is visible even to staff using the personal route");
        Check(Receipts(author) == $"{removed} | Open\n{shifted:N} | Open\n{lastReceipt:N} | Open"
            && Receipts(author,2) == "No open reports on this page."
            && Receipts(reader) == "No open reports on this page."
            && Receipts(author,0,true) == "Signalements indisponibles.",
            "three ordered receipt IDs are private even from staff and have no selection");
        void RetainedChoices(Connection who,int page,bool withdrawn,params string[] expected)
        {
            var before = (reportReplies.Count,replies.Count,reports.Count,ownReceiptState);
            var history = reportHistory.ToArray();
            ownChoices.Clear();
            Time.NowDouble += 0.25;
            var token = Guid.NewGuid();
            Guid[] requests = [token,Guid.NewGuid()];
            foreach (var key in requests) ShowOwnRetainedReports(who,page,true,withdrawn,key);
            string Slot(int index) => expected.ElementAtOrDefault(index) ?? "";
            Check((expected == null ? ownChoices.Count == 0 : ownChoices.SequenceEqual(requests.Select(key => (who,who.Id,key,Slot(0),Slot(1),Slot(2)))))
                && Rpc.Recipient == null && before == (reportReplies.Count,replies.Count,reports.Count,ownReceiptState)
                && reportHistory.SequenceEqual(history),"private retained IDs only, no staff selection or history mutation");
        }
        void OwnChoices(Connection who,int? page,params string[] expected) => ReceiptChoices(who,page,false,expected);
        void ReceiptChoices(Connection who,int? page,bool helpOnly,params string[] expected)
        {
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var before = (reports.Count,reportReplies.Count,replies.Count,reportHistory.Count,ownReceiptState);
            ownChoices.Clear();
            if (helpOnly) ShowOwnReportReceipts(who,page,true,Guid.Empty,helpOnly:true);
            Guid[] requests = [request,Guid.NewGuid()];
            foreach (var key in requests) ShowOwnReportReceipts(who,page,true,key,helpOnly);
            string Slot(int index) => expected.ElementAtOrDefault(index) ?? "";
            Check((expected == null ? ownChoices.Count == 0 : ownChoices.SequenceEqual(requests.Select(key => (who,who.Id,key,Slot(0),Slot(1),Slot(2)))))
                && before == (reports.Count,reportReplies.Count,replies.Count,reportHistory.Count,ownReceiptState)
                && Rpc.Recipient == null,"only the author's open receipt IDs with no text, claims, staff selection or duplicate");
        }
        OwnChoices(author,1,removed,shifted.ToString("N"),lastReceipt.ToString("N"));
        OwnChoices(author,2);
        OwnChoices(author,null,lastReceipt.ToString("N"));
        OwnChoices(reader,1);
        var secondPage = ReadGranted(2);
        Check(secondPage.EndsWith(reason) && secondPage == Lookup(reader,shifted.ToString("N"),shifted)
            && Summary(reader) == "Open reports: 3 | Oldest: 90s", "exact lookup matches second page before resolution");
        FileSystem.Data[ReportConfig.Path] = """{"Enabled":false}""";
        ReloadReportPolicy(author);
        Check(File(reason) == "Report limit reached. Try again later.", "player cannot disable reports");
        ReloadReportPolicy(host);
        OwnRoom(author,false,0,-1);
        Check(FileFr(reason) == "Les nouveaux signalements sont désactivés."
            && File(reason) == "New reports are disabled." && ReadGranted().EndsWith(reason)
            && Resolve(resolver, reports.AtPage(1).Id.ToString("N")) == "Report resolved.",
            "disabled submission preserves authorized review and resolution");
        Check(Lookup(reader,removed) == "No matching open report."
            && Lookup(reader,shifted.ToString("N"),shifted) == secondPage.Replace("Open report 2 of 3","Open report 1 of 2")
            && reports.Count == 2 && Summary(reader) == "Open reports: 2 | Oldest: 60s",
            "removed ID stays absent and surviving selection follows its shifted page");
        OwnChoices(author,1,shifted.ToString("N"),lastReceipt.ToString("N"));
        Check(Receipts(author,1,true) == $"{shifted:N} | Ouvert\n{lastReceipt:N} | Ouvert",
            "resolved receipt disappears while submission is paused");
        Check(Own(author) == "My open reports: 2/3", "personal report count falls after resolution while submission paused");
        FileSystem.Data[ReportConfig.Path] = """{"CooldownSeconds":1,"ShowMyReports":false}""";
        ReloadReportPolicy(host);
        ownRooms.Clear();
        Time.NowDouble += 0.25;
        ShowMyReportCapacity(author,false,Guid.NewGuid());
        Check(ownRooms.Count == 0,"personal status opt-out hides typed submission capacity");
        ownChoices.Clear();
        Check(Call(author,() => ShowOwnReportReceipts(author,1,true,Guid.NewGuid())) == "Signalements indisponibles."
            && ownChoices.Count == 0,"personal opt-out refuses typed choices without returning IDs");
        Check(Call(author,() => ShowOwnRetainedReports(author,1,false,false,Guid.NewGuid())) == "Reports unavailable."
            && ownChoices.Count == 0,"personal policy loss withholds typed resolved IDs");
        Check(Progress(author,id) == unavailable && Closed(author) == "Reports unavailable." && Closed(author,1,true) == "Signalements indisponibles.",
            "personal report opt-out hides retained receipts");
        Check(Receipts(author) == "Reports unavailable." && LatestReceipt(author,true) == "Signalements indisponibles.",
            "personal report opt-out hides receipt IDs");
        Check(Own(author) == "Reports unavailable." && Progress(author,shifted.ToString("N")) == unavailable
            && ReadGranted().EndsWith(reason),
            "personal report opt-out preserves staff access");
        var frenchReceipt = FileFr(reason);
        Check(reports.Count == 3 && frenchReceipt == $"Signalement reçu. ID {reports.AtPage(3).Id:N}"
            && FileFr(reason) == "Attendez 1 seconde entre deux signalements."
            && File(reason) == "Wait 1 second between reports." && reports.Count == 3,
            "French admission returns one exact private receipt and shares cooldown with English");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        Check(File(reason) == "Wait 1 second between reports.", "existing cooldown retains original interval");
        RealTime.NowDouble++;
        Check(File(reason) == "Report limit reached. Try again later.", "original deadline survives cooldown reload");
        string HandBack(Connection who,bool french = false) => Call(who,() => ReleaseOwnReportClaims(who,french));
        Reload(dual);
        var assignedFirst = reports.AtPage(1);
        var assignedSecond = reports.AtPage(2);
        var retained = reports.AtPage(3);
        Check(ClaimOpen(reader,assignedFirst.Id) == "Report claimed."
            && ClaimOpen(reader,assignedSecond.Id) == "Report claimed."
            && ClaimOpen(resolver,retained.Id) == "Report claimed."
            && Call(reader,() => AcknowledgeClaimedReport(reader,assignedFirst.Id.ToString("N"),false)) == "Report acknowledged.",
            "two staff share the open queue before one releases all");
        void PendingAcknowledgments(int page,params Guid[] expectedIds)
        {
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var offset = pendingAcknowledgments.Count;
            var before = (reportHistory.Count,reportReplies.Count,replies.Count,staffChoices.Count);
            var claims = Enumerable.Range(1,reports.Count).Select(i => reports.AtPage(i).Claim).ToArray();
            SendUnacknowledgedClaims(reader,page,request);
            string Slot(int index) => index < expectedIds.Length ? expectedIds[index].ToString("N") : "";
            Check(pendingAcknowledgments.Skip(offset).Single() == (reader,reader.Id,request,Slot(0),Slot(1),Slot(2))
                && Rpc.Recipient == null && before == (reportHistory.Count,reportReplies.Count,replies.Count,staffChoices.Count)
                && claims.Select((claim,i) => ReferenceEquals(claim,reports.AtPage(i+1).Claim)).All(same => same),
                "unacknowledged page preserves claim identity and excludes other staff and acknowledged cases");
        }
        PendingAcknowledgments(1,assignedSecond.Id);
        var retainedClaim = retained.Claim;
        var beforeRelease = reportHistory.Count;
        var beforeHandBack = reportReplies.Count;
        Time.NowDouble += 0.25;
        ReleaseOwnReportClaims(former,false);
        Check(reportReplies.Count == beforeHandBack && assignedFirst.Claim.Acknowledged && assignedSecond.Claim != null,
            "former connection cannot release a new admission's claims");
        Check(HandBack(reader,true) == "Prises en charge annulées : 2"
            && assignedFirst.Claim == null && assignedSecond.Claim == null && retainedClaim != null
            && ReferenceEquals(retained.Claim,retainedClaim) && reports.Count == 3
            && reportHistory.Skip(beforeRelease).Select(entry => (entry.Action,entry.ReportId)).SequenceEqual(
                [(ReportChange.Released,assignedFirst.Id),(ReportChange.Released,assignedSecond.Id)]),
            "bulk release drops only caller claims and records each exactly once");
        Check(HandBack(reader) == "Claims released: 0" && reportHistory.Count == beforeRelease + 2
            && Receipts(author) == $"{assignedFirst.Id:N} | Open\n{assignedSecond.Id:N} | Open\n{retained.Id:N} | Under review",
            "repeated release leaves reports open and clears acknowledgment without touching another reviewer");
        Reload(roles);
        Check(HandBack(reader) == denied && reportHistory.Count == beforeRelease + 2 && reports.Count == 3,
            "read-only staff cannot release claims or resolve reports");
        releaseReviews.Clear();
        Check(Call(reader,() => SendClaimRelease(reader,Guid.NewGuid())) == denied && releaseReviews.Count == 0,
            "read-only reviewer cannot obtain a release token");
        Reload(dual);
        Guid PreviewRelease(int count,bool helpOnly = false,bool answeredOnly = false,bool awaitingOnly = false)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var before = (reportReplies.Count,reportHistory.Count,reports.Count);
            releaseReviews.Clear();
            SendClaimRelease(reader,nonce,helpOnly,answeredOnly,awaitingOnly);
            var row = releaseReviews.Single();
            Check((row.Filter,row.Recipient,row.Request,row.Count) == (reader,reader.Id,nonce,count)
                && (row.Token == Guid.Empty) == (count == 0) && Rpc.Recipient == null
                && before == (reportReplies.Count,reportHistory.Count,reports.Count),
                "release snapshot counts only this admission without changing the queue");
            return row.Token;
        }
        PreviewRelease(0);
        Check(ClaimOpen(reader,assignedFirst.Id) == "Report claimed."
            && ClaimOpen(reader,assignedSecond.Id) == "Report claimed.","prepare two reviewed claims");
        var previewClock = RealTime.NowDouble;
        var previewClaim = assignedFirst.Claim;
        foreach (var interruption in new[] { "expire", "reclaim", "replace" })
        {
            Time.NowDouble += 0.25;
            releaseReviews.Clear();
            var replacementNonce = Guid.NewGuid();
            Rpc.OnNextRecipient = viewer =>
            {
                Check(viewer == reader,"review targets the claimant");
                if (interruption == "expire") RealTime.NowDouble += 10;
                else if (interruption == "reclaim")
                    assignedFirst.Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],RealTime.NowDouble);
                else
                {
                    Time.NowDouble += 0.25;
                    SendClaimRelease(reader,replacementNonce);
                }
            };
            try
            {
                SendClaimRelease(reader,Guid.NewGuid());
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && (interruption == "replace"
                    ? releaseReviews.Count == 1 && releaseReviews.Single().Request == replacementNonce
                        && releaseReviews.Single().Count == 2 && releaseReviews.Single().Token != Guid.Empty
                    : releaseReviews.Count == 0),"stale release preview suppressed at delivery " + interruption);
            }
            finally { Rpc.OnNextRecipient = null; assignedFirst.Claim = previewClaim; RealTime.NowDouble = previewClock; }
        }
        var keptRelease = PreviewRelease(2);
        var keepCount = reportReplies.Count;
        AbandonClaimRelease(reader,keptRelease);
        ConfirmClaimRelease(reader,keptRelease,false);
        Check(reportReplies.Count == keepCount && assignedFirst.Claim != null && assignedSecond.Claim != null,
            "kept release cannot be confirmed later");
        void ReleaseResult(Guid token,int? expected,Connection who = null)
        {
            who ??= reader;
            var offset = releaseResults.Count;
            var nonce = Guid.NewGuid();
            ConfirmClaimRelease(who,token,false,nonce);
            Check((expected is int count ? releaseResults.Skip(offset).Single() == (who,who.Id,nonce,count)
                : releaseResults.Count == offset) && Rpc.Recipient == null,"only the current reviewer receives the committed release count");
        }
        var releaseToken = PreviewRelease(2);
        ReleaseResult(releaseToken,null,new Connection { Id = reader.Id, SteamId = reader.SteamId });
        AbandonClaimRelease(reader,keptRelease);
        Check(ClaimOpen(reader,assignedSecond.Id,true) == "Report claim released."
            && ClaimOpen(reader,assignedSecond.Id) == "Report claimed.","replace just one reviewed claim");
        var reclaimed = assignedSecond.Claim;
        var releaseTrail = reportHistory.ToArray();
        Check(Call(reader,() => ReleaseResult(releaseToken,1)) == "Claims released: 1"
            && assignedFirst.Claim == null && ReferenceEquals(assignedSecond.Claim,reclaimed)
            && reports.Count == 3 && reportHistory.Skip(releaseTrail.Length).Single().ReportId == assignedFirst.Id,
            "confirmation releases only the original claim and preserves a same-ID reclaim");
        var priorReleaseReply = reportReplies.Count;
        ReleaseResult(releaseToken,-1);
        Check(reportReplies.Count == priorReleaseReply && ReferenceEquals(assignedSecond.Claim,reclaimed),
            "spent release token cannot touch a successor");
        var turnoverRelease = PreviewRelease(1);
        var releaseAdmission = sessions[reader.Id];
        var releaseSuccessor = new Session { Owner = reader };
        var turnoverAudit = reportHistory.Count;
        // The ordinary text precedes the correlated receipt.
        Rpc.OnNextRecipient = _ => Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && assignedSecond.Claim == null,
                "the reviewed release committed before the receipt filter");
            sessions[reader.Id] = releaseSuccessor;
        };
        try
        {
            Check(Call(reader,() => ReleaseResult(turnoverRelease,null)) == "Claims released: 1"
                && ReferenceEquals(sessions[reader.Id],releaseSuccessor)
                && reportHistory.Skip(turnoverAudit).Single().ReportId == assignedSecond.Id,
                "release survives admission turnover without sending its receipt to the successor");
        }
        finally { Rpc.OnNextRecipient = null; sessions[reader.Id] = releaseAdmission; }
        ReleaseResult(turnoverRelease,-1);
        Check(assignedSecond.Claim == null && reportHistory.Count == turnoverAudit + 1,
            "suppressed receipt cannot replay the release");
        Reload(roles);
        // Leave the earlier policy and exact cooldown checks intact, then isolate a tied pair.
        for (var remaining = reports.Count; remaining > 0; remaining--)
            Check(Resolve(resolver,reports.AtPage(1).Id.ToString("N")) == "Report resolved.","close prior report");
        string Oldest(Connection who,Guid selected = default,bool french = false) =>
            Call(who,() => ShowOldestOpenReport(who,french),selected);
        Check(Oldest(reader) == "No unclaimed open reports." && Oldest(resolver) == denied,
            "empty and denied oldest requests carry no selection");
        Check(Call(reader,() => ReadReportPage(reader,1,true)) == "Aucun signalement ouvert sur cette page."
            && Call(reader,() => ReadClaimedReportPage(reader,1,true)) == "Vous ne traitez aucun signalement sur cette page."
            && Call(reader,() => ReadExactReport(reader,Guid.NewGuid().ToString("N"),true)) == "Aucun signalement ouvert correspondant."
            && Call(resolver,() => ReadReportPage(resolver,1,true)) == "Accès aux signalements refusé.",
            "French empty and denied staff reads carry no selection");
        RealTime.NowDouble += 31;
        void FillDuringRead(Connection reporter,string subject,string text,Action read)
        {
            var open = reports.Count;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,reader),"private staff read selects the current reader");
                SubmitReport(reporter,subject,text);
            };
            try
            {
                // The nested author's receipt must be the only delivery.
                Check(Call(reporter,read).StartsWith("Report received.") && reports.Count == open+1
                    && Rpc.OnNextRecipient == null,"new submission retires stale summary or missing page");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        FillDuringRead(author,targetId,reason,() => ReadReportSummary(reader,false));
        Check(Summary(reader) == "Open reports: 1 | Oldest: 0s","fresh summary sees the nested submission");
        FillDuringRead(target,author.SteamId.Value.ToString(),"second",() => ReadReportPage(reader,2,true));
        Check(ReadGranted(2).Contains(reports.AtPage(2).Id.ToString("N")),
            "fresh review selects the report that filled the missing page");
        var firstOpen = reports.AtPage(1);
        var secondOpen = reports.AtPage(2);
        Check(firstOpen.SubmittedAt == secondOpen.SubmittedAt && Oldest(reader,firstOpen.Id) == ReadGranted(1),
            "oldest preserves submission order on equal timestamps");
        Reload(dual);
        string ClaimOpen(Connection who,Guid key,bool release = false) =>
            Call(who,() => ChangeReportClaim(who,key.ToString("N"),release));
        void FirstUnclaimed(string first,string second)
        {
            var output = (reportHistory.Count,reportReplies.Count,replies.Count,staffChoices.Count);
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            SendUnclaimedChoices(reader,1,false,false,nonce);
            Check(staffChoices.Count == output.Item4 + 1 && staffChoices.Last() == (false,reader,reader.Id,nonce,first,second,"")
                && Rpc.Recipient == null && (reportHistory.Count,reportReplies.Count,replies.Count) == (output.Item1,output.Item2,output.Item3),
                "ordinary first unclaimed choice follows oldest detail in submission order without mutation");
        }
        FirstUnclaimed(firstOpen.Id.ToString("N"),secondOpen.Id.ToString("N"));
        Check(ClaimOpen(reader,firstOpen.Id) == "Report claimed.","reader claims first tied row");
        FirstUnclaimed(secondOpen.Id.ToString("N"),"");
        var historyBefore = reportHistory.Count;
        OwnChoices(author,null,firstOpen.Id.ToString("N"));
        Check(LatestReceipt(author,true) == $"Votre dernier signalement ouvert | ID {firstOpen.Id:N} | En cours d’examen"
            && LatestReceipt(target) == $"Your latest open report | ID {secondOpen.Id:N} | Open",
            "a later submission from another account cannot replace the caller's latest receipt");
        Check(Receipts(author) == $"{firstOpen.Id:N} | Under review"
            && Receipts(author,1,true) == $"{firstOpen.Id:N} | En cours d’examen"
            && Receipts(target) == $"{secondOpen.Id:N} | Open" && reportHistory.Count == historyBefore,
            "concurrent reporters see only their own receipt and review status without staff action");
        var detailsFr = $"\nID {firstOpen.Id:N}\nDe {author.SteamId}  •  À propos de {targetId}\nMotif : {reason}";
        var reviewFr = "Signalement ouvert 1 sur 2 | Pris en charge par vous" + detailsFr;
        Check(Call(reader,() => ReadReportPage(reader,1,true),firstOpen.Id) == reviewFr
            && Call(reader,() => ReadExactReport(reader,firstOpen.Id.ToString("N"),true),firstOpen.Id) == reviewFr
            && Call(reader,() => ReadClaimedReportPage(reader,1,true),firstOpen.Id) == "Mes signalements en cours 1 sur 1" + detailsFr
            && reportHistory.Count == historyBefore,"French review preserves typed selection and private claim history");
        Check(Oldest(reader,secondOpen.Id,true) ==
            $"Signalement ouvert 2 sur 2\nID {secondOpen.Id:N}\nDe {targetId}  •  À propos de {author.SteamId}\nMotif : second"
            && Oldest(reader,secondOpen.Id) == ReadGranted(2) && secondOpen.Claim == null
            && reportHistory.Count == historyBefore,"private oldest skips own claim without claiming the next row");
        var sentBefore = reportReplies.Count;
        ShowOldestOpenReport(reader,false);
        Check(reportReplies.Count == sentBefore + 1 && reportReplies.Last() == reportReplies[sentBefore - 1],
            "oldest within the read budget returns the same private record as page two");
        Check(ClaimOpen(resolver,secondOpen.Id) == "Report claimed."
            && Oldest(reader,french:true) == "Aucun signalement en attente de prise en charge.",
            "all claimed returns no ID");
        FirstUnclaimed("","");
        var heldFirst = firstOpen.Claim;
        var emptyDelivery = (reportHistory.Count,reportReplies.Count,replies.Count);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader),"empty oldest read targets the current reviewer");
            firstOpen.Claim = null;
        };
        try
        {
            ShowOldestOpenReport(reader,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && firstOpen.Claim == null
                && emptyDelivery == (reportHistory.Count,reportReplies.Count,replies.Count),
                "release during delivery suppresses the obsolete empty oldest response");
            FirstUnclaimed(firstOpen.Id.ToString("N"),"");
            Check(Oldest(reader,firstOpen.Id) == ReadGranted(1),"fresh oldest matches the newly available first ID");
        }
        finally { Rpc.OnNextRecipient = null; firstOpen.Claim = heldFirst; }
        Check(ClaimOpen(reader,firstOpen.Id,true) == "Report claim released."
            && Oldest(reader,firstOpen.Id) == ReadGranted(1),"release restores first tied row");
        Reload(roles);
        Check(Resolve(resolver,firstOpen.Id.ToString("N")) == "Report resolved."
            && Oldest(reader,secondOpen.Id) == ReadGranted(1)
            && Oldest(resolver) == denied,"oldest follows shifted page after claim permission loss and resolution");
        Reload(dual);
        var remainingId = secondOpen.Id.ToString("N");
        string ChangeFr(Connection who,bool release = false) =>
            Call(who,() => ChangeReportClaim(who,remainingId,release,true));
        string ResolveFr(Connection who) => Call(who,() => CloseReport(who,remainingId,true));
        const string missingFr = "Aucun signalement ouvert correspondant.";
        var priorActions = reportHistory.Count;
        bool OneAction(int offset,ReportChange action) => reportHistory.Count == priorActions + offset
            && reportHistory[^1].Action == action && reportHistory[^1].ReportId == secondOpen.Id;
        Check(ChangeFr(author) == "Accès aux signalements refusé." && ResolveFr(author) == "Accès aux signalements refusé."
            && reportHistory.Count == priorActions,"private French denials cannot change history");
        Check(ChangeFr(reader) == "Vous avez pris en charge ce signalement."
            && ChangeFr(reader) == "Vous prenez déjà en charge ce signalement."
            && ChangeFr(resolver,true) == "Signalement déjà pris en charge."
            && OneAction(1,ReportChange.Claimed),"French claim recorded once despite repeat and competing release");
        string Acknowledge(Connection who,string key,bool french = false) =>
            Call(who,() => AcknowledgeClaimedReport(who,key,french));
        var claimed = secondOpen.Claim;
        Check(Acknowledge(resolver,remainingId) == "Acknowledgment unavailable."
            && Acknowledge(reader,remainingId[..8],true) == "Accusé de réception indisponible."
            && Acknowledge(author,remainingId) == denied && !claimed.Acknowledged,
            "only the current claimant can acknowledge the exact report");
        string RecordedAcknowledgment(bool french,bool recorded)
        {
            var nonce = Guid.NewGuid();
            var offset = acknowledgmentResults.Count;
            var before = (notices.Count,replies.Count,staffInbox.Count,guidanceReplies.Count);
            string text;
            if (recorded)
            {
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,target) && !claimed.Acknowledged,
                        "latest receipt selects its author before acknowledgment");
                    Time.NowDouble += 0.25;
                    ConfirmReportAcknowledgment(reader,remainingId,french,nonce);
                };
                // The only private text allowed is the nested confirmation to the reviewer.
                try { text = Call(reader,() => ShowLatestOwnReport(target,false)); }
                finally { Rpc.OnNextRecipient = null; }
            }
            else text = Call(reader,() => ConfirmReportAcknowledgment(reader,remainingId,french,nonce));
            Check(acknowledgmentResults.Skip(offset).Single() == (reader,reader.Id,nonce,recorded)
                && before == (notices.Count,replies.Count,staffInbox.Count,guidanceReplies.Count),
                "only the original claimant receives the correlated acknowledgment outcome");
            return text;
        }
        var beforeStaleAck = (reportReplies.Count,acknowledgmentResults.Count);
        Time.NowDouble += 0.25;
        ConfirmReportAcknowledgment(new Connection { Id = reader.Id, SteamId = reader.SteamId },remainingId,false,Guid.NewGuid());
        ConfirmReportAcknowledgment(reader,remainingId,false,Guid.Empty);
        Check(!claimed.Acknowledged && beforeStaleAck == (reportReplies.Count,acknowledgmentResults.Count),
            "stale staff and empty requests cannot acknowledge or receive an outcome");
        Check(RecordedAcknowledgment(true,true) == "Réception du signalement confirmée."
            && RecordedAcknowledgment(false,false) == "Report already acknowledged."
            && ReferenceEquals(secondOpen.Claim,claimed) && claimed.Acknowledged && OneAction(1,ReportChange.Claimed),
            "acknowledgment replies only to staff without pushing or recording a second action");
        Check(Progress(target,remainingId) == "Your report has been acknowledged."
            && Receipts(target,1,true) == remainingId + " | Réception confirmée"
            && LatestReceipt(target) == "Your latest open report | ID " + remainingId + " | Acknowledged"
            && Progress(author,remainingId) == unavailable,"acknowledgment visible only on the author's private reads");
        Check(ChangeFr(reader,true) == "Vous ne prenez plus en charge ce signalement."
            && ChangeFr(reader,true) == "Ce signalement n’est pas pris en charge."
            && OneAction(2,ReportChange.Released),"French release recorded once");
        Check(Acknowledge(reader,remainingId) == "Acknowledgment unavailable."
            && Progress(target,remainingId) == openStatus && Receipts(target) == remainingId + " | Open"
            && OneAction(2,ReportChange.Released),"release clears acknowledgment and blocks stale staff action");
        Check(ResolveFr(resolver) == "Signalement résolu." && reports.Count == 0
            && ResolveFr(resolver) == missingFr && ChangeFr(reader) == missingFr && ChangeFr(reader,true) == missingFr
            && OneAction(3,ReportChange.Resolved),"stale French actions return no selection or duplicate history");
        Check(Receipts(target,1,true) == "Aucun signalement ouvert sur cette page."
            && LatestReceipt(target,true) == "Vous n’avez aucun signalement ouvert.",
            "last resolution leaves no personal receipt or staff selection");
        OwnChoices(target,null);
        RetainedChoices(author,1,false,firstOpen.Id.ToString("N"),retained.Id.ToString("N"),assignedSecond.Id.ToString("N"));
        RetainedChoices(author,2,false,assignedFirst.Id.ToString("N"),removed,id);
        RetainedChoices(target,1,false,remainingId);
        RetainedChoices(author,1,true);
        RetainedChoices(new Connection { Id = author.Id, SteamId = author.SteamId },1,false,(string[])null);
        var retainedHistory = reportHistory.ToArray();
        var retainedOutput = (reportReplies.Count,replies.Count,ownChoices.Count,ownReceiptState);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,author) && reportHistory.RemoveAll(row =>
                row.ReportId == firstOpen.Id && row.Action == ReportChange.Resolved) == 1,
                "evict the first personal resolution while delivering page two");
        };
        try
        {
            ShowOwnClosedReports(author,2,true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && retainedOutput == (reportReplies.Count,replies.Count,ownChoices.Count,ownReceiptState),
                "plain retained history suppresses stale rows even when page count stays unchanged");
            Check(Closed(author,2,true) == $"Mes signalements résolus 2/2\n{removed}\n{id}",
                "fresh personal history reflects the shifted page without foreign receipts");
        }
        finally { Rpc.OnNextRecipient = null; reportHistory.Clear(); reportHistory.AddRange(retainedHistory); }
        Check(Closed(author) == $"My resolved reports 1/2\n{firstOpen.Id:N}\n{retained.Id:N}\n{assignedSecond.Id:N}"
            && Closed(author,2,true) == $"Mes signalements résolus 2/2\n{assignedFirst.Id:N}\n{removed}\n{id}"
            && Closed(target) == $"My resolved reports 1/1\n{remainingId}"
            && Closed(author,0) == "Invalid page." && Closed(author,int.MaxValue,true) == "Page invalide."
            && reportHistory.SequenceEqual(retainedHistory),"owner filter precedes paging and excludes claims and foreign receipts");
        void HistoryIds(int page,string scope,params Guid[] expected)
        {
            var token = Guid.NewGuid();
            var snapshot = reportHistory.ToArray();
            var prior = (reportReplies.Count,replies.Count,reports.Count);
            string Slot(int index) => index < expected.Length ? expected[index].ToString("N") : "";
            Time.NowDouble += 0.25;
            historyChoices.Clear();
            SendHistoryChoices(reader,page,scope,true,Guid.Empty);
            SendHistoryChoices(reader,page,scope,true,token);
            Check(historyChoices.Single() == (reader,reader.Id,token,Slot(0),Slot(1),Slot(2),Slot(3))
                && Rpc.Recipient == null && reportHistory.SequenceEqual(snapshot)
                && prior == (reportReplies.Count,replies.Count,reports.Count),
                "private action page compacts distinct receipt IDs without opening a case");
        }
        var historyKeys = Enumerable.Range(0,5).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var keyIndex in new[] {0,1,2,3,4,4}) RecordReportAction(ReportChange.Claimed,historyKeys[keyIndex]);
        RecordReportAction(ReportChange.Released,historyKeys[3]);
        HistoryIds(1,"all",historyKeys[3],historyKeys[4]);
        var scopedActions = reportHistory.ToArray();
        foreach (var repeatedId in new[] { false, true })
        {
            Time.NowDouble += 0.25;
            var textBeforeShift = (reportReplies.Count,replies.Count);
            historyChoices.Clear();
            Rpc.OnNextRecipient = viewer =>
            {
                Check(viewer == reader,"scoped history selected the reviewer");
                // The newest action is a release. Replace the last claim without changing its ID,
                // or drop it so the fifth claim enters the four-action window.
                if (repeatedId) (reportHistory[^2],reportHistory[^3]) = (reportHistory[^3],reportHistory[^2]);
                else reportHistory.RemoveAt(reportHistory.Count - 2);
            };
            try
            {
                SendHistoryChoices(reader,1,"claimed",true,Guid.NewGuid());
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && historyChoices.Count == 0
                    && textBeforeShift == (reportReplies.Count,replies.Count) && !reportHistory.SequenceEqual(scopedActions),
                    "retire changed action page even when distinct IDs match " + repeatedId);
                if (!repeatedId) HistoryIds(1,"claimed",historyKeys[4],historyKeys[3],historyKeys[2],historyKeys[1]);
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                reportHistory.Clear();
                reportHistory.AddRange(scopedActions);
            }
        }
        HistoryIds(1,"claimed",historyKeys[4],historyKeys[3],historyKeys[2]);
        RecordReportAction(ReportChange.Resolved,historyKeys[0]);
        foreach (var (scope,outcome,key,enLabel,frLabel) in new[] {
            ("handled",ReportOutcome.Handled,historyKeys[1],"Handled","Traité"),
            ("duplicate",ReportOutcome.Duplicate,historyKeys[2],"Duplicate","Doublon"),
            ("no_action",ReportOutcome.NoAction,historyKeys[3],"No action","Sans suite") })
        {
            RecordReportAction(ReportChange.Resolved,key,outcome:outcome);
            HistoryIds(1,scope,key);
            Check(Filtered(1,scope) == $"Report history 1/1 — Resolved | {enLabel}\nResolved | {key:N} | 0s ago"
                && Filtered(1,scope,true) == $"Historique des signalements 1/1 — Résolution | {frLabel}\nRésolution | {key:N} | il y a 0 s",
                "categorized history matches the exact private receipt in both languages");
        }
        HistoryIds(1,"resolved",historyKeys[3],historyKeys[2],historyKeys[1],historyKeys[0]);
        var legacyKeys = reportHistory.Where(row => row.Action == ReportChange.Resolved && row.Outcome == ReportOutcome.Unspecified)
            .Reverse().Select(row => row.ReportId).ToArray();
        HistoryIds(1,"unspecified",legacyKeys.Take(4).Distinct().ToArray());
        var legacyPages = (legacyKeys.Length + 3) / 4;
        Check(legacyKeys[0] == historyKeys[0]
            && Filtered(1,"unspecified").StartsWith($"Report history 1/{legacyPages} — Resolved | Unspecified\nResolved | {historyKeys[0]:N} | 0s ago")
            && Filtered(1,"unspecified",true).StartsWith($"Historique des signalements 1/{legacyPages} — Résolution | Résultat non précisé\nRésolution | {historyKeys[0]:N} | il y a 0 s"),
            "legacy picker and both history languages exclude categorized outcomes and unrelated actions");
        Check(Filtered(1,"resolved").EndsWith($"\nResolved | {historyKeys[0]:N} | 0s ago"),
            "an uncategorized resolution remains in the aggregate");
        for (var i = 0; i < ReportHistoryLimit; i++) RecordReportAction(ReportChange.Claimed,Guid.NewGuid());
        HistoryIds(16,"claimed",reportHistory[3].ReportId,reportHistory[2].ReportId,reportHistory[1].ReportId,reportHistory[0].ReportId);
        HistoryIds(1,"released");
        string Audit(Connection who,bool french = false) => Call(who,() => ShowStaffAudit(who,french));
        void AuditCounts((int Claims,int Releases,int Resolutions,int Withdrawn)? expected,int eachOutcome = 0)
        {
            var history = reportHistory.ToArray();
            var before = (reportReplies.Count,replies.Count,recipients.Count,LocalStore.Writes.Count);
            var nonce = Guid.NewGuid();
            auditCounts.Clear();
            resolutionCounts.Clear();
            Time.NowDouble += 0.25;
            Guid[] requests = [nonce,Guid.NewGuid()];
            foreach (var key in requests) ShowStaffAudit(reader,false,key);
            Check((expected is { } totals ? auditCounts.SequenceEqual(requests.Select(key =>
                (reader,reader.Id,key,totals.Claims,totals.Releases,totals.Resolutions,totals.Withdrawn))) : auditCounts.Count == 0)
                && Rpc.Recipient == null && reportHistory.SequenceEqual(history)
                && before == (reportReplies.Count,replies.Count,recipients.Count,LocalStore.Writes.Count)
                && resolutionCounts.Count == 0,
                "current audit grant returns one private snapshot per request without history or text changes");
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            ShowStaffAudit(reader,false,Guid.Empty,outcomesOnly:true);
            Guid[] outcomeRequests = [request,Guid.NewGuid()];
            foreach (var key in outcomeRequests) ShowStaffAudit(reader,false,key,outcomesOnly:true);
            Check((expected is { } granted ? resolutionCounts.SequenceEqual(outcomeRequests.Select(key =>
                (reader,reader.Id,key,eachOutcome,eachOutcome,eachOutcome,granted.Resolutions - 3 * eachOutcome)))
                : resolutionCounts.Count == 0) && auditCounts.Count == (expected.HasValue ? requests.Length : 0)
                && Rpc.Recipient == null && reportHistory.SequenceEqual(history)
                && before == (reportReplies.Count,replies.Count,recipients.Count,LocalStore.Writes.Count),
                "outcome-only requests isolate categorized and unspecified resolutions from other audit actions");
        }
        AuditCounts(null);
        Check(Audit(reader) == "Audit access denied.","report grants alone cannot read audit totals");
        const string auditOnly = """{"auditors":{"Members":["76561198000000003"],"Capabilities":["drn.audit.read"]}}""";
        Reload(auditOnly);
        void ReadAuditAlone(bool outcomes)
        {
            auditCounts.Clear();
            resolutionCounts.Clear();
            var request = Guid.NewGuid();
            Time.NowDouble += 0.25;
            ShowStaffAudit(reader,false,request,outcomesOnly:outcomes);
            Check((outcomes ? resolutionCounts.Single() == (reader,reader.Id,request,0,0,0,0) && auditCounts.Count == 0
                : auditCounts.Single() == (reader,reader.Id,request,64,0,0,0) && resolutionCounts.Count == 0)
                && Rpc.Recipient == null,"audit-only receipt without first checking staff access");
        }
        foreach (bool outcomesOnly in new[] { false,true })
        {
            staffInvalidations.Clear();
            var auditOutput = (auditCounts.Count,resolutionCounts.Count,reportReplies.Count,replies.Count);
            var auditHistory = reportHistory.ToArray();
            Time.NowDouble += 0.25;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,reader) && access.Has(reader,"drn.audit.read")
                    && !staffSnapshotAdmissions.ContainsKey(reader.Id),
                    "audit-only reader has no receipt registration before delivery");
                Reload("{}");
            };
            try
            {
                ShowStaffAudit(reader,false,Guid.NewGuid(),outcomesOnly:outcomesOnly);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !access.Has(reader,"drn.audit.read")
                    && auditOutput == (auditCounts.Count,resolutionCounts.Count,reportReplies.Count,replies.Count)
                    && !staffSnapshotAdmissions.ContainsKey(reader.Id) && staffInvalidations.Count == 0
                    && reportHistory.SequenceEqual(auditHistory),
                    "grant revoked inside audit filter suppresses counts without registration, invalidation or history changes");
            }
            finally { Rpc.OnNextRecipient = null; Reload(auditOnly); }
            Check(staffInvalidations.Count == 0 && !staffSnapshotAdmissions.ContainsKey(reader.Id),
                "restored audit access cannot invalidate a receipt that was never delivered");
            ReadAuditAlone(outcomesOnly);
            var auditRevision = access.AppliedRevision;
            Reload("{");
            Check(staffInvalidations.Count == 0 && ReferenceEquals(auditRevision,access.AppliedRevision),
                "rejected staff edit retains audit-only receipt registration");
            Reload(auditOnly);
            Check(staffInvalidations.Single() == (reader,reader.Id) && Rpc.Recipient == null,
                "accepted reload retires the audit-only recipient without notifying other sessions");
            Reload(auditOnly);
            Check(staffInvalidations.Count == 1,"no repeated invalidation without a fresh typed read");
        }
        staffInvalidations.Clear();
        ReadAuditAlone(false);
        var delayedInvalidation = CaptureStaffChoiceInvalidation(access,_ => false);
        var oldAuditSession = sessions[reader.Id];
        try
        {
            sessions[reader.Id] = new Session { Owner = reader };
            ReadAuditAlone(true);
            delayedInvalidation();
            Check(staffInvalidations.Count == 0,"old captured admission cannot retire a replacement with the same connection");
            Reload(auditOnly);
            Check(staffInvalidations.Single() == (reader,reader.Id) && Rpc.Recipient == null,
                "replacement outcome receipt survives stale invalidation until its own reload");
        }
        finally { sessions[reader.Id] = oldAuditSession; }
        historyChoices.Clear();
        Check(Call(reader,() => SendHistoryChoices(reader,1,"all",false,Guid.NewGuid())) == denied
            && historyChoices.Count == 0,"audit access alone cannot fetch private history choices");
        Check(Filtered(1,"handled") == denied
            && Call(reader,() => SendHistoryChoices(reader,1,"duplicate",false,Guid.NewGuid())) == denied
            && historyChoices.Count == 0,"lost resolve authority closes categorized text and typed history");
        Access(reader,"Reports | Read: no | Resolve: no | Claim: no | Staff messages: no | Audit: yes");
        CheckAccessSnapshot(reader,(false,false,false,true));
        AuditCounts((64,0,0,0));
        Check(Audit(reader) == "Report audit | Claims: 64 | Releases: 0 | Resolutions: 0\nLast 64 actions in this scene only. History is not saved."
            && Read(reader) == denied && Resolve(reader,id) == denied,"audit grants disclose totals only, never case authority");
        RecordReportAction(ReportChange.Released,Guid.NewGuid());
        RecordReportAction(ReportChange.Resolved,Guid.NewGuid());
        AuditCounts((62,1,1,0));
        var auditWindow = reportHistory.ToArray();
        Check(Audit(reader,true) == "Audit des signalements | Prises en charge : 62 | Prises en charge annulées : 1 | Résolutions : 1\n64 dernières actions de cette scène uniquement. Aucun historique sauvegardé."
            && reportHistory.SequenceEqual(auditWindow),"French totals reflect eviction without exposing or changing entries");
        var staleAudit = reportReplies.Count;
        ShowStaffAudit(reader,false);
        Time.NowDouble += 0.25;
        ShowStaffAudit(new Connection { Id = reader.Id, SteamId = reader.SteamId },false);
        Check(reportReplies.Count == staleAudit + 1 && reportReplies.Last() == (reader,reader.Id,
            "Report audit | Claims: 62 | Releases: 1 | Resolutions: 1\nLast 64 actions in this scene only. History is not saved.",Guid.Empty),
            "only the admitted reader receives the repeated audit lookup");
        Reload(dual);
        Check(Audit(reader,true) == "Accès à l’audit refusé." && reportHistory.SequenceEqual(auditWindow),
            "revoking audit access takes effect without touching the history");
        AuditCounts(null);
        Check(Progress(author,id) == unavailable && Progress(author,reportHistory[^1].ReportId.ToString("N")) == unavailable
            && Closed(author) == noClosed && Closed(target) == noClosed && reportHistory.Count == ReportHistoryLimit,
            "eviction by unrelated actions leaves no historical receipt available");
        void QueueRead(Connection who,int open,int available,int help,int age,bool revoked = false,Action during = null)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var before = reportReplies.Count;
            var claims = Enumerable.Range(1,reports.Count).Select(i => reports.AtPage(i).Claim).ToArray();
            var history = reportHistory.ToArray();
            queueSnapshots.Clear();
            SendQueueSnapshot(who,Guid.Empty,false);
            if (during != null) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who),"queue clock advances only for the requesting reviewer");
                during();
            };
            try { SendQueueSnapshot(who,nonce,false); }
            finally { Rpc.OnNextRecipient = null; }
            var repeat = Guid.NewGuid();
            SendQueueSnapshot(who,repeat,false);
            Check((revoked ? queueSnapshots.Count == 0 && reportReplies.Skip(before).SequenceEqual(
                    [(who,who.Id,denied,Guid.Empty),(who,who.Id,denied,Guid.Empty)])
                : queueSnapshots.SequenceEqual([(who,who.Id,nonce,open,available,help,age),
                    (who,who.Id,repeat,open,available,help,age)]) && reportReplies.Count == before)
                && Rpc.Recipient == null && reports.Count == claims.Length && history.SequenceEqual(reportHistory)
                && claims.Select((claim,i) => ReferenceEquals(claim,reports.AtPage(i+1).Claim)).All(same => same),
                "one private queue snapshot or denial without selection or claim mutation");
        }
        string Waiting(Connection who,int page,bool french = false) =>
            Call(who,() => ShowUnclaimedReports(who,page,french));
        void RetireQueueRead(Action change)
        {
            Time.NowDouble += 0.25;
            var before = (queueSnapshots.Count,reportReplies.Count,replies.Count,reports.Count);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,reader),"queue snapshot targets the active reader");
                change();
            };
            try
            {
                SendQueueSnapshot(reader,Guid.NewGuid(),false);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && before == (queueSnapshots.Count,reportReplies.Count,replies.Count,reports.Count),
                    "changed grant or equal-size claim replacement retires private queue delivery without fallback");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        Reload(dual);
        RetireQueueRead(() => Reload("{}"));
        Check(!access.Has(reader,"drn.reports.read") && !staffSnapshotAdmissions.ContainsKey(reader.Id),
            "revoked reader retains no queue registration");
        Reload(dual);
        QueueRead(reader,0,0,0,-1);
        for (var round = 0; round < 2; round++)
        {
            RealTime.NowDouble += 31;
            Check(File("queue").StartsWith("Report received.") && Call(target,() =>
                SubmitReport(target,author.SteamId.Value.ToString(),"queue")).StartsWith("Report received."),
                "two timestamp ties fill unclaimed pages");
        }
        void OwnCountRead(Connection who,(int Waiting,int Taken)? expected,Action change = null)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var output = (reports.Count,reportReplies.Count,replies.Count,ownChoices.Count,ownReceiptState);
            var history = reportHistory.ToArray();
            ownReportCounts.Clear();
            if (change != null) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who),"open counts target the exact reporting author");
                change();
            };
            try
            {
                SendOwnReportCounts(who,Guid.Empty);
                SendOwnReportCounts(who,nonce);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && (expected is { } counts ? ownReportCounts.Single() == (who,who.Id,nonce,counts.Waiting,counts.Taken)
                        : ownReportCounts.Count == 0)
                    && output == (reports.Count,reportReplies.Count,replies.Count,ownChoices.Count,ownReceiptState)
                    && reportHistory.SequenceEqual(history),"private open counts neither select a case nor write report history");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        void OwnTotals(Connection who,int waiting,int claimed,int pending,bool french = false)
        {
            var snapshot = Enumerable.Range(1,reports.Count).Select(i => reports.AtPage(i))
                .Select(row => (Row:row,row.Claim,row.DetailsPending)).ToArray();
            var history = reportHistory.ToArray();
            var expected = french
                ? $"Mes signalements ouverts | En attente : {waiting} | Pris en charge : {claimed} | En attente de ma réponse : {pending}"
                : $"My open reports | Waiting: {waiting} | Claimed: {claimed} | Awaiting my clarification: {pending}";
            if (pending > 0)
                expected += french ? $" | Total pris en charge, y compris ceux en attente de ma réponse : {claimed + pending}"
                    : $" | Total claimed, including those awaiting my clarification: {claimed + pending}";
            Check(Call(who,() => ShowMyReportSummary(who,french)) == expected
                && history.SequenceEqual(reportHistory) && reports.Count == snapshot.Length
                && snapshot.All(entry => ReferenceEquals(entry.Row.Claim,entry.Claim) && entry.Row.DetailsPending == entry.DetailsPending),
                "personal totals partition only this author's open cases without pruning claims or selecting a report");
        }
        var waitingIds = Enumerable.Range(1,4).Select(index => reports.AtPage(index).Id).ToArray();
        // Temporarily fill both pages without adding claim actions to the waiting-queue history.
        var waitingRows = Enumerable.Range(1,4).Select(i => reports.AtPage(i)).ToArray();
        var originalAssignments = waitingRows.Select(row => row.Claim).ToArray();
        try
        {
            foreach (var row in waitingRows) row.Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id]);
            PendingAcknowledgments(1,waitingIds[0],waitingIds[1],waitingIds[2]);
            PendingAcknowledgments(2,waitingIds[3]);
            waitingRows[0].Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],
                RealTime.NowDouble-60,RealTime.NowDouble,60);
            PendingAcknowledgments(1,waitingIds[1],waitingIds[2],waitingIds[3]);
            PendingAcknowledgments(2);
            var priorPending = pendingAcknowledgments.Count;
            Rpc.OnNextRecipient = _ => waitingRows[1].Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id]);
            Time.NowDouble += 0.25;
            SendUnacknowledgedClaims(reader,1,Guid.NewGuid());
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && pendingAcknowledgments.Count == priorPending,
                "same staff reclaim at delivery retires the old unacknowledged page");
        }
        finally
        {
            Rpc.OnNextRecipient = null;
            for (var i = 0; i < waitingRows.Length; i++) waitingRows[i].Claim = originalAssignments[i];
        }
        void WaitingPage(double elapsed,int page,bool help,params int[] expected) =>
            WaitingMinutes(5,elapsed,page,help,expected);
        void WaitingMinutes(int minutes,double elapsed,int page,bool help,params int[] expected)
        {
            var now = RealTime.NowDouble;
            var nonce = Guid.NewGuid();
            var before = reportReplies.Count;
            staffChoices.Clear();
            Time.NowDouble += 0.25;
            try
            {
                RealTime.NowDouble = now + elapsed;
                if (minutes == 5) SendUnclaimedChoices(reader,page,help,false,nonce,waitingOnly:true);
                else SendUnclaimedChoices(reader,page,help,false,nonce,waitingOnly:true,minutes:minutes);
            }
            finally { RealTime.NowDouble = now; }
            string At(int index) => index < expected.Length ? waitingIds[expected[index]].ToString("N") : "";
            Check((double.IsFinite(elapsed) ? staffChoices.Single() == (false,reader,reader.Id,nonce,At(0),At(1),At(2))
                    : staffChoices.Count == 0)
                && reportReplies.Count == before && Rpc.Recipient == null,"private waiting page excludes live claims and suppresses invalid clocks");
        }
        // The earlier pair is already 31 seconds old.
        WaitingMinutes(1,28.99,1,false);
        WaitingMinutes(1,29,1,false,0,1);
        WaitingMinutes(60,3600,2,false,3);
        WaitingPage(268.99,1,false);
        WaitingPage(269,1,false,0,1);
        WaitingPage(300,1,false,0,1,2);
        var waitingClock = RealTime.NowDouble;
        var waitingHistory = reportHistory.ToArray();
        staffChoices.Clear();
        Time.NowDouble += 0.25;
        RealTime.NowDouble += 300;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(viewer == reader,"waiting page targets the reader");
            waitingRows[0].Claim = new SessionReport.ClaimState(resolver.Id,sessions[resolver.Id],RealTime.NowDouble);
        };
        try
        {
            SendUnclaimedChoices(reader,2,false,false,Guid.NewGuid(),waitingOnly:true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && staffChoices.Count == 0
                && waitingRows[0].Claim != null && reportHistory.SequenceEqual(waitingHistory),
                "first-page claim retires the second waiting page at delivery");
            WaitingPage(0,2,false);
        }
        finally
        {
            Rpc.OnNextRecipient = null;
            waitingRows[0].Claim = originalAssignments[0];
            RealTime.NowDouble = waitingClock;
        }
        WaitingPage(300,2,false,3);
        WaitingPage(-1,1,false);
        WaitingPage(double.NaN,1,false);
        OwnTotals(author,2,0,0);
        OwnTotals(reader,0,0,0);
        const string hint = "After review, use rp_report_claim with the exact ID.";
        var waitingLast = $"Unclaimed reports 2/2\n{waitingIds[3]:N}\n{hint}";
        Check(Waiting(reader,2) == waitingLast && Waiting(author,1) == denied,
            "unclaimed page exposes only the fourth reference to current readers");
        Check(ClaimOpen(reader,waitingIds[1]) == "Report claimed."
            && Waiting(resolver,1,true) == $"Signalements à prendre en charge 1/1\n{waitingIds[0]:N}\n{waitingIds[2]:N}\n{waitingIds[3]:N}\nAprès examen, utilisez rp_report_claim avec l’ID exact."
            && Waiting(reader,2) == "No unclaimed reports on this page.",
            "claim filtering precedes paging without changing tie order or selecting a report");
        var claimedWaitingRow = reports.AtPage(2);
        var waitingLease = claimedWaitingRow.Claim;
        var waitingOutput = (reportReplies.Count,replies.Count,staffChoices.Count);
        var emptyPageHistory = reportHistory.ToArray();
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && claimedWaitingRow.Id == waitingIds[1] && waitingLease != null,
                "second unclaimed page is empty before the held report returns");
            claimedWaitingRow.Claim = null;
        };
        try
        {
            ShowUnclaimedReports(reader,2,true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && claimedWaitingRow.Claim == null
                && waitingOutput == (reportReplies.Count,replies.Count,staffChoices.Count)
                && reportHistory.SequenceEqual(emptyPageHistory),
                "newly populated page retires its empty reply without a selection or history write");
            Check(Waiting(reader,2) == waitingLast,"fresh page two returns only the fourth report after release");
        }
        finally { Rpc.OnNextRecipient = null; claimedWaitingRow.Claim = waitingLease; }
        string Help(Connection who,string code,bool needed,bool french = false) =>
            Call(who,() => ChangeReportHelpNeeded(who,code,needed,french));
        string ReviewedHelp(Connection who,string code,bool needed,bool accepted,bool french = false)
        {
            var request = Guid.NewGuid();
            var offset = helpResults.Count;
            var result = Call(who,() => ChangeReportHelpNeeded(who,code,needed,french,request));
            Check(helpResults.Skip(offset).Single() == (who,who.Id,request,accepted),
                "private help result requires a change on the same open receipt after feedback");
            return result;
        }
        string HelpQueue(Connection who,int page = 1,bool french = false) =>
            Call(who,() => ShowHelpQueue(who,page,french));
        string OldestHelp(Connection who,Guid selected = default,bool french = false) =>
            Call(who,() => ShowOldestHelpReport(who,french),selected,who);
        var claimedHelp = reports.AtPage(2).Claim;
        var helpQueueHistory = reportHistory.ToArray();
        string MyHelp(Connection who,Guid selected = default,int page = 1,bool french = false) =>
            Call(who,() => ReadMyHelpClaimsPage(who,page,french),selected,who);
        const string noHelpClaim = "No claims of yours still need help on this page.";
        void HelpChoices(Connection who,int page,int[] expected,Action change = null)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var output = (reportReplies.Count,replies.Count,ownReceiptState,reports.Count);
            var claims = waitingRows.Select(row => row.Claim).ToArray();
            var history = reportHistory.ToArray();
            string Slot(int index) => index < expected.Length ? waitingIds[expected[index]].ToString("N") : "";
            helpQueueChoices.Clear();
            if (change != null) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who),"help picker targets the requesting staff member");
                change();
            };
            try
            {
                SendHelpQueueChoices(who,page,true,Guid.Empty);
                SendHelpQueueChoices(who,page,true,nonce);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && (expected == null ? helpQueueChoices.Count == 0
                        : helpQueueChoices.Single() == (who,who.Id,nonce,Slot(0),Slot(1),Slot(2)))
                    && output == (reportReplies.Count,replies.Count,ownReceiptState,reports.Count)
                    && history.SequenceEqual(reportHistory)
                    && waitingRows.Select((row,i) => ReferenceEquals(row.Claim,claims[i])).All(same => same),
                    "private help IDs follow the text page without taking, pruning or selecting a case");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        var markedId = waitingIds[1].ToString("N");
        var withdrawnHelpReview = PreviewRelease(1,helpOnly:true);
        Check(MyHelp(reader,waitingIds[1]).StartsWith($"My claims still needing help 1/1\nID {markedId}\n")
            && MyHelp(reader,page:2) == noHelpClaim && MyHelp(resolver) == noHelpClaim
            && Help(target,markedId,false) == "You no longer need help. Your report remains open."
            && MyHelp(reader) == noHelpClaim
            && Call(reader,() => ReleaseResult(withdrawnHelpReview,0)) == "Claims released: 0"
            && Help(target,markedId,true) == "You still need help. Your report remains open."
            && MyHelp(reader,waitingIds[1],french:true).StartsWith($"Mes signalements nécessitant encore de l’aide 1/1\nID {markedId}\n")
            && ReferenceEquals(claimedHelp,reports.AtPage(2).Claim) && reportHistory.SequenceEqual(helpQueueHistory),
            "own actionable claims follow the author marker without reassignment or a history write");
        Check(HelpQueue(reader) == $"Still needs help 1/2\n{waitingIds[0]:N} | Available\n{waitingIds[1]:N} | Taken\n{waitingIds[2]:N} | Available"
            && HelpQueue(reader,1,true) == $"Aide toujours demandée 1/2\n{waitingIds[0]:N} | Disponible\n{waitingIds[1]:N} | Prise en charge\n{waitingIds[2]:N} | Disponible"
            && HelpQueue(resolver,2,true) == $"Aide toujours demandée 2/2\n{waitingIds[3]:N} | Disponible"
            && HelpQueue(author) == denied,"help queue includes claimed rows in submission order and exposes only private references");
        HelpChoices(reader,1,[0,1,2]);
        HelpChoices(resolver,2,[3]);
        HelpChoices(reader,3,[]);
        HelpChoices(author,1,null);
        HelpChoices(reader,0,null);
        Check(Help(author,waitingIds[0].ToString("N"),false) == "You no longer need help. Your report remains open."
            && HelpQueue(resolver) == $"Still needs help 1/1\n{waitingIds[1]:N} | Taken\n{waitingIds[2]:N} | Available\n{waitingIds[3]:N} | Available"
            && HelpQueue(reader,2) == "No requests for help on this page."
            && OldestHelp(reader,waitingIds[2]) == ReadGranted(3)
            && OldestHelp(reader,waitingIds[2],true) ==
                $"Signalement ouvert 3 sur 4\nID {waitingIds[2]:N}\nDe {author.SteamId}  •  À propos de {targetId}\nMotif : queue"
            && Oldest(reader,waitingIds[0]) == ReadGranted() && OldestHelp(author) == denied,
            "help review skips withdrawn and claimed rows while ordinary oldest keeps the first submission");
        void OldestHelpId(string expected,Action change = null)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var output = (reportReplies.Count,replies.Count,helpQueueChoices.Count,ownReceiptState);
            oldestHelpChoices.Clear();
            if (change != null) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,resolver),"oldest help ID targets the current reader");
                change();
            };
            try
            {
                SendOldestHelpChoice(resolver,false,Guid.Empty);
                SendOldestHelpChoice(resolver,true,nonce);
                Check(Rpc.Recipient == null && Rpc.OnNextRecipient == null
                    && (expected == null ? oldestHelpChoices.Count == 0
                        : oldestHelpChoices.Single() == (resolver,resolver.Id,nonce,expected))
                    && output == (reportReplies.Count,replies.Count,helpQueueChoices.Count,ownReceiptState)
                    && reportHistory.SequenceEqual(helpQueueHistory) && ReferenceEquals(waitingRows[1].Claim,claimedHelp),
                    "oldest available help ID excludes withdrawn and taken cases without claim or selection");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        var temporaryWinner = new SessionReport.ClaimState(reader.Id,sessions[reader.Id]);
        try
        {
            OldestHelpId(waitingIds[2].ToString("N"));
            OldestHelpId(null,() => waitingRows[2].Claim = temporaryWinner);
            OldestHelpId(waitingIds[3].ToString("N"));
            waitingRows[3].Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id]);
            OldestHelpId("");
            OldestHelpId(null,() => waitingRows[2].Claim = null);
            OldestHelpId(waitingIds[2].ToString("N"));
        }
        finally { waitingRows[2].Claim = waitingRows[3].Claim = null; }
        HelpChoices(reader,1,[1,2,3]);
        HelpChoices(reader,2,[]);
        QueueRead(reader,4,3,2,31);
        ReceiptChoices(author,1,true,waitingIds[2].ToString("N"));
        ReceiptChoices(target,1,true,markedId,waitingIds[3].ToString("N"));
        ReceiptChoices(target,2,true);
        ReceiptChoices(reader,1,true);
        ReceiptChoices(new Connection { Id = author.Id, SteamId = author.SteamId },1,true,null);
        WaitingMinutes(1,59.99,1,true);
        WaitingMinutes(1,60,1,true,2,3);
        WaitingPage(300,1,true,2,3);
        WaitingPage(300,1,false,0,2,3);
        WaitingPage(300,2,false);
        void RetireHelpPage(int page,Action change)
        {
            Time.NowDouble += 0.25;
            var output = (reportReplies.Count,replies.Count,ownReceiptState);
            var history = reportHistory.ToArray();
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,resolver) && access.Has(resolver,"drn.reports.read"),
                    "help page enters the authorized reader's private filter");
                change();
            };
            try
            {
                ShowHelpQueue(resolver,page,false);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && output == (reportReplies.Count,replies.Count,ownReceiptState)
                    && history.SequenceEqual(reportHistory),"retired help page sends no text or selection and writes no history");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        try
        {
            HelpChoices(resolver,1,null,() => reader.IsActive = false);
            Check(!reader.IsActive,"unchanged IDs retire when the claim holder disconnects");
            reader.IsActive = true;
            RetireHelpPage(1,() => reader.IsActive = false);
            Check(!reader.IsActive && ReferenceEquals(claimedHelp,reports.AtPage(2).Claim)
                && HelpQueue(resolver) == $"Still needs help 1/1\n{waitingIds[1]:N} | Available\n{waitingIds[2]:N} | Available\n{waitingIds[3]:N} | Available",
                "fresh page marks the departed holder's row available without pruning the claim");
        }
        finally { reader.IsActive = true; }
        var beforeStaleHelp = reportReplies.Count;
        reader.IsActive = false;
        try
        {
            Time.NowDouble += 1;
            staffChoices.Clear();
            SendUnclaimedChoices(reader,1,false,false,Guid.NewGuid(),waitingOnly:true);
            Check(staffChoices.Count == 0,"inactive reader cannot add a waiting page");
            ShowOldestHelpReport(reader,false);
            ShowHelpQueue(reader,1,false);
            Check(reportReplies.Count == beforeStaleHelp
                && OldestHelp(resolver,waitingIds[1]).StartsWith($"Open report 2 of 4\nID {waitingIds[1]:N}\n")
                && ReferenceEquals(claimedHelp,reports.AtPage(2).Claim),
                "inactive reader receives nothing and a stale holder no longer masks an available request");
        }
        finally { reader.IsActive = true; }
        Check(OldestHelp(reader,waitingIds[2]) == ReadGranted(3)
            && Help(author,waitingIds[0].ToString("N"),true) == "You still need help. Your report remains open."
            && HelpQueue(reader,2) == $"Still needs help 2/2\n{waitingIds[3]:N} | Available"
            && reports.Count == 4 && claimedHelp != null && ReferenceEquals(claimedHelp,reports.AtPage(2).Claim)
            && reportHistory.SequenceEqual(helpQueueHistory),"filter before paging preserves ordinary queue, claim identity and history");
        string TakeHelp(Connection who,string token,Guid selected = default,bool french = false) =>
            Call(who,() => TakeOldestAvailableReport(who,token,french,helpOnly:true),selected,who);
        var helpToken = Guid.NewGuid().ToString("N");
        Check(Help(author,waitingIds[0].ToString("N"),false) == "You no longer need help. Your report remains open."
            && TakeHelp(author,helpToken) == denied && TakeHelp(resolver,Guid.Empty.ToString("N")) == "Invalid request reference."
            && TakeHelp(resolver,helpToken,waitingIds[2],true) == $"Signalement pris en charge : {waitingIds[2]:N}"
            && TakeHelp(resolver,helpToken,waitingIds[2]) == $"Report claimed: {waitingIds[2]:N}"
            && Take(resolver,helpToken) == "Request reference already used for a different action."
            && reports.AtPage(1).Claim == null && ReferenceEquals(reports.AtPage(2).Claim,claimedHelp)
            && reports.AtPage(4).Claim == null && reportHistory.Count(row => row.ReportId == waitingIds[2]
                && row.Action == ReportChange.Claimed) == 1,"help take skips withdrawn and claimed reports and replays exactly once");
        Check(ClaimOpen(resolver,waitingIds[2],true) == "Report claim released."
            && TakeHelp(resolver,helpToken) == $"Request already processed for report {waitingIds[2]:N}."
            && Help(author,waitingIds[0].ToString("N"),true) == "You still need help. Your report remains open.",
            "released help receipt cannot claim another report");
        Check(ClaimOpen(reader,waitingIds[1],true) == "Report claim released." && Waiting(resolver,2) == waitingLast,
            "release restores the second page");
        string Trail(Connection who,string reference,int page = 1,bool french = false) =>
            Call(who,() => ReadReportTrailPage(who,reference,page,french));
        var trailId = waitingIds[1].ToString("N");
        Check(ClaimOpen(reader,waitingIds[1]) == "Report claimed."
            && ClaimOpen(resolver,waitingIds[0]) == "Report claimed."
            && ClaimOpen(reader,waitingIds[1],true) == "Report claim released."
            && ClaimOpen(resolver,waitingIds[0],true) == "Report claim released."
            && ClaimOpen(reader,waitingIds[1]) == "Report claimed."
            && ClaimOpen(reader,waitingIds[1],true) == "Report claim released.",
            "interleave unrelated staff actions at the same timestamp");
        var beforeTrail = reportHistory.ToArray();
        var releaseRow = $"Released | {trailId} | 0s ago";
        var claimRow = $"Claimed | {trailId} | 0s ago";
        Check(Trail(reader,trailId) == $"Report trail 1/2\nReleased (latest retained claim change) | {trailId} | 0s ago\n{claimRow}\n{releaseRow}\n{claimRow}"
            && Trail(resolver,trailId,2,true) == $"Historique du signalement 2/2\nPrise en charge annulée | {trailId} | il y a 0 s\nPrise en charge | {trailId} | il y a 0 s"
            && Trail(reader,trailId,3) == "No report actions on this page."
            && Trail(reader,trailId[..8]) == "Invalid report ID.",
            "exact trail filters before paging in reverse append order without selecting a case");
        HelpChoices(resolver,1,null,() => Reload(roles));
        Check(!access.Has(resolver,"drn.reports.read"),"help picker loses access inside the recipient filter");
        Reload(dual);
        RetireHelpPage(3,() => Reload(roles));
        Check(!access.Has(resolver,"drn.reports.read"),"an empty help page cannot outlive read access");
        Reload(dual);
        RetireHelpPage(1,() => Reload(roles));
        Check(Trail(reader,trailId) == denied && Trail(resolver,trailId,2,true) == "Accès aux signalements refusé."
            && Trail(author,"") == denied && reportHistory.SequenceEqual(beforeTrail),
            "loss of either capability denies subsequent trail reads before validation without mutation");
        Check(MyHelp(reader) == denied && MyHelp(resolver) == denied && reportHistory.SequenceEqual(beforeTrail),
            "own help claims require both staff grants even for an empty result");
        Check(HelpQueue(resolver) == denied && HelpQueue(reader,2) == $"Still needs help 2/2\n{waitingIds[3]:N} | Available",
            "read-only staff can browse help and resolve-only staff cannot");
        Check(Waiting(resolver,2) == denied && Waiting(reader,2) == waitingLast,"staff read grant checked on each request");
        Reload(dual);
        var requestedCase = reports.AtPage(1);
        var requestId = requestedCase.Id.ToString("N");
        const string cannotAsk = "Clarification request unavailable.";
        string Ask(Connection staff,string code) => Call(staff,() => AskForReportDetails(staff,code,false));
        void ReviewedDetails(Connection claimant,string code,bool french,bool accepted)
        {
            var request = Guid.NewGuid();
            var offset = detailsResults.Count;
            var history = reportHistory.ToArray();
            ConfirmReportDetails(claimant,code,french,request);
            Check(detailsResults.Skip(offset).Single() == (claimant,claimant.Id,request,accepted)
                && Rpc.Recipient == null && history.SequenceEqual(reportHistory),
                "private details outcome follows the original claim without history changes");
        }
        string RefusedDetails(string code) => Call(reader,() => ReviewedDetails(reader,code,false,false));
        void Prompt(string code,bool french,Connection claimant = null,Connection reporter = null,bool reviewed = false)
        {
            claimant ??= reader;
            reporter ??= author;
            Time.NowDouble += 0.25;
            var before = reportReplies.Count;
            if (reviewed) ReviewedDetails(claimant,code,french,true);
            else AskForReportDetails(claimant,code,french);
            var question = french ? $"Pouvez-vous ajouter une précision à votre signalement ? ID {code}"
                : $"Could you add a clarification to your report? ID {code}";
            var confirmation = french ? "Précision demandée." : "Clarification requested.";
            Check(Rpc.Recipient == null && reportReplies.Count == before + 2
                && reportReplies[before] == (reporter,reporter.Id,question,Guid.Empty)
                && reportReplies[before+1] == (claimant,claimant.Id,confirmation,Guid.Empty),
                "fixed prompt goes only to the author and private confirmation only to claimant");
        }
        Check(Ask(reader,requestId) == cannotAsk && ClaimOpen(reader,requestedCase.Id) == "Report claimed."
            && Ask(resolver,requestId) == cannotAsk && !requestedCase.DetailsRequested,
            "only the active claimant can prompt");
        string PendingDetails(Connection who,bool french = false) =>
            Call(who,() => ShowPendingReportDetails(who,1,french));
        const string noPending = "No pending clarification requests on this page.";
        string Awaiting(Connection who,int page = 1,bool french = false) =>
            Call(who,() => ReadAwaitingClaimsPage(who,page,french));
        void DetailPage(Connection who,string first,int page = 1)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var before = (reportReplies.Count,replies.Count,reports.Count,ownReceiptState);
            var rows = Enumerable.Range(1,reports.Count).Select(i => reports.AtPage(i))
                .Select(row => (Row:row,row.Claim,row.DetailsPending)).ToArray();
            ownChoices.Clear();
            ShowPendingReportDetails(who,page,false,nonce);
            Check((first == null ? ownChoices.Count == 0 : ownChoices.Single() == (who,who.Id,nonce,first,"",""))
                && before == (reportReplies.Count,replies.Count,reports.Count,ownReceiptState) && Rpc.Recipient == null
                && rows.All(row => ReferenceEquals(row.Claim,row.Row.Claim) && row.DetailsPending == row.Row.DetailsPending),
                "only current author can choose a live unanswered request without claiming or pruning");
        }
        var beforeInvalidPrompt = (reportReplies.Count,detailsResults.Count);
        Time.NowDouble += 0.25;
        ConfirmReportDetails(reader,requestId,false,Guid.Empty);
        ConfirmReportDetails(new Connection { Id = reader.Id, SteamId = reader.SteamId },requestId,false,Guid.NewGuid());
        Check(beforeInvalidPrompt == (reportReplies.Count,detailsResults.Count) && !requestedCase.DetailsRequested,
            "empty request and replaced reviewer cannot prompt or receive a result");
        Prompt(requestId,false,reviewed:true);
        DetailPage(author,requestId);
        DetailPage(author,"",2);
        DetailPage(target,"");
        DetailPage(new Connection { Id = author.Id, SteamId = author.SteamId },null);
        detailInvalidations.Clear();
        staffInvalidations.Clear();
        FileSystem.Data[ReportConfig.Path] = "{";
        ReloadReportPolicy(host);
        Check(detailInvalidations.Count == 0 && staffInvalidations.Count == 0,"failed reload retains personal and staff selections");
        FileSystem.Data[ReportConfig.Path] = "{}";
        var freshDetailRequest = Guid.NewGuid();
        ownChoices.Clear();
        duringDetailInvalidation = recipient =>
        {
            if (recipient != author.Id) return;
            Time.NowDouble += 0.25;
            ShowPendingReportDetails(author,1,false,freshDetailRequest);
        };
        try { ReloadReportPolicy(host); }
        finally { duringDetailInvalidation = null; }
        // The earlier empty personal help page also registered reader, independently of staff grants.
        Check(detailInvalidations.Count == 3 && detailInvalidations.Contains((author,author.Id))
            && detailInvalidations.Contains((reader,reader.Id)) && detailInvalidations.Contains((target,target.Id))
            && staffInvalidations.Count == 0
            && ownChoices.Single() == (author,author.Id,freshDetailRequest,requestId,"","") && Rpc.Recipient == null,
            "successful policy reload retires only private detail snapshots and permits a nested read");
        detailInvalidations.Clear();
        ReloadReportPolicy(host);
        ReloadReportPolicy(host);
        Check(detailInvalidations.Single() == (author,author.Id) && staffInvalidations.Count == 0 && Rpc.Recipient == null,
            "nested registration survives its original reload and is retired once on the next");
        Check(PendingDetails(author) == $"Pending clarification requests 1/1\n{requestId}"
            && PendingDetails(target) == noPending && PendingDetails(reader) == noPending,
            "only current author sees the pending reference without reason or identities");
        var promptClaim = requestedCase.Claim;
        var promptReplacement = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],RealTime.NowDouble);
        var promptResults = detailsResults.Count;
        var promptHistory = reportHistory.ToArray();
        Rpc.OnNextRecipient = _ => Rpc.OnNextRecipient = viewer =>
        {
            Check(viewer == reader,"details result targets the original reviewer");
            requestedCase.Claim = promptReplacement;
        };
        try
        {
            Check(Call(reader,() => ConfirmReportDetails(reader,requestId,false,Guid.NewGuid())) == cannotAsk
                && ReferenceEquals(requestedCase.Claim,promptReplacement) && !promptReplacement.RequestedDetails
                && detailsResults.Count == promptResults && reportHistory.SequenceEqual(promptHistory),
                "reclaimed report receives no previous details receipt or second author prompt");
        }
        finally { Rpc.OnNextRecipient = null; requestedCase.Claim = promptClaim; }
        Check(requestedCase.DetailsPending && RefusedDetails(requestId) == cannotAsk
            && Progress(author,requestId) == "A clarification has been requested for your report."
            && ClaimOpen(reader,requestedCase.Id,true) == "Report claim released."
            && !requestedCase.DetailsPending && Progress(author,requestId) == openStatus && PendingDetails(author) == noPending
            && ClaimOpen(resolver,requestedCase.Id) == "Report claimed." && Ask(resolver,requestId) == cannotAsk,
            "release retires pending status without granting a second prompt");
        DetailPage(author,"");
        var answerCase = reports.AtPage(3);
        var answerId = answerCase.Id.ToString("N");
        Check(ClaimOpen(reader,answerCase.Id) == "Report claimed.","claim separate clarification case");
        author.IsActive = false;
        Check(RefusedDetails(answerId) == cannotAsk && !answerCase.DetailsRequested,"offline author cannot be prompted");
        author.IsActive = true;
        FileSystem.Data[ReportConfig.Path] = """{"ShowMyReports":false}""";
        ReloadReportPolicy(host);
        Check(Ask(reader,answerId) == cannotAsk && !answerCase.DetailsRequested
            && PendingDetails(author) == "Reports unavailable.","disabled receipts suppress prompts and personal list");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        string Answers(Connection who,int page = 1,bool french = false) =>
            Call(who,() => ReadAnsweredClaimsPage(who,page,french));
        const string noAnswers = "No answers to your clarification requests on this page.";
        RenewalPolicy("""{"AllowClarifications":false}""");
        Check(RefusedDetails(answerId) == cannotAsk && !answerCase.DetailsRequested
            && Progress(author,answerId) == "Your report is being reviewed.","clarifications off preserves existing review");
        RenewalPolicy("{}");
        Prompt(answerId,true);
        DetailPage(author,answerId);
        RenewalPolicy("""{"AllowClarifications":false}""");
        Check(Clarify(author,answerId,"blocked") == "Report clarifications unavailable."
            && Clarify(author,answerId,"blocked",true) == "Ajout de précisions indisponible."
            && answerCase.DetailsPending && answerCase.Clarification == null
            && Lookup(reader,answerId,answerCase.Id).EndsWith("Clarification pending."),
            "disabling replies keeps the original unanswered request and staff access");
        RenewalPolicy("{}");
        OwnTotals(author,0,1,1,true);
        OwnTotals(author,0,1,1);
        OwnCountRead(target,(2,0));
        OwnCountRead(reader,(0,0));
        var countedClaim = requestedCase.Claim;
        try
        {
            OwnCountRead(author,null,() => requestedCase.Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id]));
            OwnCountRead(author,(0,2));
            OwnCountRead(author,null,() => requestedCase.Claim = null);
            Check(requestedCase.Claim == null && answerCase.DetailsPending,"the read leaves the changed claim and pending question intact");
            OwnCountRead(author,(1,1));
        }
        finally { requestedCase.Claim = countedClaim; }
        OwnCountRead(author,(0,2));
        var claimedReceiptRequest = Guid.NewGuid();
        var claimedReceiptOffset = ownChoices.Count;
        Time.NowDouble += 0.25;
        SendOwnClaimStateChoices(author,1,true,false,claimedReceiptRequest);
        Check(ownChoices.Skip(claimedReceiptOffset).Single() == (author,author.Id,claimedReceiptRequest,requestId,answerId,"")
            && Rpc.Recipient == null && !requestedCase.DetailsPending && answerCase.DetailsPending,
            "claimed picker includes the ordinary claim and pending clarification in submission order");
        OwnTotals(target,2,0,0);
        StaffChoices(answerId,mine:true,answered:false,row:answerCase);
        StaffChoices("",mine:true,answered:true,row:answerCase);
        Check(Awaiting(reader) == $"My pending clarification requests 1/1\n{answerId}"
            && Awaiting(reader,1,true) == $"Mes demandes de précision en attente 1/1\n{answerId}"
            && Awaiting(reader,2) == noPending && Awaiting(resolver) == noPending && Awaiting(author) == denied
            && Answers(reader) == noAnswers,"only the current claimant sees a pending request, excluding released and inherited requests");
        Check(PendingDetails(author,true) == $"Demandes de précision 1/1\n{answerId}",
            "fresh French prompt excludes the released case");
        PreviewRelease(0,answeredOnly:true);
        var unansweredReview = PreviewRelease(1,helpOnly:true);
        var originalAnswerClaim = answerCase.Claim;
        Check(Progress(author,answerId,true) == "Une précision est demandée pour votre signalement."
            && Lookup(reader,answerId,answerCase.Id).EndsWith("\nClarification pending.")
            && !ReadGranted(3).Contains("Clarification pending.")
            && Clarify(target,answerId,"wrong") == refused && Clarify(author,answerId[..8],"short") == refused
            && answerCase.DetailsPending,"foreign and abbreviated receipts leave the original prompt pending");
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,author) && answerCase.DetailsPending,"pending page targets the original reporter");
            Time.NowDouble += 0.25;
            SubmitReportClarification(author,answerId,"exact",false);
        };
        try
        {
            // PendingDetails requires one private reply. Only the nested answer may produce it.
            Check(PendingDetails(author,true) == "Clarification added to your report."
                && Rpc.OnNextRecipient == null && answerCase.Clarification == "exact"
                && ReferenceEquals(answerCase.Claim,originalAnswerClaim),
                "answering during delivery suppresses the stale page and preserves the exact clarification receipt");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(!answerCase.DetailsPending && PendingDetails(author,true) == "Aucune demande de précision sur cette page."
            && Progress(author,answerId) == "Your report is being reviewed."
            && Lookup(reader,answerId,answerCase.Id).EndsWith("\nClarification request answered.\nClarification: exact")
            && RefusedDetails(answerId) == cannotAsk,"only exact author clarification retires the prompt");
        DetailPage(author,"");
        Check(Call(reader,() => ConfirmClaimRelease(reader,unansweredReview,true)) == "Prises en charge annulées : 0"
            && ReferenceEquals(answerCase.Claim,originalAnswerClaim),"an answer arriving during review protects the current claim");
        RenewalPolicy("""{"AllowClarifications":false}""");
        Check(Lookup(reader,answerId,answerCase.Id).EndsWith("Clarification: exact"),
            "disabling new clarifications preserves the recorded answer");
        RenewalPolicy("{}");
        OwnTotals(author,0,2,0);
        var beforeAnswers = reportHistory.ToArray();
        StaffChoices("",mine:true,answered:false,row:answerCase);
        StaffChoices(answerId,mine:true,answered:true,row:answerCase);
        Check(Awaiting(reader) == noPending && Awaiting(reader,1,true) == "Aucune demande de précision en attente sur cette page."
            && Answers(reader) == $"My answered clarification requests 1/1\n{answerId}"
            && Answers(reader,1,true) == $"Réponses à mes demandes de précision 1/1\n{answerId}"
            && Answers(reader,2) == noAnswers && Answers(resolver) == noAnswers && Answers(author) == denied
            && reportHistory.SequenceEqual(beforeAnswers),"only the requester sees the answered ID without history or selection changes");
        PreviewRelease(0,helpOnly:true);
        AbandonClaimRelease(reader,PreviewRelease(1));
        Check(ClaimOpen(reader,waitingIds[1]) == "Report claimed.","add one eligible help claim");
        var oldAnswered = PreviewRelease(1,answeredOnly:true);
        var onlyHelp = PreviewRelease(1,helpOnly:true);
        var priorScopeReplies = reportReplies.Count;
        ConfirmClaimRelease(reader,oldAnswered,false);
        Check(reportReplies.Count == priorScopeReplies && ReferenceEquals(answerCase.Claim,originalAnswerClaim),
            "switching to help-only retires the answered token without consuming the new scope");
        var peerClaim = requestedCase.Claim;
        Check(ClaimOpen(reader,waitingIds[3]) == "Report claimed.","claim another case after the help snapshot");
        var laterHelp = reports.AtPage(4).Claim;
        Check(Call(reader,() => ConfirmClaimRelease(reader,onlyHelp,false)) == "Claims released: 1"
            && reports.AtPage(2).Claim == null && ReferenceEquals(answerCase.Claim,originalAnswerClaim)
            && ReferenceEquals(requestedCase.Claim,peerClaim) && ReferenceEquals(reports.AtPage(4).Claim,laterHelp),
            "help release preserves answered, peer and later claims");
        var replacedCase = reports.AtPage(4);
        var replacedCode = replacedCase.Id.ToString("N");
        var beforeReclaim = reportReplies.Count;
        afterReportReply = () => replacedCase.Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id]);
        Time.NowDouble += 0.25;
        ReviewedDetails(reader,replacedCode,false,false);
        Check(afterReportReply == null && laterHelp.RequestedDetails && replacedCase.DetailsRequested
            && !ReferenceEquals(replacedCase.Claim,laterHelp) && !replacedCase.DetailsPending
            && reportReplies.Skip(beforeReclaim).Single() == (target,target.Id,
                $"Could you add a clarification to your report? ID {replacedCode}",Guid.Empty)
            && RefusedDetails(replacedCode) == cannotAsk,
            "same-owner reclaim during the single author prompt cannot inherit or repeat the request");
        Reload(roles);
        Check(Answers(reader) == denied && Answers(resolver) == denied,"answered claims require both current grants");
        Reload(dual);
        Check(Answers(reader) == noAnswers && ClaimOpen(resolver,answerCase.Id) == "Report claimed."
            && Answers(resolver) == noAnswers,"restored grants and a new claimant cannot inherit a prior request");
        afterReportReply = () => Check(reports.Resolve(waitingIds[0]),"retire receipt during help feedback");
        Check(ReviewedHelp(author,waitingIds[0].ToString("N"),false,false) == "You no longer need help. Your report remains open."
            && afterReportReply == null,"retired receipt cannot return a successful help result");
        foreach (var key in waitingIds.Skip(1)) Check(reports.Resolve(key),"remove unclaimed paging fixture");
        string Alerts(Connection who,bool enabled,bool french = false) =>
            Call(who,() => ChangeReportResolutionAlerts(who,enabled,french));
        const string resolutionOff = "Resolution alerts off for this session.";
        void Preference(Connection who,bool? expected)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var before = reportReplies.Count;
            var subscriptions = resolutionAlerts.ToArray();
            resolutionPreferences.Clear();
            SendResolutionPreference(who,Guid.Empty);
            SendResolutionPreference(who,nonce);
            var repeat = Guid.NewGuid();
            SendResolutionPreference(who,repeat);
            Check((expected.HasValue ? resolutionPreferences.SequenceEqual(
                    [(who,who.Id,nonce,expected.Value),(who,who.Id,repeat,expected.Value)])
                    : resolutionPreferences.Count == 0) && Rpc.Recipient == null && reportReplies.Count == before
                && resolutionAlerts.SequenceEqual(subscriptions),"private effective preference leaves enrollment unchanged");
        }
        void DetailedResolution(Connection who,bool allowed,bool enrolled,bool french,bool replace = false)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var output = (reportReplies.Count,replies.Count,resolutionPreferences.Count,ownReceiptState);
            var subscriptions = resolutionAlerts.ToArray();
            resolutionStatuses.Clear();
            if (replace) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who),"detailed resolution status selects its original reader");
                resolutionAlerts[who.Id] = resolutionAlerts[who.Id] with { };
            };
            try
            {
                SendResolutionStatus(who,Guid.Empty);
                SendResolutionStatus(who,nonce);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && output == (reportReplies.Count,replies.Count,resolutionPreferences.Count,ownReceiptState)
                    && resolutionAlerts.SequenceEqual(subscriptions)
                    && (replace ? resolutionStatuses.Count == 0
                        && !ReferenceEquals(resolutionAlerts[who.Id],subscriptions.Single(row => row.Key == who.Id).Value)
                        : resolutionStatuses.Single() == (who,who.Id,nonce,allowed,enrolled,french)),
                    "private detailed status masks hidden preferences and rejects replaced enrollment without fallback");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        string ResolutionStatus(Connection who,bool french = false) =>
            Call(who,() => ShowReportResolutionAlerts(who,french));
        string OpenForAlert(Connection who,Connection against,double advance = 31)
        {
            RealTime.NowDouble += advance;
            var receipt = Call(who,() => SubmitReport(who,against.SteamId.Value.ToString(),"private alert reason"));
            var code = reports.AtPage(reports.Count).Id.ToString("N");
            Check(receipt == $"Report received. ID {code}","new private alert fixture");
            return code;
        }
        void ReviewedResolution(string code,string outcome,bool accepted)
        {
            var nonce = Guid.NewGuid();
            var offset = resolutionResults.Count;
            ConfirmReportResolution(resolver,code,outcome,false,nonce);
            Check(resolutionResults.Skip(offset).Single() == (resolver,resolver.Id,nonce,accepted)
                && Rpc.Recipient == null,"only the acting reviewer receives the correlated resolution result");
        }
        void CloseWithAlert(Connection who,string code,bool french)
        {
            var prior = reportReplies.Count;
            Time.NowDouble += 0.25;
            ReviewedResolution(code,"generic",true);
            var message = french ? "Votre signalement a été résolu. ID " : "Your report has been resolved. ID ";
            Check(reportReplies.Count == prior+2 && Rpc.Recipient == null
                && reportReplies[prior] == (resolver,resolver.Id,"Report resolved.",Guid.Empty)
                && reportReplies.Last() == (who,who.Id,message+code,Guid.Empty)
                && Resolve(resolver,code) == "No matching open report.",
                "one private localized ID-only alert, independent of staff reply and repeated resolution");
        }
        string ForPlayer(Connection who,string subject,bool french = false) =>
            Call(who,() => ShowMyReportsForPlayer(who,subject,french));
        var subjectId = reader.SteamId.Value.ToString();
        var earlierOwn = OpenForAlert(author,reader);
        var latestOwn = OpenForAlert(author,reader);
        var otherLatest = OpenForAlert(target,reader,0);
        var subjectHistory = reportHistory.ToArray();
        reader.IsActive = false;
        try
        {
            Check(ForPlayer(author,subjectId) == $"My open reports for this player: 2 | Latest receipt: {latestOwn}"
                && ForPlayer(target,subjectId,true) == $"Mes signalements ouverts pour ce joueur : 1 | Dernière référence : {otherLatest}"
                && ForPlayer(resolver,subjectId) == "My open reports for this player: 0"
                && ForPlayer(author,targetId,true) == "Mes signalements ouverts pour ce joueur : 0",
                "an offline subject and tied submissions disclose only the current author's matching open receipts");
            const string badSubject = "Enter another player's exact SteamID64.";
            Check(ForPlayer(author,"0"+subjectId) == badSubject && ForPlayer(author,author.SteamId.Value.ToString()) == badSubject,
                "noncanonical and self lookups cannot expose a receipt");
            var beforeStale = reportReplies.Count;
            Time.NowDouble += 0.25;
            ShowMyReportsForPlayer(new Connection { Id = author.Id, SteamId = author.SteamId },subjectId,false);
            Check(reportReplies.Count == beforeStale && reports.Count == 3 && reportHistory.SequenceEqual(subjectHistory),
                "a recycled caller cannot read receipts and lookups leave the queue and history intact");
        }
        finally { reader.IsActive = true; }
        void RetireOwnPage(bool withdrawn,Action retire)
        {
            var feedbackBeforeTurnover = (reportReplies.Count,replies.Count,ownChoices.Count,ownReceiptState);
            Time.NowDouble += 0.25;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,author),"receipt page targets the author");
                retire();
            };
            try
            {
                if (withdrawn) ShowOwnRetainedReports(author,1,false,true,Guid.NewGuid());
                else ShowOwnReportReceipts(author,1,false,Guid.NewGuid());
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && feedbackBeforeTurnover == (reportReplies.Count,replies.Count,ownChoices.Count,ownReceiptState),
                    "receipt turnover suppresses the captured IDs without substituting the next page");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        RetireOwnPage(false,() => Check(reports.Resolve(Guid.ParseExact(latestOwn,"N")),"close the newest report at delivery"));
        OwnChoices(author,1,earlierOwn);
        Check(ForPlayer(author,subjectId) == $"My open reports for this player: 1 | Latest receipt: {earlierOwn}"
            && reports.Count == 2,"closing the newest own receipt falls back to the earlier one without revealing another author");
        var subjectOutput = (reportReplies.Count,replies.Count,ownReceiptState);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,author) && reports.Resolve(Guid.ParseExact(earlierOwn,"N")),
                "close the last matching personal report at the author's delivery boundary");
        };
        try
        {
            ShowMyReportsForPlayer(author,subjectId,true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && reports.Count == 1
                && subjectOutput == (reportReplies.Count,replies.Count,ownReceiptState) && reportHistory.SequenceEqual(subjectHistory),
                "retired personal count and latest receipt stay private without a fallback or selection");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(ForPlayer(author,subjectId,true) == "Mes signalements ouverts pour ce joueur : 0"
            && ForPlayer(target,subjectId) == $"My open reports for this player: 1 | Latest receipt: {otherLatest}"
            && reports.Resolve(Guid.ParseExact(otherLatest,"N")),
            "fresh subject lookup excludes the other author's still-open receipt");
        Check(ResolutionStatus(author) == resolutionOff,"reading personal status cannot opt in");
        DetailedResolution(author,true,false,false);
        Preference(author,false);
        var genericCode = OpenForAlert(author,target);
        void RetireResolution(string expectedText)
        {
            var before = resolutionResults.Count;
            var originalResolver = sessions[resolver.Id];
            var replacementResolver = new Session { Owner = resolver };
            afterReportReply = () => Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,resolver),"resolution result enters the original reviewer filter");
                sessions[resolver.Id] = replacementResolver;
            };
            try
            {
                Check(Call(resolver,() => ConfirmReportResolution(resolver,genericCode,"generic",false,Guid.NewGuid())) == expectedText
                    && ReferenceEquals(sessions[resolver.Id],replacementResolver) && resolutionResults.Count == before,
                    "reviewer turnover after private feedback suppresses the typed resolution outcome");
            }
            finally
            {
                sessions[resolver.Id] = originalResolver;
                afterReportReply = null;
                Rpc.OnNextRecipient = null;
            }
        }
        RetireResolution("Report resolved.");
        RetireResolution("No matching open report.");
        Check(reports.Count == 0 && reportHistory.Count(entry => entry.ReportId == Guid.ParseExact(genericCode,"N")
            && entry.Action == ReportChange.Resolved) == 1,"late reviewer loss preserves one default silent resolution");
        Check(Alerts(author,true,true) == "Avis de résolution activés pour cette session."
            && Alerts(target,true) == "Resolution alerts on for this session.","independent session alert languages");
        var otherEnrollment = resolutionAlerts[target.Id];
        foreach (var enableFirst in new[] { true,false })
        {
            var priorOutput = (replies.Count,resolutionPreferences.Count);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,author) && (enableFirst
                    ? resolutionAlerts[author.Id].French == false : !resolutionAlerts.ContainsKey(author.Id)),
                    "the first enrollment change commits before its private confirmation");
                Time.NowDouble += 0.25;
                ChangeReportResolutionAlerts(author,true,true);
            };
            try
            {
                Check(Alerts(author,enableFirst) == "Avis de résolution activés pour cette session."
                    && Rpc.OnNextRecipient == null && resolutionAlerts[author.Id].French
                    && ReferenceEquals(otherEnrollment,resolutionAlerts[target.Id])
                    && priorOutput == (replies.Count,resolutionPreferences.Count)
                    && ownReceiptState == (author,author.Id,Guid.Empty,false),
                    "only the later French enrollment confirms, including when replacing a withdrawal");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        var priorEnrollment = resolutionAlerts[author.Id];
        var equalEnrollment = priorEnrollment with { };
        var preferenceOutput = (reportReplies.Count,replies.Count,resolutionPreferences.Count,ownReceiptState);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,author) && ReferenceEquals(resolutionAlerts[author.Id],priorEnrollment),
                "personal alert status selects the original enrollment");
            resolutionAlerts[author.Id] = equalEnrollment;
        };
        try
        {
            ShowReportResolutionAlerts(author,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && ReferenceEquals(resolutionAlerts[author.Id],equalEnrollment)
                && preferenceOutput == (reportReplies.Count,replies.Count,resolutionPreferences.Count,ownReceiptState),
                "value-equal reenrollment retires the previous status without overwriting its replacement");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(ResolutionStatus(author) == "Resolution alerts on in French."
            && ReferenceEquals(resolutionAlerts[author.Id],equalEnrollment)
            && ResolutionStatus(target,true) == "Avis de résolution activés en anglais.",
            "status language does not change either author's delivery preference");
        void RetireReporterRead(Action<Guid> read)
        {
            var original = sessions[author.Id];
            var replacement = new Session { Owner = author };
            var subscriptions = resolutionAlerts.ToArray();
            var before = (reporterOptions.Count,resolutionPreferences.Count,reportReplies.Count,replies.Count);
            Time.NowDouble += 0.25;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,author),"reporter read targets the enrolled author");
                sessions[author.Id] = replacement;
            };
            try
            {
                read(Guid.NewGuid());
                Check(ReferenceEquals(sessions[author.Id],replacement) && Rpc.Recipient == null
                    && before == (reporterOptions.Count,resolutionPreferences.Count,reportReplies.Count,replies.Count)
                    && resolutionAlerts.SequenceEqual(subscriptions),
                    "replacement admission cannot receive reporter settings or change enrollment");
            }
            finally { Rpc.OnNextRecipient = null; sessions[author.Id] = original; }
        }
        RetireReporterRead(token => SendReporterOptions(author,token));
        RetireReporterRead(token => SendResolutionPreference(author,token));
        Preference(author,true);
        DetailedResolution(author,true,true,true,replace:true);
        DetailedResolution(author,true,true,true);
        DetailedResolution(target,true,true,false);
        CloseWithAlert(author,OpenForAlert(author,target),true);
        CloseWithAlert(target,OpenForAlert(target,author),false);
        var categorized = OpenForAlert(author,target);
        var categoryKey = Guid.ParseExact(categorized,"N");
        string Categorize(Connection who,string category) =>
            Call(who,() => CloseReportWithOutcome(who,categorized,category,false));
        const string needClaim = "You must claim this report first.";
        Check(Categorize(reader,"handled") == needClaim && ClaimOpen(reader,categoryKey) == "Report claimed."
            && Categorize(resolver,"duplicate") == needClaim && Categorize(reader,"Handled") == "Invalid report outcome."
            && Categorize(reader,"unspecified") == "Invalid report outcome."
            && ClaimOpen(reader,categoryKey,true) == "Report claim released." && Categorize(reader,"handled") == needClaim
            && ClaimOpen(resolver,categoryKey) == "Report claimed." && Categorize(reader,"duplicate") == needClaim,
            "category closure requires the exact live claim and a supported literal outcome");
        var categoryReplies = reportReplies.Count;
        Time.NowDouble += 0.25;
        ReviewedResolution(categorized,"duplicate",true);
        Check(reportReplies.Count == categoryReplies+2 && Rpc.Recipient == null
            && reportReplies[categoryReplies] == (resolver,resolver.Id,"Report resolved.",Guid.Empty)
            && reportReplies.Last() == (author,author.Id,$"Votre signalement a été résolu. ID {categorized} | Doublon",Guid.Empty)
            && Call(resolver,() => ReviewedResolution(categorized,"duplicate",false)) == "No matching open report."
            && Closed(author).Contains(categorized + " | Duplicate") && !Closed(target).Contains(categorized)
            && Trail(reader,categorized).Contains("Resolved | Duplicate | " + categorized)
            && reportHistory.Count(entry => entry.ReportId == categoryKey && entry.Action == ReportChange.Resolved) == 1,
            "one category reaches only the author receipt, opted-in alert and authorized exact trail");
        var suppressedCode = OpenForAlert(author,target);
        FileSystem.Data[ReportConfig.Path] = """{"ShowMyReports":false}""";
        ReloadReportPolicy(host);
        Check(ResolutionStatus(author,true) == "Avis de résolution désactivés par le serveur."
            && ResolutionStatus(target) == "Resolution alerts disabled by the server.",
            "disabled personal policy hides both subscription languages");
        Preference(author,false);
        DetailedResolution(author,false,false,false);
        OwnCountRead(author,null);
        Check(Resolve(resolver,suppressedCode) == "Report resolved."
            && Alerts(author,true) == "Resolution alerts unavailable."
            && Alerts(author,false,true) == "Avis de résolution désactivés.","policy suppresses delivery but permits withdrawal");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        Check(Resolve(resolver,OpenForAlert(author,target)) == "Report resolved.","policy restoration does not undo opt-out");
        Check(ResolutionStatus(author) == resolutionOff,"restored policy preserves personal opt-out");
        var disconnectedCode = OpenForAlert(target,author);
        var previousTarget = target;
        Leave(target);
        target = Join(target.SteamId.Value,target.Id);
        Preference(previousTarget,null);
        Preference(target,false);
        var staleStatusCount = reportReplies.Count;
        Time.NowDouble += 0.25;
        ShowReportResolutionAlerts(previousTarget,false);
        Check(reportReplies.Count == staleStatusCount && ResolutionStatus(target) == resolutionOff,
            "a retired session receives nothing and its replacement starts unsubscribed");
        Check(Resolve(resolver,disconnectedCode) == "Report resolved." && !resolutionAlerts.ContainsKey(target.Id),
            "recycled connection inherits no alert enrollment");
        Check(Progress(author,genericCode) == $"Your report has been resolved. ID {genericCode}"
            && Progress(author,categorized) == $"Your report has been resolved. ID {categorized} | Duplicate"
            && Progress(author,categorized,true) == $"Votre signalement a été résolu. ID {categorized} | Doublon"
            && Progress(target,categorized) == unavailable,"opted-out author can recover only their own exact outcome");
        foreach (var (code,en,fr) in new[] { ("handled","Handled","Traité"), ("no_action","No action","Sans suite") })
        {
            var key = OpenForAlert(author,target);
            Check(ClaimOpen(reader,Guid.ParseExact(key,"N")) == "Report claimed."
                && Call(reader,() => CloseReportWithOutcome(reader,key,code,false)) == "Report resolved."
                && Progress(author,key) == $"Your report has been resolved. ID {key} | {en}"
                && Progress(author,key,true) == $"Votre signalement a été résolu. ID {key} | {fr}",
                "private exact outcome without alert enrollment " + code);
        }
        Reload(auditOnly);
        RecordReportAction(ReportChange.Withdrawn,Guid.NewGuid());
        var mixedWindow = reportHistory.ToArray();
        var claimCount = mixedWindow.Count(row => row.Action == ReportChange.Claimed);
        var releaseCount = mixedWindow.Count(row => row.Action == ReportChange.Released);
        var totalClosed = mixedWindow.Count(row => row.Action == ReportChange.Resolved);
        var withdrawalCount = mixedWindow.Count(row => row.Action == ReportChange.Withdrawn);
        AuditCounts((claimCount,releaseCount,totalClosed,withdrawalCount),eachOutcome:1);
        Check(totalClosed > 3 && Audit(reader) == $"Report audit | Claims: {claimCount} | Releases: {releaseCount} | Resolutions: {totalClosed} | Withdrawals: {withdrawalCount}\nHandled: 1 | Duplicates: 1 | No action: 1\nLast 64 actions in this scene only. History is not saved."
            && Audit(reader,true) == $"Audit des signalements | Prises en charge : {claimCount} | Prises en charge annulées : {releaseCount} | Résolutions : {totalClosed} | Retraits : {withdrawalCount}\nTraités : 1 | Doublons : 1 | Sans suite : 1\n64 dernières actions de cette scène uniquement. Aucun historique sauvegardé."
            && Audit(resolver) == "Audit access denied." && Progress(reader,categorized) == unavailable
            && reportHistory.SequenceEqual(mixedWindow),"aggregate audit counts generic closures only in total and exposes no case or author");
        Reload(dual);
        string Take(Connection who,string token,Guid selected = default,bool french = false) =>
            Call(who,() => TakeOldestReport(who,token,french),selected,who == resolver ? resolver : reader);
        var emptyToken = Guid.NewGuid().ToString("N");
        const string emptyTake = "No unclaimed open reports at the time of this request.";
        Check(reports.Count == 0 && Take(reader,emptyToken) == emptyTake,"empty take has no typed case");
        Check(TakeHelp(reader,emptyToken,french:true) == "Référence déjà utilisée pour une autre demande.",
            "ordinary receipt cannot be replayed as a help claim");
        var receiptBook = oldestReceipts[reader.Id].Results;
        var savedReceipts = receiptBook.ToArray();
        try
        {
            while (receiptBook.Count < OldestReceiptLimit - 1) receiptBook.Add(Guid.NewGuid(),default);
            var lastHelpToken = Guid.NewGuid().ToString("N");
            const string fullBook = "Session limit reached. Claim by exact report ID.";
            Check(TakeHelp(reader,lastHelpToken) == "No unclaimed requests for help at the time of this request."
                && receiptBook.Count == OldestReceiptLimit && Take(reader,Guid.NewGuid().ToString("N")) == fullBook
                && TakeHelp(reader,Guid.NewGuid().ToString("N")) == fullBook && Take(reader,emptyToken) == emptyTake,
                "help and ordinary requests share the last receipt slot and retain prior results");
        }
        finally
        {
            receiptBook.Clear();
            foreach (var item in savedReceipts) receiptBook.Add(item.Key,item.Value);
        }
        RealTime.NowDouble += 31;
        Check(File("first tied case").StartsWith("Report received.") &&
            Call(target,() => SubmitReport(target,author.SteamId.Value.ToString(),"second tied case")).StartsWith("Report received."),
            "two authors file before either staff member takes a case");
        var oldest = reports.AtPage(1);
        var following = reports.AtPage(2);
        var sharedToken = Guid.NewGuid().ToString("N");
        var priorTake = reportHistory.ToArray();
        Check(oldest.SubmittedAt == following.SubmittedAt && Take(reader,emptyToken) == emptyTake
            && Take(author,sharedToken) == denied && Take(reader,Guid.Empty.ToString("N")) == "Invalid request reference."
            && Take(reader,Guid.NewGuid().ToString("D"),french:true) == "Référence de demande invalide."
            && oldest.Claim == null && following.Claim == null && reportHistory.SequenceEqual(priorTake),
            "empty retry, denied caller and malformed requests leave the tied queue untouched");
        Check(Take(reader,sharedToken,oldest.Id) == $"Report claimed: {oldest.Id:N}"
            && Take(reader,sharedToken,oldest.Id,true) == $"Signalement pris en charge : {oldest.Id:N}"
            && following.Claim == null && Take(resolver,sharedToken,following.Id) == $"Report claimed: {following.Id:N}"
            && ReferenceEquals(oldest.Claim?.Admission,sessions[reader.Id])
            && ReferenceEquals(following.Claim?.Admission,sessions[resolver.Id])
            && reportHistory.Count(row => row.Action == ReportChange.Claimed && (row.ReportId == oldest.Id || row.ReportId == following.Id)) == 2,
            "tied submissions go to distinct staff in order with one audit row per claim despite nonce reuse");
        Check(Take(reader,Guid.NewGuid().ToString("N")) == emptyTake && ClaimOpen(reader,oldest.Id,true) == "Report claim released.",
            "a second deliberate take cannot displace either staff member");
        var releasedHistory = reportHistory.ToArray();
        Check(Take(reader,sharedToken) == $"Request already processed for report {oldest.Id:N}."
            && oldest.Claim == null && reportHistory.SequenceEqual(releasedHistory)
            && Resolve(resolver,following.Id.ToString("N")) == "Report resolved."
            && Take(resolver,sharedToken,french:true) == $"Demande déjà traitée pour le signalement {following.Id:N}."
            && oldest.Claim == null,"released and resolved retries return history without selection or reassignment");
        Reload(roles);
        Check(Take(reader,sharedToken) == denied,"permission withdrawal precedes receipt replay");
        Reload(dual);
        Leave(reader);
        reader = Join(reader.SteamId.Value,reader.Id);
        Check(Take(reader,sharedToken,oldest.Id) == $"Report claimed: {oldest.Id:N}"
            && Resolve(reader,oldest.Id.ToString("N")) == "Report resolved." && reports.Count == 0,
            "replacement admission starts a fresh receipt scope");
        string Subscribe(Connection who,bool enabled = true,bool french = false) =>
            Call(who,() => ChangeStaffQueueAlerts(who,enabled,french));
        string QueueStatus(Connection who,bool french = false) => Call(who,() => ShowStaffQueueAlerts(who,french));
        void StaffAlertRead(Connection who,(int Queue,int Answers,int Review)? expected,bool revoke = false)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var output = (reportReplies.Count,replies.Count,staffInbox.Count,ownReceiptState);
            staffAlertSnapshots.Clear();
            if (revoke) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who) && access.Has(who,"drn.reports.read"),
                    "staff snapshot enters the authorized reader filter");
                Reload("{}");
            };
            try
            {
                SendStaffAlertSnapshot(who,Guid.Empty);
                SendStaffAlertSnapshot(who,nonce);
                Check(Rpc.Recipient == null && Rpc.OnNextRecipient == null
                    && output == (reportReplies.Count,replies.Count,staffInbox.Count,ownReceiptState)
                    && (expected is { } codes
                        ? staffAlertSnapshots.Single() == (who,who.Id,nonce,codes.Queue,codes.Answers,codes.Review)
                        : staffAlertSnapshots.Count == 0)
                    && (!revoke || (!access.Has(who,"drn.reports.read") && !staffSnapshotAdmissions.ContainsKey(who.Id))),
                    "only an authorized current reviewer receives one private staff snapshot without text or case selection");
            }
            finally { Rpc.OnNextRecipient = null; if (revoke) Reload(roles); }
        }
        string NotificationStatus(Connection who,bool french = false) =>
            Call(who,() => ShowStaffNotificationStatus(who,french));
        void QueueDelivery(Connection subscriber = null,bool french = false,Connection reporter = null)
        {
            var count = staffInbox.Count;
            var reference = reporter == null ? OpenForAlert(author,target) : OpenForAlert(reporter,author,0);
            Check(staffInbox.Count == count + (subscriber is null ? 0 : 1)
                && (subscriber is null || staffInbox.Last() == (subscriber,french
                    ? "Un nouveau signalement attend une prise en charge." : "A new report is waiting for review."))
                && reports.Count == 1 && reports.AtPage(1).Claim == null,
                "only the subscribed reader receives one generic private hint without a case selection");
            Check(reports.Resolve(Guid.ParseExact(reference,"N")),"clear the unclaimed alert fixture");
        }
        const string subscribed = "Queue alerts on for this session.";
        const string queueDenied = "Queue alerts unavailable.";
        Check(staffInbox.Count == 0 && Subscribe(author) == queueDenied,"no alerts by default or for unauthorized reporters");
        QueueDelivery();
        Check(Subscribe(resolver,french:true) == "Alertes de file activées pour cette session.",
            "explicit French session opt-in");
        QueueDelivery(resolver,true);
        var firstHintAt = RealTime.NowDouble;
        RealTime.NowDouble = firstHintAt + 4.99;
        Check(QueueStatus(resolver) == "Queue alerts on in French." && staffInbox.Count == 1,
            "English status reads preserve French delivery without sending a hint");
        QueueDelivery(reporter:target);
        RealTime.NowDouble = firstHintAt + 5;
        QueueDelivery(resolver,true,reader);
        RealTime.NowDouble += 31;
        Check(File(" ").StartsWith("Check the other") && staffInbox.Count == 2,"rejected submission sends no hint");
        var notificationOutput = (reportReplies.Count,replies.Count,staffInbox.Count,ownReceiptState);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver) && Rp.Server.HasStaffCapability(resolver,"drn.reports.read")
                && queueAlerts[resolver.Id].French,"notification status selects the current French subscriber");
            Reload(roles);
        };
        try
        {
            ShowStaffNotificationStatus(resolver,true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && !Rp.Server.HasStaffCapability(resolver,"drn.reports.read")
                && notificationOutput == (reportReplies.Count,replies.Count,staffInbox.Count,ownReceiptState),
                "loss of read access at delivery suppresses stale alert preferences without fallback or notification");
        }
        finally { Rpc.OnNextRecipient = null; }
        QueueDelivery();
        QueueRead(resolver,0,0,0,-1,revoked:true);
        Check(QueueStatus(resolver) == denied && Subscribe(resolver) == queueDenied,"resolve alone cannot subscribe");
        Check(NotificationStatus(resolver) == denied && NotificationStatus(reader) ==
            "Queue alerts: off | Answer alerts: unavailable | Second-review requests: unavailable",
            "read-only staff can inspect queue status while resolve alone cannot read it");
        StaffAlertRead(resolver,null);
        StaffAlertRead(reader,null,revoke:true);
        StaffAlertRead(reader,(1,0,-2));
        Reload(dual);
        QueueDelivery();
        Check(Subscribe(reader) == subscribed,"authorized reader opts in");
        QueueDelivery(reader);
        var withdrawnQueue = queueAlerts[reader.Id];
        var queueHintCount = staffInbox.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && !queueAlerts.ContainsKey(reader.Id),
                "queue opt-out removes the old enrollment before private feedback");
            Time.NowDouble += 0.25;
            ChangeStaffQueueAlerts(reader,true,true);
        };
        try
        {
            Check(Subscribe(reader,false) == "Alertes de file activées pour cette session."
                && !ReferenceEquals(queueAlerts[reader.Id],withdrawnQueue) && queueAlerts[reader.Id].French
                && staffInbox.Count == queueHintCount,
                "nested French resubscription retires the individual off receipt without a queue hint");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(QueueStatus(reader) == "Queue alerts on in French.","the replacement subscription survives the outer opt-out");
        Check(Subscribe(reader,false) == "Queue alerts off.","manual opt-out");
        QueueDelivery();
        Check(Subscribe(reader) == subscribed,"subscribe before policy disable");
        FileSystem.Data[ReportConfig.Path] = """{"AllowStaffQueueAlerts":false}""";
        ReloadReportPolicy(host);
        QueueDelivery();
        Check(QueueStatus(reader) == "Queue alerts disabled by the server." && Subscribe(resolver) == queueDenied,"disabled policy refuses new subscriptions");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        QueueDelivery();
        Check(Subscribe(reader) == subscribed,"fresh opt-in before reconnect");
        Leave(reader);
        reader = Join(reader.SteamId.Value,reader.Id);
        QueueDelivery();
        Check(Subscribe(reader) == subscribed,"replacement admission explicitly opts back in");
        QueueDelivery(reader);
        var enrolledSettings = RpConfig.Current;
        RpConfig.ReloadCommand(host);
        const string sessionOff = "Queue alerts off for this session.";
        Check(!ReferenceEquals(enrolledSettings,RpConfig.Current) && QueueStatus(reader) == sessionOff,
            "a new settings snapshot retires the session subscription on read");
        typeof(RpConfig).GetProperty(nameof(RpConfig.Current)).SetValue(null,enrolledSettings);
        Check(QueueStatus(reader) == sessionOff,"restoring the old snapshot cannot resurrect the subscription");
        QueueDelivery();
        string AnswerAlerts(Connection who,bool enabled,bool french = false) =>
            Call(who,() => ChangeClaimAnswerAlerts(who,enabled,french));
        QueueAlert renewedAnswer = null;
        var answerOffset = reportReplies.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            var original = answerAlerts[reader.Id];
            Check(ReferenceEquals(viewer,reader) && original.French,"French answer enrollment precedes its receipt");
            Time.NowDouble += 0.25;
            ChangeClaimAnswerAlerts(reader,true,true);
            renewedAnswer = answerAlerts[reader.Id];
            Check(!ReferenceEquals(original,renewedAnswer) && renewedAnswer.French && reportReplies.Count == answerOffset + 1,
                "same-language replacement delivers its own confirmation inside the original filter");
        };
        try
        {
            Check(AnswerAlerts(reader,true,true) == "Alertes de réponse activées pour cette session."
                && renewedAnswer != null && ReferenceEquals(answerAlerts[reader.Id],renewedAnswer),
                "only the replacement French enrollment is confirmed and retained");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(AnswerAlerts(reader,true,true) == "Alertes de réponse activées pour cette session."
            && AnswerAlerts(resolver,true) == "Answer alerts on for this session."
            && AnswerAlerts(author,true) == "Answer alerts unavailable.","answer notifications require current staff grants");
        string AnswerStatus(Connection who,bool french = false) =>
            Call(who,() => ShowClaimAnswerAlerts(who,french));
        const string answersOff = "Answer alerts off for this session.";
        Check(AnswerStatus(reader) == "Answer alerts on in French."
            && AnswerStatus(resolver,true) == "Alertes de réponse activées en anglais."
            && AnswerStatus(author) == denied && QueueStatus(reader) == sessionOff,
            "answer status preserves delivery language and leaves the independent queue off");
        void AnswerHint(bool expected,bool reassign = false)
        {
            var prior = staffInbox.Count;
            var code = OpenForAlert(author,target);
            var entry = reports.AtPage(1);
            Check(ClaimOpen(reader,entry.Id) == "Report claimed.","claim for private answer hint");
            Prompt(code,false);
            var awaitingClaim = entry.Claim;
            var awaitingToken = reassign ? Guid.Empty : PreviewRelease(1,awaitingOnly:true);
            if (reassign)
                afterReportReply = () => entry.Claim = new SessionReport.ClaimState(resolver.Id,sessions[resolver.Id]);
            var noteToken = Guid.NewGuid();
            var startNotes = noteResults.Count;
            Check(Call(author,() => SendClarificationDraft(author,code,"private response",false,noteToken)) == "Clarification added to your report."
                && noteResults.Skip(startNotes).Single() == (author,author.Id,noteToken,true)
                && afterReportReply == null && (!reassign || entry.Claim.SessionId == resolver.Id)
                && staffInbox.Count == prior + (expected ? 1 : 0)
                && (!expected || staffInbox.Last() == (reader,"Une réponse à votre demande de précision est disponible.")),
                "only the exact subscribed claimant receives a generic hint after author feedback");
            var repeatedNote = Guid.NewGuid();
            Check(Call(author,() => SendClarificationDraft(author,code,"another note",false,repeatedNote)) == refused
                && noteResults.Skip(startNotes+1).Single() == (author,author.Id,repeatedNote,false)
                && entry.Clarification == "private response" && staffInbox.Count == prior + (expected ? 1 : 0),
                "one private refusal preserves the original clarification and cannot repeat the alert");
            if (reassign) PreviewRelease(0,answeredOnly:true);
            else
            {
                var afterAnswer = reportHistory.ToArray();
                Check(Call(reader,() => ConfirmClaimRelease(reader,awaitingToken,false)) == "Claims released: 0"
                    && ReferenceEquals(entry.Claim,awaitingClaim) && reportHistory.SequenceEqual(afterAnswer),
                    "an answer retires eligibility for the pending release without changing the claim or audit");
                PreviewRelease(0,awaitingOnly:true);
                var answeredToken = PreviewRelease(1,answeredOnly:true);
                if (!expected)
                    Check(ClaimOpen(reader,entry.Id,true) == "Report claim released."
                        && ClaimOpen(reader,entry.Id) == "Report claimed.","replace the reviewed claim under the same reader");
                var currentClaim = entry.Claim;
                var history = reportHistory.ToArray();
                Check(Call(reader,() => ConfirmClaimRelease(reader,answeredToken,false)) == (expected ? "Claims released: 1" : "Claims released: 0")
                    && (expected ? entry.Claim == null : ReferenceEquals(currentClaim,entry.Claim) && reportHistory.SequenceEqual(history))
                    && reports.Count == 1,"answered release requires the original claim and never resolves the report");
                if (expected)
                    Check(reportHistory[^1].Action == ReportChange.Released && reportHistory[^1].ReportId == entry.Id,
                        "the answered claim records a release on the reviewed case");
                var auditAfter = reportHistory.ToArray();
                var receiptsAfter = reportReplies.Count;
                ConfirmClaimRelease(reader,answeredToken,false);
                Check(reportReplies.Count == receiptsAfter && reportHistory.SequenceEqual(auditAfter),
                    "replaying the answered token cannot report or record another release");
            }
            Check(reports.Resolve(entry.Id),"remove answered fixture");
        }
        AnswerHint(true);
        AnswerHint(false,reassign:true);
        Check(AnswerAlerts(reader,false) == "Answer alerts off.","claimant opts out independently of other subscribers");
        Check(AnswerStatus(reader) == answersOff,"answer status cannot resubscribe a reader");
        AnswerHint(false);
        var alertStatusOutput = (reportReplies.Count,replies.Count,staffInbox.Count,ownReceiptState);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver) && answerAlerts.ContainsKey(resolver.Id)
                && Rp.Server.HasStaffCapability(resolver,"drn.reports.read"),
                "individual answer status selects the enrolled reviewer");
            Reload(roles);
        };
        try
        {
            ShowClaimAnswerAlerts(resolver,true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && !Rp.Server.HasStaffCapability(resolver,"drn.reports.read")
                && Rp.Server.HasStaffCapability(resolver,"drn.reports.resolve")
                && alertStatusOutput == (reportReplies.Count,replies.Count,staffInbox.Count,ownReceiptState),
                "resolve alone cannot receive stale answer status or a substitute reply at delivery");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(AnswerStatus(reader) == denied && AnswerStatus(resolver) == denied,
            "read and resolve separately grant no answer preference access");
        Reload(dual);
        Check(AnswerStatus(resolver) == answersOff && AnswerAlerts(resolver,true) == "Answer alerts on for this session.",
            "restoring both capabilities requires fresh answer enrollment");
        var guidanceId = OpenForAlert(author,target);
        var guidedCase = reports.AtPage(1);
        string Direct(Connection staff,string topic,bool french = false) =>
            Call(staff,() => GiveReportGuidance(staff,guidanceId,topic,french));
        void ReviewedGuidance(string code,bool french,bool recorded,string feedback)
        {
            var outerRecipient = Rpc.Recipient;
            var offset = guidanceResults.Count;
            var nonce = Guid.NewGuid();
            var prior = (guidanceReplies.Count,reportReplies.Count);
            Time.NowDouble += 0.25;
            ConfirmReportGuidance(reader,code,"garage",french,Guid.Empty);
            ConfirmReportGuidance(reader,code,"garage",french,nonce);
            Check(guidanceResults.Skip(offset).Single() == (reader,reader.Id,nonce,recorded)
                && guidanceReplies.Count == prior.Item1 + (recorded ? 1 : 0)
                && (feedback == null ? reportReplies.Count == prior.Item2 :
                    reportReplies.Count == prior.Item2+1 && reportReplies.Last().Filter == reader
                    && reportReplies.Last().Recipient == reader.Id && reportReplies.Last().Text == feedback
                    && reportReplies.Last().ReportId == Guid.Empty)
                && ReferenceEquals(Rpc.Recipient,outerRecipient),"one private guidance result follows the live claim and actual recording");
        }
        const string noGuide = "Guidance unavailable.";
        Check(ClaimOpen(reader,guidedCase.Id) == "Report claimed." && Direct(resolver,"garage") == noGuide
            && Direct(reader,"garage free text") == noGuide && Direct(reader,"Garage") == noGuide
            && ClaimOpen(reader,guidedCase.Id,true) == "Report claim released." && Direct(reader,"garage") == noGuide
            && ClaimOpen(reader,guidedCase.Id) == "Report claimed.","guidance requires a current exact claim and fixed topic");
        foreach (var source in new[] { """{"ShowMyReports":false}""", """{"AllowStaffGuidance":false}""" })
        {
            FileSystem.Data[ReportConfig.Path] = source;
            ReloadReportPolicy(host);
            Check(Direct(reader,"garage") == noGuide,"hidden personal reports or guidance opt-out block the direction");
        }
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        author.IsActive = false;
        Check(Direct(reader,"garage") == noGuide && guidanceReplies.Count == 0 && guidedCase.GuidanceTopic == null,
            "refused attempts never contact a bystander or consume the one direction");
        author.IsActive = true;
        var guidanceHistory = reportHistory.ToArray();
        var beforeDirection = ReadGranted();
        var beforeDirectionTrail = Trail(reader,guidanceId);
        var guidanceClaim = guidedCase.Claim;
        void ClaimDirection(Connection who,string expected)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var offset = claimGuidanceReplies.Count;
            var readHistory = reportHistory.ToArray();
            var claim = guidedCase.Claim;
            var before = (guidedCase.GuidanceTopic,claim.SentGuidance,guidanceReplies.Count,reportReplies.Count,
                ownGuidanceReplies.Count,guidanceResults.Count,replies.Count);
            SendClaimGuidance(who,guidanceId,Guid.Empty);
            SendClaimGuidance(who,guidanceId,nonce);
            var stage = !ReferenceEquals(claim,guidanceClaim) ? "reclaimed" : who == reader ? "holder" : "peer";
            Check(expected == null ? claimGuidanceReplies.Count == offset :
                claimGuidanceReplies.Count == offset+1 && claimGuidanceReplies[offset] == (who,who.Id,nonce,expected),
                $"claim guidance {stage} expected {expected ?? "silence"}, received {claimGuidanceReplies.Count-offset} replies");
            Check(Rpc.Recipient == null && ReferenceEquals(claim,guidedCase.Claim)
                && before == (guidedCase.GuidanceTopic,claim.SentGuidance,guidanceReplies.Count,reportReplies.Count,
                    ownGuidanceReplies.Count,guidanceResults.Count,replies.Count),
                $"claim guidance {stage} preserves claim, notifications and direction");
            Check(reportHistory.SequenceEqual(readHistory),$"claim guidance {stage} adds no audit entry");
        }
        ClaimDirection(reader,"");
        OwnDirection(author,guidanceId,"");
        OwnDirection(author,Guid.NewGuid().ToString("N"),"");
        Check(!detailSnapshots.ContainsKey(author.Id),"neither an absent report nor an empty topic registers a detail snapshot");
        Time.NowDouble += 0.25;
        ownGuidanceReplies.Clear();
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,author),"empty guidance read selects the author");
            ReviewedGuidance(guidanceId,true,true,"Conseil envoyé.");
        };
        try
        {
            SendOwnGuidance(author,guidanceId,Guid.NewGuid());
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && guidedCase.GuidanceTopic == "garage"
                && ownGuidanceReplies.Count == 0 && !detailSnapshots.ContainsKey(author.Id),
                "newly recorded guidance retires an in-flight empty reply without registering it");
        }
        finally { Rpc.OnNextRecipient = null; }
        ClaimDirection(reader,"garage");
        ClaimDirection(resolver,null);
        ClaimDirection(author,null);
        ReviewedGuidance(guidanceId,false,false,noGuide);
        Check(guidanceReplies.Single() == (author,author.Id,"Dans le guide de la ville, ouvrez Boutique puis le garage.")
            && Progress(author,guidanceId) == "Your report is being reviewed.\nIn the city guide, go to Shop and choose Open garage."
            && Direct(reader,"garage") == noGuide && Direct(reader,"jobs") == noGuide
            && guidanceReplies.Count == 1 && guidedCase.GuidanceTopic == "garage"
            && ReferenceEquals(guidedCase.Claim,guidanceClaim) && reports.Count == 1 && reportHistory.SequenceEqual(guidanceHistory),
            "one fixed private direction reaches only the reporter without changing claim or history");
        void OwnDirection(Connection who,string code,string expected)
        {
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var before = (guidanceReplies.Count,reportReplies.Count,replies.Count,reports.Count,ownReceiptState);
            var history = reportHistory.ToArray();
            ownGuidanceReplies.Clear();
            SendOwnGuidance(who,code,Guid.Empty);
            SendOwnGuidance(who,code,request);
            Check((expected == null ? ownGuidanceReplies.Count == 0 : ownGuidanceReplies.Single() == (who,who.Id,request,expected))
                && before == (guidanceReplies.Count,reportReplies.Count,replies.Count,reports.Count,ownReceiptState)
                && Rpc.Recipient == null && reportHistory.SequenceEqual(history),
                "personal guidance lookup is private without a second direction, history or receipt mutation");
        }
        detailInvalidations.Clear();
        staffInvalidations.Clear();
        var priorAdviceAdmission = sessions[author.Id];
        var nextAdviceAdmission = new Session { Owner = author };
        Rpc.OnNextRecipient = _ => sessions[author.Id] = nextAdviceAdmission;
        try
        {
            OwnDirection(author,guidanceId,null);
            Check(ReferenceEquals(sessions[author.Id],nextAdviceAdmission) && !detailSnapshots.ContainsKey(author.Id),
                "retired author gets no private direction or future invalidation");
        }
        finally { Rpc.OnNextRecipient = null; sessions[author.Id] = priorAdviceAdmission; }
        OwnDirection(author,guidanceId,"garage");
        OwnDirection(author,guidanceId,"garage");
        FileSystem.Data[ReportConfig.Path] = "{";
        ReloadReportPolicy(host);
        Check(detailInvalidations.Count == 0 && staffInvalidations.Count == 0,"malformed policy retains current advice");
        var renewedAdvice = Guid.NewGuid();
        ownGuidanceReplies.Clear();
        duringDetailInvalidation = recipient =>
        {
            if (recipient != author.Id) return;
            Time.NowDouble += 0.25;
            SendOwnGuidance(author,guidanceId,renewedAdvice);
        };
        FileSystem.Data[ReportConfig.Path] = "{}";
        try { ReloadReportPolicy(host); }
        finally { duringDetailInvalidation = null; }
        Check(detailInvalidations.Single() == (author,author.Id) && staffInvalidations.Count == 0
            && ownGuidanceReplies.Single() == (author,author.Id,renewedAdvice,"garage") && Rpc.Recipient == null,
            "one personal retirement permits a fresh nested advice lookup without resetting staff");
        detailInvalidations.Clear();
        ReloadReportPolicy(host);
        ReloadReportPolicy(host);
        Check(detailInvalidations.Single() == (author,author.Id) && staffInvalidations.Count == 0 && guidanceReplies.Count == 1,
            "the renewed advice registration survives until the next successful reload without a repeated notification");
        OwnDirection(target,guidanceId,"");
        OwnDirection(reader,guidanceId,"");
        OwnDirection(new Connection { Id = author.Id, SteamId = author.SteamId },guidanceId,null);
        Check(ReferenceEquals(guidedCase.Claim,guidanceClaim),"personal rereads preserve the original claimant");
        string ExactGuidance(Connection who,bool french = false) =>
            Call(who,() => ReadExactReport(who,guidanceId,french),guidedCase.Id,who);
        Check(ExactGuidance(reader) == beforeDirection + "\nGuidance sent: In the city guide, go to Shop and choose Open garage."
            && ExactGuidance(reader,true).EndsWith("\nConseil envoyé : Dans le guide de la ville, ouvrez Boutique puis le garage.")
            && ExactGuidance(resolver) == beforeDirection.Replace("Claimed by you","Already claimed")
            && ReadGranted() == beforeDirection && Trail(reader,guidanceId) == beforeDirectionTrail
            && reportHistory.SequenceEqual(guidanceHistory) && guidanceReplies.Count == 1,
            "only exact review by the sending claimant shows localized guidance without a new notification or history");
        FileSystem.Data[ReportConfig.Path] = """{"AllowStaffGuidance":false}""";
        ReloadReportPolicy(host);
        Check(ExactGuidance(reader) == beforeDirection,"policy withdrawal hides guidance even from the sender");
        ClaimDirection(reader,null);
        OwnDirection(author,guidanceId,"");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        Check(ClaimOpen(reader,guidedCase.Id,true) == "Report claim released."
            && ClaimOpen(reader,guidedCase.Id) == "Report claimed." && ExactGuidance(reader) == beforeDirection
            && Direct(reader,"garage") == noGuide && guidanceReplies.Count == 1
            && Progress(author,guidanceId).EndsWith("\nIn the city guide, go to Shop and choose Open garage."),
            "same-session reclaim retires sender visibility without replaying or losing the author's direction");
        Check(reportHistory.TakeLast(2).Select(entry => (entry.ReportId,entry.Action)).SequenceEqual(
            [(guidedCase.Id,ReportChange.Released),(guidedCase.Id,ReportChange.Claimed)]),
            "release and reclaim are recorded before the replacement claimant reads");
        ClaimDirection(reader,"");
        var finalClaim = guidedCase.Claim;
        var replacedAtFilter = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],RealTime.NowDouble);
        var atFilter = (claimGuidanceReplies.Count,guidanceReplies.Count,reportReplies.Count);
        var filterHistory = reportHistory.ToArray();
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(viewer == reader,"guidance selected the current claimant");
            guidedCase.Claim = replacedAtFilter;
        };
        try
        {
            SendClaimGuidance(reader,guidanceId,Guid.NewGuid());
            Check(ReferenceEquals(guidedCase.Claim,replacedAtFilter) && Rpc.Recipient == null
                && atFilter == (claimGuidanceReplies.Count,guidanceReplies.Count,reportReplies.Count)
                && reportHistory.SequenceEqual(filterHistory),"same reader with a replacement claim gets no retired guidance reply");
        }
        finally { Rpc.OnNextRecipient = null; guidedCase.Claim = finalClaim; }
        var progressOutput = (reportReplies.Count,replies.Count,ownReceiptState,guidanceReplies.Count);
        var progressCallbacks = 0;
        afterReportReply = () => progressCallbacks++;
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,author) && ReferenceEquals(guidedCase.Claim,finalClaim),
                "progress selects the author against the original claim");
            guidedCase.Claim = replacedAtFilter;
        };
        try
        {
            ShowOwnReportProgress(author,guidanceId,false);
            Check(ReferenceEquals(guidedCase.Claim,replacedAtFilter) && Rpc.Recipient == null && progressCallbacks == 0
                && progressOutput == (reportReplies.Count,replies.Count,ownReceiptState,guidanceReplies.Count),
                "same-reviewer claim replacement retires the pending receipt without consuming its callback");
            Check(Progress(author,guidanceId) == "Your report is being reviewed.\nIn the city guide, go to Shop and choose Open garage."
                && ownReceiptState == (author,author.Id,guidedCase.Id,false) && progressCallbacks == 1
                && afterReportReply == null && ReferenceEquals(guidedCase.Claim,replacedAtFilter)
                && guidanceReplies.Count == progressOutput.Item4 && reportHistory.SequenceEqual(filterHistory),
                "fresh progress invokes the callback once with the current receipt and no new guidance or history");
        }
        finally { Rpc.OnNextRecipient = null; afterReportReply = null; guidedCase.Claim = finalClaim; }
        var beforeRetiredResult = (guidanceResults.Count,guidanceReplies.Count);
        Rpc.OnNextRecipient = _ => Rpc.OnNextRecipient = viewer =>
        {
            Check(viewer == reader,"guidance result targets the reviewer");
            guidedCase.Claim = replacedAtFilter;
        };
        try
        {
            Check(Call(reader,() => ConfirmReportGuidance(reader,guidanceId,"garage",false,Guid.NewGuid())) == noGuide
                && ReferenceEquals(guidedCase.Claim,replacedAtFilter)
                && beforeRetiredResult == (guidanceResults.Count,guidanceReplies.Count)
                && guidedCase.GuidanceTopic == "garage" && reportHistory.SequenceEqual(filterHistory),
                "claim turnover after private refusal suppresses the typed result without resending guidance");
        }
        finally { Rpc.OnNextRecipient = null; guidedCase.Claim = finalClaim; }
        // U5-31. Continue the answered report through its actual history selection and revoke the reviewer.
        {
            var journeyRequest = Guid.NewGuid();
            var journeyHistory = reportHistory.ToArray();
            var journeyReplies = guidanceReplies.Count;
            historyChoices.Clear();
            Time.NowDouble += 0.25;
            SendHistoryChoices(reader,1,"claimed",false,journeyRequest);
            var journeyChoice = historyChoices.Single();
            var journeyId = journeyChoice.Item4;
            Check(ReferenceEquals(journeyChoice.Item1,reader) && journeyChoice.Item2 == reader.Id
                && journeyChoice.Item3 == journeyRequest && journeyId == guidanceId && Rpc.Recipient == null
                && Lookup(reader,journeyId,guidedCase.Id) == beforeDirection
                && ReferenceEquals(guidedCase.Claim,finalClaim) && guidedCase.GuidanceTopic == "garage",
                "staff returns from private claim history to the answered case without replaying guidance");
            historyChoices.Clear();
            try
            {
                Reload("{}");
                Check(Lookup(reader,journeyId) == denied
                    && Call(reader,() => SendHistoryChoices(reader,1,"claimed",false,Guid.NewGuid())) == denied
                    && historyChoices.Count == 0 && guidedCase.Claim == null
                    && ReferenceEquals(reports.FindOpen(guidedCase.Id,out _),guidedCase)
                    && reportHistory.SequenceEqual(journeyHistory) && guidanceReplies.Count == journeyReplies
                    && Rpc.Recipient == null,
                    "revocation blocks the selected receipt and history without closing the case or resending the response");
            }
            finally { Reload(dual); }
        }
        Check(reports.Resolve(guidedCase.Id),"clear guidance fixture");

        FileSystem.Data[ReportConfig.Path] = """{"ClaimLifetimeSeconds":60}""";
        ReloadReportPolicy(host);
        QueueRead(reader,0,0,0,-1);
        var manualCode = OpenForAlert(author,target);
        var oldestCode = OpenForAlert(target,author,0);
        var manualCase = reports.AtPage(1);
        var timedOldest = reports.AtPage(2);
        var takeReceipt = Guid.NewGuid().ToString("N");
        var claimStart = RealTime.NowDouble;
        var notifications = (staffInbox.Count,guidanceReplies.Count);
        Check(ClaimOpen(reader,manualCase.Id) == "Report claimed."
            && Take(resolver,takeReceipt,timedOldest.Id) == $"Report claimed: {oldestCode}",
            "manual and oldest claims start at the same monotonic time");
        var timedHistory = reportHistory.ToArray();
        var manualLease = manualCase.Claim;
        var oldestLease = timedOldest.Claim;
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        void ClaimWindow(Connection who,string code,int expected,Action atDelivery = null,SessionReport.ClaimState replacement = null)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var before = (reportReplies.Count,replies.Count,reports.Count,manualCase.Claim,timedOldest.Claim);
            var audit = reportHistory.ToArray();
            claimWindows.Clear();
            if (atDelivery != null) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who),"claim window reaches the exact reviewer filter");
                atDelivery();
            };
            try
            {
                SendClaimWindow(who,code,nonce);
                Check(Rpc.OnNextRecipient == null && ReferenceEquals(manualCase.Claim,replacement ?? before.Item4),
                    "claim window samples at delivery without pruning or restoring an intervening claim");
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                if (replacement != null) manualCase.Claim = before.Item4;
            }
            Check(claimWindows.Single() == (who,who.Id,nonce,expected) && Rpc.Recipient == null
                && before == (reportReplies.Count,replies.Count,reports.Count,manualCase.Claim,timedOldest.Claim)
                && reportHistory.SequenceEqual(audit),"private exact claim window without selection, renewal or release");
        }
        var unsampled = (manualLease.RemainingSeconds,oldestLease.RemainingSeconds);
        ClaimWindow(reader,manualCode,60);
        ClaimWindow(resolver,manualCode,0);
        var sameDeadline = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],claimStart,claimStart+60,60);
        ClaimWindow(reader,manualCode,0,() => manualCase.Claim = sameDeadline,sameDeadline);
        ClaimWindow(reader,manualCode,1,() => RealTime.NowDouble = claimStart + 59.99);
        ClaimWindow(reader,manualCode,1);
        try
        {
            RetireQueueRead(() => manualCase.Claim = sameDeadline);
            Check(ReferenceEquals(manualCase.Claim,sameDeadline),"snapshot does not overwrite the replacement claim");
        }
        finally { manualCase.Claim = manualLease; }
        QueueRead(reader,2,0,0,59);
        Check(HelpQueue(reader) == $"Still needs help 1/1\n{manualCode} | Taken\n{oldestCode} | Taken"
            && OldestHelp(reader,french:true) == "Aucune demande d’aide disponible."
            && unsampled == (manualLease.RemainingSeconds,oldestLease.RemainingSeconds),
            "help reads just before expiry neither advance the claim clocks nor select a taken report");
        Check(Progress(author,manualCode) == "Your report is being reviewed."
            && Lookup(reader,manualCode,manualCase.Id).EndsWith("\nClaim remaining: 1s")
            && Call(resolver,() => ReadExactReport(resolver,oldestCode,true),timedOldest.Id,resolver)
                .EndsWith("\nPrise en charge : 1 s restantes")
            && ClaimOpen(reader,manualCase.Id) == "Already claimed by you."
            && Take(resolver,takeReceipt,timedOldest.Id) == $"Report claimed: {oldestCode}"
            && ReferenceEquals(manualLease,manualCase.Claim) && ReferenceEquals(oldestLease,timedOldest.Claim)
            && reportHistory.SequenceEqual(timedHistory),"reload, read and retries leave both original claims unchanged");
        QueueRead(reader,2,2,2,60,during:() => RealTime.NowDouble = claimStart + 60);
        Check(ReferenceEquals(manualCase.Claim,manualLease) && ReferenceEquals(timedOldest.Claim,oldestLease)
            && manualLease.RemainingSeconds == 1 && oldestLease.RemainingSeconds == 1,
            "delivery at exact expiry counts both waiting without pruning or advancing either claim");
        RealTime.NowDouble = claimStart + 59.99;
        ClaimWindow(reader,manualCode,0,() => RealTime.NowDouble = claimStart + 60);
        ClaimWindow(reader,manualCode,0);
        QueueRead(reader,2,2,2,60);
        Check(HelpQueue(reader,1,true) == $"Aide toujours demandée 1/1\n{manualCode} | Disponible\n{oldestCode} | Disponible"
            && OldestHelp(reader,manualCase.Id).StartsWith($"Open report 1 of 2\nID {manualCode}\n")
            && ReferenceEquals(manualLease,manualCase.Claim) && ReferenceEquals(oldestLease,timedOldest.Claim)
            && manualLease.RemainingSeconds == 1 && oldestLease.RemainingSeconds == 1
            && reportHistory.SequenceEqual(timedHistory) && notifications == (staffInbox.Count,guidanceReplies.Count),
            "deadline exposes the first available submission without pruning, reassignment, notification or audit");
        ReviewedGuidance(manualCode,false,false,null);
        Check(manualCase.GuidanceTopic == null && Progress(author,manualCode) == openStatus && manualCase.Claim == null
            && Take(resolver,takeReceipt) == $"Request already processed for report {oldestCode}."
            && Progress(target,oldestCode) == openStatus && timedOldest.Claim == null
            && reports.Count == 2 && reportHistory.SequenceEqual(timedHistory)
            && notifications == (staffInbox.Count,guidanceReplies.Count),
            "both claims expire at the captured deadline without resolution, duplicate notification or replay");
        Check(Take(reader,Guid.NewGuid().ToString("N"),manualCase.Id) == $"Report claimed: {manualCode}",
            "a new request can claim the first reopened case");
        RealTime.NowDouble += 61;
        Check(Progress(author,manualCode) == "Your report is being reviewed." && Progress(target,oldestCode) == openStatus,
            "only new claims inherit the restored no-expiry policy");
        ClaimWindow(reader,manualCode,-1);
        FileSystem.Data[ReportConfig.Path] = """{"MaxClaimsPerStaff":1,"ClaimLifetimeSeconds":60}""";
        ReloadReportPolicy(host);
        const string limitEn = "Claim limit reached at request time: 1/1.";
        const string limitFr = "Limite de prise en charge atteinte lors de la demande : 1/1.";
        var heldBeforeLimit = manualCase.Claim;
        var atLimitHistory = reportHistory.ToArray();
        var refusedTake = Guid.NewGuid().ToString("N");
        Check(ClaimOpen(reader,manualCase.Id) == "Already claimed by you."
            && ClaimOpen(reader,timedOldest.Id) == limitEn
            && Take(reader,refusedTake,french:true) == limitFr
            && ReferenceEquals(manualCase.Claim,heldBeforeLimit) && timedOldest.Claim == null
            && reportHistory.SequenceEqual(atLimitHistory),"lowering the ceiling preserves the current claim and denies both new routes");
        Check(ClaimOpen(reader,manualCase.Id,true) == "Report claim released."
            && Take(reader,refusedTake) == limitEn && manualCase.Claim == null && timedOldest.Claim == null
            && ClaimOpen(reader,timedOldest.Id) == "Report claimed.","a denied receipt stays denied after release frees a slot for a deliberate new claim");
        var fullAgain = reportHistory.ToArray();
        Check(Take(reader,Guid.NewGuid().ToString("N")) == limitEn && manualCase.Claim == null
            && reportHistory.SequenceEqual(fullAgain),"manual admission also blocks excess oldest claims");
        RealTime.NowDouble += 60;
        var nextTake = Guid.NewGuid().ToString("N");
        Check(Take(reader,nextTake,manualCase.Id) == $"Report claimed: {manualCode}"
            && timedOldest.Claim == null && ClaimOpen(reader,timedOldest.Id) == limitEn,
            "expiry frees exactly one slot for an explicit oldest request");
        var afterNextTake = reportHistory.ToArray();
        Check(Take(reader,nextTake,manualCase.Id) == $"Report claimed: {manualCode}"
            && reportHistory.SequenceEqual(afterNextTake) && timedOldest.Claim == null,
            "receipt retry at capacity cannot acquire another case");
        Check(ClaimOpen(resolver,timedOldest.Id) == "Report claimed.","a different staff admission has its own budget");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        Check(reports.Resolve(manualCase.Id) && reports.Resolve(timedOldest.Id),"clear claim deadline fixtures");

        string Workload(Connection who,bool french = false) => Call(who,() => ShowMyClaimCapacity(who,french));
        void ClaimRoom(int count,int limit,int lifetime,int soonest)
        {
            Time.NowDouble += 0.25;
            var token = Guid.NewGuid();
            var before = (reportReplies.Count,replies.Count,reportHistory.Count,reports.Count);
            claimRooms.Clear();
            ShowMyClaimCapacity(reader,true,token);
            Check(claimRooms.Single() == (reader,reader.Id,token,count,limit,lifetime,soonest)
                && Rpc.Recipient == null && before == (reportReplies.Count,replies.Count,reportHistory.Count,reports.Count),
                "private typed workload has no selection, text or action");
        }
        ClaimRoom(0,0,0,-1);
        const string emptyWorkload = "My active claims: 0 | Free slots: unlimited | New claim lifetime: no expiry";
        Check(Workload(reader) == emptyWorkload,"empty workload carries neither selection nor expiry");
        var earlyCode = OpenForAlert(author,target);
        var laterCode = OpenForAlert(target,author,0);
        var earlyRow = reports.AtPage(1);
        var laterRow = reports.AtPage(2);
        FileSystem.Data[ReportConfig.Path] = """{"MaxClaimsPerStaff":3,"ClaimLifetimeSeconds":120}""";
        ReloadReportPolicy(host);
        Check(ClaimOpen(reader,laterRow.Id) == "Report claimed."
            && Take(reader,Guid.NewGuid().ToString("N"),earlyRow.Id) == $"Report claimed: {earlyCode}",
            "manual and oldest share one staff workload");
        string NextExpiry(Connection who,Guid selected = default,bool french = false) =>
            Call(who,() => ShowNextExpiringClaim(who,french),selected,who);
        const string noExpiry = "No active claims with an expiry.";
        void ExpiryChoice(Connection who,string expected)
        {
            Time.NowDouble += 0.25;
            var token = Guid.NewGuid();
            var before = (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count);
            var early = earlyRow.Claim;
            var later = laterRow.Claim;
            staffChoices.Clear();
            ShowNextExpiringClaim(who,true,token);
            Check(staffChoices.Single() == (true,who,who.Id,token,expected,"","") && Rpc.Recipient == null
                && before == (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count)
                && ReferenceEquals(early,earlyRow.Claim) && ReferenceEquals(later,laterRow.Claim),
                "next timed claim returns only one private ID without review or renewal");
        }
        void DueChoices(Connection who,string first = "",string second = "")
        {
            Time.NowDouble += 0.25;
            var token = Guid.NewGuid();
            var before = (reportHistory.Count,reportReplies.Count,replies.Count,staffChoices.Count);
            var a = earlyRow.Claim;
            var b = laterRow.Claim;
            SendDueClaimChoices(who,1,true,token);
            Check(staffChoices.Skip(before.Item4).Single() == (true,who,who.Id,token,first,second,"")
                && Rpc.Recipient == null && ReferenceEquals(a,earlyRow.Claim) && ReferenceEquals(b,laterRow.Claim)
                && before == (reportHistory.Count,reportReplies.Count,replies.Count,staffChoices.Count-1),
                "due choices return only the holder's timed claims without renewing or releasing");
        }
        var workloadStart = RealTime.NowDouble;
        var workloadHistory = reportHistory.ToArray();
        void RetireExpiryChoice(Action change,bool plain = false)
        {
            Time.NowDouble += 0.25;
            var before = (staffChoices.Count,reportReplies.Count,replies.Count,reports.Count);
            var history = reportHistory.ToArray();
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,reader),"expiry picker reaches the exact reviewer filter");
                change();
            };
            try
            {
                ShowNextExpiringClaim(reader,false,plain ? Guid.Empty : Guid.NewGuid());
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && before == (staffChoices.Count,reportReplies.Count,replies.Count,reports.Count)
                    && reportHistory.SequenceEqual(history),"retired expiry winner produces no selection or audit mutation");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        var initialWinner = earlyRow.Claim;
        var newWinner = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],workloadStart,workloadStart+120,120);
        try
        {
            RetireExpiryChoice(() => earlyRow.Claim = newWinner);
            Check(ReferenceEquals(earlyRow.Claim,newWinner),"expiry lookup preserves the same-ID replacement claim");
        }
        finally { earlyRow.Claim = initialWinner; }
        try
        {
            RetireExpiryChoice(() => earlyRow.Claim = null,plain:true);
            Check(earlyRow.Claim == null && NextExpiry(reader,laterRow.Id).StartsWith(
                $"Open report 2 of 2 | Claimed by you\nID {laterCode}\n"),
                "fresh plain expiry lookup selects the surviving claim after the leading claim disappears");
        }
        finally { earlyRow.Claim = initialWinner; }
        var expiryAdmission = sessions[reader.Id];
        try { RetireExpiryChoice(() => sessions[reader.Id] = new Session { Owner = reader }); }
        finally { sessions[reader.Id] = expiryAdmission; }
        ExpiryChoice(reader,earlyCode);
        ExpiryChoice(resolver,"");
        ClaimRoom(2,3,120,120);
        DueChoices(reader);
        var savedLaterClaim = laterRow.Claim;
        try
        {
            laterRow.Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],workloadStart,workloadStart+60,60);
            earlyRow.Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],workloadStart,workloadStart+60,60);
            DueChoices(reader,earlyCode,laterCode);
            DueChoices(resolver);
        }
        finally { earlyRow.Claim = initialWinner; laterRow.Claim = savedLaterClaim; }
        RealTime.NowDouble += 0.25;
        Check(NextExpiry(reader,earlyRow.Id).StartsWith($"Open report 1 of 2 | Claimed by you\nID {earlyCode}\n")
            && NextExpiry(resolver) == noExpiry,"equal deadlines select the first submission despite reverse acquisition and stay private");
        Check(Workload(reader) == "My active claims: 2 | Free slots: 1 | New claim lifetime: 120 s | Next expiry in 120 s"
            && Workload(resolver) == "My active claims: 0 | Free slots: 3 | New claim lifetime: 120 s"
            && reportHistory.SequenceEqual(workloadHistory),"capacity counts only this admission and never selects or changes a case");
        FileSystem.Data[ReportConfig.Path] = """{"ClaimLifetimeSeconds":60}""";
        ReloadReportPolicy(host);
        Check(ClaimOpen(reader,laterRow.Id,true) == "Report claim released." && ClaimOpen(reader,laterRow.Id) == "Report claimed."
            && NextExpiry(reader,laterRow.Id,true).StartsWith($"Signalement ouvert 2 sur 2 | Pris en charge par vous\nID {laterCode}\n")
            && Workload(reader,true) == "Mes prises en charge : 2 | Places libres : illimitées | Durée des nouvelles prises en charge : 60 s | Prochaine expiration dans 60 s | Expirations dans les 60 s : 1",
            "current policy describes new claims and the shortest remaining captured deadline");
        ExpiryChoice(reader,laterCode);
        ClaimRoom(2,0,60,60);
        DueChoices(reader,laterCode);
        var outgoingWinner = laterRow.Claim;
        // The later submission expires at +60.25. Its rounded remaining time stays at one second.
        RealTime.NowDouble = workloadStart + 59.75;
        var dueOutput = (reportReplies.Count,replies.Count,claimRooms.Count,reportHistory.Count);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader),"due-count turnover targets the current claimant");
            RealTime.NowDouble = workloadStart + 60;
        };
        try
        {
            ShowMyClaimCapacity(reader,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && dueOutput == (reportReplies.Count,replies.Count,claimRooms.Count,reportHistory.Count)
                && ReferenceEquals(earlyRow.Claim,initialWinner) && ReferenceEquals(laterRow.Claim,outgoingWinner),
                "second deadline enters the window without changing the one-second next expiry");
        }
        finally { Rpc.OnNextRecipient = null; }
        DueChoices(reader,laterCode,earlyCode);
        Check(Workload(reader) == "My active claims: 2 | Free slots: unlimited | New claim lifetime: 60 s | Next expiry in 1 s | Due within 60 s: 2",
            "fresh workload includes both due claims");
        RetireExpiryChoice(() => RealTime.NowDouble = workloadStart + 60.25);
        Check(ReferenceEquals(laterRow.Claim,outgoingWinner),"expiry at delivery does not prune the outgoing claim");
        DueChoices(reader,earlyCode);
        ExpiryChoice(reader,earlyCode);
        Check(NextExpiry(reader,earlyRow.Id).EndsWith("\nClaim remaining: 60s")
            && Workload(reader) == "My active claims: 1 | Free slots: unlimited | New claim lifetime: 60 s | Next expiry in 60 s | Due within 60 s: 1"
            && laterRow.Claim == null && earlyRow.Claim != null,"only the elapsed claim leaves capacity");
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        Check(ClaimOpen(reader,laterRow.Id) == "Report claimed.","acquire an untimed claim alongside a timed one");
        Check(NextExpiry(reader,earlyRow.Id).Contains(earlyCode),"untimed claim does not mask the remaining deadline");
        RealTime.NowDouble = workloadStart + 119.75;
        ClaimRoom(2,0,0,1);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && earlyRow.Claim != null,"timed claim still live at room filter entry");
            RealTime.NowDouble = workloadStart + 120;
        };
        try
        {
            ClaimRoom(1,0,0,-1);
            Check(Rpc.OnNextRecipient == null && earlyRow.Claim == null && laterRow.Claim != null,
                "room delivered at expiry retains only the untimed claim");
        }
        finally { Rpc.OnNextRecipient = null; }
        ExpiryChoice(reader,"");
        DueChoices(reader);
        ClaimRoom(1,0,0,-1);
        var workloadLease = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],
            workloadStart+61,workloadStart+121,60);
        var plainWorkloadOutput = (reportReplies.Count,replies.Count,claimRooms.Count,ownReceiptState);
        var plainWorkloadHistory = reportHistory.ToArray();
        earlyRow.Claim = workloadLease;
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && workloadLease.IsActiveAt(RealTime.NowDouble),
                "plain workload selects the holder before the final timed claim expires");
            RealTime.NowDouble = workloadStart + 121;
        };
        try
        {
            ShowMyClaimCapacity(reader,true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && ReferenceEquals(earlyRow.Claim,workloadLease)
                && !workloadLease.IsActiveAt(RealTime.NowDouble) && laterRow.Claim != null
                && plainWorkloadOutput == (reportReplies.Count,replies.Count,claimRooms.Count,ownReceiptState)
                && reportHistory.SequenceEqual(plainWorkloadHistory),
                "expiry during plain workload delivery suppresses stale capacity without pruning or selecting");
            Check(Workload(reader) == "My active claims: 1 | Free slots: unlimited | New claim lifetime: no expiry",
                "fresh workload counts only the surviving untimed claim");
        }
        finally { Rpc.OnNextRecipient = null; earlyRow.Claim = null; }
        Check(NextExpiry(reader) == noExpiry,
            "an untimed claim counts without a deadline");
        Reload(roles);
        staffChoices.Clear();
        Check(Call(reader,() => ShowNextExpiringClaim(reader,false,Guid.NewGuid())) == denied && staffChoices.Count == 0,
            "revoked claim picker grants yield no typed reply");
        claimRooms.Clear();
        Check(Call(reader,() => ShowMyClaimCapacity(reader,false,Guid.NewGuid())) == denied && claimRooms.Count == 0,
            "revoked staff receives no typed capacity");
        Check(NextExpiry(reader) == denied && Workload(reader) == denied && Workload(resolver) == denied,"workload requires both grants at read time");
        Reload(dual);
        Check(reports.Resolve(earlyRow.Id) && reports.Resolve(laterRow.Id) && Workload(reader) == emptyWorkload,
            "workload reads leave no selection or residual count");

        const string noUpdate = "Help update unavailable.";
        const string noHelp = "You no longer need help. Your report remains open.";
        const string helpReview = "Your report is being reviewed.";
        var helpCode = OpenForAlert(author,target);
        var helpRow = reports.AtPage(1);
        Check(helpRow.HelpNeeded && ClaimOpen(reader,helpRow.Id) == "Report claimed.","new report starts with help needed");
        var helpClaim = helpRow.Claim;
        var helpHistory = reportHistory.ToArray();
        var reviewBeforeHelp = Lookup(reader,helpCode,helpRow.Id);
        Check(Subscribe(reader) == subscribed && AnswerAlerts(reader,true) == "Answer alerts on for this session.",
            "reviewer opts into both alert channels before the author changes the flag");
        Check(ResolutionStatus(reader) == resolutionOff && Alerts(reader,true,true) == "Avis de résolution activés pour cette session."
            && ResolutionStatus(reader) == "Resolution alerts on in French.","staff enrollment is independent of personal language");
        var beforeStop = reportReplies.Count;
        ChangeReportResolutionAlerts(reader,false,false);
        Check(reportReplies.Count == beforeStop + 1 && reportReplies.Last() == (reader,reader.Id,"Resolution alerts off.",Guid.Empty)
            && ResolutionStatus(reader) == resolutionOff
            && AnswerStatus(reader) == "Answer alerts on in English." && QueueStatus(reader) == "Queue alerts on in English.",
            "a status lookup leaves the action window free for private opt-out and preserves both staff channels");
        Check(Alerts(reader,true,true) == "Avis de résolution activés pour cette session.","personal alert before staff withdrawal");
        var staffStopStart = reportReplies.Count;
        var staffDeadline = sessions[reader.Id].NextRequest;
        StopStaffAlerts(new Connection { Id = reader.Id, SteamId = reader.SteamId },false);
        Check(queueAlerts.ContainsKey(reader.Id) && answerAlerts.ContainsKey(reader.Id),"stale session cannot withdraw live staff preferences");
        StopStaffAlerts(reader,false);
        Check(reportReplies.Count == staffStopStart + 1 && reportReplies.Last() == (reader,reader.Id,ReportBusyReply,Guid.Empty)
            && sessions[reader.Id].NextRequest == staffDeadline
            && QueueStatus(reader) == sessionOff && AnswerStatus(reader) == answersOff
            && ResolutionStatus(reader) == "Resolution alerts on in French.",
            "a throttled staff stop removes both channels with one busy reply and preserves the personal subscription");
        Check(Subscribe(reader) == subscribed && AnswerAlerts(reader,true) == "Answer alerts on for this session.",
            "both streams active before the combined stop races a queue subscription");
        QueueAlert renewedQueue = null;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && !queueAlerts.ContainsKey(reader.Id) && !answerAlerts.ContainsKey(reader.Id),
                "combined withdrawal commits both changes before confirming");
            Time.NowDouble += 0.25;
            ChangeStaffQueueAlerts(reader,true,false);
            renewedQueue = queueAlerts[reader.Id];
        };
        try
        {
            Check(Call(reader,() => StopStaffAlerts(reader,true)) == subscribed && renewedQueue != null
                && ReferenceEquals(queueAlerts[reader.Id],renewedQueue) && !answerAlerts.ContainsKey(reader.Id),
                "only the nested queue subscription is confirmed after a combined stop");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(QueueStatus(reader) == "Queue alerts on in English." && AnswerStatus(reader) == answersOff
            && ResolutionStatus(reader) == "Resolution alerts on in French.",
            "fresh reads retain the new queue preference, committed answer withdrawal and personal language");
        Check(Subscribe(reader) == subscribed && AnswerAlerts(reader,true) == "Answer alerts on for this session."
            && Call(reader,() => StopStaffAlerts(reader,true)) == "Alertes de file et de réponse désactivées."
            && QueueStatus(reader) == sessionOff && AnswerStatus(reader) == answersOff
            && ResolutionStatus(reader) == "Resolution alerts on in French.",
            "one private combined stop receipt with both staff subscriptions off");
        Check(Alerts(reader,false) == "Resolution alerts off." && Subscribe(reader) == subscribed
            && AnswerAlerts(reader,true) == "Answer alerts on for this session.","restore independent help fixture");
        ReceiptChoices(author,1,true,helpCode);
        var beforeHelpAlerts = (staffInbox.Count,guidanceReplies.Count,notices.Count,replies.Count);
        var helpStart = RealTime.NowDouble;
        RealTime.NowDouble += 12;
        var staleHelpCounts = (helpResults.Count,reportReplies.Count);
        ChangeReportHelpNeeded(new Connection { Id = author.Id, SteamId = author.SteamId },helpCode,false,false,Guid.NewGuid());
        Check(staleHelpCounts == (helpResults.Count,reportReplies.Count) && helpRow.HelpNeeded,"stale help author stays silent");
        Check(ReviewedHelp(target,helpCode,false,false) == noUpdate && Help(reader,helpCode,false) == noUpdate
            && Help(author,Guid.NewGuid().ToString("N"),false) == noUpdate && helpRow.HelpNeeded,
            "foreign, claiming staff and unknown receipt cannot change the author's choice");
        Check(ReviewedHelp(author,helpCode,false,true) == noHelp && !helpRow.HelpNeeded
            && ReviewedHelp(author,helpCode,false,false,true) == "Vous ne demandez plus d’aide. Le signalement reste ouvert."
            && Progress(author,helpCode) == helpReview + "\nYou indicated you no longer need help."
            && Lookup(reader,helpCode,helpRow.Id) == reviewBeforeHelp + "\nThe reporter no longer needs help.",
            "repeat help opt-out updates only private progress and exact staff review");
        Check(beforeHelpAlerts == (staffInbox.Count,guidanceReplies.Count,notices.Count,replies.Count),
            "neither staff alert channel nor author guidance, ordinary replies or broadcasts announce help changes");
        ReceiptChoices(author,1,true);
        OwnChoices(author,1,helpCode);
        OwnChoices(target,1);
        detailInvalidations.Clear();
        staffInvalidations.Clear();
        FileSystem.Data[ReportConfig.Path] = "{";
        ReloadReportPolicy(host);
        Check(detailInvalidations.Count == 0 && staffInvalidations.Count == 0,"rejected reload keeps the personal help page");
        foreach (var disabledHelp in new[] { """{"AllowHelpUpdates":false}""", """{"Enabled":false,"AllowHelpUpdates":true}""",
            """{"ShowMyReports":false,"AllowHelpUpdates":true}""" })
        {
            FileSystem.Data[ReportConfig.Path] = disabledHelp;
            ReloadReportPolicy(host);
            ownChoices.Clear();
            Check(detailInvalidations.Single() == (author,author.Id) && staffInvalidations.Count == 0 && Rpc.Recipient == null,
                "only the personal help page retires once, not the ordinary receipt directory or disabled requests");
            Check(Call(author,() => ShowOwnReportReceipts(author,1,false,Guid.NewGuid(),helpOnly:true)) == "Reports unavailable."
                && ownChoices.Count == 0,"disabled personal help picker cannot fall back to ordinary receipts");
            Check(!reports.AllowHelpUpdates && HelpQueue(reader) == "Help queue unavailable."
                && OldestHelp(reader,french:true) == "Liste des demandes d’aide indisponible."
                && TakeHelp(reader,Guid.NewGuid().ToString("N")) == "Help queue unavailable."
                && ReviewedHelp(author,helpCode,true,false) == noUpdate && !helpRow.HelpNeeded
                && Lookup(reader,helpCode,helpRow.Id) == reviewBeforeHelp
                && Progress(author,helpCode) == (reports.ShowMyReports ? helpReview : unavailable),
                "disabled help hides the note without clearing the choice or claim");
        }
        FileSystem.Data[ReportConfig.Path] = "{}";
        ReloadReportPolicy(host);
        Check(reports.AllowHelpUpdates && Progress(author,helpCode,true) ==
            "Votre signalement est en cours d’examen.\nVous avez indiqué ne plus avoir besoin d’aide."
            && Lookup(reader,helpCode,helpRow.Id) == reviewBeforeHelp + "\nThe reporter no longer needs help.",
            "restoring visibility reveals the retained choice on the same case");
        Check(Subscribe(reader) == subscribed && AnswerAlerts(reader,true) == "Answer alerts on for this session.",
            "reviewer explicitly restores both subscriptions after reporting was disabled");
        Check(ReviewedHelp(author,helpCode,true,true,true) == "Vous demandez toujours de l’aide. Le signalement reste ouvert."
            && helpRow.HelpNeeded && beforeHelpAlerts == (staffInbox.Count,guidanceReplies.Count,notices.Count,replies.Count)
            && Progress(author,helpCode) == helpReview
            && Lookup(reader,helpCode,helpRow.Id) == reviewBeforeHelp && Own(author) == "My open reports: 1/3 Wait remaining: 18s.",
            "reversing the flag restores the same review and preserves the original submission deadline");
        ReceiptChoices(author,1,true,helpCode);
        RealTime.NowDouble = helpStart + 30;
        Check(Own(author) == "My open reports: 1/3" && reports.Count == 1 && ReferenceEquals(reports.AtPage(1),helpRow)
            && ReferenceEquals(helpRow.Claim,helpClaim) && reportHistory.SequenceEqual(helpHistory),
            "help updates never release, resolve, replace the case, append audit or renew cooldown");
        Check(Resolve(reader,helpCode) == "Report resolved.","staff can still resolve the report");
        ReceiptChoices(author,1,true);
        var afterHelpClose = reportHistory.ToArray();
        Check(HelpQueue(reader) == "No open reports still need help." && OldestHelp(reader) == "No unclaimed requests for help."
            && ReviewedHelp(author,helpCode,false,false) == noUpdate && Help(author,helpCode,false,true) == "Mise à jour indisponible."
            && reports.Count == 0 && reportHistory.SequenceEqual(afterHelpClose),"closed receipt cannot change help or reopen");

        string Renew(Connection who,string code,bool french = false) =>
            Call(who,() => RenewClaimedReport(who,code,french));
        const string noRenewal = "Claim renewal unavailable.";
        string ReviewedRenewal(Connection reviewer,string code,bool accepted,bool french = false)
        {
            var request = Guid.NewGuid();
            var offset = claimChangeResults.Count;
            var history = reportHistory.ToArray();
            var message = Call(reviewer,() => ConfirmReportClaimAction(reviewer,code,french,request,release:false,renew:true));
            Check(claimChangeResults.Skip(offset).Single() == (reviewer,reviewer.Id,request,accepted)
                && history.SequenceEqual(reportHistory),"renewal reports the original live claim only, without audit changes");
            return message;
        }
        void RenewalPolicy(string source)
        {
            FileSystem.Data[ReportConfig.Path] = source;
            ReloadReportPolicy(host);
        }
        var untimedCode = OpenForAlert(author,target);
        var untimedRow = reports.AtPage(1);
        Check(ClaimOpen(reader,untimedRow.Id) == "Report claimed.","ordinary untimed claim before renewal opt-in");
        const string renew60 = """{"ClaimLifetimeSeconds":60,"AllowClaimRenewal":true}""";
        RenewalPolicy(renew60);
        Check(ReviewedRenewal(reader,untimedCode,false) == noRenewal && untimedRow.Claim is { RenewalUsed:false, RemainingSeconds:null }
            && Resolve(reader,untimedCode) == "Report resolved.","opt-in cannot convert an ordinary untimed claim");

        var renewalCode = OpenForAlert(author,target);
        var expiryCode = OpenForAlert(target,author,0);
        var renewalRow = reports.AtPage(1);
        var expiryRow = reports.AtPage(2);
        void OwnState(Connection who,bool claimed,string expected,Action turnover = null)
        {
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var output = (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count,ownReceiptState);
            var offset = ownChoices.Count;
            var assignments = (renewalRow.Claim,expiryRow.Claim);
            if (turnover != null) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who),"claim-state picker selects the reporter");
                turnover();
            };
            try
            {
                SendOwnClaimStateChoices(who,1,claimed,true,request);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && (expected == null ? ownChoices.Count == offset
                        : ownChoices.Skip(offset).Single() == (who,who.Id,request,expected,"",""))
                    && output == (reports.Count,reportHistory.Count,reportReplies.Count,replies.Count,ownReceiptState)
                    && ReferenceEquals(assignments.Item1,renewalRow.Claim) && ReferenceEquals(assignments.Item2,expiryRow.Claim),
                    "only current own report IDs by claim state, without selection, pruning or audit changes");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        OwnState(author,false,null,() => RenewalPolicy(renew60));
        OwnState(author,false,renewalCode);
        var renewalStart = RealTime.NowDouble;
        Check(ClaimOpen(reader,renewalRow.Id) == "Report claimed." && ClaimOpen(resolver,expiryRow.Id) == "Report claimed.",
            "both reviewers hold independent one-minute claims");
        OwnState(author,true,renewalCode);
        OwnState(target,true,expiryCode);
        OwnState(reader,true,"");
        OwnState(author,false,"");
        Prompt(renewalCode,false);
        Prompt(expiryCode,false,resolver,target);
        DetailPage(author,renewalCode);
        DetailPage(target,expiryCode);
        Check(Clarify(author,renewalCode,"renewal context") == "Clarification added to your report."
            && Call(reader,() => GiveReportGuidance(reader,renewalCode,"garage",false)) == "Guidance sent.",
            "claim carries an answer and guidance before renewal");
        var originalClaim = renewalRow.Claim;
        var staleRenewalReplies = reportReplies.Count;
        Time.NowDouble += 0.25;
        RenewClaimedReport(new Connection { Id = reader.Id, SteamId = reader.SteamId },renewalCode,false);
        Check(reportReplies.Count == staleRenewalReplies && !originalClaim.TryRenew(renewalStart - 1)
            && !originalClaim.RenewalUsed && originalClaim.ActiveDeadline(renewalStart) == renewalStart + 60,
            "same-ID stale reader and rollback cannot spend the renewal");
        var renewalHistory = reportHistory.ToArray();
        var renewalAlerts = (staffInbox.Count,guidanceReplies.Count);
        RealTime.NowDouble = renewalStart + 20;
        RenewalPolicy("""{"ClaimLifetimeSeconds":60}""");
        Check(Renew(reader,renewalCode) == noRenewal && !originalClaim.RenewalUsed,"disabled renewal leaves the live lease alone");
        RenewalPolicy("""{"ClaimLifetimeSeconds":120,"AllowClaimRenewal":true}""");
        Check(Renew(resolver,renewalCode,true) == "Renouvellement indisponible."
            && Renew(author,renewalCode) == denied && Renew(reader,renewalCode[..8]) == noRenewal
            && Lookup(reader,renewalCode,renewalRow.Id).Contains("Claim remaining: 40s | Renewal available")
            && ReviewedRenewal(reader,renewalCode,true) == "One-time renewal used. Claim remaining: 60s."
            && ReferenceEquals(originalClaim,renewalRow.Claim) && originalClaim.ActiveDeadline(RealTime.NowDouble) == renewalStart + 80,
            "only the current holder can restart the original duration from now without stacking time");
        RealTime.NowDouble = renewalStart + 59.99;
        DetailPage(target,expiryCode);
        DetailPage(author,"");
        var summaryLease = expiryRow.Claim;
        var summaryClock = summaryLease.RemainingSeconds;
        var summaryOutput = (reportReplies.Count,replies.Count,ownReceiptState);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,target) && summaryLease.IsActiveAt(RealTime.NowDouble) && expiryRow.DetailsPending,
                "personal summary selects the reporter while clarification is pending");
            RealTime.NowDouble = renewalStart + 60;
        };
        try
        {
            ShowMyReportSummary(target,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !summaryLease.IsActiveAt(RealTime.NowDouble)
                && summaryOutput == (reportReplies.Count,replies.Count,ownReceiptState),
                "expiry at delivery suppresses the obsolete pending clarification total");
        }
        finally { Rpc.OnNextRecipient = null; }
        OwnTotals(target,1,0,0);
        OwnState(target,false,expiryCode);
        OwnState(target,true,"");
        OwnState(author,true,renewalCode);
        Check(ReferenceEquals(expiryRow.Claim,summaryLease) && summaryClock == summaryLease.RemainingSeconds
            && expiryRow.DetailsPending,"fresh waiting total neither samples the claim clock nor prunes its pending details");
        DetailPage(target,"");
        Check(expiryRow.DetailsPending,"expired request is filtered without removing the original claim");
        OwnTotals(author,0,1,0);
        Check(ReviewedRenewal(resolver,expiryCode,false) == noRenewal && expiryRow.Claim == null
            && ReviewedRenewal(reader,renewalCode,false,true) == "Renouvellement déjà utilisé. Il reste 20 s."
            && ReferenceEquals(renewalRow.Claim,originalClaim) && originalClaim.ActiveDeadline(RealTime.NowDouble) == renewalStart + 80
            && Lookup(reader,renewalCode,renewalRow.Id).EndsWith("Clarification: renewal context\nClaim remaining: 20s | Renewal used\nGuidance sent: In the city guide, go to Shop and choose Open garage.")
            && renewalHistory.SequenceEqual(reportHistory) && renewalAlerts == (staffInbox.Count,guidanceReplies.Count),
            "expired peer denied, repeat keeps the original claim, answer, guidance, audit and private notifications");
        RenewalPolicy("{}");
        RealTime.NowDouble = renewalStart + 79.99;
        Check(Renew(reader,renewalCode) == noRenewal && ReferenceEquals(renewalRow.Claim,originalClaim)
            && Lookup(reader,renewalCode,renewalRow.Id).Contains("Claim remaining: 1s\nGuidance sent:"),
            "turning off renewal keeps the committed deadline");
        RenewalPolicy(renew60);
        OwnState(author,true,null,() => RealTime.NowDouble = renewalStart + 80);
        OwnState(author,false,renewalCode);
        OwnTotals(author,1,0,0,true);
        Check(Renew(reader,renewalCode) == noRenewal && renewalRow.Claim == null
            && Oldest(reader,renewalRow.Id) == ReadGranted(),"ordinary oldest sees the reopened claim at its exact renewed deadline");
        Check(ClaimOpen(reader,renewalRow.Id) == "Report claimed.","fresh claim after expiry");
        var replacedLease = renewalRow.Claim;
        afterReportReply = () => renewalRow.Claim = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],
            RealTime.NowDouble,RealTime.NowDouble+60,60);
        Check(ReviewedRenewal(reader,renewalCode,false) == "One-time renewal used. Claim remaining: 60s."
            && afterReportReply == null && replacedLease.RenewalUsed && !renewalRow.Claim.RenewalUsed
            && !ReferenceEquals(replacedLease,renewalRow.Claim),"same reviewer reclaim during feedback retires the old success");

        const string reviewers = """{"admins":{"Members":["76561198000000003","76561198000000004"],"Capabilities":["drn.reports.read","drn.reports.resolve","drn.staff.message"]},"chat":{"Members":["76561198000000001"],"Capabilities":["drn.staff.message"]}}""";
        const string assistanceEnabled = """{"Enabled":true,"MessageCooldownMilliseconds":2000}""";
        const string noReview = "Review request unavailable.";
        var assistedClaim = renewalRow.Claim;
        void RetireRenewal(bool expire)
        {
            var now = RealTime.NowDouble;
            var lease = new SessionReport.ClaimState(reader.Id,sessions[reader.Id],now-10,now+50,60);
            renewalRow.Claim = lease;
            var delivered = false;
            afterReportReply = () => Rpc.OnNextRecipient = recipient =>
            {
                Check(ReferenceEquals(reader,recipient) && lease.RenewalUsed && ReferenceEquals(renewalRow.Claim,lease),
                    "only the captured claim has renewed before the receipt");
                delivered = true;
                if (expire) RealTime.NowDouble = now+60;
                else renewalRow.Claim = assistedClaim;
            };
            try
            {
                Check(ReviewedRenewal(reader,renewalCode,false) == "One-time renewal used. Claim remaining: 60s."
                    && delivered && lease.ActiveDeadline(now) == now+60 && !assistedClaim.RenewalUsed
                    && ReferenceEquals(renewalRow.Claim,expire ? lease : assistedClaim),
                    "expiry or reclaim at delivery retires renewal success without extending another claim");
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                afterReportReply = null;
                RealTime.NowDouble = now;
                renewalRow.Claim = assistedClaim;
            }
        }
        RetireRenewal(false);
        RetireRenewal(true);
        var assistedDeadline = assistedClaim.ActiveDeadline(RealTime.NowDouble);
        var assistedHistory = reportHistory.ToArray();
        void MessagePolicy(string json)
        {
            FileSystem.Data[StaffMessageConfig.Path] = json;
            ReloadStaffMessages(host);
        }
        void Assist(Connection sender,string code,Connection recipient,string expected,bool french = false,bool preview = false,Connection also = null,int? invitations = null,bool interrupted = false)
        {
            Time.NowDouble += 0.25;
            var prior = staffInbox.Count;
            var outputs = (replies.Count,reportReplies.Count,guidanceReplies.Count,notices.Count,Log.Lines.Count);
            var timestamps = lastStaffMessage.ToArray();
            var nonce = Guid.NewGuid();
            var start = reviewDispatches.Count;
            var statuses = reviewReadiness.Count;
            var previous = renewalRow.Reviewers?.ToDictionary(p => p.Key,p => p.Value);
            if (invitations.HasValue || interrupted) HandleReportAssistance(sender,code,french,statusOnly:false,request:nonce);
            else if (preview) HandleReportAssistance(sender,code,french,statusOnly:true);
            else AskForReportAssistance(sender,code,french);
            Check(reviewReadiness.Count == statuses && (invitations.HasValue
                ? reviewDispatches.Skip(start).Single() == (sender,sender.Id,nonce,invitations.Value)
                : reviewDispatches.Count == start),"only the current typed dispatch replies once to its sender");
            if (invitations is int count)
            {
                var recorded = renewalRow.Reviewers?.Count(pair => !ReferenceEquals(previous?.GetValueOrDefault(pair.Key),pair.Value)) ?? 0;
                Check(recorded == Math.Max(0,count) && (count > 0 || lastStaffMessage.SequenceEqual(timestamps)),
                    "only newly recorded receipts count and an empty or refused send spends no cooldown");
            }
            Check(!preview || lastStaffMessage.SequenceEqual(timestamps),"review status never spends sender cooldown");
            Check(Rpc.Recipient == null && (recipient == null ? staffInbox.Count == prior
                : also == null ? staffInbox.Count == prior+1 && staffInbox.Last() == (recipient,expected)
                : staffInbox.Count == prior+2 && staffInbox.Skip(prior).Contains((recipient,expected))
                    && staffInbox.Skip(prior).Contains((also,expected)))
                && outputs == (replies.Count,reportReplies.Count,guidanceReplies.Count,notices.Count,Log.Lines.Count)
                && ReferenceEquals(renewalRow.Claim,assistedClaim) && assistedClaim.ActiveDeadline(RealTime.NowDouble) == assistedDeadline
                && expiryRow.Claim == null && reportHistory.SequenceEqual(assistedHistory),
                "exact private second review delivery with unchanged claim and history: " + expected);
        }
        string ReviewInbox(Connection who,int page = 1,bool french = false) =>
            Call(who,() => ShowMyReviewRequests(who,page,french));
        void ReviewChoices(Connection who,string first,int page = 1)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var before = (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count,staffChoices.Count);
            var cooldowns = lastStaffMessage.ToArray();
            reviewChoices.Clear();
            ShowMyReviewRequests(who,page,true,nonce);
            Check(reviewChoices.Single() == (who,who.Id,nonce,first,"","") && Rpc.Recipient == null
                && before == (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count,staffChoices.Count)
                && ReferenceEquals(renewalRow.Claim,assistedClaim) && reportHistory.SequenceEqual(assistedHistory)
                && lastStaffMessage.SequenceEqual(cooldowns),"review picker exposes only delivered IDs without claiming, sending or dismissing");
        }
        void Availability(Connection who,bool? change,string expected,bool french = false,bool timed = false,bool fifteen = false)
        {
            var before = staffInbox.Count;
            var sent = lastStaffMessage.ToArray();
            Time.NowDouble += 0.25;
            if (fifteen) PauseReviewRequestsForFifteenMinutes(who,french);
            else if (timed) PauseReviewRequestsForFiveMinutes(who,french);
            else ReviewAvailability(who,change,french);
            Check((expected == null ? staffInbox.Count == before : staffInbox.Skip(before).Single() == (who,expected))
                && Rpc.Recipient == null && lastStaffMessage.SequenceEqual(sent)
                && ReferenceEquals(renewalRow.Claim,assistedClaim) && reportHistory.SequenceEqual(assistedHistory),
                "review preference is private and leaves cooldown, claim and history unchanged");
        }
        void PauseSnapshot(Connection who,int? seconds,bool replaceAdmission = false)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var previous = reviewPauseReplies.Count;
            var before = (staffInbox.Count,reportReplies.Count,replies.Count);
            var pauses = pausedReviews.ToArray();
            var sent = lastStaffMessage.ToArray();
            if (replaceAdmission)
            {
                var original = sessions[who.Id];
                var successor = new Session { Owner = who };
                var registrations = staffSnapshotAdmissions.ToArray();
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,who),"pause status selects the current reviewer");
                    sessions[who.Id] = successor;
                };
                try
                {
                    SendReviewPause(who,nonce);
                    Check(ReferenceEquals(sessions[who.Id],successor) && staffSnapshotAdmissions.SequenceEqual(registrations),
                        "replacement admission cannot inherit the previous pause snapshot");
                }
                finally { Rpc.OnNextRecipient = null; sessions[who.Id] = original; }
            }
            else
            {
                SendReviewPause(who,Guid.Empty);
                SendReviewPause(who,nonce);
            }
            Check((seconds == null ? reviewPauseReplies.Count == previous :
                reviewPauseReplies.Skip(previous).Single() == (who,who.Id,nonce,seconds.Value))
                && Rpc.Recipient == null && before == (staffInbox.Count,reportReplies.Count,replies.Count)
                && pausedReviews.Count == pauses.Length && pauses.All(row => ReferenceEquals(pausedReviews.GetValueOrDefault(row.Key),row.Value))
                && lastStaffMessage.SequenceEqual(sent) && reportHistory.SequenceEqual(assistedHistory),
                "one private availability snapshot without changing breaks, message cooldown or report history");
        }
        const string accepting = "Accepting new second-review requests for this session.";
        const string paused = "New second-review requests paused for this session.";
        const string emptyReviews = "No review requests on this page.";
        var deliveredReview = $"Second review requests 1/1 | No assignment\n{renewalCode}";
        Reload(reviewers);
        MessagePolicy(assistanceEnabled);
        CheckAccessSnapshot(reader,(true,true,true,false));
        CheckAccessSnapshot(author,(false,false,true,false));
        Assist(resolver,renewalCode,resolver,noReview);
        Assist(reader,expiryCode,reader,noReview);
        Assist(reader,renewalRow.Id.ToString("D"),reader,noReview);
        Availability(reader,false,paused);
        Availability(reader,null,paused,timed:true);
        Availability(reader,null,paused,fifteen:true);
        const string timedPause = "New second-review requests paused for 300 s more.";
        Availability(resolver,null,timedPause,timed:true);
        var pauseStart = RealTime.NowDouble;
        var pausedAdmission = sessions[resolver.Id];
        PauseSnapshot(reader,-1);
        PauseSnapshot(author,-2);
        PauseSnapshot(new Connection { Id = resolver.Id, SteamId = resolver.SteamId },null);
        PauseSnapshot(resolver,null,replaceAdmission:true);
        PauseSnapshot(resolver,300);
        try
        {
            RealTime.NowDouble = double.NaN;
            PauseSnapshot(resolver,-2);
            RealTime.NowDouble = pauseStart - 1;
            PauseSnapshot(resolver,-2);
            RealTime.NowDouble = pauseStart + 299.5;
            Availability(resolver,null,"New second-review requests paused for 1 s more.",fifteen:true);
            PauseSnapshot(resolver,1);
            RealTime.NowDouble = pauseStart + 300;
            PauseSnapshot(resolver,0);
        }
        finally { RealTime.NowDouble = pauseStart; }
        Check(ReviewPauseRemaining(resolver,new object(),pauseStart) == 0
            && ReviewPauseRemaining(resolver,pausedAdmission,pauseStart-1) == -1
            && ReviewPauseRemaining(resolver,pausedAdmission,pauseStart+299.5) == 1
            && ReviewPauseRemaining(resolver,pausedAdmission,pauseStart+300) == 0
            && !pausedReviews.ContainsKey(resolver.Id),"timed break belongs to one admission and expires exactly at 300 seconds");
        Availability(resolver,null,accepting);
        Availability(resolver,null,"Nouvelles demandes de deuxième avis en pause encore 900 s.",true,fifteen:true);
        var longPause = pausedReviews[resolver.Id];
        try
        {
            PauseSnapshot(resolver,900);
            RealTime.NowDouble = pauseStart + 300;
            Availability(resolver,null,"New second-review requests paused for 600 s more.",timed:true);
            RealTime.NowDouble = pauseStart + 899.5;
            Availability(resolver,null,"New second-review requests paused for 1 s more.",fifteen:true);
            Check(ReferenceEquals(longPause,pausedReviews[resolver.Id]),"neither timed request replaces a live fifteen-minute break");
            RealTime.NowDouble = pauseStart + 900;
            PauseSnapshot(resolver,0);
            Availability(resolver,null,accepting);
            Check(!pausedReviews.ContainsKey(resolver.Id),"fifteen-minute break expires at its original deadline");
        }
        finally { RealTime.NowDouble = pauseStart; }
        void Readiness(string code,bool available,int wait)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var prior = reviewReadiness.Count;
            var deliveries = renewalRow.Reviewers?.ToArray() ?? [];
            var sends = lastStaffMessage.ToArray();
            var messages = (staffInbox.Count,replies.Count,reportReplies.Count);
            HandleReportAssistance(reader,code,true,statusOnly:true,request:nonce);
            Check(reviewReadiness.Skip(prior).Single() == (reader,reader.Id,nonce,available,wait)
                && Rpc.Recipient == null && messages == (staffInbox.Count,replies.Count,reportReplies.Count)
                && lastStaffMessage.SequenceEqual(sends) && deliveries.SequenceEqual(renewalRow.Reviewers?.ToArray() ?? [])
                && ReferenceEquals(renewalRow.Claim,assistedClaim) && reportHistory.SequenceEqual(assistedHistory),
                "private reviewer availability and wait never send an invitation or spend message cooldown");
        }
        Readiness(expiryCode,false,-1);
        var readinessBeforeLoss = (reviewReadiness.Count,reviewDispatches.Count,staffInbox.Count,replies.Count,reportReplies.Count);
        var readinessClocks = lastStaffMessage.ToArray();
        var readinessRegistrations = staffSnapshotAdmissions.ToArray();
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && ReferenceEquals(renewalRow.Claim,assistedClaim)
                && renewalRow.Reviewers == null && renewalRow.ReviewDispatch == null,
                "readiness reaches the original claimant before any invitation");
            renewalRow.Claim = null;
        };
        try
        {
            HandleReportAssistance(reader,renewalCode,true,statusOnly:true,request:Guid.NewGuid());
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && renewalRow.Claim == null
                && renewalRow.Reviewers == null && renewalRow.ReviewDispatch == null
                && readinessBeforeLoss == (reviewReadiness.Count,reviewDispatches.Count,staffInbox.Count,replies.Count,reportReplies.Count)
                && staffSnapshotAdmissions.SequenceEqual(readinessRegistrations) && lastStaffMessage.SequenceEqual(readinessClocks)
                && reportHistory.SequenceEqual(assistedHistory),
                "claim loss during readiness suppresses the reply without registering, inviting or spending cooldown");
        }
        finally { Rpc.OnNextRecipient = null; renewalRow.Claim = assistedClaim; }
        Readiness(renewalCode,true,0);
        Assist(reader,renewalCode,reader,"Second review | Another reviewer available: yes | Cooldown remaining: 0 ms",preview:true);
        Assist(reader,renewalCode,resolver,"Second review requested for report " + renewalCode);
        Assist(reader,renewalCode,reader,"Demande de deuxième avis | Autre membre disponible : oui | Délai restant : 2000 ms",true,preview:true);
        Readiness(renewalCode,true,2000);
        Assist(reader,renewalCode,null,null,invitations:-1);
        Availability(reader,true,accepting);
        Availability(resolver,null,accepting);
        var priorPause = staffInbox.Count;
        ReviewAvailability(resolver,false,false);
        ReviewAvailability(resolver,true,false);
        Check(staffInbox.Count == priorPause,"immediate pause is silent and early resume does not override it");
        Availability(resolver,null,"Nouvelles demandes de deuxième avis en pause pour cette session.",true);
        Assist(reader,renewalCode,reader,"Second review | Another reviewer available: no | Cooldown remaining: 2000 ms",preview:true);
        Readiness(renewalCode,false,2000);
        var priorReviewSend = lastStaffMessage.ToArray();
        var deliveredInbox = renewalRow.Reviewers;
        var retiredInboxRow = deliveredInbox[resolver.Id];
        var reviewOutput = (reportReplies.Count,staffInbox.Count,replies.Count);
        reviewChoices.Clear();
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver) && deliveredInbox.Remove(resolver.Id),
                "withdraw the exact invitation during review picker delivery");
        };
        try
        {
            ShowMyReviewRequests(resolver,1,true,Guid.NewGuid());
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && reviewChoices.Count == 0
                && !deliveredInbox.ContainsKey(resolver.Id) && reviewOutput == (reportReplies.Count,staffInbox.Count,replies.Count),
                "withdrawn invitation cannot reach the reviewer as a stale page or fallback");
            ReviewChoices(resolver,"");
        }
        finally { Rpc.OnNextRecipient = null; deliveredInbox[resolver.Id] = retiredInboxRow; }
        ReviewChoices(resolver,renewalCode);
        ReviewChoices(resolver,"",2);
        ReviewChoices(reader,"");
        Check(ReviewInbox(resolver) == deliveredReview
            && ReviewInbox(resolver,french:true) == $"Deuxièmes avis demandés 1/1 | Aucune attribution\n{renewalCode}"
            && ReviewInbox(resolver,2) == emptyReviews && ReviewInbox(reader) == emptyReviews
            && lastStaffMessage.SequenceEqual(priorReviewSend) && ReferenceEquals(renewalRow.Claim,assistedClaim)
            && reportHistory.SequenceEqual(assistedHistory),"only the delivered case appears without assignment or cooldown changes");
        Availability(resolver,true,accepting);
        Check(Subscribe(resolver) == subscribed && AnswerAlerts(resolver,true,true) == "Alertes de réponse activées pour cette session."
            && NotificationStatus(resolver) == "Queue alerts: on in English | Answer alerts: on in French | Second-review requests: accepting"
            && Alerts(resolver,true,true) == "Avis de résolution activés pour cette session.",
            "reviewer starts with invitations and both staff streams alongside personal notices");
        StaffAlertRead(resolver,(2,3,0));
        Availability(resolver,null,timedPause,timed:true);
        var initialBreak = pausedReviews[resolver.Id];
        Availability(resolver,null,"Nouvelles demandes de deuxième avis en pause encore 300 s.",true,timed:true);
        Check(ReferenceEquals(initialBreak,pausedReviews[resolver.Id]) && ReviewInbox(resolver) == deliveredReview
            && NotificationStatus(resolver).EndsWith(" | Second-review requests: paused for 300 s more"),
            "repeat keeps the break deadline, combined status and previous invitation");
        StaffAlertRead(resolver,(2,3,300));
        Check(ReferenceEquals(initialBreak,pausedReviews[resolver.Id]),"reading staff status does not renew the timed pause");
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver) && ReferenceEquals(initialBreak,pausedReviews[resolver.Id]),
                "status selected the reviewer while the original pause was live");
            Time.NowDouble += 0.25;
            ReviewAvailability(resolver,true,false);
        };
        try
        {
            // Only the nested resume may deliver. The outer French pause status is obsolete.
            Availability(resolver,null,accepting,french:true);
            Check(Rpc.OnNextRecipient == null && !pausedReviews.ContainsKey(resolver.Id),
                "manual resume retires the timed pause and suppresses the stale status");
        }
        finally { Rpc.OnNextRecipient = null; }
        Availability(resolver,null,"Vous acceptez les nouvelles demandes de deuxième avis pour cette session.",true);
        PauseSnapshot(resolver,0);
        Availability(resolver,null,timedPause,timed:true);
        Availability(resolver,null,timedPause);
        Availability(resolver,true,accepting);
        Check(!pausedReviews.ContainsKey(resolver.Id),"manual resume retires the timed pause");
        var languageQueue = queueAlerts[resolver.Id];
        var languageAnswer = answerAlerts[resolver.Id];
        var languageQueueTime = languageQueue.LastSent;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver) && !languageQueue.French && !languageAnswer.French,
                "both English choices commit before the language receipt");
            Time.NowDouble += 0.25;
            ChangeClaimAnswerAlerts(resolver,true,false);
        };
        try
        {
            Check(Call(resolver,() => ChangeStaffAlertLanguage(resolver,false)) == "Answer alerts on for this session."
                && Rpc.OnNextRecipient == null && !ReferenceEquals(languageAnswer,answerAlerts[resolver.Id])
                && !answerAlerts[resolver.Id].French && ReferenceEquals(languageQueue,queueAlerts[resolver.Id])
                && languageQueue.LastSent.Equals(languageQueueTime),
                "same-language enrollment replacement delivers only its own acknowledgement");
        }
        finally { Rpc.OnNextRecipient = null; }
        var priorAlertTimes = (queueAlerts[resolver.Id].LastSent,answerAlerts[resolver.Id].LastSent);
        Check(Call(resolver,() => ChangeStaffAlertLanguage(resolver,false)) == "Queue and answer alerts in English."
            && NotificationStatus(resolver) == "Queue alerts: on in English | Answer alerts: on in English | Second-review requests: accepting"
            && priorAlertTimes == (queueAlerts[resolver.Id].LastSent,answerAlerts[resolver.Id].LastSent)
            && ResolutionStatus(resolver) == "Resolution alerts on in French.",
            "staff language changes preserve hint clocks, review availability and personal language");
        Check(Call(resolver,() => PauseStaffNotifications(resolver,false)) ==
                "Queue and answer alerts off. New second-review requests paused for this session."
            && QueueStatus(resolver) == sessionOff && AnswerStatus(resolver) == answersOff
            && ResolutionStatus(resolver) == "Resolution alerts on in French."
            && ReviewInbox(resolver) == deliveredReview && ReferenceEquals(renewalRow.Claim,assistedClaim)
            && reportHistory.SequenceEqual(assistedHistory) && lastStaffMessage.SequenceEqual(priorReviewSend),
            "staff pause preserves the old invitation, claim, history, cooldown and personal notices");
        Check(Call(resolver,() => ChangeStaffAlertLanguage(resolver,true)) == "Aucune alerte de file ou de réponse active."
            && !queueAlerts.ContainsKey(resolver.Id) && !answerAlerts.ContainsKey(resolver.Id),
            "staff language cannot subscribe a paused reviewer");
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver),"empty language response targets the reviewer");
            Time.NowDouble += 0.25;
            ChangeStaffQueueAlerts(resolver,true,false);
        };
        try
        {
            Check(Call(resolver,() => ChangeStaffAlertLanguage(resolver,true)) == subscribed
                && Rpc.OnNextRecipient == null && !queueAlerts[resolver.Id].French && !answerAlerts.ContainsKey(resolver.Id),
                "new queue enrollment retires the empty response without inheriting its requested language");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(Subscribe(resolver,false) == "Queue alerts off.",
            "restore the paused reviewer without changing invitation preferences");
        Check(NotificationStatus(resolver,true) ==
            "Alertes de file : désactivées | Alertes de réponse : désactivées | Demandes de deuxième avis : en pause",
            "private combined status distinguishes a paused reviewer from unavailable invitations");
        Availability(resolver,null,paused);
        Assist(reader,renewalCode,reader,"Second review | Another reviewer available: no | Cooldown remaining: 2000 ms",preview:true);
        var oldReviewer = resolver;
        Leave(resolver);
        resolver = Join(resolver.SteamId.Value,resolver.Id);
        Availability(oldReviewer,false,null);
        Availability(resolver,null,accepting);
        ReviewChoices(resolver,"");
        Check(ReviewInbox(resolver) == emptyReviews,"same account and connection ID do not inherit a review request");
        var reviewTime = RealTime.NowDouble;
        Time.NowDouble += 0.25;
        var blockedSend = staffInbox.Count;
        SendStaffMessage(reader,"ordinary follow-up");
        Check(staffInbox.Count == blockedSend+1 && staffInbox.Last() ==
            (reader,"Use 1–240 plain characters and wait 2000 ms between messages.") && Rpc.Recipient == null,
            "assistance uses the ordinary staff message cooldown");
        RealTime.NowDouble = reviewTime + 1.99;
        Assist(reader,renewalCode,reader,"Demande de renfort indisponible.",true);
        RealTime.NowDouble = reviewTime + 2;
        MessagePolicy("""{"Enabled":false}""");
        Assist(reader,renewalCode,reader,noReview);
        MessagePolicy("""{"Enabled":true,"MaxMessageLength":8}""");
        Assist(reader,renewalCode,reader,noReview);
        MessagePolicy(assistanceEnabled);
        Assist(new Connection { Id = reader.Id, SteamId = reader.SteamId },renewalCode,null,null);
        Availability(resolver,false,paused);
        Assist(reader,renewalCode,reader,"Second review | Another reviewer available: no | Cooldown remaining: 0 ms",preview:true);
        Assist(reader,renewalCode,reader,"No other reviewer available.");
        Assist(reader,renewalCode,null,null,invitations:0);
        Availability(resolver,true,accepting);
        var staleReviewer = new Connection { Id = resolver.Id, SteamId = resolver.SteamId };
        Connection.All.Remove(resolver);
        Connection.All.Add(staleReviewer);
        try
        {
            Assist(reader,renewalCode,reader,"Second review | Another reviewer available: no | Cooldown remaining: 0 ms",preview:true);
            Assist(reader,renewalCode,reader,"No other reviewer available.");
        }
        finally
        {
            Connection.All.Remove(staleReviewer);
            Connection.All.Add(resolver);
        }
        Assist(reader,renewalCode,resolver,"Deuxième avis demandé pour le signalement " + renewalCode,true);
        RealTime.NowDouble += 2;
        const string reviewOff = """{"Enabled":true,"AllowReviewRequests":false,"MessageCooldownMilliseconds":2000}""";
        MessagePolicy(reviewOff);
        Check(NotificationStatus(resolver).EndsWith(" | Second-review requests: unavailable"),
            "disabled review policy cannot be reported as a personal pause");
        Assist(reader,renewalCode,reader,noReview,preview:true);
        Assist(reader,renewalCode,reader,noReview);
        MessagePolicy(assistanceEnabled);
        var extraReviewer = Join(76561198000000099);
        var threeReviewers = reviewers.Replace("76561198000000004", "76561198000000004\",\"76561198000000099");
        // Keep messaging access so this reaches the inbox check, not the staff-channel denial.
        Reload(reviewers.Replace("76561198000000001", "76561198000000001\",\"76561198000000099"));
        Check(StaffParticipant(extraReviewer) && ReviewInbox(extraReviewer) == "Review requests unavailable.",
            "a stable denial discloses no review inbox");
        var deniedInboxOutput = (reportReplies.Count,replies.Count,staffInbox.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,extraReviewer),"inbox denial targets only the requesting reviewer");
            Reload(threeReviewers);
        };
        try
        {
            Time.NowDouble += 0.25;
            ShowMyReviewRequests(extraReviewer,1,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && deniedInboxOutput == (reportReplies.Count,replies.Count,staffInbox.Count),
                "restoring reviewer access during delivery suppresses the stale denial without a fallback");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(CurrentReviewer(extraReviewer,sessions[extraReviewer.Id],extraReviewer.SteamId.Value)
            && ReviewInbox(extraReviewer) == emptyReviews,
            "second eligible peer reads the empty inbox before assistance policy changes");
        afterStaffDelivery = () =>
        {
            FileSystem.Data[StaffMessageConfig.Path] = reviewOff;
            if (!staffMessages.TryReload(out var error)) throw new Exception(error);
        };
        Assist(reader,renewalCode,resolver,"Second review requested for report " + renewalCode,interrupted:true);
        Check(afterStaffDelivery == null && !staffMessages.Current.AllowReviewRequests,
            "mid-delivery opt-out suppresses the remaining eligible reviewer");
        MessagePolicy(assistanceEnabled);
        Check(ReviewInbox(extraReviewer) == emptyReviews,"eligible peer skipped during delivery has no inbox row");
        void RequestBoth(bool typed = false,bool replaceAtReceipt = false)
        {
            RealTime.NowDouble += 2;
            var dispatchAdmission = sessions[reader.Id];
            if (replaceAtReceipt)
            {
                afterStaffDelivery = () => afterStaffDelivery = () => Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,reader) && renewalRow.ReviewDispatch != null,
                        "receipt filter selects the claimant after both invitations");
                    sessions[reader.Id] = new Session { Owner = reader };
                };
            }
            try
            {
                Assist(reader,renewalCode,resolver,"Second review requested for report " + renewalCode,
                    also:extraReviewer,invitations:typed ? 2 : null,interrupted:replaceAtReceipt);
                if (replaceAtReceipt)
                    Check(!ReferenceEquals(sessions[reader.Id],dispatchAdmission) && renewalRow.ReviewDispatch == null
                        && lastStaffMessage[reader.SteamId.Value] == RealTime.NowDouble,
                        "replaced claimant receives no dispatch receipt and the completed send retains its cooldown");
            }
            finally
            {
                if (replaceAtReceipt)
                {
                    afterStaffDelivery = null;
                    Rpc.OnNextRecipient = null;
                    sessions[reader.Id] = dispatchAdmission;
                }
            }
            Check(ReviewInbox(resolver) == deliveredReview && ReviewInbox(extraReviewer) == deliveredReview,
                "deliberate request gives each current reviewer one receipt");
        }
        RequestBoth(typed:true);
        Guid ReviewSnapshotFor(Connection who,int count,bool outgoing = false)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var prior = (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count);
            var responses = outgoing ? cancellationReviews : dismissalReviews;
            responses.Clear();
            if (outgoing) SendReviewCancellation(who,nonce);
            else SendReviewDismissal(who,nonce);
            var row = responses.Single();
            Check(row.Filter == who && row.Recipient == who.Id && row.Request == nonce && row.Count == count
                && (row.Token == Guid.Empty) == (count == 0) && Rpc.Recipient == null
                && prior == (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count),
                "private review binds nonce and issues a token only for a nonempty snapshot");
            return row.Token;
        }
        Guid ReviewDismissalFor(Connection who,int count) => ReviewSnapshotFor(who,count);
        void InvitationResult(Connection who,Guid token,bool outgoing,int expected,bool french = false)
        {
            var nonce = Guid.NewGuid();
            var offset = reviewBatchResults.Count;
            var before = (staffInbox.Count,replies.Count,notices.Count,reportReplies.Count);
            ConfirmReviewBatch(who,token,outgoing,french,nonce);
            Check(reviewBatchResults.Skip(offset).Single() == (who,who.Id,nonce,expected)
                && before == (staffInbox.Count,replies.Count,notices.Count,reportReplies.Count - (expected < 0 ? 0 : 1))
                && Rpc.Recipient == null,"one private invitation count without repeat notices or broadcasts");
        }
        void IgnoreDismissal(Connection who,Guid token)
        {
            var prior = (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count);
            ConfirmReviewDismissal(who,token,false);
            Check(prior == (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count),
                "foreign, expired, revoked and spent review tokens are silent");
        }
        var openBeforeDismissal = reports.Count;
        ReviewDismissalFor(reader,0);
        void KeepReview(Connection who,Guid token,bool outgoing)
        {
            var prior = (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count,sessions[who.Id].NextRequest);
            AbandonReviewPreview(who,token,outgoing);
            Check(prior == (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count,sessions[who.Id].NextRequest)
                && reportHistory.SequenceEqual(assistedHistory) && ReferenceEquals(renewalRow.Claim,assistedClaim),
                "Keep is silent and cannot spend another request, release the claim or alter history");
        }
        var dismissalAdmission = sessions[resolver.Id];
        var dismissalSuccessor = new Session { Owner = resolver };
        var dismissalReceipt = renewalRow.Reviewers[resolver.Id];
        var dismissalOutput = (reportReplies.Count,staffInbox.Count,replies.Count,dismissalReviews.Count);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver),"dismissal preview selected the original reviewer");
            sessions[resolver.Id] = dismissalSuccessor;
        };
        try
        {
            SendReviewDismissal(resolver,Guid.NewGuid());
            Check(ReferenceEquals(sessions[resolver.Id],dismissalSuccessor) && Rpc.Recipient == null
                && dismissalOutput == (reportReplies.Count,staffInbox.Count,replies.Count,dismissalReviews.Count)
                && ReferenceEquals(renewalRow.Reviewers[resolver.Id],dismissalReceipt),
                "reviewer turnover suppresses dismissal preview without withdrawing the invitation");
        }
        finally { Rpc.OnNextRecipient = null; sessions[resolver.Id] = dismissalAdmission; }
        var keptIncoming = ReviewDismissalFor(resolver,1);
        KeepReview(resolver,keptIncoming,false);
        IgnoreDismissal(resolver,keptIncoming);
        Check(ReviewInbox(resolver) == deliveredReview,"keeping an inbox invitation retires its exact confirmation");
        var expiredDismissal = ReviewDismissalFor(resolver,1);
        RealTime.NowDouble += 10;
        IgnoreDismissal(resolver,expiredDismissal);
        Check(ReviewInbox(resolver) == deliveredReview,"exclusive ten-second deadline preserves the invitation");
        void DeclineUnavailable(Connection reviewer)
        {
            var before = staffInbox.Count;
            var claim = renewalRow.Claim;
            Check(Call(reviewer,() => DeclineOwnReviewRequest(reviewer,renewalCode,false)) == noReview
                && staffInbox.Count == before && ReferenceEquals(renewalRow.Claim,claim),
                "revoked, consumed or superseded invitation cannot notify a claimant");
        }
        var revokedDismissal = ReviewDismissalFor(extraReviewer,1);
        Reload(reviewers);
        IgnoreDismissal(extraReviewer,revokedDismissal);
        Check(ReviewInbox(resolver) == deliveredReview,"revoking another reviewer leaves this inbox intact");
        Reload(threeReviewers);
        RequestBoth(replaceAtReceipt:true);
        var restoredDismissal = ReviewDismissalFor(extraReviewer,1);
        Reload(reviewers);
        Reload(threeReviewers);
        IgnoreDismissal(extraReviewer,restoredDismissal);
        DeclineUnavailable(extraReviewer);
        Check(ReviewInbox(extraReviewer) == emptyReviews && ReviewInbox(resolver) == deliveredReview,
            "restored reviewer rights cannot revive an earlier invitation or token");
        RequestBoth();
        var beforeRoleReload = ReviewDismissalFor(resolver,1);
        Reload(threeReviewers);
        IgnoreDismissal(resolver,beforeRoleReload);
        var beforePolicyReload = ReviewDismissalFor(resolver,1);
        MessagePolicy(assistanceEnabled);
        IgnoreDismissal(resolver,beforePolicyReload);
        Check(ReviewInbox(resolver) == deliveredReview && ReviewInbox(extraReviewer) == deliveredReview,
            "unchanged successful staff reloads retire confirmations but keep eligible invitations");
        var retainedDismissal = ReviewDismissalFor(resolver,1);
        Reload("{");
        MessagePolicy("{");
        PruneReportClaims();
        Check(Call(resolver,() => ConfirmReviewDismissal(resolver,retainedDismissal,false)) ==
                "Requests dismissed from your inbox only: 1." && ReviewInbox(resolver) == emptyReviews
            && ReviewInbox(extraReviewer) == deliveredReview && ReferenceEquals(renewalRow.Claim,assistedClaim)
            && openBeforeDismissal == reports.Count && reportHistory.SequenceEqual(assistedHistory),
            "failed assignments and messaging reloads plus ordinary pruning preserve a usable review");
        Reload(threeReviewers);
        MessagePolicy(assistanceEnabled);
        RequestBoth();
        void AcknowledgeReceipt(bool notify)
        {
            var prior = staffInbox.Count;
            var cooldown = lastStaffMessage.ToArray();
            Check(Call(resolver,() => AcknowledgeOwnReviewRequest(resolver,renewalCode,true)) ==
                    "Réception confirmée. La demande reste dans votre boîte."
                && staffInbox.Count == prior + (notify ? 1 : 0)
                && (!notify || staffInbox.Last() == (reader,"A reviewer has seen your second-review request."))
                && ReviewInbox(resolver) == deliveredReview && ReferenceEquals(renewalRow.Claim,assistedClaim)
                && reportHistory.SequenceEqual(assistedHistory) && lastStaffMessage.SequenceEqual(cooldown),
                "only the original claimant receives one anonymous acknowledgment per receipt without reassignment");
        }
        var ackAdmission = sessions[resolver.Id];
        var ackReceipt = renewalRow.Reviewers[resolver.Id];
        var ackOutput = (reportReplies.Count,replies.Count);
        var ackInbox = staffInbox.Count;
        var ackClocks = lastStaffMessage.ToArray();
        afterStaffDelivery = () => Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver) && ackReceipt.Acknowledged,
                "reviewer feedback follows the committed acknowledgment");
            sessions[resolver.Id] = new Session { Owner = resolver };
        };
        try
        {
            Time.NowDouble += 0.25;
            AcknowledgeOwnReviewRequest(resolver,renewalCode,true);
            Check(!ReferenceEquals(sessions[resolver.Id],ackAdmission) && Rpc.Recipient == null
                && ackOutput == (reportReplies.Count,replies.Count)
                && staffInbox.Skip(ackInbox).Single() == (reader,"A reviewer has seen your second-review request.")
                && ReferenceEquals(renewalRow.Reviewers[resolver.Id],ackReceipt)
                && ReferenceEquals(renewalRow.Claim,assistedClaim) && reportHistory.SequenceEqual(assistedHistory)
                && lastStaffMessage.SequenceEqual(ackClocks),
                "claimant notified once without promising a replacement reviewer an inherited inbox entry");
        }
        finally { afterStaffDelivery = null; Rpc.OnNextRecipient = null; sessions[resolver.Id] = ackAdmission; }
        AcknowledgeReceipt(false);
        var originalDismissal = ReviewDismissalFor(resolver,1);
        RequestBoth();
        Check(Call(resolver,() => InvitationResult(resolver,originalDismissal,false,0)) ==
                "Requests dismissed from your inbox only: 0." && ReviewInbox(resolver) == deliveredReview,
            "same report reissued under the same claim has a different receipt");
        AcknowledgeReceipt(true);
        var freshDismissal = ReviewDismissalFor(resolver,1);
        KeepReview(resolver,originalDismissal,false);
        KeepReview(resolver,freshDismissal,true);
        KeepReview(new Connection { Id = resolver.Id, SteamId = resolver.SteamId },freshDismissal,false);
        IgnoreDismissal(extraReviewer,freshDismissal);
        Check(freshDismissal != originalDismissal && Call(resolver,() => InvitationResult(resolver,freshDismissal,false,1,true)) ==
                "Demandes retirées de votre boîte uniquement : 1." && ReviewInbox(resolver) == emptyReviews
            && ReviewInbox(extraReviewer) == deliveredReview && openBeforeDismissal == reports.Count
            && ReferenceEquals(assistedClaim,renewalRow.Claim) && reportHistory.SequenceEqual(assistedHistory),
            "only the confirming reviewer loses the invitation without releasing or resolving the report");
        InvitationResult(resolver,freshDismissal,false,-1);
        RequestBoth();
        var replacedDismissal = renewalRow.Reviewers[resolver.Id];
        var dismissalBaseline = (Reports:reportReplies.Count,Plain:replies.Count,Inbox:staffInbox.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,resolver) && !renewalRow.Reviewers.ContainsKey(resolver.Id),
                "dismissal has removed only the old receipt before confirming");
            RealTime.NowDouble += 2;
            Time.NowDouble += 0.25;
            AskForReportAssistance(reader,renewalCode,false);
        };
        try
        {
            Time.NowDouble += 0.25;
            DismissOwnReviewRequest(resolver,renewalCode,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && reportReplies.Count == dismissalBaseline.Reports && replies.Count == dismissalBaseline.Plain
                && staffInbox.Count == dismissalBaseline.Inbox + 2
                && staffInbox.TakeLast(2).Contains((resolver,"Second review requested for report " + renewalCode))
                && staffInbox.TakeLast(2).Contains((extraReviewer,"Second review requested for report " + renewalCode))
                && !ReferenceEquals(replacedDismissal,renewalRow.Reviewers[resolver.Id])
                && ReferenceEquals(assistedClaim,renewalRow.Claim) && ReviewInbox(resolver) == deliveredReview,
                "same-report resend suppresses obsolete dismissal success and preserves the replacement without notifying the claimant");
        }
        finally { Rpc.OnNextRecipient = null; }
        var beforeDismiss = lastStaffMessage.ToArray();
        Check(Call(resolver,() => DismissOwnReviewRequest(resolver,renewalCode,true)) ==
                "Demande retirée de votre boîte de réception uniquement."
            && ReviewInbox(resolver) == emptyReviews && ReviewInbox(extraReviewer) == deliveredReview
            && Call(resolver,() => DismissOwnReviewRequest(resolver,renewalCode,false)) == noReview
            && lastStaffMessage.SequenceEqual(beforeDismiss) && reportHistory.SequenceEqual(assistedHistory)
            && ReferenceEquals(assistedClaim,renewalRow.Claim),"dismissal is private to one reviewer and cannot release the case");
        ReviewChoices(resolver,"");
        ReviewChoices(extraReviewer,renewalCode);
        RequestBoth();
        AcknowledgeReceipt(true);
        var beforeDecline = staffInbox.Count;
        var declineCooldown = lastStaffMessage.ToArray();
        Check(Call(resolver,() => DeclineOwnReviewRequest(resolver,renewalCode,true)) ==
                "Demande déclinée et retirée de votre boîte."
            && staffInbox.Count == beforeDecline+1
            && staffInbox.Last() == (reader,"A reviewer is unable to help with your second-review request.")
            && ReviewInbox(resolver) == emptyReviews && ReviewInbox(extraReviewer) == deliveredReview
            && lastStaffMessage.SequenceEqual(declineCooldown) && reportHistory.SequenceEqual(assistedHistory)
            && ReferenceEquals(assistedClaim,renewalRow.Claim) && assistedClaim.ActiveDeadline(RealTime.NowDouble) == assistedDeadline,
            "decline after acknowledgment removes only the responder's receipt and privately informs the claimant once");
        DeclineUnavailable(resolver);
        RequestBoth();
        void IgnoreCancellation(Connection who,Guid token)
        {
            var prior = (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count);
            ConfirmReviewCancellation(who,token,false);
            Check(prior == (reports.Count,reportReplies.Count,staffInbox.Count,replies.Count),
                "foreign, expired, replaced or consumed outgoing review is silent");
        }
        ReviewSnapshotFor(resolver,0,outgoing:true);
        var outgoingInbox = renewalRow.Reviewers;
        var outgoingReceipts = outgoingInbox.ToArray();
        var previewOutput = (cancellationReviews.Count,reportReplies.Count,staffInbox.Count,replies.Count);
        Time.NowDouble += 0.25;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && ReferenceEquals(renewalRow.Claim,assistedClaim)
                && reviewCancellations.ContainsKey(reader.Id),"outgoing preview staged for the original claimant");
            renewalRow.Claim = null;
        };
        try
        {
            SendReviewCancellation(reader,Guid.NewGuid());
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && renewalRow.Claim == null
                && !reviewCancellations.ContainsKey(reader.Id) && outgoingInbox.SequenceEqual(outgoingReceipts)
                && previewOutput == (cancellationReviews.Count,reportReplies.Count,staffInbox.Count,replies.Count)
                && reportHistory.SequenceEqual(assistedHistory),
                "lost claim retires the cancellation preview without cancelling or delivering");
        }
        finally
        {
            Rpc.OnNextRecipient = null;
            // Claim changes detach the inbox. Restore the same receipt objects for a deliberate retry.
            renewalRow.Claim = assistedClaim;
            foreach (var pair in outgoingReceipts) renewalRow.RememberReview(assistedClaim,pair.Key,pair.Value);
        }
        var keptOutgoing = ReviewSnapshotFor(reader,1,outgoing:true);
        Check(outgoingReceipts.Length == 2 && outgoingReceipts.All(pair =>
                ReferenceEquals(renewalRow.Reviewers.GetValueOrDefault(pair.Key),pair.Value)),
            "fresh outgoing review preserves both exact invitations");
        KeepReview(reader,keptOutgoing,true);
        IgnoreCancellation(reader,keptOutgoing);
        Check(ReviewInbox(extraReviewer) == deliveredReview,"keeping outgoing invitations preserves the peer inbox");
        var expiredOutgoing = ReviewSnapshotFor(reader,1,outgoing:true);
        RealTime.NowDouble += 10;
        InvitationResult(reader,expiredOutgoing,true,-1);
        var reissuedOutgoing = ReviewSnapshotFor(reader,1,outgoing:true);
        RequestBoth();
        Check(Call(reader,() => InvitationResult(reader,reissuedOutgoing,true,0)) ==
                "Reports with outgoing review requests cancelled: 0."
            && ReviewInbox(resolver) == deliveredReview && ReviewInbox(extraReviewer) == deliveredReview,
            "new invitations on the same report survive confirmation of an older snapshot");
        var obsoleteOutgoing = ReviewSnapshotFor(reader,1,outgoing:true);
        var currentOutgoing = ReviewSnapshotFor(reader,1,outgoing:true);
        KeepReview(reader,obsoleteOutgoing,true);
        KeepReview(reader,currentOutgoing,false);
        KeepReview(new Connection { Id = reader.Id, SteamId = reader.SteamId },currentOutgoing,true);
        IgnoreCancellation(reader,obsoleteOutgoing);
        IgnoreCancellation(resolver,currentOutgoing);
        Check(Call(reader,() => InvitationResult(reader,currentOutgoing,true,1,true)) ==
                "Signalements avec demandes de deuxième avis annulées : 1."
            && ReviewInbox(resolver) == emptyReviews && ReviewInbox(extraReviewer) == emptyReviews
            && reports.Count == openBeforeDismissal && ReferenceEquals(renewalRow.Claim,assistedClaim)
            && reportHistory.SequenceEqual(assistedHistory),
            "only the holder cancels one report across two inboxes without changing its claim");
        InvitationResult(reader,currentOutgoing,true,-1);
        RequestBoth();
        string CancelReviews(Connection who,string code,bool french = false,int? stopped = null)
        {
            var nonce = Guid.NewGuid();
            var start = cancellationResults.Count;
            var batches = reviewBatchResults.Count;
            var message = Call(who,() => {
                if (stopped.HasValue) CancelOwnReviewRequests(who,code,french,nonce);
                else CancelOwnReviewRequests(who,code,french);
            });
            Check(reviewBatchResults.Count == batches && (stopped.HasValue
                ? cancellationResults.Skip(start).Single() == (who,who.Id,nonce,stopped.Value)
                : cancellationResults.Count == start),"single cancellation only answers its own request with the exact stopped count");
            return message;
        }
        const string noCancel = "Cancellation unavailable.";
        var beforeCancel = lastStaffMessage.ToArray();
        Check(CancelReviews(resolver,renewalCode,stopped:-1) == noCancel && CancelReviews(reader,expiryCode) == noCancel
            && ReviewInbox(resolver) == deliveredReview && ReviewInbox(extraReviewer) == deliveredReview
            && CancelReviews(reader,renewalCode,true,2) == "Demandes de deuxième avis annulées. Vous gardez le signalement."
            && ReviewInbox(resolver) == emptyReviews && ReviewInbox(extraReviewer) == emptyReviews
            && CancelReviews(reader,renewalCode,stopped:0) == "No outstanding review requests to cancel."
            && lastStaffMessage.SequenceEqual(beforeCancel) && reportHistory.SequenceEqual(assistedHistory)
            && ReferenceEquals(renewalRow.Claim,assistedClaim) && assistedClaim.ActiveDeadline(RealTime.NowDouble) == assistedDeadline,
            "only the holder cancels this exact review without releasing, resolving or extending the claim");
        foreach (var replaceAtText in new[] { false, true })
        {
            RequestBoth();
            var cancelAdmission = sessions[reader.Id];
            var cancelOutput = (cancellationResults.Count,reviewBatchResults.Count,staffInbox.Count);
            var cancelClocks = lastStaffMessage.ToArray();
            void ReplaceAtCancellation(Connection viewer)
            {
                Check(ReferenceEquals(viewer,reader) && renewalRow.Reviewers is { Count: 0 },
                    "single cancellation removes both invitations before selecting the result recipient");
                sessions[reader.Id] = new Session { Owner = reader };
            }
            try
            {
                if (replaceAtText)
                {
                    Time.NowDouble += 0.25;
                    var priorText = (reportReplies.Count,replies.Count);
                    Rpc.OnNextRecipient = ReplaceAtCancellation;
                    CancelOwnReviewRequests(reader,renewalCode,true,Guid.NewGuid());
                    Check(priorText == (reportReplies.Count,replies.Count),
                        "turnover inside private text delivery suppresses the French cancellation notice");
                }
                else
                {
                    afterReportReply = () => Rpc.OnNextRecipient = ReplaceAtCancellation;
                    Check(Call(reader,() => CancelOwnReviewRequests(reader,renewalCode,false,Guid.NewGuid())) ==
                        "Review requests cancelled. You still hold the claim.",
                        "original claimant receives exactly one notice before typed result turnover");
                }
                Check(!ReferenceEquals(sessions[reader.Id],cancelAdmission) && Rpc.Recipient == null
                    && cancelOutput == (cancellationResults.Count,reviewBatchResults.Count,staffInbox.Count),
                    "successor receives no result after a committed cancellation");
            }
            finally { afterReportReply = null; Rpc.OnNextRecipient = null; sessions[reader.Id] = cancelAdmission; }
            Check(ReviewInbox(resolver) == emptyReviews && ReviewInbox(extraReviewer) == emptyReviews
                && CancelReviews(reader,renewalCode,stopped:0) == "No outstanding review requests to cancel."
                && ReferenceEquals(renewalRow.Claim,assistedClaim) && reportHistory.SequenceEqual(assistedHistory)
                && lastStaffMessage.SequenceEqual(cancelClocks),"fresh retry reports zero without replay or changes to the claim");
        }
        Leave(extraReviewer);
        RealTime.NowDouble += 2;
        Assist(reader,renewalCode,resolver,"Second review requested for report " + renewalCode);
        var formerOutgoing = ReviewSnapshotFor(reader,1,outgoing:true);
        Check(ReviewInbox(resolver) == deliveredReview
            && ClaimOpen(reader,renewalRow.Id,true) == "Report claim released."
            && ReviewInbox(resolver) == emptyReviews && ClaimOpen(resolver,renewalRow.Id) == "Report claimed.",
            "release retires the receipt before the new holder takes the case");
        DeclineUnavailable(resolver);
        var beforeLateAck = staffInbox.Count;
        Check(Call(resolver,() => AcknowledgeOwnReviewRequest(resolver,renewalCode,false)) == noReview
            && staffInbox.Count == beforeLateAck,"a former reviewer cannot acknowledge a receipt after claim replacement");
        var successorClaim = renewalRow.Claim;
        var successorHistory = reportHistory.ToArray();
        Time.NowDouble += 0.25;
        AskForReportAssistance(resolver,renewalCode,false);
        Check(Call(reader,() => ConfirmReviewCancellation(reader,formerOutgoing,false)) ==
                "Reports with outgoing review requests cancelled: 0."
            && ReviewInbox(reader) == deliveredReview && CancelReviews(reader,renewalCode) == noCancel
            && ReviewInbox(reader) == deliveredReview && ReferenceEquals(renewalRow.Claim,successorClaim)
            && reportHistory.SequenceEqual(successorHistory),"the former claimant cannot cancel a successor's request");
        Check(ClaimOpen(resolver,renewalRow.Id,true) == "Report claim released."
            && ClaimOpen(reader,renewalRow.Id) == "Report claimed." && ReviewInbox(reader) == emptyReviews,
            "reclaiming the case never revives a previous review request");
        RealTime.NowDouble += 2;
        Time.NowDouble += 0.25;
        AskForReportAssistance(reader,renewalCode,false);
        Check(ReviewInbox(resolver) == deliveredReview,"one live invitation before cancellation and reclaim");
        var claimAtCancel = renewalRow.Claim;
        var cancelRequest = Guid.NewGuid();
        var cancelStart = cancellationResults.Count;
        var confirmationStart = reportReplies.Count;
        var cancelInbox = staffInbox.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,reader) && renewalRow.Reviewers is { Count: 0 }
                && ReferenceEquals(renewalRow.Claim,claimAtCancel),"one cancellation commits before the claim changes");
            Time.NowDouble += 0.25;
            ChangeReportClaim(reader,renewalCode,true);
            Time.NowDouble += 0.25;
            ChangeReportClaim(reader,renewalCode,false);
        };
        try
        {
            Time.NowDouble += 0.25;
            CancelOwnReviewRequests(reader,renewalCode,false,cancelRequest);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && staffInbox.Count == cancelInbox
                && renewalRow.Claim != null && !ReferenceEquals(renewalRow.Claim,claimAtCancel)
                && reportReplies.Skip(confirmationStart).SequenceEqual([
                    (reader,reader.Id,"Report claim released.",Guid.Empty),(reader,reader.Id,"Report claimed.",Guid.Empty)])
                && cancellationResults.Skip(cancelStart).Single() == (reader,reader.Id,cancelRequest,1),
                "same reviewer reclaim retires the old claim confirmation but preserves the exact cancellation count");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(ReviewInbox(resolver) == emptyReviews
            && CancelReviews(reader,renewalCode,stopped:0) == "No outstanding review requests to cancel.",
            "the replacement claim cannot replay the committed cancellation");
        FileSystem.Data.Remove(StaffMessageConfig.Path);
        Reload(roles);
        Check(Renew(reader,renewalCode) == denied && renewalRow.Claim == null,"revoked resolution authority cannot extend a claim");
        Reload(dual);
        RenewalPolicy("{}");
        Check(reports.Resolve(renewalRow.Id) && reports.Resolve(expiryRow.Id),"clear renewal fixtures");
        string Withdraw(Connection caller,string code,bool french = false) =>
            Call(caller,() => WithdrawPersonalReport(caller,code,french));
        string ConfirmWithdrawal(Connection caller,string code,bool accepted,bool french = false)
        {
            var token = Guid.NewGuid();
            var offset = withdrawalResults.Count;
            var feedback = Call(caller,() => ConfirmPersonalWithdrawal(caller,code,french,token));
            Check(withdrawalResults.Skip(offset).Single() == (caller,caller.Id,token,accepted)
                && ownReceiptState == (caller,caller.Id,Guid.Empty,false),
                "correlated withdrawal targets the current author without driving legacy receipt controls");
            return feedback;
        }
        const string cannotWithdraw = "Report withdrawal unavailable.";
        var withdrawalCode = OpenForAlert(author,target);
        var withdrawalRow = reports.AtPage(1);
        var beforeWithdrawal = reportHistory.ToArray();
        Check(Withdraw(target,withdrawalCode) == cannotWithdraw && Withdraw(author,withdrawalCode[..8]) == cannotWithdraw
            && reports.Count == 1 && reportHistory.SequenceEqual(beforeWithdrawal)
            && ClaimOpen(reader,withdrawalRow.Id) == "Report claimed.","foreign and partial receipts preserve the queue");
        var assignedClaim = withdrawalRow.Claim;
        Check(ConfirmWithdrawal(author,withdrawalCode,false,true) == "Retrait du signalement indisponible."
            && assignedClaim != null && ReferenceEquals(assignedClaim,withdrawalRow.Claim),
            "author cannot withdraw an assigned report");
        RenewalPolicy("""{"AllowWithdrawal":false}""");
        Check(Withdraw(author,withdrawalCode,true) == "Le retrait des signalements est désactivé."
            && ReferenceEquals(assignedClaim,withdrawalRow.Claim)
            && ClaimOpen(reader,withdrawalRow.Id,true) == "Report claim released.",
            "disabled withdrawal leaves an assigned claim intact and permits staff release");
        RenewalPolicy("{}");
        var withdrawalAlerts = (staffInbox.Count,guidanceReplies.Count,notices.Count);
        const string withdrawalOff = """{"AllowWithdrawal":false}""";
        var unclaimedHistory = reportHistory.ToArray();
        Check(Progress(author,withdrawalCode) == openStatus && ownReceiptState == (author,author.Id,withdrawalRow.Id,true),
            "unclaimed report offers withdrawal before the policy changes");
        RenewalPolicy(withdrawalOff);
        Check(Withdraw(author,withdrawalCode) == "Report withdrawal is disabled."
            && ownReceiptState == (author,author.Id,withdrawalRow.Id,false)
            && Progress(author,withdrawalCode) == openStatus && ownReceiptState == (author,author.Id,withdrawalRow.Id,false)
            && ReferenceEquals(reports.AtPage(1),withdrawalRow) && reportHistory.SequenceEqual(unclaimedHistory),
            "a stale withdrawal control cannot remove the open row after opt-out");
        RenewalPolicy("{}");
        Check(ConfirmWithdrawal(author,withdrawalCode,true,true) == $"Votre signalement a été retiré. ID {withdrawalCode}"
            && ConfirmWithdrawal(author,withdrawalCode,false) == cannotWithdraw
            && reports.Count == 0 && Progress(author,withdrawalCode) == $"Your report was withdrawn. ID {withdrawalCode}"
            && ownReceiptState == (author,author.Id,withdrawalRow.Id,false)
            && Progress(target,withdrawalCode) == unavailable
            && Trail(reader,withdrawalCode).StartsWith($"Report trail 1/1\nWithdrawn by author | {withdrawalCode} | ")
            && reportHistory.Where(row => row.ReportId == withdrawalRow.Id).Select(row => row.Action)
                .SequenceEqual([ReportChange.Claimed,ReportChange.Released,ReportChange.Withdrawn]),
            "exact unclaimed receipt leaves the queue with distinct private progress and staff history");
        OwnDirection(author,withdrawalCode,"");
        var afterWithdrawal = reportHistory.ToArray();
        try
        {
            RetireOwnPage(true,() => Check(reportHistory.RemoveAll(row => row.ReportId == withdrawalRow.Id
                && row.Action == ReportChange.Withdrawn) == 1,"evict only the withdrawn receipt during delivery"));
            RetainedChoices(author,1,true);
        }
        finally { reportHistory.Clear(); reportHistory.AddRange(afterWithdrawal); }
        RetainedChoices(author,1,true,withdrawalCode);
        RetainedChoices(reader,1,true);
        OwnChoices(author,null);
        ReceiptChoices(author,1,true);
        string WithdrawnPage(Connection who,int page = 1,bool french = false) =>
            Call(who,() => ShowOwnWithdrawnReports(who,page,french));
        const string noWithdrawals = "No retained receipts for your withdrawn reports.";
        Check(WithdrawnPage(author) == $"My withdrawn reports 1/1\n{withdrawalCode}"
            && WithdrawnPage(author,french:true) == $"Mes signalements retirés 1/1\n{withdrawalCode}"
            && WithdrawnPage(author,2) == "Invalid page."
            && WithdrawnPage(target) == noWithdrawals && WithdrawnPage(reader) == noWithdrawals
            && !Closed(author).Contains(withdrawalCode) && reports.Count == 0
            && reportHistory.SequenceEqual(afterWithdrawal),
            "withdrawn history exposes only the author receipt, separate from resolutions and staff review");
        Check(Withdraw(author,withdrawalCode) == cannotWithdraw && reports.Count == 0
            && reportHistory.SequenceEqual(afterWithdrawal) && withdrawalAlerts == (staffInbox.Count,guidanceReplies.Count,notices.Count),
            "repeated withdrawal cannot add history or emit resolution alerts");
        RenewalPolicy(withdrawalOff);
        Check(WithdrawnPage(author) == $"My withdrawn reports 1/1\n{withdrawalCode}"
            && Progress(author,withdrawalCode) == $"Your report was withdrawn. ID {withdrawalCode}"
            && WithdrawnPage(target) == noWithdrawals && Progress(target,withdrawalCode) == unavailable
            && reports.Count == 0 && reportHistory.SequenceEqual(afterWithdrawal),
            "disabling new withdrawals keeps earlier private receipts readable only by the author");
        RenewalPolicy("{}");
        RealTime.NowDouble += 120;
        RenewalPolicy("""{"OneOpenPerTarget":true}""");
        var duplicateTarget = new Connection { SteamId = target.SteamId, Id = Guid.NewGuid() };
        Connection.All.Add(duplicateTarget);
        try
        {
            Check(File("ambiguous target").StartsWith("Check the other") && reports.Count == 0,
                "two active connections for one account cannot be selected by roster order");
        }
        finally { Connection.All.Remove(duplicateTarget); }
        Check(File("pair first").StartsWith("Report received."),"unambiguous retry opens the pair");
        var pairId = reports.AtPage(1).Id;
        RealTime.NowDouble += 31;
        RenewalPolicy("""{"OneOpenPerTarget":true,"ShowMyReports":false}""");
        Check(File("pair again") == "You already have an open report for this player.",
            "hidden personal history discloses no receipt on refusal");
        RenewalPolicy("""{"OneOpenPerTarget":true}""");
        Check(File("pair again") == $"You already have an open report for this player. Existing receipt: {pairId:N}"
            && FileFr("pair again") == $"Vous avez déjà un signalement ouvert pour ce joueur. Référence existante : {pairId:N}"
            && reports.Count == 1 && reports.AtPage(1).Id == pairId,"open pair refusal keeps the original receipt");
        Check(Call(reader,() => SubmitReport(reader,targetId,"different author")).StartsWith("Report received.")
            && File("different subject",reader.SteamId.Value.ToString()).StartsWith("Report received.") && reports.Count == 3,
            "neither another author nor another subject shares the pair restriction");
        RenewalPolicy("{}");
        void RetireAuthorResult(Action<Guid> send,string expected)
        {
            var originalAuthor = sessions[author.Id];
            var nextAuthor = new Session { Owner = author };
            var before = (noteResults.Count,withdrawalResults.Count,helpResults.Count);
            afterReportReply = () => Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,author),"personal result uses the original author filter");
                sessions[author.Id] = nextAuthor;
            };
            try
            {
                var message = Call(author,() => send(Guid.NewGuid()));
                Check(message == expected && ReferenceEquals(sessions[author.Id],nextAuthor)
                    && before == (noteResults.Count,withdrawalResults.Count,helpResults.Count),
                    "same-account rejoin after private feedback cannot inherit a typed author result");
            }
            finally
            {
                sessions[author.Id] = originalAuthor;
                afterReportReply = null;
                Rpc.OnNextRecipient = null;
            }
        }
        void RetiredHelp(Guid nonce) => ChangeReportHelpNeeded(author,pairId.ToString("N"),false,false,nonce);
        void RetiredNote(Guid nonce) => SendClarificationDraft(author,pairId.ToString("N"),"final note",false,nonce);
        void RetiredWithdrawal(Guid nonce) => ConfirmPersonalWithdrawal(author,pairId.ToString("N"),false,nonce);
        RetireAuthorResult(RetiredHelp,noHelp);
        RetireAuthorResult(RetiredHelp,noHelp);
        Check(!reports.AtPage(1).HelpNeeded,"retiring the author receipt preserves the help decision");
        RetireAuthorResult(RetiredNote,"Clarification added to your report.");
        RetireAuthorResult(RetiredNote,refused);
        Check(reports.AtPage(1).Clarification == "final note","only the first clarification committed");
        RetireAuthorResult(RetiredWithdrawal,$"Your report was withdrawn. ID {pairId:N}");
        RetireAuthorResult(RetiredWithdrawal,cannotWithdraw);
        Check(reports.Count == 2 && reports.FindOpen(pairId,out _) == null
            && reportHistory.Count(row => row.ReportId == pairId && row.Action == ReportChange.Withdrawn) == 1,
            "receipt retirement never repeats or rolls back the withdrawal");
        Check(reportReplies.Count(r => r.Text.Contains(detail)) == 2
            && reportReplies.Where(r => r.Text.Contains(detail)).All(r => r.Filter.SteamId == reader.SteamId)
            && !replies.Any(text => text.Contains(detail)) && !Log.Lines.Any(text => text.Contains(detail)),
            "only the two requested staff detail reads include the clarification");
        Check(notices.Count == 0 && replies.Count == welcomes + personalReads && !replies.Any(text => text.Contains(reason))
            && !Log.Lines.Any(text => text.Contains(reason))
            && reportReplies.Where(r => r.Text.Contains(reason)).All(r => r.Filter.SteamId == reader.SteamId),
            "no reason in logs, broadcasts, ordinary replies or nonreader reports");
    }
}
