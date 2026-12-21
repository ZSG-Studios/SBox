public sealed partial class GameManager
{
    // Admission leaves the owner employed as Courier and the previous applicant disconnected.
    private void ExerciseSalaries(Connection host, Connection departed, string job)
    {
        const string rates = """{"IntervalSeconds":90,"Amounts":{"drn.citizen":25,"drn.courier":40,"harbor.dock_clerk":39}}""";
        const string tax = """{"RateBasisPoints":1250}""";
        const string changed = """{"IntervalSeconds":60,"Amounts":{"drn.citizen":1000000}}""";
        const string full = """{"RateBasisPoints":10000}""";
        const string citizen = "Preview only: drn.citizen — $25 gross, $3 tax, $22 net every 90s. This preview does not issue a payment.";
        const string courier = "Preview only: drn.courier — $40 gross, $5 tax, $35 net every 90s. This preview does not issue a payment.";
        const string optional = "Preview only: harbor.dock_clerk — $39 gross, $4 tax, $35 net every 90s. This preview does not issue a payment.";
        const string unavailable = "Salary previews unavailable.";
        var data = FileSystem.Data;
        var peer = new Connection { SteamId = 506 };
        Connection.All.Add(peer);
        if (!OpenProfile(peer)) throw new Exception("salary peer profile");
        var startup = JobCatalogStartup.For(Scene);
        var initial = startup.ActiveJobIds();
        Check(initial.SetEquals(["drn.citizen","drn.courier",CityJobs.Police,job]), "active jobs exactly built-ins and approved Harbor");
        bool Preview(Connection actor, string expected, double advance = 0.25, bool french = false)
        {
            var writes = LocalStore.Writes.Count;
            var before = profiles.Get(actor.Id);
            var announcements = notices.Count;
            Rpc.Caller = actor;
            Time.NowDouble += advance;
            replies.Clear();
            recipients.Clear();
            if (french) PreviewSalaryLocalized(true);
            else PreviewSalary();
            if (Rpc.Recipient != null || notices.Count != announcements || LocalStore.Writes.Count != writes
                || !ReferenceEquals(before,profiles.Get(actor.Id))) throw new Exception("salary preview changed profile or broadcast");
            return expected == null ? replies.Count == 0 && recipients.Count == 0
                : replies.Count == 1 && recipients.Single() == (actor,actor.Id)
                    && replies.Single().EndsWith(" | " + expected,StringComparison.Ordinal);
        }
        void Pair(string salary, string taxation)
        {
            if (salary == null) data.Remove(SalaryConfig.Path);
            else data[SalaryConfig.Path] = salary;
            if (taxation == null) data.Remove(SalaryTaxConfig.Path);
            else data[SalaryTaxConfig.Path] = taxation;
            ReloadSalaries(host);
        }

        data[SalaryConfig.Path] = rates;
        data[SalaryTaxConfig.Path] = "{";
        Check(Preview(owner,unavailable), "invalid cold tax hides both preview policies");
        data[SalaryTaxConfig.Path] = tax;
        ReloadSalaries(peer);
        Check(Preview(peer,unavailable), "non-host cannot publish corrected pair");
        ReloadSalaries(host);
        Check(Preview(peer,citizen), "private citizen preview rounds fractional tax down");
        Check(Preview(peer,null,0) && Preview(owner,courier,0), "cooldown is private to requesting session");
        Check(Preview(peer,citizen), "preview available at exact cooldown boundary");
        var previewBalance = profiles.Get(peer.Id).Balance;
        Check(Preview(peer,"Aperçu uniquement pour drn.citizen — brut 25 $, impôt 3 $, net 22 $ toutes les 90 s. Aucun versement effectué.",french:true)
            && profiles.Get(peer.Id).Balance == previewBalance,"French gross, rounded tax and net preview leaves the wallet unchanged");
        Check(Preview(departed,null), "departed employee receives no preview");
        Pair(changed,"{");
        Check(Preview(peer,citizen) && Preview(owner,courier), "bad tax retains prior amounts, interval and tax");
        Pair("{",full);
        Check(Preview(peer,citizen), "bad salary cannot publish new tax");
        Pair(changed,null);
        Check(Preview(peer,citizen), "removed tax retains paired policy");
        Pair(null,full);
        Check(Preview(peer,citizen), "removed salaries retain paired policy");
        data.FailedRead = SalaryTaxConfig.Path;
        Pair(changed,full);
        data.FailedRead = null;
        Check(Preview(peer,citizen), "tax read failure preserves prior pair");
        Pair(rates.Replace(job,"harbor.unknown"),full);
        Check(Preview(peer,citizen), "unapproved job rejects pair");
        Pair(rates.Replace(job,"Harbor.Dock_Clerk"),full);
        Check(Preview(peer,citizen), "noncanonical job rejects pair");

        Rpc.Caller = owner;
        Time.NowDouble++;
        RequestJob(job);
        Check(Preview(owner,optional), "actual optional job uses its own rate");
        data[JobApprovals.Path] = "{}";
        JobCatalogStartup.RefreshCommand(host);
        Check(startup.ActiveJobIds().SetEquals(["drn.citizen","drn.courier",CityJobs.Police]) && initial.Contains(job)
            && Preview(owner,null), "revoked optional job unavailable before reconciliation");
        Pair(rates,full);
        Check(Preview(peer,citizen), "stale optional rate cannot replace valid pair");
        RealTime.NowDouble++;
        ReconcileJobs();
        Check(Preview(owner,citizen), "reconciled citizen uses retained rate");
        Pair(changed,full);
        Check(Preview(peer,"Preview only: drn.citizen — $1000000 gross, $1000000 tax, $0 net every 60s. This preview does not issue a payment."),
            "maximum gross and full tax without overflow");
        Pair(changed,"{}");
        Check(Preview(peer,"Preview only: drn.citizen — $1000000 gross, $0 tax, $1000000 net every 60s. This preview does not issue a payment."),
            "explicit tax reset");
        Pair("{}","{}");
        Check(Preview(peer,"No salary configured for drn.citizen."), "explicit empty pair removes rates");
        const string config = "darkrp/settings.json";
        var saved = data[config];
        data[config] = """{"Modules":{"Economy":false}}""";
        RpConfig.ReloadCommand(host);
        Check(Preview(peer,unavailable), "economy gate disables preview");
        data[config] = saved;
        RpConfig.ReloadCommand(host);
        CloseProfile(peer);
        Connection.All.Remove(peer);
        data.Remove(SalaryConfig.Path);
        data.Remove(SalaryTaxConfig.Path);
    }
}
