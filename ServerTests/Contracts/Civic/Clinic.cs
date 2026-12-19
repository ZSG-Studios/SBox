public sealed partial class GameManager
{
    public static void CheckClinic()
    {
        var clock = Time.NowDouble;
        Connection.All.Clear();
        FileSystem.Data.Remove(ClinicConfig.Path);
        const string enabled = """{"Enabled":true,"MapId":"qa.harbor","Position":[10,20,30],"Radius":5,"Directions":"East gate","HealPoints":25,"CooldownSeconds":10}""";
        var config = new ClinicConfig();
        Check(config.TryReload(out _) && !config.Enabled, "clinic absent defaults off");
        foreach (var active in new[] { false, true })
        {
            if (active)
            {
                FileSystem.Data[ClinicConfig.Path] = enabled;
                Check(config.TryReload(out _) && config.Enabled && config.Position == new Vector3(10,20,30),
                    "clinic accepts explicit three-axis location");
                Check(!config.HasAnnex && config.GetAnnexLabel(false) == null, "primary-only clinic remains default");
                var sites = enabled[..^1] + ""","Annex":{"Position":[50,20,30],"Label":"Quay","FrenchLabel":"Quai","Directions":"West gate","FrenchDirections":"Porte ouest"}}""";
                FileSystem.Data[ClinicConfig.Path] = sites;
                Check(config.TryReload(out _) && config.HasAnnex && config.AnnexPosition == new Vector3(50,20,30)
                    && config.GetAnnexLabel(true) == "Quai" && config.GetAnnexDirections(false) == "West gate",
                    "annex has its own location and directions");
                FileSystem.Data[ClinicConfig.Path] = sites.Replace("FrenchLabel", "MissingLabel").Replace("East gate", "changed");
                Check(!config.TryReload(out _) && config.GetDirections(false) == "East gate" && config.GetAnnexLabel(false) == "Quay",
                    "invalid annex rejects entire candidate");
                FileSystem.Data[ClinicConfig.Path] = sites.Replace("[50,20,30]", "[10,20,30]");
                Check(!config.TryReload(out _) && config.AnnexPosition == new Vector3(50,20,30),
                    "duplicate clinic coordinates cannot replace valid pair");
                FileSystem.Data[ClinicConfig.Path] = sites.Replace("[50,20,30]", "[10,20,31]");
                Check(config.TryReload(out _) && config.AnnexPosition == new Vector3(10,20,31) && config.Radius == 5,
                    "distinct sites with overlapping radii allowed");
                FileSystem.Data[ClinicConfig.Path] = enabled;
                Check(config.TryReload(out _) && !config.HasAnnex, "valid omission retires annex");
                FileSystem.Data[ClinicConfig.Path] = enabled.Replace("qa.harbor", "QA.Harbor");
                Check(!config.TryReload(out _) && config.MapId == "qa.harbor", "clinic retains exact map after bad replacement");
                FileSystem.Data[ClinicConfig.Path] = sites;
            }
            var manager = Current = new GameManager();
            Game.ActiveScene = manager.Scene;
            manager.Scene.Manager = manager;
            manager.ExerciseClinic(active);
        }
        FileSystem.Data.Remove(ClinicConfig.Path);
        Time.NowDouble = clock;
    }

    private void ExerciseClinic(bool enabled)
    {
        var map = new MapInstance { GameObject = new GameObject(Scene), MapName = "qa.harbor" };
        Scene.Components.Add(map);
        var player = new Connection { SteamId = 8075 };
        Connection.All.Add(player);
        var patient = additionalPlayers[player] = new Actor { Owner = player, Scene = Scene, Health = 90, Position = new(10,23,34) };
        Check(OpenProfile(player), "clinic profile");
        var writes = LocalStore.Writes.Count;
        var profile = Accounts.Get(player.Id);
        string Ask(double time, string action)
        {
            Time.NowDouble = time;
            return CaptureRead(player, () => RunRoleplay(player, action, Guid.Empty));
        }
        bool Unavailable() => !DarkRPNext.Api.Rp.Clinics.TryGet(Scene, false, out var name, out var location, out var range)
            && name == null && location == default && range == 0
            && !DarkRPNext.Api.Rp.Clinics.TryGetDirections(Scene, true, out var directions) && directions == null;
        if (!enabled)
            Check(Unavailable() && Ask(1, "clinic") == "Clinic unavailable." && Ask(2, "treat fr") == "Clinique indisponible."
                && patient.Health == 90, "disabled clinic private denial");
        else
        {
            Check(DarkRPNext.Api.Rp.Clinics.TryGet(Scene, true, out var label, out var point, out var radius) && label == "Clinique"
                && DarkRPNext.Api.Rp.Clinics.TryGetDirections(Scene, true, out var hint) && hint == "East gate"
                && point == new Vector3(10,20,30) && radius == 5, "clinic linked map and policy");
            var annex = new Vector3(50,20,30);
            Check(DarkRPNext.Api.Rp.Clinics.TryGetNearest(Scene, annex, true, out var nearest, out var center, out var reach)
                && nearest == "Quai" && center == annex && reach == radius
                && DarkRPNext.Api.Rp.Clinics.TryGetNearestDirections(Scene, annex, true, out var directions) && directions == "Porte ouest"
                && !DarkRPNext.Api.Rp.Clinics.TryGetNearest(Scene, new Vector3(float.NaN), false, out nearest, out center, out reach)
                && nearest == null && center == default && reach == 0, "SDK nearest site and invalid origin");
            map.MapName = "qa.harbor2";
            Check(!DarkRPNext.Api.Rp.Clinics.TryGetNearest(Scene, annex, true, out nearest, out center, out reach)
                && nearest == null && center == default && reach == 0
                && !DarkRPNext.Api.Rp.Clinics.TryGetNearestDirections(Scene, annex, false, out directions) && directions == null,
                "wrong map hides annex and directions");
            Check(Unavailable() && Ask(1, "treat") == "Clinic unavailable." && patient.Health == 90, "clinic requires exact map");
            map.MapName = "qa.harbor";
            patient.Position = new(30,20,30);
            Check(Ask(1.25, "clinic") == "Clinic — treatment +10, wait 0s. Distance 20, radius 5. East gate",
                "equidistant status selects primary directions");
            patient.Position = new(31,20,30);
            Check(Ask(1.5, "clinic fr") == "Quai — soin +10, attente 0 s. Distance 19, rayon 5. Porte ouest",
                "nearest status selects annex label and directions together");
            patient.Position = new(10,23,34.01f);
            Check(Ask(2, "clinic fr") == "Clinique — soin +10, attente 0 s. Distance 6, rayon 5. East gate"
                && Ask(3, "treat") == "Clinic — distance 6, radius 5." && patient.Health == 90,
                "clinic French directions fallback just outside radius");
            patient.Position = new(10,23,34);
            foreach (var invalid in new[] { 0f, 0.5f, float.NaN, 101f })
            {
                patient.Health = invalid;
                Check(Ask(Time.NowDouble + 1, "treat") == "Clinic unavailable." && patient.Health.Equals(invalid),
                    $"clinic rejects dead or invalid health {invalid}");
            }
            patient.Health = 90;
            const string ready = "Clinic — treatment +10, wait 0s. Free treatment with rp treat";
            Check(Ask(8, "clinic") == ready && Ask(9, "clinic") == ready && patient.Health == 90
                && clinicReadyAt.Count == 0, "clinic repeated capped preview inert");
            patient.Position = new(50,23,34);
            Check(Ask(10, "treat fr") == "Quai — santé après soin 100/100." && patient.Health == 100,
                "moving after preview selects annex for explicit treatment at exact radius");
            patient = additionalPlayers[player] = new Actor { Owner = player, Scene = Scene, Health = 40, Position = point };
            Check(Ask(11, "treat") == "Clinic — try again in 9s." && patient.Health == 40,
                "primary clinic shares annex cooldown after respawn");
            var deadline = clinicReadyAt[player.SteamId.Value];
            void Directory(double time, string command, string expected)
            {
                var count = replies.Count;
                Ask(time, command);
                Check(replies.Count == count + 1 && recipients.Last() == (player, player.Id)
                    && replies.Last() == ReplyStatus(player) + expected && patient.Health == 40
                    && clinicReadyAt.Count == 1 && clinicReadyAt[player.SteamId.Value] == deadline,
                    "private clinic directory preserves health and deadline " + command);
            }
            Directory(12, "clinics", "Primary — Clinic — East gate | Annex — Quay — West gate");
            Directory(13, "clinics fr", "Site principal — Clinique — East gate | Annexe — Quai — Porte ouest");
            map.MapName = "qa.other";
            Directory(14, "clinics fr", "Clinique indisponible.");
            map.MapName = "qa.harbor";
            Check(ReferenceEquals(profile, Accounts.Get(player.Id)), "clinic first profile unchanged");
            CloseProfile(player);
            Connection.All.Remove(player);
            additionalPlayers.Remove(player);
            player = new Connection { SteamId = player.SteamId };
            Connection.All.Add(player);
            patient = additionalPlayers[player] = new Actor { Owner = player, Scene = Scene, Health = 50, Position = point };
            Check(OpenProfile(player), "clinic new connection same account");
            profile = Accounts.Get(player.Id);
            Check(Ask(18, "clinic") == "Clinic — treatment +25, wait 2s."
                && Ask(19, "treat") == "Clinic — try again in 1s." && patient.Health == 50
                && Ask(20, "treat") == "Clinic — health after treatment 75/100." && patient.Health == 75,
                "clinic reconnect and status preserve exact deadline");
        }
        Check(writes == LocalStore.Writes.Count && ReferenceEquals(profile, Accounts.Get(player.Id)),
            "clinic never changes wallet or inventory");
        CloseProfile(player);
        Connection.All.Remove(player);
    }
}
