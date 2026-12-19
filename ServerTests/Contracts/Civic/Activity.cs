public sealed partial class GameManager
{
    private void ExerciseActivity(bool enabled)
    {
        var player = new Connection { SteamId = 8061 };
        void Join()
        {
            Connection.All.Add(player);
            additionalPlayers[player] = new Actor { Owner = player, Scene = Scene };
            if (!OpenProfile(player)) throw new Exception("activity admission");
        }
        Join();
        var writes = LocalStore.Writes.Count;
        void Expect(double now, string action, string expected)
        {
            Time.NowDouble = now;
            replies.Clear();
            recipients.Clear();
            if (action == null) AdvanceActivity();
            else RunRoleplay(player, action, Guid.Empty);
            Check((expected == null ? replies.Count == 0 && recipients.Count == 0 :
                replies.Single() == ReplyStatus(player) + expected && recipients.Single() == (player, player.Id))
                && LocalStore.Writes.Count == writes, $"private activity sample {now} {action} {expected}");
        }
        if (!enabled)
        {
            Expect(0.5, "activitystatus", "Activity reminders are disabled.");
            Expect(1, "activity", "Activity reminders are disabled.");
            Expect(2, "rest", "Rest is disabled.");
            Expect(3, "stoprest", "Rest is disabled.");
            Expect(4, "reststatus", "Rest is disabled.");
            Expect(5, "restbenefit", "Rest is disabled.");
            Expect(600, null, null);
        }
        else
        {
            const string start = "Rest started. Stay still for 5 seconds.";
            const string idle = "You are not resting.";
            Expect(1, "activity", "Activity acknowledged. Private reminder after 60 seconds without movement.");
            var original = Accounts.Get(player.Id);
            Expect(1.5, "activitystatus", "No activity reminder pending.");
            Expect(2, null, null);
            Expect(61.5, "activitystatus", "Activity reminder in 1s if you stay still.");
            Expect(62, "activitystatus", "Activity reminder due.");
            Expect(62, null, "You have been stationary. Use rp activity to check in. Your job is unchanged.");
            Expect(62.5, "activitystatus", "No activity reminder pending.");
            Expect(63, null, null);
            Expect(123, null, null);
            Check(ReferenceEquals(original, Accounts.Get(player.Id)) && sessions[player.Id].CustomJob == null,
                "activitystatus neither rearms a delivered reminder nor changes employment");
            Expect(124, "rest", start);
            additionalPlayers[player].Position = new(2);
            Expect(125, "reststatus", "Resting. 4 seconds remaining.");
            Expect(125.75, "reststatus", "Resting. 4 seconds remaining.");
            additionalPlayers[player].Position = new(3);
            Expect(129, null, "Rest interrupted.");
            Expect(130, "reststatus", idle);
            Expect(131, "rest", start);
            Expect(132, "stoprest", "Rest cancelled.");
            Expect(136, null, null);
            Expect(137, "rest", start);
            CloseProfile(player);
            Connection.All.Remove(player);
            player = new Connection { SteamId = player.SteamId, Id = player.Id };
            Join();
            Expect(138, "reststatus", idle);
            Expect(142, null, null);
            Expect(143, "rest", start);
            additionalPlayers[player] = new Actor { Owner = player, Scene = Scene };
            Expect(144, null, "Rest interrupted.");
            Expect(145, "rest", start);
            additionalPlayers[player].Position = new(3);
            Expect(146, null, "Rest interrupted.");
            Expect(147, "rest", start);
            Expect(148, "stoprest", "Rest cancelled.");
            Expect(152, null, null);
            var before = Accounts.Get(player.Id);
            Expect(153, "needs", "Fullness: 100/100.");
            Expect(153.25, "rest", start);
            Expect(158.25, null, "Rest complete.");
            Expect(159, null, null);
            Expect(163, "needs", "Fullness: 99/100.");
            Check(sessions[player.Id].Rest.BenefitRemaining(163) == 0 && ReferenceEquals(before, Accounts.Get(player.Id)),
                "default zero benefit preserves normal hunger drain and inventory");
            Expect(163.25, "restbenefit", "Rest benefits are disabled.");
            FileSystem.Data[RestConfig.Path] = """{"Enabled":true,"SecondsToRest":5,"RestBenefitSeconds":10}""";
            Check(restPolicy.TryReload(out _), "enable optional rest benefit");
            const string available = "Complete a rest to pause fullness drain for 10s.";
            const string complete = "Rest complete. Fullness drain paused for 10s.";
            Expect(164, "rest", start);
            Expect(165, "stoprest", "Rest cancelled.");
            Expect(165.5, "restbenefit", available);
            Expect(166, "rest", start);
            Expect(171, null, complete);
            Expect(171.5, "restbenefit", "Fullness drain paused for 10s.");
            Expect(180, "needs", "Fullness: 99/100.");
            Expect(181, "restbenefit", available);
            // Eight seconds of the next point accrued before the pause. Only two remain.
            Expect(182.75, "needs", "Fullness: 99/100.");
            Expect(183, "needs", "Fullness: 98/100.");
            Check(ReferenceEquals(before, Accounts.Get(player.Id)) && sessions[player.Id].Needs.LastFoodReceipt == Guid.Empty,
                "rest benefit preserves the fractional clock without restoring food or changing inventory");
            Expect(184, "rest", start);
            Expect(189, null, complete);
            CloseProfile(player);
            Connection.All.Remove(player);
            player = new Connection { SteamId = player.SteamId, Id = player.Id };
            Join();
            Expect(190, "restbenefit", available);
            Expect(190.5, "needs", "Fullness: 100/100.");
            Expect(200.5, "needs", "Fullness: 99/100.");
            FileSystem.Data[ActivityConfig.Path] = """{"Enabled":true,"ReminderSeconds":60,"FollowUpSeconds":60}""";
            Check(activityPolicy.TryReload(out _), "enable private follow-up");
            Time.NowDouble = 200.75;
            RunRoleplay(player, "courier", sessions[player.Id].Route.Ticket);
            var enrolled = Accounts.Get(player.Id);
            Check(enrolled.Job == JobId.Courier, "active courier before idle reminders");
            writes = LocalStore.Writes.Count;
            Expect(201, "activity", "Activity acknowledged. Private reminder after 60 seconds without movement.");
            Expect(202, null, null);
            Expect(280, null, "You have been stationary. Use rp activity to check in. Your job is unchanged.");
            Expect(339.5, "activitystatus", "Follow-up reminder in 1s if you stay still.");
            Expect(340, "activitystatus", "Follow-up reminder due.");
            Expect(340, null, "Still away? Use rp activity to check in or rp citizen to leave your job and cancel your route. No change was made.");
            Expect(401, null, null);
            Check(ReferenceEquals(enrolled, Accounts.Get(player.Id)) && enrolled.Job == JobId.Courier, "private follow-up preserves active Courier");

            FileSystem.Data[RestConfig.Path] = """{"Enabled":true,"SecondsToRest":5,"RestBenefitSeconds":10,"RestBenefitCooldownSeconds":20}""";
            Check(restPolicy.TryReload(out _), "enable post-benefit wait");
            Expect(402, "rest", start);
            Expect(407, null, complete);
            Expect(416.5, "restbenefit", "Fullness drain paused for 1s.");
            Expect(417, "restbenefit", "You can rest now. Next fullness pause available in 20s.");
            Expect(418, "rest", start);
            Expect(423, null, "Rest complete. Next fullness pause available in 14s.");
            Check(sessions[player.Id].Rest.BenefitRemaining(423) == 0, "completed rest during wait does not pause fullness");
            Expect(432, "rest", start);
            Expect(436.5, "restbenefit", "You can rest now. Next fullness pause available in 1s.");
            Expect(437, null, complete);
        }
        CloseProfile(player);
        Connection.All.Remove(player);
    }

    public static void CheckActivity()
    {
        var policy = new ActivityConfig();
        var timer = new ActivityReminder();
        var writes = LocalStore.Writes.Count;
        bool Sample(double now, float x = 0, bool live = true) =>
            timer.ShouldRemind(now, live && policy.Enabled, new Vector3(x), policy.ReminderSeconds, policy.MovementTolerance, policy.FollowUpSeconds);

        FileSystem.Data.Remove(ActivityConfig.Path);
        Check(policy.TryReload(out _) && policy.FollowUpSeconds == 0 && !Sample(0) && !Sample(600), "activity reminder dormant by default");
        FileSystem.Data[ActivityConfig.Path] = """{"Enabled":true,"ReminderSeconds":60}""";
        Check(policy.TryReload(out _) && policy.MovementTolerance == 8 && !Sample(601) && !Sample(660, 4) && Sample(661, 8)
            && !Sample(721, 8), "one activity reminder per idle stretch including eight units of drift");
        Check(!Sample(722, 9) && !Sample(781, 14) && Sample(782, 17) && !Sample(842, 17),
            "movement beyond original anchor starts a fresh reminder interval");
        timer.MarkActive();
        Check(!Sample(843) && !Sample(902) && Sample(903), "explicit activity restarts a full interval");
        Check(!Sample(1000, live: false) && !Sample(10) && !Sample(70) && !Sample(1000)
            && !Sample(1059) && Sample(1060), "ineligible sample prevents stale clock catch-up");
        timer = new ActivityReminder();
        Check(!Sample(0) && Sample(60) && LocalStore.Writes.Count == writes,
            "fresh reminder has independent time and no profile writes");
        foreach (var tolerance in new[] { 0, 64 })
        {
            FileSystem.Data[ActivityConfig.Path] = $$"""{"Enabled":true,"ReminderSeconds":60,"MovementTolerance":{{tolerance}}}""";
            timer = new ActivityReminder();
            Check(policy.TryReload(out _) && policy.MovementTolerance == tolerance && !Sample(0)
                && Sample(60, tolerance), "inclusive activity movement tolerance " + tolerance);
            var beyond = MathF.BitIncrement(tolerance);
            Check(!Sample(61, beyond) && !Sample(120, beyond) && Sample(121, beyond),
                "movement just beyond tolerance rearms for a full interval " + tolerance);
        }
        foreach (var invalid in new[] { "-1", "65", "1.5", "true", "\"8\"", "8,\"MovementTolerance\":0" })
        {
            FileSystem.Data[ActivityConfig.Path] = "{\"Enabled\":false,\"MovementTolerance\":" + invalid + "}";
            Check(!policy.TryReload(out _) && policy.Enabled && policy.ReminderSeconds == 60 && policy.MovementTolerance == 64,
                "malformed activity edit retains prior settings " + invalid);
        }
        foreach (var delay in new[] { 3600, 60 })
        {
            FileSystem.Data[ActivityConfig.Path] = $$"""{"FollowUpSeconds":{{delay}},"Enabled":true,"ReminderSeconds":60}""";
            Check(policy.TryReload(out _) && policy.FollowUpSeconds == delay, "valid follow-up interval " + delay);
        }
        foreach (var invalid in new[] { """{"FollowUpSeconds":60}""", """{"Enabled":false,"FollowUpSeconds":60}""",
            """{"Enabled":true,"FollowUpSeconds":59}""", """{"Enabled":true,"FollowUpSeconds":3601}""" })
        {
            FileSystem.Data[ActivityConfig.Path] = invalid;
            Check(!policy.TryReload(out _) && policy.Enabled && policy.FollowUpSeconds == 60,
                "invalid follow-up retains enabled policy " + invalid);
        }
        timer = new ActivityReminder();
        Check(!Sample(0) && timer.FollowUpRemainingSeconds(90) == null && Sample(100.5) && !timer.IsFollowUp
            && timer.FollowUpRemainingSeconds(100.5) == 60, "late first emission starts full follow-up window");
        Check(!Sample(160.49) && timer.FollowUpRemainingSeconds(160.49) == 1
            && timer.FollowUpRemainingSeconds(160.5) == 0 && Sample(160.5) && timer.IsFollowUp
            && !Sample(160.5) && !Sample(600) && timer.FollowUpRemainingSeconds(600) == null,
            "read-only countdown and exactly one additional reminder");
        foreach (var reset in new[] { "movement", "check-in", "ineligible", "clock", "position" })
        {
            timer = new ActivityReminder();
            Check(!Sample(0) && Sample(60) && !timer.IsFollowUp, "first reminder before " + reset);
            if (reset == "check-in") timer.MarkActive();
            var x = reset == "movement" ? 9 : 0;
            Check(!Sample(reset == "clock" ? double.NaN : 90, reset == "position" ? float.NaN : x, reset != "ineligible")
                && timer.FollowUpRemainingSeconds(120) == null && !Sample(120, x), "cancel pending follow-up on " + reset);
            var rearmed = reset is "movement" or "check-in" or "ineligible";
            Check(Sample(180, x) == rearmed && !timer.IsFollowUp, "only a new idle episode can restart after " + reset);
        }
        timer = new ActivityReminder();
        Check(!Sample(0) && Sample(60), "first reminder before disabling follow-up");
        FileSystem.Data[ActivityConfig.Path] = """{"Enabled":true,"ReminderSeconds":60}""";
        Check(policy.TryReload(out _) && policy.FollowUpSeconds == 0 && !Sample(120) && !Sample(180)
            && LocalStore.Writes.Count == writes, "omission cancels pending follow-up without writes");
        var clock = Time.NowDouble;
        Connection.All.Clear();
        FileSystem.Data[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":10}""";
        FileSystem.Data[RestConfig.Path] = """{"Enabled":true,"SecondsToRest":5,"MovementTolerance":2}""";
        foreach (var enabled in new[] { true, false })
        {
            var manager = Current = new GameManager();
            Game.ActiveScene = manager.Scene;
            manager.Scene.Manager = manager;
            manager.ExerciseActivity(enabled);
            FileSystem.Data.Remove(NeedsConfig.Path);
            FileSystem.Data.Remove(RestConfig.Path);
            FileSystem.Data.Remove(ActivityConfig.Path);
        }
        Time.NowDouble = clock;
    }
}
