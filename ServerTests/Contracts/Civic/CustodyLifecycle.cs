public sealed partial class GameManager
{
    private void ExerciseCustodyLifecycle(Connection actor, Connection target, Action grantRelease)
    {
        var saved = RealTime.NowDouble;
        var generation = Guid.NewGuid();
        CustodyMapGeneration = scene => scene == Scene ? generation : Guid.Empty;
        var state = custodyState = new CustodyTransitions(Scene);
        var account = target.SteamId.Value;
        var now = RealTime.NowDouble = 100;
        Check(new GameManager().custodyState == null && state.TryAdvance(now,out _), "custody state belongs to manager");
        Check(state.TryCommitDetention(account,30,now,out var first), "manual custody fixture");
        Check(!TryReleaseCustody(actor,target,first.Token), "detention grant cannot release");
        grantRelease();
        Check(!TryReleaseCustody(actor,target,Guid.NewGuid()) && !TryReleaseCustody(actor,target,Guid.Empty)
            && state.TryRead(account,now,out var active) && active == first, "wrong release token preserves timer");
        SpawnPlacement.Occupied.UnionWith([new(301),new(601)]);
        bool Pending(Guid expected) => state.TryGetPendingRecovery(account,out var pending) && pending == expected;
        Check(TryReleaseCustody(actor,target,first.Token) && !TryReleaseCustody(actor,target,first.Token)
            && Pending(first.Token), "authorized release once with both exits blocked");
        var player = additionalPlayers[target] = new Actor { Scene = Scene, Owner = target, Follow = true };
        AdvanceCustody();
        Check(!TryCustodySpawn(target,out var blocked) && blocked == default && Pending(first.Token)
            && player.Resets == 0, "blocked retry keeps exact token");
        SpawnPlacement.Occupied.Clear();
        AdvanceCustody();
        Check(Pending(first.Token), "no same-frame recovery retry");
        RealTime.NowDouble = ++now;
        AdvanceCustody();
        Check(!Pending(first.Token) && player.Resets == 1 && player.WorldPosition == new Vector3(301),
            "next eligible tick confirms movement");
        additionalPlayers.Remove(target);
        Check(state.TryCommitDetention(account,30,now,out var next), "new timer after confirmed release");
        Check(!TryReleaseCustody(actor,target,first.Token), "old release token cannot end new timer");

        void Leave(Connection who)
        {
            Connection.All.Remove(who);
            CloseProfile(who);
        }
        void Join(Connection who)
        {
            Connection.All.Add(who);
            Check(OpenProfile(who), "custody reconnect profile ready");
        }
        Leave(target);
        var peer = new Connection { SteamId = target.SteamId };
        Join(peer);
        RealTime.NowDouble = next.ExpiresAt - 1;
        Check(!TryCustodySpawn(target,out _) && TryCustodySpawn(peer,out var cell) && cell.Position == new Vector3(51)
            && state.TryRead(account,RealTime.NowDouble,out var current) && current == next,
            "reconnect before deadline preserves original timer");
        var root = Scene.GetAllComponents<MapInstance>().Single().GameObject;
        var marker = Scene.GetAllComponents<CustodyPointMarker>().Single(m => m.Purpose == CustodyPointPurpose.Release);
        var original = marker.GameObject;
        int scans = 0;
        root.DuringScan = () => {
            if (++scans == 3) marker.GameObject = new GameObject(Scene) { Parent = root, WorldTransform = original.WorldTransform };
        };
        Check(!TryCustodySpawn(peer,out var replaced) && replaced == default && scans >= 3
            && marker.GameObject != original && state.TryRead(account,RealTime.NowDouble,out var intact) && intact == next,"same-pose release owner replacement refuses reconnect");
        root.DuringScan = null;
        marker.GameObject = original;
        var session = sessions[peer.Id];
        root.DuringScan = () => sessions[peer.Id] = new Session { Owner = peer };
        Check(!TryCustodySpawn(peer,out var stale) && stale == default && sessions[peer.Id] != session,
            "session replaced during spawn callback rejects pose");
        root.DuringScan = null;
        Leave(peer);
        RealTime.NowDouble = next.ExpiresAt;
        AdvanceCustody();
        Check(Pending(next.Token), "offline expiry queues recovery at exact deadline");
        Join(target);
        RealTime.NowDouble++;
        scans = 0;
        root.DuringScan = () => {
            if (++scans == 2) marker.GameObject = new GameObject(Scene) { Parent = root, WorldTransform = original.WorldTransform };
        };
        Check(!TryCustodySpawn(target,out var changedExit) && changedExit == default && scans >= 2
            && marker.GameObject != original && Pending(next.Token),"expired reconnect rejects same-pose release owner swap");
        root.DuringScan = null;
        marker.GameObject = original;
        var parent = original.Parent = new GameObject(Scene) { Parent = root };
        foreach (var node in new[] { original,parent,root })
        {
            var lifetime = node.EnabledToken;
            scans = 0;
            root.DuringScan = () => { if (++scans == 2) node.DisableAndRestore(); };
            Check(!TryCustodySpawn(target,out var interrupted) && interrupted == default && lifetime.IsCancellationRequested
                && node.EnabledToken != lifetime && Pending(next.Token),"disable and restore during selection refuses stale pose");
            root.DuringScan = null;
            Check(TryCustodySpawn(target,out var freshExit) && freshExit.Position == new Vector3(301) && Pending(next.Token),
                "fresh lifetime permits a new selection only");
        }
        original.Parent = root;
        Check(TryCustodySpawn(target,out var retried) && retried.Position == new Vector3(301) && Pending(next.Token),
            "stable release retries without consuming pending token");
        SpawnPlacement.Occupied.Add(new(301));
        Check(TryCustodySpawn(target,out var fallback) && fallback.Position == new Vector3(601) && Pending(next.Token),
            "occupied stable release uses verified public fallback");
        SpawnPlacement.Occupied.Clear();
        Check(TryCustodySpawn(target,out var exit) && exit.Position == new Vector3(301) && Pending(next.Token),
            "expired reconnect resolves exit without claiming arrival");
        player = additionalPlayers[target] = new Actor { Scene = Scene, Owner = target, Follow = true };
        AdvanceCustody();
        Check(!state.TryGetPendingRecovery(account,out _) && player.Resets == 1 && !TryCustodySpawn(target,out _),
            "reconnected actor completes original recovery once");
        additionalPlayers.Remove(target);
        var events = new CustodyEvents(Scene);
        now = RealTime.NowDouble;
        Check(state.TryCommitDetention(999,30,now,out _), "independent expiry before manual decision");
        Check(state.TryCommitDetention(account,60,now,out var later), "later live timer");
        var prior = sessions[target.Id];
        Check(Rp.Server.TryObserveCustodyChanges(Scene,"qa.lifecycle",0,_ =>
            sessions[target.Id] = new Session { Owner = target },out var observer), "observe expiry during release");
        RealTime.NowDouble = now + 30;
        using (observer)
            Check(!TryReleaseCustody(actor,target,later.Token) && sessions[target.Id] != prior
                && state.TryRead(account,RealTime.NowDouble,out var unchanged) && unchanged == later,
                "expiry observer replacing recipient invalidates manual decision");
        sessions[target.Id] = prior;
        foreach (var manual in new[] { true,false })
        {
            var independent = manual ? 998 : 997;
            Check(state.TryCommitDetention(independent,1,RealTime.NowDouble,out _),"short independent timer");
            var seen = new List<CustodyChanged>();
            Check(Rp.Server.TryObserveCustodyChanges(Scene,"qa.clock",0,fact =>
            {
                seen.Add(fact);
                if (fact.Account == independent && fact.Outcome == CustodyOutcome.Expired)
                    RealTime.NowDouble = later.ExpiresAt;
            },out var jump),"expiry clock observer");
            using (jump)
            {
                RealTime.NowDouble++;
                var refused = manual ? !TryReleaseCustody(actor,target,later.Token)
                    : !TryCustodySpawn(target,out var latePose) && latePose == default;
                Check(refused && RealTime.NowDouble == later.ExpiresAt && !Pending(later.Token)
                    && seen.SequenceEqual([new CustodyChanged(independent,CustodyOutcome.Expired,0)]),
                    "observer reaches deadline before " + (manual ? "manual release" : "detention spawn"));
                AdvanceCustody();
                AdvanceCustody();
                Check(Pending(later.Token) && seen.SequenceEqual([new CustodyChanged(independent,CustodyOutcome.Expired,0),
                    new CustodyChanged(account,CustodyOutcome.Expired,0)]),"regular advancement expires exactly once");
            }
            if (manual)
            {
                Check(state.TryCompleteRecovery(account,later.Token),"manual case retires pending recovery");
                Check(state.TryCommitDetention(account,20,RealTime.NowDouble,out later),"fresh timer for spawn case");
            }
        }
        events.Dispose();
        CloseCustody();
        Check(CustodyMapGeneration == null && custodyState == null && !TryCustodySpawn(target,out _) && !state.TryAdvance(200,out _),
            "closed manager retires custody state");
        RealTime.NowDouble = saved;
    }
}
