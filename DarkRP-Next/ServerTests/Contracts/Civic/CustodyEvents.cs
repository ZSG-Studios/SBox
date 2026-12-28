public sealed partial class GameManager
{
    public static void CheckCustodyTransitions()
    {
        var scene = Game.ActiveScene = new Scene();
        var events = new CustodyEvents(scene);
        using var state = new CustodyTransitions(scene);
        var seen = new List<CustodyChanged>();
        var attempts = 0;
        var nested = false;
        Guid expectedToken = default;
        double now = 10;
        Check(Rp.Server.TryObserveCustodyChanges(scene,"qa.reentry",0,fact =>
        {
            attempts++;
            nested |= state.TryAdvance(now,out _) || state.TryRead(fact.Account,now,out _)
                || state.TryCommitDetention(503,30,now,out _)
                || state.TryGetPendingRecovery(fact.Account,out _)
                || state.TryCompleteRecovery(fact.Account,expectedToken)
                || state.TryCommitRelease(fact.Account,expectedToken,now);
            throw new Exception("observer failure");
        },out var probe), "transition reentry probe");
        Check(Rp.Server.TryObserveCustodyChanges(scene,"qa.audit",1,seen.Add,out var audit), "transition audit");
        Check(!state.TryCommitDetention(501,30,now,out _) && !state.TryRead(501,now,out _),
            "advance required before first commit");
        Check(state.TryAdvance(now,out var first) && first.Count == 0, "transition initial advance");
        Check(state.TryCommitDetention(501,30,now,out var timer), "commit survives listener fault");
        Check(!state.TryCommitDetention(501,30,now,out _) && !state.TryCommitRelease(501,Guid.NewGuid(),now)
            && !state.TryRead(501,40,out _) && !state.TryCommitRelease(501,timer.Token,40)
            && !state.TryCommitDetention(502,30,9,out _) && seen.Count == 1, "wrong timestamp or token cannot mutate or sweep");
        Check(state.TryAdvance(now = 39.99,out var early) && early.Count == 0
            && state.TryRead(501,now,out var current) && current == timer, "detained until exact boundary");
        expectedToken = timer.Token;
        Check(state.TryAdvance(now = 40,out var due) && due.SequenceEqual([new CustodyExpiry(501,timer.Token)])
            && !state.TryCommitRelease(501,timer.Token,now), "exact expiry before manual release");
        Check(state.TryAdvance(now,out var retry) && retry.Count == 0 && !state.TryAdvance(39,out _),
            "advance retry and reversal cannot duplicate expiry");
        Check(state.TryGetPendingRecovery(501,out var pending) && pending == timer.Token
            && !state.TryCompleteRecovery(501,Guid.NewGuid()) && !state.TryCommitDetention(501,45,now,out _)
            && state.TryCompleteRecovery(501,pending) && !state.TryCompleteRecovery(501,pending),
            "expiry recovery blocks repeat detention until exact completion");
        Check(state.TryCommitDetention(501,45,now,out var next), "recovered account eligible again");
        expectedToken = next.Token;
        Check(!state.TryCommitRelease(501,timer.Token,now)
            && state.TryCommitRelease(501,next.Token,now) && !state.TryCommitRelease(501,next.Token,now),
            "only current token releases once");
        Check(state.TryGetPendingRecovery(501,out var manual) && manual == next.Token
            && !state.TryCompleteRecovery(501,timer.Token) && !state.TryCompleteRecovery(502,next.Token)
            && !state.TryCommitDetention(501,30,now,out _) && state.TryCompleteRecovery(501,next.Token)
            && !state.TryGetPendingRecovery(501,out _), "manual recovery rejects stale account and token");
        Check(state.TryAdvance(now = 85,out var later) && later.Count == 0 && !nested && attempts == 4
            && seen.SequenceEqual([new(501,CustodyOutcome.Detained,30),new(501,CustodyOutcome.Expired,0),
                new(501,CustodyOutcome.Detained,45),new(501,CustodyOutcome.Released,0)]),
            "ordered committed facts survive faults without reentry or manual release expiry");
        probe.Dispose();
        audit.Dispose();
        using var full = new CustodyTransitions(scene);
        var ids = Enumerable.Range(1,CustodyLedger.Capacity);
        Check(full.TryAdvance(1,out _) && !full.TryCommitDetention(1,0,1,out _)
            && ids.All(id => full.TryCommitDetention(id,30,1,out _)), "invalid commit releases recovery reservation");
        var callbacks = 0;
        Check(Rp.Server.TryObserveCustodyChanges(scene,"qa.full",1,fact =>
        {
            callbacks++;
            nested |= full.TryGetPendingRecovery(fact.Account,out _) || full.TryCommitDetention(999,30,31,out _);
        },out var observer), "full batch observer");
        Check(full.TryAdvance(31,out var batch) && batch.Count == CustodyLedger.Capacity
            && callbacks == batch.Count && !nested && batch.All(row =>
                full.TryGetPendingRecovery(row.Account,out var token) && token == row.Token),
            "all expiries have exact pending tokens after isolated publication");
        observer.Dispose();
        var released = batch.First();
        Check(!full.TryCommitDetention(999,30,31,out _) && full.TryCompleteRecovery(released.Account,released.Token)
            && full.TryCommitDetention(999,30,31,out _) && !full.TryCommitDetention(998,30,31,out _),
            "pending recovery holds capacity until one completion frees one slot");
        full.Dispose();
        Check(!full.TryGetPendingRecovery(batch.Last().Account,out _)
            && !full.TryCompleteRecovery(batch.Last().Account,batch.Last().Token), "disposed pending recovery unavailable");
        using var interrupted = new CustodyTransitions(scene);
        Check(interrupted.TryAdvance(1,out _) && interrupted.TryCommitDetention(1,30,1,out _)
            && interrupted.TryCommitDetention(2,30,1,out _), "two expiries before scene change");
        Check(Rp.Server.TryObserveCustodyChanges(scene,"qa.scene",0,_ => Game.ActiveScene = new Scene(),
            out var switcher), "scene change observer");
        var advanced = interrupted.TryAdvance(31,out var both);
        var changed = Game.ActiveScene != scene;
        Game.ActiveScene = scene;
        switcher.Dispose();
        Check(changed && advanced && both.Count == 2 && both.All(row =>
            interrupted.TryGetPendingRecovery(row.Account,out var token) && token == row.Token),
            "entire batch queued before first observer invalidates scene");
        state.Dispose();
        Check(!state.TryAdvance(now,out _) && !state.TryRead(501,now,out _)
            && !state.TryCommitDetention(501,30,now,out _) && seen.Count == 4, "disposed transitions silent");
        events.Dispose();
    }

    public static void CheckCustodyEvents()
    {
        var scene = Game.ActiveScene = new Scene();
        var term = new CustodyChanged(501,CustodyOutcome.Detained,120);
        var ended = new CustodyChanged(501,CustodyOutcome.Released,0);
        var expired = new CustodyChanged(501,CustodyOutcome.Expired,0);
        var seen = new List<CustodyChanged>();
        bool Subscribe(string id, int order, Action<CustodyChanged> action, out IDisposable handle) =>
            Rp.Server.TryObserveCustodyChanges(scene,id,order,action,out handle);
        void Send(CustodyChanged fact) => CustodyEvents.Publish(scene,fact);
        Check(!Subscribe("qa.absent",0,seen.Add,out _), "custody listener requires active event system");
        var events = new CustodyEvents(scene);
        Check(Subscribe("qa.audit",10,seen.Add,out var audit)
            && !Subscribe("qa.audit",0,seen.Add,out _), "custody listener ID unique");
        Check(Subscribe("qa.fault",0,_ => throw new Exception("private-observer-detail"),out var fault),
            "custody fault listener");
        int logs = Log.Lines.Count;
        foreach (var invalid in new[] {default, term with { Account = 0 }, term with { DurationSeconds = 0 },
            term with { DurationSeconds = 901 }, ended with { DurationSeconds = 1 }, expired with { DurationSeconds = 1 },
            term with { Outcome = (CustodyOutcome)99 }}) Send(invalid);
        Check(seen.Count == 0 && Log.Lines.Count == logs, "invalid custody outcomes ignored");
        Send(term);
        Check(seen.SequenceEqual([term]) && Log.Lines.Count == logs + 1 && Log.Lines.Last().Contains("qa.fault")
            && !Log.Lines.Last().Contains("private-observer-detail"), "observer fault isolated and redacted");
        fault.Dispose();
        Check(Subscribe("qa.nested",0,_ => Send(term),out var nested), "custody reentry probe");
        Send(ended);
        nested.Dispose();
        Send(expired);
        Check(seen.SequenceEqual([term,ended,expired]), "no recursive custody delivery and all valid outcomes observed");
        Check(Subscribe("qa.remove",0,_ => audit.Dispose(),out var remove), "custody mid-delivery removal");
        Send(term);
        remove.Dispose();
        audit.Dispose();
        Check(seen.Count == 3, "disposed pending observer skipped");
        Check(Subscribe("qa.audit",10,seen.Add,out var fresh), "custody ID reusable after unload");
        audit.Dispose();
        var other = Game.ActiveScene = new Scene();
        var isolated = new CustodyEvents(other);
        Send(term);
        CustodyEvents.Publish(other,term);
        Check(seen.Count == 3, "stale and independent custody scenes isolated");
        isolated.Dispose();
        Game.ActiveScene = scene;
        Send(term);
        Check(seen.Count == 4, "old listener handle cannot cancel replacement");
        Check(Subscribe("qa.dispose",0,_ => events.Dispose(),out var shutdown), "custody scene teardown probe");
        Send(ended);
        Check(seen.Count == 4 && !Subscribe("qa.late",0,seen.Add,out _), "scene teardown skips pending custody callbacks");
        shutdown.Dispose();
        fresh.Dispose();
    }
}
