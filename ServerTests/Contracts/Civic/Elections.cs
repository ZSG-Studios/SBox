public sealed partial class GameManager
{
    public static void CheckElections()
    {
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.ExerciseElection();
    }

    private void ExerciseElection()
    {
        var host = new Connection { IsHost = true };
        const string config = "darkrp/settings.json";
        const string policy = """{"NominationSeconds":10,"TermSeconds":60,"MaxCandidates":2,"MinimumElectorate":3}""";
        var data = FileSystem.Data;
        var previous = data[config];
        data[config] = """{"VoteDurationSeconds":10,"VoteQuorumPercent":50}""";
        RpConfig.ReloadCommand(host);
        Connection.All.Clear();
        Connection Join(long account, string name)
        {
            var person = new Connection { SteamId = account, DisplayName = name };
            Connection.All.Add(person);
            if (!OpenProfile(person)) throw new Exception("election profile");
            return person;
        }
        void Leave(Connection person)
        {
            Connection.All.Remove(person);
            CloseProfile(person);
        }
        string Send(Connection person, Action action)
        {
            Rpc.Caller = person;
            Time.NowDouble++;
            int before = replies.Count;
            action();
            if (replies.Count == before) return null;
            if (replies.Count != before + 1 || recipients.Last() != (person, person.Id) || Rpc.Recipient != null)
                throw new Exception("expected private election response");
            return replies.Last().Split(" | ").Last();
        }
        string Stand(Connection person) => Send(person, StandForElection);
        string Cast(Connection person, int choice) => Send(person, () => Vote(poll.Id.ToString("N"), choice));
        void Advance(double instant)
        {
            RealTime.NowDouble = instant;
            AdvancePoll();
        }
        const string accepted = "Nomination accepted. Stay online through the result.";
        const string denied = "Candidate list full, invalid name or duplicate candidate.";
        const string item = "willowquay.riverside"; // CheckPolls leaves this approved and mounted.
        var a = Join(701, "Rowan");
        var b = Join(702, "Alex");
        var c = Join(703, "rowan");
        data[ElectionConfig.Path] = policy;
        Check(ElectionPolicy.Defaults.MinimumCandidates == 2, "minimum candidates defaults to two");
        OpenElection(a);
        Check(!electionReserved && Stand(a) == "Nominations are closed.", "player cannot open election");
        data[ElectionConfig.Path] = """{"Enabled":false}""";
        OpenElection(host);
        Check(!electionReserved && notices.Count == 0, "disabled election");
        data[ElectionConfig.Path] = policy;
        OpenPoll(host, item);
        OpenElection(host);
        Check(poll != null && !electionReserved, "advisory poll excludes nominations");
        Advance(poll.ClosesAt);
        OpenElection(host);
        var advisory = notices.Last(text => text.StartsWith("Poll closed"));
        var end = nominationsEnd;
        OpenPoll(host, item);
        OpenElection(host);
        Check(electionReserved && poll == null && nominationsEnd == end, "nominations reserve ballot slot");
        var nominationAdmission = sessions[a.Id];
        var nominationOutput = (recipients.Count,notices.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,a) && candidates.Single() == (701L,"Rowan"),
                "nomination commits before private acceptance");
            sessions[a.Id] = new Session { Owner = a };
        };
        try
        {
            Check(Stand(a) == null && !ReferenceEquals(sessions[a.Id],nominationAdmission) && Rpc.Recipient == null
                && candidates.Single() == (701L,"Rowan") && electionReserved && nominationsEnd == end
                && nominationOutput == (recipients.Count,notices.Count),
                "replacement admission receives no acceptance and committed nomination remains exactly once");
        }
        finally { Rpc.OnNextRecipient = null; sessions[a.Id] = nominationAdmission; }
        Check(Stand(a) == denied && Stand(c) == denied && candidates.Single() == (701L,"Rowan"),
            "no nomination replay and public names unique ignoring case");
        Leave(a);
        Check(Stand(a) == null, "departed candidate cannot act");
        a = Join(701, "Renamed");
        Check(Stand(a) == denied && candidates.Count == 1, "reconnect cannot nominate account twice");
        c.DisplayName = "<bad>";
        Check(Stand(c) == denied && Stand(b) == accepted, "plain candidate names only");
        c.DisplayName = "Casey";
        Check(Stand(c) == denied, "candidate capacity");
        var announcements = notices.Count;
        var statusAdmission = sessions[a.Id];
        var nextAdmission = new Session { Owner = a };
        var nominees = candidates.ToArray();
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,a),"election status selects the requesting nominee");
            sessions[a.Id] = nextAdmission;
        };
        try
        {
            Check(Send(a,ReadElectionStatus) == null && ReferenceEquals(sessions[a.Id],nextAdmission)
                && Rpc.Recipient == null && electionReserved && poll == null && nominationsEnd == end
                && candidates.SequenceEqual(nominees) && notices.Count == announcements,
                "replacement admission gets no stale nomination status and cannot advance the phase");
        }
        finally { Rpc.OnNextRecipient = null; sessions[a.Id] = statusAdmission; }
        Check(Send(a, ReadElectionStatus) == "Nominations open for 10s. Candidates: 2. You are nominated."
            && Send(c, ReadElectionStatus) == "Nominations open for 10s. Candidates: 2. You are not nominated."
            && Send(c, WithdrawFromElection) == "You are not nominated." && candidates.Count == 2
            && electionReserved && poll == null && nominationsEnd == end && notices.Count == announcements,
            "private status and noncandidate withdrawal preserve roster");
        b.IsActive = false;
        Check(Send(b, WithdrawFromElection) == null && Send(b, ReadElectionStatus) == null && candidates.Count == 2,
            "inactive nominee cannot read or withdraw");
        b.IsActive = true;
        Check(Send(b, WithdrawFromElection) == "Nomination withdrawn." && candidates.Single() == (701L, "Rowan")
            && Send(b, ReadElectionStatus) == "Nominations open for 10s. Candidates: 1. You are not nominated."
            && Stand(b) == accepted && notices.Count == announcements, "self withdrawal frees only own slot privately");
        Advance(end - 0.01);
        Check(poll == null, "nominations still active before deadline");
        RealTime.NowDouble = end;
        Check(Send(a, ReadElectionStatus) == "Nominations are closed." && Send(a, WithdrawFromElection) == "Nominations are closed."
            && poll == null && candidates.Count == 2 && notices.Count == announcements, "deadline requests cannot open ballot");
        Check(Stand(c) == "Nominations are closed." && poll.EligibleCount == 3 && poll.MinimumTurnout == 2
            && proposal.Labels.SequenceEqual(["Rowan", "Alex"]), "deadline freezes names and electorate");
        var active = poll;
        Check(Send(a, ReadElectionStatus) == "Election voting open for 10s." && Send(a, WithdrawFromElection) == "Nominations are closed."
            && poll == active && active.Turnout == 0 && candidates.Count == 2, "frozen ballot rejects withdrawal");
        OpenPoll(host, item);
        Check(active == poll && electionReserved, "election excludes advisory poll");
        data[BallotReminderConfig.Path] = """{"SecondsBeforeClose":5,"ShowTurnout":true}""";
        Check(Send(a, () => SetPollReminder(true, false)) == "Poll reminder unavailable."
            && sessions[a.Id].ReminderSettings == null && active.Turnout == 0, "election rejects advisory reminder");
        Check(Send(a, () => ReadPollTurnout(false)) == "Poll turnout unavailable.", "no advisory turnout for election");
        data.Remove(BallotReminderConfig.Path);
        var late = Join(704, "Late");
        Check(Cast(late, 1).StartsWith("Only players present"), "late account excluded");
        Check(Cast(a, 1) == "Vote recorded." && Cast(c, 1) == "Vote recorded.", "eligible votes counted");
        Leave(a);
        Advance(active.ClosesAt);
        Check(!electionReserved && officeHolder == 0 && candidates.Count == 0
            && notices.Last() == "Election closed without an eligible winner.", "offline winner gets no term");

        OpenElection(host);
        Check(Stand(b) == accepted && Stand(c) == accepted, "new nominations after offline winner");
        Leave(c);
        Advance(nominationsEnd);
        Check(!electionReserved && poll == null && candidates.Count == 0, "departed candidate pruned before opening");
        OpenElection(host);
        Check(Stand(b) == accepted && Stand(late) == accepted, "two candidates available");
        Connection.All.Add(b);
        Advance(nominationsEnd);
        Connection.All.Remove(b);
        Check(!electionReserved && poll == null, "duplicate connection entry cannot satisfy minimum electorate");
        c = Join(703, "Casey");
        foreach (var fields in new[] { "\"MinimumCandidates\":3,\"MaxCandidates\":3", "\"MaxCandidates\":3,\"MinimumCandidates\":3" })
        {
            data[ElectionConfig.Path] = "{\"NominationSeconds\":10," + fields + "}";
            OpenElection(host);
            Check(Stand(b) == accepted && Stand(c) == accepted, "custom threshold accepts nominations");
            Advance(nominationsEnd);
            Check(!electionReserved && poll == null, "three voters and two nominees below custom threshold");
            OpenElection(host);
            Check(Stand(b) == accepted && Stand(c) == accepted && Stand(late) == accepted, "third nominee fills custom threshold");
            Advance(nominationsEnd);
            Check(poll?.EligibleCount == 3 && proposal.Labels.Count == 3, "custom threshold opens regardless of field order");
            Advance(poll.ClosesAt);
            var valid = electionConfig.Current;
            data[ElectionConfig.Path] = data[ElectionConfig.Path].Replace("\"MaxCandidates\":3", "\"MaxCandidates\":2");
            OpenElection(host);
            Check(!electionReserved && electionConfig.Current == valid, "inverted candidate bounds retain valid policy");
        }
        data[ElectionConfig.Path] = policy;
        void Begin()
        {
            OpenElection(host);
            if (Stand(b) != accepted || Stand(c) != accepted) throw new Exception("new nominations rejected");
            Advance(nominationsEnd);
        }
        Begin();
        Advance(poll.ClosesAt);
        Check(officeHolder == 0 && !electionReserved && poll == null, "idle election times out");
        Begin();
        Check(Cast(b, 2) == "Vote recorded." && Cast(late, 2) == "Vote recorded.", "second candidate wins");
        var close = poll.ClosesAt;
        RealTime.NowDouble = close;
        var frozen = poll;
        Check(Send(b, ReadElectionStatus) == "Election voting closed." && Send(c, WithdrawFromElection) == "Nominations are closed."
            && poll == frozen && poll.Turnout == 2 && officeHolder == 0, "closed ballot reads reveal no winner or votes");
        Advance(close);
        Check(Send(b, ReadElectionStatus) == "Mayor term active for 60s.", "term status omits identity");
        Check(advisory.StartsWith("Poll closed") && Send(b, ReadPollResult) == advisory,
            "election winner and votes never replace the advisory poll result");
        Check(Send(b, () => ReadRecentPoll(1, false)) == advisory, "recent advisory history excludes elections");
        OpenElection(host);
        Check(!electionReserved && officeHolder == c.SteamId.Value && termEnd == close + 60, "active term blocks election");
        Advance(termEnd - 0.01);
        Check(officeHolder == c.SteamId.Value, "term remains active before boundary");
        var count = civicEvents.Count;
        Advance(termEnd);
        AdvancePoll();
        Check(officeHolder == 0 && civicEvents.Count == count + 1 && civicEvents.Last().EndsWith("term ended"),
            "exclusive term end announced once");
        Begin();
        data[config] = """{"Modules":{"Voting":false}}""";
        RpConfig.ReloadCommand(host);
        AdvancePoll();
        Check(!electionReserved && candidates.Count == 0 && poll == null, "voting shutdown releases election slot");
        data[config] = previous;
        RpConfig.ReloadCommand(host);
    }
}
