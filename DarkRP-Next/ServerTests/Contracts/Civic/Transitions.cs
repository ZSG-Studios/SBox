public sealed partial class GameManager
{
    private static void CheckRunPolicy()
    {
        var config = new CourierRunConfig();
        const string path = CourierRunConfig.Path;
        bool Read(string distances)
        {
            FileSystem.Data[path] = "{\"Enabled\":true,\"MinimumDistances\":" + distances + "}";
            return config.TryReload(out _);
        }
        Check(config.TryReload(out _) && !config.Enabled && Read("[900,300,500,500,400,600]")
            && config.MinimumDistances.SequenceEqual([900,300,500,500,400,600]), "run opt-in preserves six ordered distance thresholds");
        Check(!config.TrackPersonalBest && config.MaximumDistances.SequenceEqual(Enumerable.Repeat(900, 6)), "legacy runs default to 900 without personal timing");
        FileSystem.Data[path] = """{"TrackPersonalBest":true,"Enabled":false}""";
        Check(config.TryReload(out _) && !config.TrackPersonalBest, "disabled runs cannot enable personal timing");
        FileSystem.Data[path] = """{"Enabled":true,"MinimumDistances":[300,900],"MaximumDistances":[300,900],"TrackPersonalBest":true}""";
        Check(config.TryReload(out _) && config.MaximumDistances.SequenceEqual([300,900]), "equal minimum and maximum allowed");
        Check(config.TrackPersonalBest, "enabled run accepts explicit personal timing");
        var paired = config.MaximumDistances;
        var accepted = config.MinimumDistances;
        foreach (var value in new[] { "1", "\"true\"", "false,\"TrackPersonalBest\":true" })
        {
            FileSystem.Data[path] = "{\"Enabled\":true,\"MinimumDistances\":[400,500],\"TrackPersonalBest\":" + value + "}";
            Check(!config.TryReload(out _) && config.TrackPersonalBest && ReferenceEquals(accepted, config.MinimumDistances)
                && ReferenceEquals(paired, config.MaximumDistances), "malformed timing switch retains paired run policy " + value);
        }
        foreach (var bad in new[] { "[300]", "[299,900]", "[300,899]", "[300,901]", "[300,900.5]" })
        {
            FileSystem.Data[path] = "{\"Enabled\":true,\"MinimumDistances\":[300,900],\"MaximumDistances\":" + bad + "}";
            Check(!config.TryReload(out _) && ReferenceEquals(accepted, config.MinimumDistances)
                && ReferenceEquals(paired, config.MaximumDistances), "invalid paired run distances preserve both arrays " + bad);
        }
        Check(!Read("[299,900]") && !Read("[300,901]") && !Read("[300]") && !Read("[300,300,300,300,300,300,300]")
            && ReferenceEquals(accepted, config.MinimumDistances), "invalid distances or leg count retain complete run policy");
        FileSystem.Data[path] = "{}";
        Check(config.TryReload(out _) && !config.Enabled && !config.TrackPersonalBest, "explicit default clears run legs and timing");
        FileSystem.Data.Remove(path);
    }

    private readonly List<(Connection Filter,Guid Recipient)> jobRevisions = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveJobRevision(Guid recipient,bool capture = true) => jobRevisions.Add((Rpc.Recipient,recipient));

    public static void CheckBuiltinJobs(string disabled)
    {

        CheckRunPolicy();
        const string path = BuiltinJobConfig.Path;
        var config = new BuiltinJobConfig();
        FileSystem.Data[path] = disabled;
        Check(config.TryReload(out _) && !config.Current.CourierEnabled && config.CourierLimit == null,
            "legacy Courier boolean retains unlimited policy");
        FileSystem.Data[path] = """{"drn.courier":false,"CourierLimit":64}""";
        Check(config.TryReload(out _) && !config.Current.CourierEnabled && config.CourierLimit == 64,
            "Courier limit upper bound does not enable disabled job");
        FileSystem.Data[path] = """{"CourierLimit":1}""";
        Check(config.TryReload(out _) && config.Current.CourierEnabled && config.CourierLimit == 1,
            "Courier limit lower bound keeps default availability");
        var accepted = config.Current;
        foreach (var invalid in new[] { "0", "65", "1.5", "null", "\"1\"", "true", "2,\"CourierLimit\":3" })
        {
            FileSystem.Data[path] = "{\"CourierLimit\":" + invalid + "}";
            Check(!config.TryReload(out _) && config.Current == accepted, "Courier limit rejects " + invalid);
        }
        FileSystem.Data[path] = """{"CourierLimit":1,"CourierWatchSeconds":3600}""";
        Check(config.TryReload(out _) && config.Current.CourierWatchSeconds == 3600, "Courier alert upper bound");
        var alert = config.Current;
        foreach (var value in new[] { "-1", "3601", "true", "5.1", "1,\"CourierWatchSeconds\":0" })
        {
            FileSystem.Data[path] = "{\"CourierWatchSeconds\":" + value + "}";
            Check(!config.TryReload(out _) && config.Current == alert, "invalid Courier alert retains policy " + value);
        }
        FileSystem.Data[path] = "{}";
        Check(config.TryReload(out _) && config.Current.CourierEnabled && config.CourierLimit == null
            && config.Current.CourierWatchSeconds == 0,
            "omitting Courier limit restores unlimited default");
        foreach (var initial in new[] { "{", disabled })
        {
            FileSystem.Data[path] = initial;
            Current = new GameManager();
            Game.ActiveScene = Current.Scene;
            Current.Scene.Manager = Current;
            Current.ExerciseBuiltinJobs(initial == disabled ? 611 : 76561198000900612L, disabled);
        }
        FileSystem.Data[path] = """{"CourierLimit":1,"DeliveryGoal":1}""";
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.Scene.Manager = Current;
        Current.ExerciseCourierLimit();
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.Scene.Manager = Current;
        Current.CheckPersonalBest();
        FileSystem.Data.Remove(path);
    }

    private void CheckPersonalBest()
    {
        var player = new Connection { SteamId = 615 };
        var other = new Connection { SteamId = 616 };
        Connection.All.AddRange([player, other]);
        var pawn = additionalPlayers[player] = new Actor { Owner = player };
        Check(OpenProfile(player) && OpenProfile(other), "personal best player and bystander ready");
        FileSystem.Data[CourierRunConfig.Path] = """{"Enabled":true,"MinimumDistances":[300,400],"TrackPersonalBest":true}""";
        var session = sessions[player.Id];
        var route = session.Route;
        void Send(string action, double delay = 1, Guid? ticket = null)
        {
            Time.NowDouble += delay;
            RunRoleplay(player, action, ticket ?? route.Ticket);
        }
        Send("courier");
        var balance = profiles.Get(player.Id).Balance;
        var writes = LocalStore.Writes.Count;
        var paid = 0;
        void Finish(int wait, double expectedBest, double? badSample = null)
        {
            Send("runstart");
            var run = session.Run;
            var start = Time.NowDouble;
            Send("runstart");
            Check(run != null && session.Run == run && run.StartedAt == start, "repeat start cannot reset run clock");
            for (int leg = 1; leg <= 2; leg++)
            {
                pawn.Position = default;
                Scene.Trace.HitPosition = new(400);
                Send("start");
                var ticket = route.Ticket;
                pawn.Position = route.Destination;
                var restored = Time.NowDouble + wait;
                var paying = profiles.Get(player.Id);
                var busyDenied = false;
                if (paid == 0) LocalStore.AfterSave = saved =>
                    busyDenied = saved.Account == paying.Account && ReferenceEquals(profiles.Get(player.Id),paying)
                        && !profiles.CanChangeJob(player.Id,paying);
                if (leg == 2 && badSample.HasValue) LocalStore.AfterSave = _ => Time.NowDouble = badSample.Value;
                try { Send("deliver", wait); }
                finally { LocalStore.AfterSave = null; Time.NowDouble = restored; }
                if (paid == 0) Check(busyDenied && !profiles.CanChangeJob(player.Id,paying)
                    && profiles.CanChangeJob(player.Id,profiles.Get(player.Id)),
                    "operator changes blocked during payment and restored only for the committed profile");
                paid++;
                Check(run.Completed == leg && route.CompletedCount == paid && !route.Active
                    && LocalStore.Writes.Count == writes + paid && profiles.Get(player.Id).Balance == balance + paid * RpConfig.Current.DeliveryPay,
                    "timed leg advances once with ordinary pay");
                if (leg == 2)
                {
                    Check(session.BestRunSeconds == expectedBest && (badSample.HasValue
                        ? run.LastSample == null && !replies.Last().Contains("Time:")
                        : replies.Last().EndsWith($" Time: {3 + 2 * wait}.00s")), "finish time independent of retained session best");
                    Send("deliver", ticket:ticket);
                    Check(session.BestRunSeconds == expectedBest && route.CompletedCount == paid && LocalStore.Writes.Count == writes + paid,
                        "repeat finish changes neither time nor payment");
                }
            }
        }
        Finish(6, 15);
        Finish(4, 11);
        Finish(7, 11);
        Finish(3, 11, 0);
        Finish(3, 11, double.NaN);
        Send("runstart");
        Send("runcancel");
        var before = replies.Count;
        var ticket = route.Ticket;
        Send("runbest");
        Send("runbest fr");
        Check(session.Run == null && session.BestRunSeconds == 11 && route.Ticket == ticket
            && replies.Skip(before).SequenceEqual([ReplyStatus(player) + "Session best: 11.00s", ReplyStatus(player) + "Meilleur temps de la session : 11,00 s"])
            && recipients.TakeLast(2).All(r => r == (player, player.Id)) && LocalStore.Writes.Count == writes + paid,
            "cancel keeps private bilingual best with no profile or parcel change");
        Time.NowDouble++;
        RunRoleplay(other, "runbest", sessions[other.Id].Route.Ticket);
        Check(recipients.Last() == (other, other.Id) && replies.Last() == ReplyStatus(other) + "No time recorded this session.",
            "bystander cannot read another player's record");
        CloseProfile(player);
        Check(OpenProfile(player) && sessions[player.Id].BestRunSeconds == null, "same account rejoin has no best time");
        CloseProfile(player);
        CloseProfile(other);
        Connection.All.Clear();
        FileSystem.Data.Remove(CourierRunConfig.Path);
    }

    private void CheckCourierSeats(Connection caller, string expected)
    {
        Rpc.Caller = caller;
        Time.NowDouble++;
        var before = replies.Count;
        var profile = profiles.Get(caller.Id);
        var ticket = sessions[caller.Id].Route.Ticket;
        var writes = LocalStore.Writes.Count;
        BrowseCourierSeats();
        BrowseOpenJobs(1);
        BrowseCourierSeats();
        Check(replies.Count == before + 1 && replies.Last() == ReplyStatus(caller) + expected
            && recipients.Last() == (caller, caller.Id) && Rpc.Recipient == null
            && ReferenceEquals(profile, profiles.Get(caller.Id)) && ticket == sessions[caller.Id].Route.Ticket
            && LocalStore.Writes.Count == writes, "private throttled Courier seat read " + expected);
    }

    private void ExerciseCourierLimit()
    {
        var first = new Connection { SteamId = 613 };
        var second = new Connection { SteamId = 614 };
        Connection.All.Clear();
        Connection.All.AddRange([first, second]);
        additionalPlayers[first] = new Actor { Owner = first };
        additionalPlayers[second] = new Actor { Owner = second };
        Check(OpenProfile(first) && OpenProfile(second), "Courier slot applicants ready");
        void Send(Connection player, string action)
        {
            Time.NowDouble++;
            RunRoleplay(player, action, sessions[player.Id].Route.Ticket);
        }
        CheckShiftGoal(second, 0, " Goal: 0/1.");
        CheckCourierSeats(first, "Courier seats: 0/1");
        Send(first, "courier");
        FileSystem.Data[CourierChallengeConfig.Path] = """{"Enabled":true,"MinimumSecondsBetweenStarts":60}""";
        Send(first, "challengestart");
        FileSystem.Data.Remove(CourierChallengeConfig.Path);
        var retryAt = sessions[first.Id].NextChallengeStart;
        Check(sessions[first.Id].Challenge != null && retryAt == Time.NowDouble + 60, "Courier challenge admitted before role departure");
        FileSystem.Data[CourierRunConfig.Path] = """{"Enabled":true,"MinimumDistances":[400,300],"MaximumDistances":[500,900]}""";
        var challenge = sessions[first.Id].Challenge;
        var originalRoute = sessions[first.Id].Route.Ticket;
        Send(first, "runbest");
        Check(replies.Last() == ReplyStatus(first) + "Courier run unavailable." && sessions[first.Id].Run == null
            && sessions[first.Id].Challenge == challenge && challenge.Count == 0 && sessions[first.Id].NextChallengeStart == retryAt
            && sessions[first.Id].Route.Ticket == originalRoute, "personal timing off leaves timed delivery challenge untouched");
        Send(first, "start");
        var route = sessions[first.Id].Route;
        var ticket = route.Ticket;
        var writes = LocalStore.Writes.Count;
        CheckCourierSeats(second, "Courier seats: 1/1");
        Send(second, "courier");
        Check(CourierOccupancy() == 1 && route.Active && profiles.Get(second.Id).Job == JobId.Citizen
            && recipients.Last() == (second, second.Id) && replies.Last().EndsWith("Job change unavailable. Try again later.")
            && LocalStore.Writes.Count == writes, "one Courier slot denies competing applicant without writing");
        ReloadBuiltinJobs(new Connection { IsHost = true });
        Check(route.Active && route.Ticket == ticket && profiles.Get(first.Id).Job == JobId.Courier
            && LocalStore.Writes.Count == writes, "full Courier slot reload preserves incumbent and route");
        var applicant = sessions[second.Id];
        void WatchPolicy(string json)
        {
            FileSystem.Data[BuiltinJobConfig.Path] = json;
            ReloadBuiltinJobs(new Connection { IsHost = true });
            Send(second, "courierwatch");
        }
        const string enabled = """{"CourierLimit":1,"CourierWatchSeconds":10}""";
        Send(second, "courierwatch");
        Check(applicant.CourierWatchUntil == 0 && replies.Last().EndsWith("Courier alert unavailable."), "Courier alert default off");
        WatchPolicy(enabled);
        Check(applicant.CourierWatchUntil == RealTime.NowDouble + 10, "Courier alert accepted at capacity");
        WatchPolicy("""{"CourierWatchSeconds":10}""");
        Check(applicant.CourierWatchUntil == 0 && replies.Last().EndsWith("Courier alert unavailable."), "uncapped retires Courier alert");
        WatchPolicy(enabled);
        var silent = replies.Count;
        RealTime.NowDouble = applicant.CourierWatchUntil;
        ReconcileJobs();
        Check(applicant.CourierWatchUntil == 0 && replies.Count == silent, "Courier alert expires at equality");
        Send(second, "courierwatch");
        var clock = RealTime.NowDouble;
        RealTime.NowDouble--;
        ReconcileJobs();
        Check(applicant.CourierWatchUntil == 0 && replies.Count == silent + 1, "clock rollback clears Courier alert silently");
        RealTime.NowDouble = clock;
        Send(second, "courierwatch");
        Check(applicant.CourierWatchUntil > clock, "Courier alert restored before vacancy");
        Send(first, "citizen");
        Check(sessions[first.Id].Challenge == null && sessions[first.Id].NextChallengeStart == retryAt,
            "Courier departure clears challenge and preserves retry time");
        Check(!route.Active && CourierOccupancy() == 0, "Citizen exit releases Courier slot and cancels route");
        Send(second, "courier");
        Check(applicant.CourierWatchUntil == 0, "Courier admission retires pending Courier alert");
        Check(CourierOccupancy() == 1 && profiles.Get(second.Id).Job == JobId.Courier
            && profiles.Get(first.Id).Job == JobId.Citizen, "previously denied applicant takes released Courier slot");
        CheckDeliveryDuration(second);
        CheckDistanceRun(second, first);
        CloseProfile(second);
        Check(CourierOccupancy() == 0, "disconnect releases Courier slot");
        CloseProfile(first);
        Connection.All.Clear();
    }

    private void CheckDistanceRun(Connection player, Connection reader)
    {
        var session = sessions[player.Id];
        var route = session.Route;
        var pawn = additionalPlayers[player];
        var origin = pawn.Position;
        var prior = Scene.Trace.HitPosition;
        var balance = profiles.Get(player.Id).Balance;
        var writes = LocalStore.Writes.Count;
        var completed = route.CompletedCount;
        void Send(string action, Guid? ticket = null)
        {
            Time.NowDouble += 4;
            RunRoleplay(player, action, ticket ?? route.Ticket);
        }
        void Pickup(int distance)
        {
            pawn.Position = default;
            Scene.Trace.HitPosition = new(distance);
            Send("start");
            Check(route.Active && session.RunDistance == distance, "run pickup distance " + distance);
        }
        
        var citizen = sessions[reader.Id];
        var originalTicket = citizen.Route.Ticket;
        var before = replies.Count;
        foreach (var french in new[] { false, true })
        {
            Time.NowDouble++;
            RunRoleplay(reader, french ? "runrules fr" : "runrules", originalTicket);
            Check(replies.Count == ++before && recipients.Last() == (reader, reader.Id)
                && replies.Last() == ReplyStatus(reader) + (french
                    ? "Tournée — distances au départ en unités : 400–500 → 300–900. Aucun bonus."
                    : "Courier run — pickup distances in units: 400–500 → 300–900. No bonus.")
                && citizen.Run == null && !citizen.Route.Active && citizen.Route.Ticket == originalTicket
                && profiles.Get(reader.Id).Job == JobId.Citizen && LocalStore.Writes.Count == writes,
                "private run rules before joining, French " + french);
        }
        Send("runstart fr");
        var run = session.Run;
        Check(run != null && run.French && run.Completed == 0 && !route.Active, "explicit French run without parcel");
        var paid = 0;
        void Deliver(int distance, int progress)
        {
            Pickup(distance);
            var ticket = route.Ticket;
            pawn.Position = route.Destination;
            Send("deliver", ticket);
            paid++;
            Check(!route.Active && run.Completed == progress && session.Run == run && route.CompletedCount == completed + paid
                && (distance != 501 || replies.Last().Contains("Livraison trop longue."))
                && replies.Last().Contains($"Tournée {progress}/2") && recipients.Last() == (player, player.Id),
                "one private distance result for paid parcel " + distance);
            Send("deliver", ticket);
            Check(run.Completed == progress && LocalStore.Writes.Count == writes + paid
                && profiles.Get(player.Id).Balance == balance + paid * RpConfig.Current.DeliveryPay,
                "replay cannot advance run or add bonus " + distance);
        }
        Deliver(399, 0);
        Deliver(501, 0);
        Deliver(500, 1);
        Deliver(300, 2);
        Send("runbest fr");
        Check(run.StartedAt == null && session.BestRunSeconds == null && replies.Last() == ReplyStatus(player) + "Tournée indisponible.",
            "legacy distance run completes without timing");
        Send("runstart");
        Pickup(400);
        var parcel = route.Ticket;
        Send("runcancel");
        Check(session.Run == null && route.Active && route.Ticket == parcel, "run cancellation preserves current parcel");
        Send("cancel");
        Send("runstart");
        Pickup(400);
        var active = session.Run;
        Send("cancel");
        Check(!route.Active && active != null && session.Run == active && active.Completed == 0, "parcel cancellation preserves active run");
        Send("citizen");
        Check(session.Run == null && profiles.Get(player.Id).Job == JobId.Citizen, "leaving Courier retires run");
        Send("courier");
        Send("runstart");
        Check(session.Run != null, "fresh run before departure");
        CloseProfile(player);
        Check(OpenProfile(player) && sessions[player.Id].Run == null, "same connection rejoin starts without prior run");
        FileSystem.Data.Remove(CourierRunConfig.Path);
        Scene.Trace.HitPosition = prior;
        pawn.Position = origin;
    }

    private void CheckShiftGoal(Connection player, int completed, string progress)
    {
        var before = replies.Count;
        var writes = LocalStore.Writes.Count;
        var ticket = sessions[player.Id].Route.Ticket;
        Time.NowDouble++;
        RunRoleplay(player, "shift", Guid.Empty);
        var earned = completed * RpConfig.Current.DeliveryPay;
        Check(replies.Count == before + 1 && recipients.Last() == (player, player.Id)
            && replies.Last() == ReplyStatus(player) + $"Courier this session | Deliveries: {completed} | Earned: ${earned}." + progress
            && LocalStore.Writes.Count == writes && sessions[player.Id].Route.Ticket == ticket,
            "private delivery goal " + completed + progress);
    }

    public static Action<Guid,Action,Action> ReplaceCourier { get; set; }

    private readonly List<(Connection Filter,Guid Recipient,string Message)> timingReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveCourierTiming(Guid recipient,string message,bool capture = true) =>
        timingReplies.Add((Rpc.Recipient,recipient,message));

    private void CheckDeliveryDuration(Connection player)
    {
        var route = sessions[player.Id].Route;
        void Timing(bool french,string expected)
        {
            var profile = profiles.Get(player.Id);
            var state = (route.Active,route.Ticket,route.Destination,LocalStore.Writes.Count,replies.Count,notices.Count);
            Rpc.Caller = player;
            timingReplies.Clear();
            ReadCourierTiming(french);
            ReadCourierTiming(!french);
            Check(timingReplies.Single() == (player,player.Id,expected) && Rpc.Recipient == null
                && ReferenceEquals(profile,profiles.Get(player.Id))
                && state == (route.Active,route.Ticket,route.Destination,LocalStore.Writes.Count,replies.Count,notices.Count),
                "private timing read throttles repeats and preserves parcel and payout " + expected);
        }
        var host = new Connection { IsHost = true };
        var pawn = additionalPlayers[player];
        var origin = pawn.Position;
        FileSystem.Data[BuiltinJobConfig.Path] = """{"CourierLimit":1,"DeliverySeconds":10}""";
        ReloadBuiltinJobs(host);
        Time.NowDouble++;
        Timing(false,"No active route. Minimum travel time after pickup: 10s.");
        Time.NowDouble++;
        var pickup = Time.NowDouble;
        RunRoleplay(player, "start", route.Ticket);
        var ticket = route.Ticket;
        var before = profiles.Get(player.Id);
        var writes = LocalStore.Writes.Count;
        Check(route.Active && replies.Last().Contains("Wait at least 10 seconds"), "configured delivery duration at pickup");
        // Bridge the isolated lifecycle and command fixtures at actor destruction and local spawn.
        var previous = pawn;
        var replyCount = replies.Count;
        ReplaceCourier(player.Id, () => previous.Health = 0, () =>
        {
            Check(previous.Health == 0 && route.Active && route.Ticket == ticket, "old courier retired before replacement");
            additionalPlayers[player] = pawn = new Actor { Position = origin };
        });
        Check(pawn != previous && FindLivePlayer(player) == pawn && sessions[player.Id].Route == route
            && route.Active && route.Ticket == ticket && LocalStore.Writes.Count == writes && replies.Count == replyCount,
            "forced respawn preserves original ticket without automatic delivery or reply");
        FileSystem.Data[BuiltinJobConfig.Path] = """{"CourierLimit":1,"DeliveryGoal":1}""";
        ReloadBuiltinJobs(host);
        pawn.Position = route.Destination;
        Time.NowDouble = pickup + 2.5;
        Timing(true,"Colis en cours. Attente minimale restante : 8 s.");
        Time.NowDouble = pickup + 3;
        RunRoleplay(player, "deliver", ticket);
        Check(replies.Last() == ReplyStatus(player) + "No payment. Wait 7 more seconds." && route.Ticket == ticket,
            "early delivery reports remaining original duration");
        Time.NowDouble = pickup + 9;
        Timing(false,"Active parcel. Minimum wait remaining: 1s.");
        Time.NowDouble = pickup + 9.5;
        RunRoleplay(player, "deliver", ticket);
        Check(replies.Last() == ReplyStatus(player) + "No payment. Wait 1 more second."
            && route.Active && route.Ticket == ticket && ReferenceEquals(before, profiles.Get(player.Id))
            && LocalStore.Writes.Count == writes && recipients.Last() == (player, player.Id),
            "shorter reload cannot authorize early delivery or rotate ticket");
        Time.NowDouble = pickup + 10;
        RunRoleplay(player, "deliver", ticket);
        Check(!route.Active && route.Ticket != ticket && LocalStore.Writes.Count == writes + 1
            && profiles.Get(player.Id).Balance == before.Balance + RpConfig.Current.DeliveryPay,
            "delivery retry at original deadline credits once");
        Check(recipients.Last() == (player,player.Id) && profiles.Get(player.Id).Receipt == ticket,
            "replacement courier alone receives credit for original pickup");
        Time.NowDouble++;
        RunRoleplay(player, "deliver", ticket);
        Check(LocalStore.Writes.Count == writes + 1 && route.CompletedCount == 1
            && recipients.Last() == (player,player.Id) && replies.Last().Contains("Your status changed"),
            "spent pre-respawn ticket rejected privately without duplicate credit");
        CheckShiftGoal(player, 1, " Goal reached (1).");
        pawn.Position = origin;
        Time.NowDouble++;
        RunRoleplay(player, "start", route.Ticket);
        Check(route.Active && replies.Last().Contains("Parcel collected. Walk to the marked coordinates"),
            "new delivery uses restored default pickup");
        pawn.Position = route.Destination;
        Time.NowDouble += 3;
        RunRoleplay(player, "deliver", route.Ticket);
        Check(!route.Active && LocalStore.Writes.Count == writes + 2
            && profiles.Get(player.Id).Balance == before.Balance + 2 * RpConfig.Current.DeliveryPay,
            "delivery past goal pays exactly one additional regular credit");
        CheckShiftGoal(player, 2, " Goal reached (1).");
        FileSystem.Data[BuiltinJobConfig.Path] = """{"CourierLimit":1,"DeliveryGoal":3}""";
        ReloadBuiltinJobs(host);
        CheckShiftGoal(player, 2, " Goal: 2/3.");
        FileSystem.Data[BuiltinJobConfig.Path] = """{"CourierLimit":1}""";
        ReloadBuiltinJobs(host);
        CheckShiftGoal(player, 2, "");
        Check(LocalStore.Writes.Count == writes + 2 && profiles.Get(player.Id).Balance == before.Balance + 2 * RpConfig.Current.DeliveryPay,
            "delivery goal reload and omission preserve earnings without extra credits");
    }

    private void ExerciseBuiltinJobs(long account, string disabled)
    {
        const string path = BuiltinJobConfig.Path;
        var host = new Connection { IsHost = true };
        var player = new Connection { SteamId = account };
        Connection.All.Clear();
        Connection.All.Add(player);
        var pawn = additionalPlayers[player] = new Actor { Owner = player };
        Check(OpenProfile(player), "built-in job applicant ready");
        var route = sessions[player.Id].Route;
        var balance = profiles.Get(player.Id).Balance;
        var publisher = new JobChangeEvents(Scene);
        var changes = new List<JobChanged>();
        Check(Rp.Server.TryObserveJobChanges(Scene,"qa.builtin",0,changes.Add,out var audit), "built-in job audit");
        void Send(string action, Guid? ticket = null)
        {
            Time.NowDouble += 4;
            RunRoleplay(player,action,ticket ?? route.Ticket);
        }
        var menu = Rp.Jobs.GetAll().ToArray();
        bool Available(JobId id) => Rp.Jobs.IsBuiltInAvailable(Scene,id);
        bool StableMenu() => Rp.Jobs.GetAll().SequenceEqual(menu)
            && menu.Select(j => Rp.Jobs.GetCanonicalId(j.Id)).SequenceEqual(["drn.citizen","drn.courier"]);
        bool Citizen() => Rp.Jobs.TryGetCurrent(player,out var id) && id == "drn.citizen" && !route.Active;
        Send("courier");
        Check(Citizen() && changes.Count == 0 && replies.Last().EndsWith("Job unavailable."),
            "initial invalid or disabled Courier leaves Citizen available");
        CheckCourierSeats(player, "Courier is disabled.");
        Check(Available(JobId.Citizen) && !Available(JobId.Courier) && !Available((JobId)999) && StableMenu(),
            "unavailable Courier stays in canonical menu alongside mandatory Citizen");
        FileSystem.Data[path] = "{}";
        ReloadBuiltinJobs(player);
        Send("courier");
        Check(Citizen() && changes.Count == 0, "player cannot restore Courier");
        ReloadBuiltinJobs(host);
        Send("courier");
        Send("start");
        var ticket = route.Ticket;
        CheckCourierSeats(player, "Courier seats: 1/unlimited");
        Check(Available(JobId.Courier) && StableMenu(), "enabled Courier visible without menu mutation");
        Networking.IsHost = false;
        Check(!Available(JobId.Citizen), "availability requires host");
        Networking.IsHost = true;
        Application.IsDedicatedServer = false;
        Check(!Available(JobId.Courier), "availability requires dedicated runtime");
        Application.IsDedicatedServer = true;
        Scene.IsEditor = true;
        Check(!Available(JobId.Courier), "availability excludes editor");
        Scene.IsEditor = false;
        Game.ActiveScene = new Scene();
        Check(!Available(JobId.Courier) && !Rp.Jobs.IsBuiltInAvailable(Game.ActiveScene,JobId.Courier),
            "stale scene and mismatched manager cannot report availability");
        Game.ActiveScene = Scene;
        Check(route.Active && changes.SequenceEqual([new JobChanged(account,"drn.citizen","drn.courier")]),
            "host enables new route once");
        FileSystem.Data[path] = "{";
        ReloadBuiltinJobs(host);
        Check(route.Active && route.Ticket == ticket && changes.Count == 1
            && Rp.Jobs.TryGetCurrent(player,out var current) && current == "drn.courier",
            "failed reload retains active Courier");
        FileSystem.Data[path] = disabled;
        var admitted = lastJobAdmission[account];
        RealTime.NowDouble += 2;
        var before = replies.Count;
        ReloadBuiltinJobs(host);
        Check(lastJobAdmission[account] == admitted, "withdrawal preserves original job cooldown clock");
        Check(!Available(JobId.Courier) && Available(JobId.Citizen) && StableMenu(),
            "withdrawal reflected in SDK without changing menu");
        Check(Citizen() && changes.Count == 2 && changes.Last() == new JobChanged(account,"drn.courier","drn.citizen")
            && recipients.Last() == (player,player.Id) && replies.Count == before + 1,
            "withdrawal immediately cancels route and reports one Citizen transition");
        ReloadBuiltinJobs(host);
        FileSystem.Data[path] = "{";
        ReloadBuiltinJobs(host);
        Send("courier");
        Check(Citizen() && changes.Count == 2 && replies.Count == before + 2, "repeated and rejected reload retain withdrawal");
        pawn.Position = Scene.Trace.HitPosition;
        Send("deliver",ticket);
        FileSystem.Data[path] = "{}";
        ReloadBuiltinJobs(host);
        var beforeReadmission = profiles.Get(player.Id);
        Send("courier");
        Check(!profiles.CanChangeJob(player.Id,beforeReadmission) && profiles.CanChangeJob(player.Id,profiles.Get(player.Id)),
            "job transition retires the prior profile for operator changes");
        Send("deliver",ticket);
        Check(changes.Count == 3 && changes.Last() == new JobChanged(account,"drn.citizen","drn.courier")
            && !route.Active && profiles.Get(player.Id).Balance == balance
            && LocalStore.Writes.Where(p => p.Account == account).All(p => p.Balance == balance),
            "re-enabled Courier cannot collect withdrawn route pay");
        if (account == 611)
        {
            FileSystem.Data[path] = """{"AllowOperatorDemotion":true,"DemotionRejoinSeconds":15}""";
            ReloadBuiltinJobs(host);
            var started = RealTime.NowDouble;
            CheckDemoteCommand(host,"611","drn.courier");
            DemoteCommand(host,"611","archive.other");
            Check(JobRejoinWait(account,"drn.courier",started) == 0 && changes.Count == 3,
                "neither preview nor refused role creates a rejoin delay");
            DemoteCommand(host,"611","drn.courier");
            var otherDenied = false;
            CheckJobSwitch(account,"archive.other",ref otherDenied);
            Check(Citizen() && changes.Count == 4 && !otherDenied
                && JobRejoinWait(account,"drn.courier",started) == 15 && JobRejoinWait(account+1,"drn.courier",started) == 0
                && replies.Last() == ReplyStatus(player) + "An operator returned you to Citizen. Wait 15s before returning to drn.courier.",
                "only the vacated job and account receive the private delay");
            CloseProfile(player);
            Connection.All.Remove(player);
            additionalPlayers.Remove(player);
            player = new Connection { SteamId = account };
            Connection.All.Add(player);
            additionalPlayers[player] = new Actor { Owner = player };
            Check(OpenProfile(player),"new admission during operator delay");
            route = sessions[player.Id].Route;
            FileSystem.Data[path] = "{}";
            ReloadBuiltinJobs(host);
            Check(JobRejoinWait(account,"drn.courier",started - 1) == -1,
                "clock rollback cannot release an existing delay after configuration reset");
            var retryTicket = route.Ticket;
            var beforeSelf = replies.Count;
            Time.NowDouble++;
            Rpc.Caller = pawn.Owner;
            JobRejoinCommand("drn.courier");
            JobRejoinsCommand();
            Check(replies.Count == beforeSelf,"retired admission cannot inspect the replacement's countdown");
            Rpc.Caller = player;
            RealTime.NowDouble = started + 0.25;
            JobRejoinsCommand();
            Check(replies.Count == beforeSelf + 1 && recipients.Last() == (player,player.Id)
                && replies.Last() == ReplyStatus(player) + "Remaining job return delays\ndrn.courier | 15s"
                && route.Ticket == retryTicket && Citizen(),"fresh admission reads its own rounded delay without applying");
            void ExactDelay(string id,bool french,string expectedText)
            {
                var count = replies.Count;
                var currentProfile = profiles.Get(player.Id);
                var deadlines = rejoinDelays.ToArray();
                var state = (route.Ticket,changes.Count,LocalStore.Writes.Count);
                Time.NowDouble++;
                Rpc.Caller = player;
                if (french) ReadMyJobRejoin(id,true);
                else JobRejoinCommand(id);
                Check((expectedText == null ? replies.Count == count : replies.Count == count + 1
                        && recipients.Last() == (player,player.Id) && replies.Last() == ReplyStatus(player) + expectedText)
                    && Rpc.Recipient == null && rejoinDelays.SequenceEqual(deadlines)
                    && ReferenceEquals(currentProfile,profiles.Get(player.Id))
                    && state == (route.Ticket,changes.Count,LocalStore.Writes.Count),
                    "exact delay read is private and cannot prune, apply or reserve " + id);
            }
            ExactDelay("drn.Courier",false,null);
            ExactDelay("drn.courier",true,"Délai de retour restant\ndrn.courier | 15 s");
            var retryReplies = replies.Count;
            Send("courier");
            Check(replies.Count == retryReplies + 1 && recipients.Last() == (player,player.Id)
                && replies.Last() == ReplyStatus(player) + "Wait 15s before returning to drn.courier."
                && route.Ticket == retryTicket && Citizen(),"first rejoin retry rounds up once without rotating the ticket");
            RealTime.NowDouble = started + 14.75;
            Send("courier");
            Check(Citizen() && changes.Count == 4 && replies.Count == retryReplies + 2 && route.Ticket == retryTicket
                && JobRejoinWait(account,"drn.courier",RealTime.NowDouble) == 1
                && recipients.Last() == (player,player.Id) && replies.Last() == ReplyStatus(player) + "Wait 1s before returning to drn.courier.",
                "reconnect and early attempt cannot erase or extend a fractional second");
            RealTime.NowDouble = started + 15;
            ExactDelay("drn.courier",false,"No active return delay for this job.");
            Send("courier");
            Check(changes.Count == 5 && profiles.Get(player.Id).Job == JobId.Courier
                && JobRejoinWait(account,"drn.courier",RealTime.NowDouble) == 0,"same role reopens at exact deadline");
            FileSystem.Data[path] = """{"AllowOperatorDemotion":true,"DemotionRejoinSeconds":15}""";
            ReloadBuiltinJobs(host);
            DemoteCommand(host,"611","drn.courier");
            var currentTicket = route.Ticket;
            var preceding = replies.Count;
            var instant = RealTime.NowDouble;
            rejoinDelays[(account,"archive.other")] = (instant,instant+30);
            rejoinDelays[(account+1,"archive.foreign")] = (instant,instant+5);
            try
            {
                ExactDelay("archive.other",false,"Remaining job return delay\narchive.other | 30s");
                ExactDelay("archive.foreign",true,"Aucun délai de retour pour ce métier.");
                preceding = replies.Count;
                var ambiguous = new Connection { SteamId = account };
                Connection.All.Add(ambiguous);
                try { ClearJobRejoinCommand(host,"611","drn.courier"); }
                finally { Connection.All.Remove(ambiguous); }
                ClearJobRejoinCommand(player,"611","drn.courier");
                ClearJobRejoinCommand(host,"612","archive.foreign");
                CheckJobRejoinCommand(host,"611","drn.courier");
                Check(Log.Lines.Last() == "Job return delay: 15s." && replies.Count == preceding
                    && JobRejoinWait(account+1,"archive.foreign",instant) == 5,"only an exact active account allows an operator clear");
                Time.NowDouble++;
                Rpc.Caller = player;
                ReadMyJobRejoins(true);
                Check(replies.Count == preceding + 1 && recipients.Last() == (player,player.Id)
                    && replies.Last() == ReplyStatus(player) + "Délais de retour restants\ndrn.courier | 15 s\narchive.other | 30 s",
                    "private delays exclude a shorter foreign restriction");
                ClearJobRejoinCommand(host,"611","drn.courier");
                ClearJobRejoinCommand(host,"611","drn.courier");
                Check(replies.Count == preceding + 2 && recipients.Last() == (player,player.Id)
                    && replies.Last() == ReplyStatus(player) + "Return delay cleared for drn.courier. Other job requirements still apply."
                    && Log.Lines.Last() == "Job return delay: 0s." && JobRejoinWait(account,"drn.courier",instant) == 0
                    && JobRejoinWait(account,"archive.other",instant) == 30 && Citizen() && changes.Count == 6
                    && route.Ticket == currentTicket,"exact clear notifies once without automatic switch or clearing sibling roles");
            }
            finally
            {
                rejoinDelays.Remove((account,"archive.other"));
                rejoinDelays.Remove((account+1,"archive.foreign"));
                FileSystem.Data[path] = "{}";
                ReloadBuiltinJobs(host);
            }
        }
        if (account == 76561198000900612L)
        {
            var courier = profiles.Get(player.Id);
            var writesBefore = LocalStore.Writes.Count;
            var noticesBefore = replies.Count;
            var revisionsBefore = jobRevisions.Count;
            Check(!builtinJobs.Current.AllowOperatorDemotion && profiles.CanChangeJob(player.Id,courier)
                && !profiles.CanChangeJob(player.Id,courier with { }) && !profiles.CanChangeJob(Guid.NewGuid(),courier),
                "operator return defaults off even for a ready Courier and requires the exact admitted profile");
            const string expected = "drn.courier";
            var targetAccount = account.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var originalTicket = route.Ticket;
            void Member(string target,string result)
            {
                var session = sessions[player.Id];
                var state = (route.Ticket,route.Active,session.WatchedJob,session.WatchDeadline,session.CourierWatchUntil);
                var prior = (replies.Count,changes.Count,LocalStore.Writes.Count);
                var profile = profiles.Get(player.Id);
                var policy = builtinJobs.Current;
                var logs = Log.Lines.Count;
                CheckJobMemberCommand(host,target);
                Check(Log.Lines.Skip(logs).Single() == result && ReferenceEquals(profile,profiles.Get(player.Id))
                    && ReferenceEquals(policy,builtinJobs.Current) && prior == (replies.Count,changes.Count,LocalStore.Writes.Count)
                    && state == (route.Ticket,route.Active,session.WatchedJob,session.WatchDeadline,session.CourierWatchUntil),
                    "operator membership reads only applied state and preserves the current admission");
            }
            const string unavailableMember = "Current job unavailable.";
            Member(targetAccount,unavailableMember);
            void Reject(string target, string role)
            {
                var logs = Log.Lines.Count;
                CheckDemoteCommand(host,target,role);
                DemoteCommand(host,target,role);
                Check(Log.Lines.Skip(logs).SequenceEqual(["Job demotion unavailable.","Job demotion unavailable."])
                    && ReferenceEquals(profiles.Get(player.Id),courier) && route.Ticket == originalTicket
                    && changes.Count == 3 && replies.Count == noticesBefore && LocalStore.Writes.Count == writesBefore,
                    "operator check and commit both refuse without affecting the target");
            }
            Reject(targetAccount,expected);
            FileSystem.Data[path] = """{"AllowOperatorDemotion":true}""";
            ReloadBuiltinJobs(host);
            Member("0" + targetAccount,unavailableMember);
            Check(profiles.TryBeginProperty(player.Id,courier,Guid.NewGuid(),out var block),
                "unresolved property transaction holds the operator return target");
            Reject(targetAccount,expected);
            Member(targetAccount,unavailableMember);
            Check(builtinJobs.Current.AllowOperatorDemotion && !profiles.CanChangeJob(player.Id,courier)
                && profiles.TryReleaseProperty(block) && profiles.CanChangeJob(player.Id,courier)
                && ReferenceEquals(profiles.Get(player.Id),courier) && LocalStore.Writes.Count == writesBefore
                && replies.Count == noticesBefore && changes.Count == 3,
                "opt-in cannot bypass an unresolved account and eligibility alone has no effects");
            var priorLogs = Log.Lines.Count;
            CheckJobMemberCommand(player,targetAccount);
            CheckDemoteCommand(player,targetAccount,expected);
            DemoteCommand(player,targetAccount,expected);
            Application.IsDedicatedServer = false;
            try { DemoteCommand(host,targetAccount,expected); }
            finally { Application.IsDedicatedServer = true; }
            Check(Log.Lines.Count == priorLogs && changes.Count == 3,"operator commands require a dedicated host caller");
            Reject("0" + targetAccount,expected);
            Reject((account + 1).ToString(),expected);
            Reject(targetAccount,"archive.other");
            Reject(targetAccount,"drn.citizen");
            drainingSalaries = true;
            try { DemoteCommand(host,targetAccount,expected); }
            finally { drainingSalaries = false; }
            Check(ReferenceEquals(profiles.Get(player.Id),courier) && replies.Count == noticesBefore
                && changes.Count == 3 && route.Ticket == originalTicket,"salary drain prevents operator return");
            Check(route.Start(originalTicket,courier,new Vector3(400),400,Time.NowDouble),"start route before operator recheck");
            originalTicket = route.Ticket;
            Reject(targetAccount,expected);
            FileSystem.Data[path] = "{}";
            Member(targetAccount,"Current job: drn.courier");
            Check(route.Active,"operator refusal preserves the active route");
            route.Cancel();
            originalTicket = route.Ticket;
            var duplicate = new Connection { SteamId = account };
            Connection.All.Add(duplicate);
            try { Member(targetAccount,unavailableMember); Reject(targetAccount,expected); }
            finally { Connection.All.Remove(duplicate); }
            CheckDemoteCommand(host,targetAccount,expected);
            Check(jobRevisions.Count == revisionsBefore && Log.Lines.Last() == "Eligible for return to Citizen." && ReferenceEquals(profiles.Get(player.Id),courier)
                && route.Ticket == originalTicket && changes.Count == 3 && replies.Count == noticesBefore,
                "exact operator preview leaves job, route and private channel intact");
            DemoteCommand(host,targetAccount,expected);
            var citizenTicket = route.Ticket;
            Check(Log.Lines.Last() == "Returned to Citizen." && Citizen() && citizenTicket != originalTicket
                && changes.Count == 4 && changes.Last() == new JobChanged(account,expected,"drn.citizen")
                && replies.Count == noticesBefore + 1 && recipients.Last() == (player,player.Id)
                && replies.Last() == ReplyStatus(player) + "An operator returned you to Citizen.",
                "exact operator return publishes once and privately informs the affected Courier");
            Member(targetAccount,"Current job: drn.citizen");
            DemoteCommand(host,targetAccount,expected);
            Check(jobRevisions.Skip(revisionsBefore).Single() == (player,player.Id) && Rpc.Recipient == null
                && Log.Lines.Last() == "Job demotion unavailable." && Citizen() && route.Ticket == citizenTicket
                && changes.Count == 4 && replies.Count == noticesBefore + 1 && profiles.Get(player.Id).Balance == balance
                && LocalStore.Writes.Count == writesBefore,"replayed return cannot rotate the ticket, pay or notify twice");
            FileSystem.Data[path] = "{}";
            ReloadBuiltinJobs(host);
        }
        audit.Dispose();
        publisher.Dispose();
        var departingProfile = profiles.Get(player.Id);
        CloseProfile(player);
        Connection.All.Remove(player);
        Check(departingProfile != null && !profiles.CanChangeJob(player.Id,departingProfile),
            "closed session cannot reuse the exact former profile for an operator change");
    }

    private void ExerciseTransitions(Connection host, string job, string approval)
    {
        const long account = 508;
        const string citizen = "drn.citizen", courier = "drn.courier";
        const string path = JobSwitchConfig.Path;
        var publisher = new JobChangeEvents(Scene);
        var changes = new List<JobChanged>();
        var observed = new List<string>();
        Connection Join()
        {
            var player = new Connection { SteamId = account };
            Connection.All.Add(player);
            additionalPlayers[player] = new Actor { Owner = player };
            if (!OpenProfile(player)) throw new Exception("job transition fixture");
            return player;
        }
        var who = Join();
        bool Hidden(Connection actor) => !Rp.Jobs.TryGetCurrent(actor, out var result) && result == null;
        void Jobs(string json)
        {
            FileSystem.Data[JobApprovals.Path] = json;
            JobCatalogStartup.RefreshCommand(host);
        }
        void Switch(string destination)
        {
            Time.NowDouble++;
            Rpc.Caller = who;
            if (destination == job) RequestJob(job);
            else RunRoleplay(who,destination,sessions[who.Id].Route.Ticket);
        }
        void WaitRead(int? seconds)
        {
            Time.NowDouble++;
            Rpc.Caller = who;
            var before = replies.Count;
            var profile = Accounts.Get(who.Id);
            var session = sessions[who.Id];
            var snapshot = (session.CustomJob, session.Route.Ticket, changes.Count, LocalStore.Writes.Count);
            var admissions = lastJobAdmission.ToArray();
            ReadJobWait();
            ReadJobWait();
            var expected = seconds.HasValue
                ? $"Job switch cooldown: {seconds}s. Citizen is exempt. Other job requirements still apply."
                : "Job switch cooldown unavailable.";
            Check(replies.Count == before + 1 && replies.Last() == ReplyStatus(who) + expected
                && recipients.Last() == (who, who.Id) && Rpc.Recipient == null && LastReplyTicket == session.Route.Ticket
                && ReferenceEquals(profile, Accounts.Get(who.Id)) && sessions[who.Id] == session
                && snapshot == (session.CustomJob, session.Route.Ticket, changes.Count, LocalStore.Writes.Count)
                && admissions.SequenceEqual(lastJobAdmission), "private throttled job wait " + expected);
        }
        bool At(string id, int count) =>
            Rp.Jobs.TryGetCurrent(who,out var current) && current == id && changes.Count == count;
        bool Changed(string previous, string next, int count) => At(next,count)
            && changes.Last() == new JobChanged(account,previous,next) && observed.Last() == next;

        Jobs(approval);
        RealTime.NowDouble += 100;
        var start = RealTime.NowDouble;
        FileSystem.Data[path] = """{"CooldownSeconds":10}""";
        ReloadJobSwitches(host);
        var policy = jobSwitches.Current;
        Check(policy.RemainingSeconds(null) == 0 && policy.CanSwitch(courier, null)
            && policy.RemainingSeconds(0) == 10 && !policy.CanSwitch(courier, 0),
            "first admission and immediate repeat have distinct cooldowns");
        Check(policy.RemainingSeconds(Math.BitDecrement(1d)) == 10 && policy.RemainingSeconds(1) == 9
            && policy.RemainingSeconds(Math.BitDecrement(10d)) == 1 && !policy.CanSwitch(job, Math.BitDecrement(10d))
            && policy.RemainingSeconds(10) == 0 && policy.CanSwitch(job, 10),
            "fractional job cooldown rounds up through exact admission deadline");
        foreach (var elapsed in new[] { -0.5, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
            Check(policy.RemainingSeconds(elapsed) == null && !policy.CanSwitch(job, elapsed)
                && JobSwitchPolicy.Defaults.RemainingSeconds(elapsed) == null && !JobSwitchPolicy.Defaults.CanSwitch(courier, elapsed)
                && policy.CanSwitch(citizen, elapsed) && policy.CanSwitch(null, elapsed, true)
                && !policy.CanSwitch(job, elapsed, true), "invalid elapsed preserves Citizen and forced removal only " + elapsed);
        int faults = 0;
        Check(Rp.Server.TryObserveJobChanges(Scene,"qa.failure",0,_ =>
        {
            faults++;
            throw new InvalidOperationException("fixture observer");
        },out var fault), "faulting job observer registered");
        Check(Rp.Server.TryObserveJobChanges(Scene,"qa.commits",1,change =>
        {
            changes.Add(change);
            Rp.Jobs.TryGetCurrent(who,out var current);
            observed.Add(current);
        },out var audit), "post-commit job observer registered");
        Switch("citizen");
        Check(At(citizen,0), "no-op citizen emits nothing");
        WaitRead(0);
        Switch("courier");
        WaitRead(10);
        RealTime.NowDouble = start - 0.5;
        WaitRead(null);
        RealTime.NowDouble = start;
        Check(Changed(citizen,courier,1) && faults == 1, "observer fault cannot undo built-in commit or skip next listener");
        Switch("courier");
        Switch(job);
        Check(At(courier,1), "no-op and cooldown denial emit nothing");
        Switch("citizen");
        Check(Changed(courier,citizen,2), "immediate Citizen exit during cooldown");
        var old = who;
        Connection.All.Remove(old);
        Check(Hidden(old), "disconnect hides job before profile teardown");
        CloseProfile(old);
        Connection.All.Add(old);
        Check(Hidden(old), "connected actor without an open session cannot query a job");
        Connection.All.Remove(old);
        who = Join();
        Check(Hidden(old) && At(citizen,2), "same account reconnect only exposes the new session");
        var prior = replies.Count;
        Rpc.Caller = old;
        Time.NowDouble++;
        ReadJobWait();
        Check(replies.Count == prior, "former session cannot read job wait after reconnect");
        RealTime.NowDouble = start + 9.99;
        WaitRead(1);
        Switch(job);
        Check(At(citizen,2), "returning account retains admission clock");
        RealTime.NowDouble = start + 10;
        WaitRead(0);
        Jobs("{}");
        Switch(job);
        Check(At(citizen,2), "unapproved admission has no event");
        Jobs(approval);
        Switch(job);
        Check(Changed(citizen,job,3), "refusal did not extend exact deadline");
        Switch(job);
        Check(At(job,3), "optional no-op emits nothing");
        WaitRead(10);
        var replacement = new Connection { Id = who.Id, SteamId = account + 1 };
        Connection.All.Remove(who);
        Connection.All.Add(replacement);
        Check(Hidden(who) && Hidden(replacement), "another account with a reused ID cannot inherit optional employment");
        Connection.All.Remove(replacement);
        var alias = new Connection { Id = who.Id, SteamId = account };
        Connection.All.Add(alias);
        Check(Hidden(who) && Hidden(alias), "identical account and GUID replacement lacks the original session owner");
        Connection.All.Remove(alias);
        Connection.All.Add(who);
        Check(At(job,3) && Hidden(old), "only the original live session reads the optional assignment");
        Jobs("{}");
        RealTime.NowDouble++;
        ReconcileJobs();
        Check(Changed(job,citizen,4), "forced reconciliation publishes once during cooldown");
        RealTime.NowDouble++;
        ReconcileJobs();
        Check(At(citizen,4) && faults == 4, "repeat reconciliation silent");
        FileSystem.Data[path] = "{}";
        ReloadJobSwitches(who);
        Switch("courier");
        Check(At(citizen,4), "player reload cannot clear interval");
        FileSystem.Data[path] = "{";
        ReloadJobSwitches(host);
        Switch("courier");
        Check(At(citizen,4), "failed reload keeps interval");
        WaitRead(8);
        FileSystem.Data[path] = """{"CooldownSeconds":3}""";
        ReloadJobSwitches(host);
        WaitRead(1);
        RealTime.NowDouble = start + 13;
        WaitRead(0);
        Switch("courier");
        Check(Changed(citizen,courier,5), "shortened interval applies to original admission");
        Jobs(approval);
        FileSystem.Data[path] = "{}";
        ReloadJobSwitches(host);
        Switch(job);
        Check(Changed(courier,job,6), "reset allows direct courier to optional transition");
        Switch("courier");
        Check(Changed(job,courier,7) && faults == 7, "optional to built-in publishes exact previous ID");
        fault.Dispose();
        audit.Dispose();
        Switch("citizen");
        Check(At(citizen,7) && faults == 7, "unsubscribed observers stay silent");
        Switch(job);
        Check(At(job,7), "approved optional assignment before disconnect");
        var former = who;
        Connection.All.Remove(former);
        CloseProfile(former);
        Jobs("{}");
        who = Join();
        Check(Hidden(former) && At(citizen,7), "withdrawal during disconnect cannot restore optional employment");
        Jobs(approval);
        Check(Hidden(former) && At(citizen,7), "reapproval cannot revive stale employment");
        publisher.Dispose();
        CloseProfile(who);
        Connection.All.Remove(who);
        FileSystem.Data.Remove(path);
        Jobs("{}");
    }
}
