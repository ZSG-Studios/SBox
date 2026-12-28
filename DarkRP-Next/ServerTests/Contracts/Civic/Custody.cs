public sealed partial class GameManager
{
    public static void CheckCustodyLocation()
    {
        var manager = Current = new GameManager();
        var scene = Game.ActiveScene = manager.Scene;
        var root = new GameObject(scene);
        var map = new MapInstance { GameObject = root, MapName = "qa.harbor" };
        scene.Components.Add(map);
        const CustodyPointPurpose cell = CustodyPointPurpose.Detention, exit = CustodyPointPurpose.Release;
        CustodyPointMarker Place(string id, CustodyPointPurpose purpose, float height)
        {
            var go = new GameObject(scene) { Parent = root, WorldTransform = new(new(height),new(30),1) };
            var marker = new CustodyPointMarker { GameObject = go, PointId = id, Purpose = purpose };
            scene.Components.Add(marker);
            return marker;
        }
        bool Missing(CustodyPointPurpose purpose) => !manager.TryCustodyLocation(purpose,out var value) && value == default;
        bool At(CustodyPointPurpose purpose, float height) => manager.TryCustodyLocation(purpose,out var value)
            && value == new Transform(new(height),new(30),1);
        Check(Missing(exit) && Missing(CustodyPointPurpose.Unspecified), "no implicit custody destination");
        var first = Place("qa.a",cell,100);
        Place("qa.b",cell,200);
        var release = Place("qa.exit",exit,300);
        Check(Missing(exit), "release 300 too close to second detention point 200");
        release.GameObject.WorldTransform = new(new(350),new(30),1);
        Check(At(cell,101) && At(exit,351), "grounded custody poses preserve purpose and yaw");
        SpawnPlacement.Occupied.Add(new(101));
        Check(At(cell,201), "occupied first custody point skipped");
        SpawnPlacement.Occupied.Add(new(201));
        Check(Missing(cell) && At(exit,351), "no fallback across custody purposes");
        SpawnPlacement.Occupied.Clear();
        scene.Trace.BlockHull = true;
        Check(Missing(exit), "blocked custody hull defers placement");
        scene.Trace.BlockHull = false;
        scene.Trace.Hit = false;
        Check(Missing(exit), "ungrounded release point rejected");
        scene.Trace.Hit = true;
        map.IsLoaded = false;
        Check(Missing(cell), "unloaded custody map has no location");
        map.IsLoaded = true;
        int scans = 0;
        root.DuringScan = () => { if (++scans == 2) first.GameObject.WorldTransform = new(new(500),new(30),1); };
        Check(Missing(cell) && scans == 2, "moved marker rejected during final custody recheck");
        scans = 0;
        root.DuringScan = () => { if (++scans == 2) map.MapName = "qa.next"; };
        Check(Missing(exit), "changed map invalidates release choice");
        root.DuringScan = () => throw new InvalidOperationException();
        Check(Missing(exit), "custody discovery failure leaves no destination");
        root.DuringScan = null;
        release.Active = false;
        Check(Missing(exit) && At(cell,501), "absent release never selects detention");
    }

    public static void CheckCustodyAccess()
    {
        var manager = Current = new GameManager();
        var scene = Game.ActiveScene = manager.Scene;
        var host = new Connection { IsHost = true };
        var actor = new Connection { SteamId = 76561198000000001 };
        var target = new Connection { SteamId = 76561198000000002 };
        Connection.All.Clear();
        Connection.All.AddRange([actor,target]);
        Check(manager.OpenProfile(actor) && manager.OpenProfile(target), "custody participants have ready profiles");
        var staff = new StaffAccess(scene);
        var rules = new CustodyAdmissionRules(scene);
        const string detain = "drn.custody.detain", release = "drn.custody.release";
        const string roles = ModerationRoles.Path;
        FileSystem.Data[roles] = "{}";
        ((ISceneStartup)staff).OnHostInitialize();
        void Grant(string id)
        {
            FileSystem.Data[roles] = id == null ? "{}" :
                $$$"""{"reviewer":{"Members":["76561198000000001"],"Capabilities":["{{{id}}}"]}}""";
            StaffAccess.ReloadCommand(host);
        }
        bool Has(string id) => Rp.Server.HasStaffCapability(actor,id);
        bool Start() => manager.CanStartCustody(actor,target,CustodyPolicy.Defaults);
        bool Release() => manager.CanReleaseCustody(actor,target);
        Check(!Has(detain) && !Has(release) && !Start() && !Release(), "no implicit custody grants");
        Grant(release);
        Check(Has(release) && !Has(detain) && !Start(), "release does not grant detention");
        Grant(detain);
        Check(Has(detain) && !Has(release) && !Release(), "detain does not grant release");
        Check(Start() && !manager.CanStartCustody(actor,target,null) && !manager.CanStartCustody(actor,actor,CustodyPolicy.Defaults),
            "independent detain requires policy and distinct target");
        Grant(release);
        Check(Release() && !Start(), "independent release works without detain grant");
        const string settings = "darkrp/settings.json";
        var prior = FileSystem.Data[settings];
        foreach (var module in new[] { "Characters", "Custody", "Moderation" })
        {
            FileSystem.Data[settings] = "{\"Modules\":{\"" + module + "\":false}}";
            RpConfig.ReloadCommand(host);
            Check(!Release(), module + " pause blocks manual release");
            Grant(detain);
            Check(!Start(), module + " pause blocks manual admission");
            FileSystem.Data[settings] = prior;
            RpConfig.ReloadCommand(host);
            Grant(release);
        }
        Grant(detain);
        void Recheck(Action change, string reason)
        {
            bool called = false;
            if (!Rp.Server.TryRegisterCustodyRule(scene,"qa.revalidate",0,_ =>
                { called = true; change(); return false; },out var handle)) throw new Exception("custody authority fixture");
            using (handle) Check(!Start() && called, reason);
        }
        Recheck(() => Grant(null), "admission callback revokes grant before return");
        Grant(detain);
        Recheck(() => Connection.All.Remove(target), "departing target prevents admission");
        Grant(release);
        Check(!Release(), "disconnected target cannot receive manual release");
        Connection.All.Add(target);
        Grant(detain);
        foreach (var participant in new[] { actor,target })
        {
            var session = manager.sessions[participant.Id];
            Recheck(() => manager.sessions[participant.Id] = new Session { Owner = participant },
                "reopened participant session invalidates pending admission");
            manager.sessions[participant.Id] = session;
        }
        Check(Start(), "fresh admission after callback unload");
        manager.ExerciseCustodyPreflight(actor,target);
        manager.ExerciseCustodyLifecycle(actor,target,() => Grant(release));
        Grant(detain);
        Grant("drn.custody.*");
        Check(Has(detain) && !Has(release), "invalid wildcard reload retains prior exact grant");
        Grant(null);
        Check(!Has(detain) && !Has(release), "reloading empty roles revokes custody grants");
        rules.Dispose();
        staff.Dispose();
        manager.CloseProfile(actor);
        manager.CloseProfile(target);
        Connection.All.Clear();
    }

    public static void CheckCustodyRules()
    {
        var scene = Game.ActiveScene = new Scene();
        var a = new Connection { SteamId = 401 };
        var b = new Connection { SteamId = 402 };
        Connection.All.Clear();
        Connection.All.AddRange([a,b]);
        bool Allowed(int seconds = 120) => CustodyAdmissionRules.CanDetain(scene,a,b,seconds);
        IDisposable Register(Predicate<CustodyAdmission> veto)
        {
            if (!Rp.Server.TryRegisterCustodyRule(scene,"qa.custody",0,veto,out var handle))
                throw new Exception("failed custody registration");
            return handle;
        }
        Check(!Allowed(), "missing custody registry fails closed");
        var system = new CustodyAdmissionRules(scene);
        Check(Allowed(1) && Allowed(900), "valid custody context has no extra veto");
        var events = new CustodyEvents(scene);
        using (var summary = new CityExamples.CustodySummary())
        using (var replacement = new CityExamples.CustodySummary())
        {
            Check(Rp.Server.TryObserveCustodyChanges(scene,"harbor.custody_totals",0,_ => {},out var occupied),
                "custody summary listener collision fixture");
            Check(!summary.TryAttach(scene) && Allowed(61), "custody summary failed listener releases rule");
            occupied.Dispose();
            Check(summary.TryAttach(scene) && !replacement.TryAttach(scene) && Allowed(60) && !Allowed(61),
                "custody summary clean retry and duplicate rejection at duration boundary");
            CustodyEvents.Publish(scene,new(402,CustodyOutcome.Detained,60));
            CustodyEvents.Publish(scene,new(402,CustodyOutcome.Released,0));
            CustodyEvents.Publish(scene,new(401,CustodyOutcome.Expired,0));
            Check((summary.Detained,summary.Released,summary.Expired) == (1,1,1),
                "custody summary counts each outcome once");
            summary.Dispose();
            Check(Allowed(61) && !summary.TryAttach(scene) && replacement.TryAttach(scene),
                "custody summary unload releases both registrations");
            summary.Dispose();
            CustodyEvents.Publish(scene,new(402,CustodyOutcome.Released,0));
            Check(!Allowed(61) && (summary.Detained,summary.Released,summary.Expired) == (0,0,0)
                && (replacement.Detained,replacement.Released,replacement.Expired) == (0,1,0),
                "custody summary stale disposal leaves only fresh listener and rule");
        }
        events.Dispose();
        int calls = 0;
        CustodyAdmission seen = default;
        var rule = Register(request => { calls++; seen = request; return true; });
        Check(!Rp.Server.TryRegisterCustodyRule(scene,"qa.custody",1,_ => false,out var duplicate) && duplicate == null,
            "duplicate custody rule denied");
        Check(!Allowed(0) && !Allowed(901) && !CustodyAdmissionRules.CanDetain(scene,null,b,120)
            && !CustodyAdmissionRules.CanDetain(scene,a,a,120) && calls == 0, "invalid custody input never reaches rules");
        b.SteamId = a.SteamId;
        Check(!Allowed() && calls == 0, "same custody account under two connections");
        b.SteamId = 402;
        Application.IsDedicatedServer = false;
        Check(!Allowed() && calls == 0, "custody unavailable on listen host");
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        Check(!Allowed() && calls == 0, "custody unavailable on client");
        Networking.IsHost = true;
        Check(!Allowed() && seen == new CustodyAdmission(401,402,120) && calls == 1,
            "custody veto receives verified accounts and duration");
        rule.Dispose();
        rule.Dispose();
        Check(Allowed() && calls == 1, "custody policy unload removes only its veto");
        using (Register(_ => throw new InvalidOperationException("qa_private_rule")))
            Check(!Allowed() && !Log.Lines.Any(line => line.Contains("qa_private_rule")), "custody rule exception denies without detail");
        using (Register(_ => { Allowed(); return false; }))
            Check(!Allowed(), "nested custody evaluation closes outer call");
        using (Register(_ => { a.SteamId = 404; return false; }))
            Check(!Allowed(), "custody actor changed during callback");
        a.SteamId = 401;
        var alias = new Connection { Id = b.Id, SteamId = b.SteamId };
        using (Register(_ => { Connection.All.Remove(b); Connection.All.Add(alias); return false; }))
            Check(!Allowed(), "target reconnect invalidates pending custody evaluation");
        Connection.All.Remove(alias);
        Connection.All.Add(b);
        using (Register(_ => { Game.ActiveScene = new Scene(); return false; }))
            Check(!Allowed(), "custody scene switched during callback");
        Game.ActiveScene = scene;
        using (Register(_ => { system.Dispose(); return false; }))
            Check(!Allowed() && !Rp.Server.TryRegisterCustodyRule(scene,"qa.late",0,_ => false,out _),
                "disposed custody registry denies during callback and refuses late registration");
        Connection.All.Clear();
    }

    public static void CheckCustodyPoints()
    {
        var scene = Game.ActiveScene = new Scene();
        var root = new GameObject(scene);
        var map = new MapInstance { GameObject = root, MapName = "qa.city" };
        scene.Components.Add(map);
        CustodyPointMarker Add(string id, CustodyPointPurpose purpose)
        {
            var go = new GameObject(scene) { Parent = root, WorldTransform = new(new(12),new(10),1) };
            var marker = new CustodyPointMarker { GameObject = go, PointId = id, Purpose = purpose };
            scene.Components.Add(marker);
            return marker;
        }
        bool Rejected() => !CustodyPointCatalog.TryDiscover(scene,root,out var points) && points.Count == 0;
        var exit = Add("qa.exit",CustodyPointPurpose.Release);
        var cell = Add("qa.cell",CustodyPointPurpose.Detention);
        Check(CustodyPointCatalog.TryDiscover(scene,root,out var snapshot) && snapshot.Select(p => p.PointId)
            .SequenceEqual(["qa.cell","qa.exit"]), "custody points ordered across purposes");
        var child = cell.GameObject;
        cell.GameObject = root;
        Check(Rejected(), "custody marker directly on map root fails discovery");
        cell.GameObject = child;
        (cell.Purpose,exit.Purpose) = (exit.Purpose,cell.Purpose);
        Check(CustodyPointCatalog.TryDiscover(scene,root,out var swapped)
            && swapped.Single(p => p.PointId == "qa.cell").Purpose != CustodyPointPurpose.Detention,
            "discovery alone does not prove expected marker purpose");
        (cell.Purpose,exit.Purpose) = (exit.Purpose,cell.Purpose);
        exit.PointId = cell.PointId;
        Check(Rejected() && snapshot.Last().PointId == "qa.exit", "duplicate custody IDs rejected without mutating old snapshot");
        exit.PointId = "qa.exit";
        var original = exit.GameObject;
        exit.GameObject = cell.GameObject;
        Check(Rejected(), "two custody markers on one object rejected");
        exit.GameObject = original;
        exit.Purpose = CustodyPointPurpose.Unspecified;
        Check(Rejected(), "custody purpose required");
        exit.Active = false;
        Check(CustodyPointCatalog.TryDiscover(scene,root,out var active) && active.Single().PointId == cell.PointId,
            "inactive custody marker ignored");
        cell.GameObject.WorldTransform = new(new(1),new(float.NaN),1);
        Check(Rejected(), "invalid custody facing rejected");
        cell.GameObject.WorldTransform = new(new(1),new(10),1);
        map.IsLoaded = false;
        Check(Rejected(), "unloaded custody map rejected");
        map.IsLoaded = true;
        var other = new MapInstance { GameObject = new GameObject(scene) };
        scene.Components.Add(other);
        Check(Rejected(), "ambiguous custody map rejected");
        other.UseMapFromLaunch = false;
        root.DuringScan = () => map.MapName = "qa.replaced";
        Check(Rejected(), "custody map replaced mid-scan");
        root.DuringScan = null;
        Game.ActiveScene = new Scene();
        Check(Rejected(), "stale custody scene rejected");
    }

    public static void CheckCustodyRecovery()
    {
        using var recovery = new CustodyRecovery();
        using var timers = new CustodyLedger();
        Check(recovery.TryReserve(1,out var stale) && recovery.TryCancel(stale), "recovery reservation rollback");
        Check(recovery.TryReserve(1,out var slot) && !recovery.TryCancel(stale)
            && !recovery.TryBind(stale,Guid.NewGuid()) && !recovery.TryBind(slot,Guid.Empty)
            && !recovery.TryReserve(1,out _), "only current reservation owns recovery slot");
        var token = Guid.NewGuid();
        Check(recovery.TryBind(slot,token) && !recovery.TryCancel(slot) && !recovery.TryComplete(1,token)
            && !recovery.TryQueue(1,Guid.NewGuid()), "bound slot requires exact token before completion");
        Check(recovery.TryReserve(2,out var second) && !recovery.TryBind(second,token)
            && recovery.TryQueue(1,token) && recovery.TryQueue(1,token) && !recovery.TryBind(second,token)
            && !recovery.TryReserve(1,out _) && recovery.TryCancel(second), "duplicate token denied in both states");
        Check(recovery.PendingCount == 1 && !recovery.TryComplete(1,Guid.NewGuid())
            && recovery.TryGetPending(1,out var saved) && saved == token
            && recovery.TryComplete(1,token) && !recovery.TryComplete(1,token), "pending recovery completes once");
        bool Admit(int id) => recovery.TryReserve(id,out var hold) && timers.TryDetain(id,30,10,out var row)
            && recovery.TryBind(hold,row.Token);
        Check(Enumerable.Range(1,CustodyLedger.Capacity).All(Admit) && !recovery.TryReserve(999,out _),
            "recovery capacity matches timer ledger");
        Check(timers.TryAdvance(40,out var expired) && expired.Count == CustodyLedger.Capacity
            && expired.All(row => recovery.TryQueue(row.Account,row.Token))
            && recovery.PendingCount == recovery.Count && !recovery.TryReserve(999,out _),
            "full simultaneous expiry needs no spare recovery slots");
        Check(!recovery.TryComplete(1,token) && expired.All(row => recovery.TryComplete(row.Account,row.Token))
            && recovery.Count == 0, "old release cannot clear a newer pending recovery");
        Check(recovery.TryReserve(1,out var last), "completed recovery frees capacity");
        recovery.Dispose();
        Check(recovery.Count == 0 && !recovery.TryBind(last,token) && !recovery.TryReserve(1,out _),
            "disposed recovery refuses old and new reservations");
    }

    public static void CheckCustodyTimers()
    {
        using var ledger = new CustodyLedger();
        Check(!ledger.TryDetain(0,120,1,out _) && !ledger.TryDetain(1,0,1,out _)
            && !ledger.TryDetain(1,901,1,out _) && ledger.Count == 0, "custody rejects invalid account and duration");
        Check(ledger.TryDetain(1,1,1.5,out var original) && original.Token != Guid.Empty && original.ExpiresAt == 2.5,
            "custody deadline from supplied fractional clock");
        Check(!ledger.TryDetain(1,900,1.5,out var duplicate) && duplicate == default
            && ledger.TryRead(1,2.499,out var retained) && retained == original, "duplicate cannot extend custody");
        foreach (double invalid in new[] { -1, 2, double.NaN, double.PositiveInfinity, double.MaxValue })
            Check(!ledger.TryRead(1,invalid,out var result) && result == null && ledger.Count == 1, "invalid or reversed custody clock");
        Check(ledger.TryRead(1,2.5,out var gone) && gone == null && ledger.Count == 0, "expiry inclusive at exact deadline");
        Check(ledger.TryDetain(1,900,2.5,out var next) && next.Token != original.Token
            && !ledger.TryRelease(1,original.Token,2.5) && !ledger.TryRelease(2,next.Token,2.5)
            && !ledger.TryRelease(1,Guid.Empty,2.5) && ledger.TryRelease(1,next.Token,2.5)
            && !ledger.TryRelease(1,next.Token,2.5), "release requires current account and one-use custody token");
        using var other = new CustodyLedger();
        var tokens = new HashSet<Guid>();
        var expected = new HashSet<CustodyExpiry>();
        for (int i = 1; i <= 256; i++)
            if (!ledger.TryDetain(i, i % 2 + 1, 10, out var timer) || !tokens.Add(timer.Token) || !expected.Add(new(i,timer.Token)))
                throw new Exception("custody capacity or duplicate token");
        Check(!ledger.TryDetain(257,1,10,out _) && ledger.Count == 256 && other.Count == 0,
            "full custody ledger never evicts or crosses scenes");
        Check(!ledger.TryAdvance(9,out var reversed) && reversed.Count == 0 && ledger.Count == 256,
            "reversed batch retains all rows");
        Check(ledger.TryAdvance(11,out var batch) && batch.Count == 128 && ledger.Count == 128
            && expected.Where(e => e.Account % 2 == 0).ToHashSet().SetEquals(batch),
            "simultaneous custody expiries report exact accounts and original tokens");
        Check(batch is not ICollection<CustodyExpiry> collection || collection.IsReadOnly, "expiry batch read-only");
        Check(ledger.TryAdvance(11,out var again) && again.Count == 0, "repeated expiry tick emits no duplicates");
        var first = batch[0];
        Check(ledger.TryDetain(first.Account,1,11,out var fresh) && fresh.Token != first.Token
            && !ledger.TryRelease(first.Account,first.Token,11) && ledger.TryRelease(first.Account,fresh.Token,11),
            "old expiry cannot release replacement term");
        Check(ledger.TryDetain(257,1,11,out var extra) && ledger.Count == 129 && ledger.TryAdvance(12,out var second)
            && second.Count == 129 && second.Contains(new CustodyExpiry(257,extra.Token))
            && !second.Any(e => e.Account == first.Account) && ledger.Count == 0,
            "simultaneous expiries free capacity before admission");
        Check(batch.Count == 128 && batch.All(expected.Contains), "earlier expiry batch detached");
        Check(ledger.TryDetain(1,1,13,out _) && ledger.TryRead(1,14,out var missing) && missing == null
            && ledger.TryAdvance(14,out var late) && late.Count == 0,
            "ordinary read advancing first does not queue expiries");
        const double limit = 9007199254740992d;
        Check(!ledger.TryDetain(1,2,limit-1,out _) && ledger.TryDetain(1,1,limit-1,out _)
            && ledger.TryAdvance(limit) && ledger.Count == 0, "clock precision limit cannot create unexpirable timer");
        other.TryDetain(1,30,0,out var pending);
        other.Dispose();
        other.Dispose();
        Check(!other.TryAdvance(15,out var closed) && closed.Count == 0, "disposed ledger cannot report expiries");
        Check(other.Count == 0 && !other.TryRead(1,0,out _) && !other.TryAdvance(1)
            && !other.TryRelease(1,pending.Token,1) && !other.TryDetain(1,30,1,out _), "disposed ledger stays inert");
    }
}
