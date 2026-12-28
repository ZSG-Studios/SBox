public sealed partial class GameManager
{
    // Only the empty in-memory fixture has known first-install history.
    private void ExerciseProvisioning(Connection host, PropertyDoorMarker marker, GameObject balcony, GameObject studio)
    {
        const string path = "darkrp/property-prices/drn.old-town.json";
        var data = FileSystem.Data;
        var initial = data[path];
        var rows = data.Rows;
        var writes = LocalStore.Writes.Count;
        var stairs = marker.GameObject;
        var loft = new PropertyKey("drn.old-town","clocklane.loft");
        var other = new PropertyKey(loft.MapId,"clocklane.studio");
        var lookup = new PropertyTitleLookup(Scene);
        PropertyJournal.ContinuityMatch match = null;
        PropertyTitleLookup.VacancyProvision Stage() => PropertyTitleLookup.VacancyProvision.Observe(lookup,stairs,loft,match);
        // Independent expected rows for this fixture only. Never read evidence from the journal under test.
        static byte[] Tip(int version, int sequence, byte[] prior, PropertyKey key, long? account, bool world) =>
            System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new {
                Version = version, Sequence = sequence, Previous = prior, key.MapId, key.GroupId, Revision = 1,
                Owner = account, World = world, Grants = Array.Empty<object>() }));
        var vacantTip = Tip(3,1,[],loft,null,false);
        Check(rows.Count == 0 && Stage() == null, "cold title lookup cannot stage vacancy");
        ((ISceneStartup)lookup).OnHostInitialize();
        Check(Stage() == null && lookup.CompareContinuity(0,[],false) == null
            && lookup.CompareContinuity(0,null,true) == null, "empty fixture requires explicit first-install approval");
        match = lookup.CompareContinuity(0,[],true);
        Check(match != null && lookup.Lookup(stairs,out _) == PropertyLookupStatus.MissingTitle
            && PropertyTitleLookup.VacancyProvision.Observe(lookup,studio,other,match) == null
            && PropertyTitleLookup.VacancyProvision.Observe(lookup,stairs,other,match) == null
            && PropertyTitleLookup.VacancyProvision.Observe(lookup,stairs,new("other.map",loft.GroupId),match) == null,
            "only the exact priced missing binding can stage");
        var staged = Stage();
        Check(staged != null && !staged.Commit(lookup,balcony) && rows.Count == 0, "sibling door cannot commit observation");
        Networking.IsHost = false;
        Check(Stage() == null && !staged.Commit(lookup,stairs), "host loss blocks observation and commit");
        Networking.IsHost = true;
        marker.Active = false;
        Check(Stage() == null && !staged.Commit(lookup,stairs), "inactive marker blocks provisioning");
        marker.Active = true;
        PropertyBindings.RefreshCommand(host);
        Check(!staged.Commit(lookup,stairs) && rows.Count == 0, "same-price binding replacement invalidates stage");
        staged = Stage();
        Check(lookup.TryRecover() && Stage() == null && !staged.Commit(lookup,stairs) && rows.Count == 0,
            "unchanged replay invalidates both match and stage");
        match = lookup.CompareContinuity(0,[],true);
        staged = Stage();
        data[path] = """{"clocklane.loft":{"Price":13000},"clocklane.studio":{"Price":9000}}""";
        PropertyBindings.RefreshCommand(host);
        Check(!staged.Commit(lookup,stairs) && rows.Count == 0, "repricing invalidates stage without creating title");
        var unrelated = PropertyTitleLookup.VacancyProvision.Observe(lookup,studio,other,match);
        var duplicate = Stage();
        staged = Stage();
        Check(rows.Count == 0 && staged.Commit(lookup,stairs) && !staged.Commit(lookup,stairs)
            && !duplicate.Commit(lookup,stairs) && Stage() == null && rows.Count == 1,
            "one explicit provision across duplicate observations");
        Check(!unrelated.Commit(lookup,studio) && PropertyTitleLookup.VacancyProvision.Observe(lookup,studio,other,match) == null
            && rows.Count == 1, "unrelated append invalidates earlier journal sequence");
        match = lookup.CompareContinuity(1,vacantTip,false);
        Check(match != null && Stage() == null && PropertyTitleLookup.VacancyProvision.Observe(lookup,studio,other,match) != null,
            "fresh evidence permits staging only remaining missing groups");
        Check(lookup.Lookup(balcony,out var result) == PropertyLookupStatus.Found
            && result.Title is { Revision: 1, Owner: null, IsWorld: false } && result.Title.Key == loft,
            "single vacant title visible across both doors");
        var firstPath = rows.Keys.Single();
        lookup.Dispose();
        rows.Clear();

        lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        match = lookup.CompareContinuity(0,[],true);
        staged = Stage();
        var oldWriter = lookup;
        lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        Check(oldWriter.CompareContinuity(0,[],true) == null && Stage() == null
            && !staged.Commit(oldWriter,stairs) && !staged.Commit(lookup,stairs) && rows.Count == 0,
            "replacement writer rejects foreign match and earlier stage");
        oldWriter.Dispose();
        match = lookup.CompareContinuity(0,[],true);
        staged = Stage();
        data.FailedReadback = firstPath;
        bool interrupted = false;
        try { staged.Commit(lookup,stairs); }
        catch (System.IO.IOException) { interrupted = true; }
        finally { data.FailedReadback = null; }
        Check(interrupted && rows.Count == 1 && Stage() == null && !staged.Commit(lookup,stairs)
            && lookup.Lookup(stairs,out _) == PropertyLookupStatus.Unavailable, "lost acknowledgement requires replay");
        Check(lookup.TryRecover() && (match = lookup.CompareContinuity(1,vacantTip,false)) != null
            && lookup.Lookup(stairs,out _) == PropertyLookupStatus.Found
            && Stage() == null && rows.Count == 1, "readback retry recovers original row without duplicate");
        lookup.Dispose();
        rows.Clear();

        var seed = new LocalPropertyJournal(_ => default);
        seed.Recover();
        Check(seed.Initialize(loft,null) && seed.Initialize(other,owner.SteamId.Value), "seed protected and owned groups");
        lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        var worldTip = Tip(1,1,[],loft,null,true);
        var ownedTip = Tip(1,2,worldTip,other,owner.SteamId.Value,false);
        match = lookup.CompareContinuity(2,ownedTip,false);
        Check(match != null && Stage() == null && PropertyTitleLookup.VacancyProvision.Observe(lookup,studio,other,match) == null
            && rows.Count == 2 && LocalStore.Writes.Count == writes, "world and owned titles cannot become vacancies");
        lookup.Dispose();
        rows.Clear();
        data[path] = initial;
        PropertyBindings.RefreshCommand(host);
    }

    private void ExerciseVacancies(Connection host, GameObject stairs, GameObject balcony, GameObject studio)
    {
        const string path = "darkrp/property-prices/drn.old-town.json";
        const string settings = "darkrp/settings.json";
        const string pair = """{"clocklane.loft":{"Price":12500},"clocklane.studio":{"Price":9000}}""";
        var data = FileSystem.Data;
        var initial = data[path];
        var peer = Connection.All.Single(c => c != owner);
        PropertyTitleLookup.Get(Scene).Dispose();
        var seed = new LocalPropertyJournal(id => id == owner.Id ? new PropertyActor(owner.SteamId.Value) : default);
        seed.Recover();
        var key = new PropertyKey("drn.old-town", "clocklane.loft");
        Check(seed.Sell(seed.Find(key), owner.Id)
            && seed.ProvisionVacant(seed.ObserveMissing(new PropertyKey(key.MapId, "clocklane.studio"))),
            "two vacant groups on launch map");
        var baseline = data.Rows.ToDictionary(p => p.Key, p => p.Value.ToArray());
        var writes = LocalStore.Writes.Count;
        var lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        PropertyDoorTitle Observe(GameObject target)
        {
            if (lookup.Lookup(target, out var title) != PropertyLookupStatus.Found)
                throw new Exception("expected recovered door title");
            return title;
        }
        PropertyTitleLookup.VacancyReservation Hold(Connection who, GameObject target) =>
            lookup.ReserveVacancy(who, target, Observe(target));
        void Prices(string json)
        {
            data[path] = json;
            PropertyBindings.RefreshCommand(host);
        }
        void Configure(string json)
        {
            data[settings] = json;
            RpConfig.ReloadCommand(host);
        }

        ExerciseQuotes(host, peer, stairs, balcony, studio, lookup, Prices, Configure);
        Prices(initial);
        var observed = Observe(stairs);
        Check(observed.Price == 12500 && Observe(studio).Price == null && Hold(owner, studio) == null,
            "unpriced vacancy cannot reserve");
        Check(lookup.ReserveVacancy(owner, balcony, observed) == null
            && lookup.ReserveVacancy(owner, stairs, observed with { Price = 1 }) == null,
            "exact observed door and price required");
        var first = Hold(owner, stairs);
        Check(first.IsCurrent(owner, stairs) && !first.IsCurrent(owner, balcony)
            && !first.IsCurrent(peer, stairs) && Hold(peer, balcony) == null && first.Valid,
            "wrong caller and sibling door cannot displace group reservation");
        Check(lookup.Check(owner, stairs, observed, PropertyAction.Use) == PropertyDecision.Denied,
            "reservation conveys no property right");
        Prices("{");
        Check(first.Valid, "failed same-map price reload retains hold");
        Prices(pair);
        Check(!first.IsCurrent(owner, stairs) && lookup.ReserveVacancy(owner, stairs, observed) == null,
            "successful binding replacement invalidates same-price observation");
        Configure("""{"MaxProperties":1}""");
        const string one = """{"MaxProperties":1}""";
        const string two = """{"MaxProperties":2}""";
        var retained = Hold(owner, stairs);
        var accepted = RpConfig.Current;
        Configure("{");
        Check(ReferenceEquals(accepted, RpConfig.Current) && retained.IsCurrent(owner, stairs)
            && Hold(peer, balcony) == null && Hold(owner, studio) == null,
            "malformed settings retain reservation and cap");
        Configure("""{"MaxProperties":1,"Modules":{"Property":false}}""");
        Check(!RpConfig.Current.Enabled("Property"), "property switch disabled before restoration");
        Configure(one);
        // Let the contender trigger the sweep before the old owner checks or disposes.
        using (var successor = Hold(peer, balcony))
        {
            Check(successor != null && successor.IsCurrent(peer, balcony) && !retained.Valid,
                "off then on releases sibling door without prior recheck");
            retained.Dispose();
            Check(successor.Valid && Hold(owner, stairs) == null, "late former owner cannot drop successor");
        }

        var previous = Hold(owner, stairs);
        Configure(one);
        using (var nextGroup = Hold(owner, studio))
        {
            Check(nextGroup != null && nextGroup.Valid && !previous.Valid,
                "equivalent settings sweep same buyer across groups before cap check");
            previous.Dispose();
            Check(nextGroup.IsCurrent(owner, studio) && Hold(owner, stairs) == null,
                "equivalent replacement still occupies exactly one slot");
        }
        foreach (var edit in new[] { two, one })
        {
            var originalHold = Hold(owner, stairs);
            Check(originalHold.IsCurrent(owner, stairs), "current vacancy before cap replacement");
            Configure(edit);
            Check(!originalHold.IsCurrent(owner, stairs), "cap replacement invalidates hold " + edit);
            using var fresh = Hold(peer, balcony);
            originalHold.Dispose();
            Check(fresh.IsCurrent(peer, balcony), "cap replacement permits fresh sibling claim");
        }
        var held = Hold(owner, stairs);
        Check(held.Valid && Hold(owner, studio) == null, "last slot blocked across groups");
        using (var independent = Hold(peer, studio))
            Check(independent.Valid, "different buyer can reserve independent group");
        Configure("""{"MaxProperties":0}""");
        Check(!held.IsCurrent(owner, stairs) && Hold(owner, balcony) == null, "zero cap releases and rejects");
        Configure("""{"MaxProperties":1}""");
        var replacement = Hold(peer, balcony);
        held.Dispose();
        Check(replacement.Valid && Hold(owner, stairs) == null, "stale disposal preserves replacement");
        Prices(pair.Replace("12500", "13000"));
        var repriced = Hold(owner, stairs);
        Check(!replacement.Valid && repriced.Valid && Observe(stairs).Price == 13000,
            "new request sweeps stale price before contention");
        Connection.All.Remove(owner);
        var takeover = Hold(peer, balcony);
        Connection.All.Add(owner);
        repriced.Dispose();
        Check(!repriced.Valid && takeover.IsCurrent(peer, balcony), "disconnect releases group before next request");
        var before = Observe(balcony);
        Check(lookup.TryRecover() && !takeover.Valid && lookup.ReserveVacancy(peer, balcony, before) == null,
            "replay releases holds and invalidates prior observations");
        var renewed = Hold(peer, balcony);
        takeover.Dispose();
        Check(renewed.Valid && Hold(owner, stairs) == null, "pre-replay disposal cannot release new hold");
        Configure("""{"Modules":{"Characters":false}}""");
        Check(!renewed.IsCurrent(peer, balcony) && Hold(owner, stairs) == null, "character shutdown invalidates hold");
        Configure("{}");
        var final = Hold(owner, stairs);
        var tail = baseline.Keys.Order().Last();
        data.FailedReadback = tail;
        Check(!lookup.TryRecover() && !final.Valid && lookup.Lookup(stairs, out _) == PropertyLookupStatus.Unavailable,
            "failed replay clears reservations and hides titles");
        data.FailedReadback = null;
        Check(lookup.TryRecover(), "title adapter recovers after storage outage");
        var last = Hold(peer, balcony);
        lookup.Dispose();
        Check(!last.Valid && lookup.ReserveVacancy(owner, stairs, observed) == null, "scene disposal drops all holds");
        Prices(initial);
        Check(data.Rows.Count == baseline.Count && baseline.All(p => data.Rows[p.Key].ToArray().SequenceEqual(p.Value))
            && LocalStore.Writes.Count == writes, "reservation operations preserve journal bytes and profile writes");

        Prices("""{"clocklane.loft":{"Price":500},"clocklane.studio":{"Price":400}}""");
        ExerciseTitleAccess(peer, stairs, balcony, studio);
        Prices(initial);
    }
}
