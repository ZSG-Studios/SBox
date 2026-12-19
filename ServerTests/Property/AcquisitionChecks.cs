using DarkRPNext;
using static DarkRPNext.AcquisitionResult;

static class AcquisitionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var seller = Guid.NewGuid();
        var buyer = Guid.NewGuid();
        var sessions = new Dictionary<Guid,PropertyActor> { [seller] = new(10, false), [buyer] = new(20, false) };
        PropertyActor Resolve(Guid session) => sessions.GetValueOrDefault(session);
        var rows = new Dictionary<string,byte[]>();
        var journal = new TitleRows(Resolve, rows);
        journal.Recover();
        var orphan = new PropertyKey("4100000001", "removed.home");
        var shared = new PropertyKey("drn.old-town", "clocklane.shared");
        var world = new PropertyKey("drn.old-town", "clocklane.world");
        check(journal.Initialize(orphan, 20) && journal.Initialize(shared, 10) && journal.Initialize(world, null)
            && journal.SetCoOwner(journal.Find(shared)!, seller, 20, PropertyAction.Use, true), "orphan and co-owner grant");
        PropertySnapshot Vacate(string group)
        {
            var key = new PropertyKey("drn.old-town", group);
            check(journal.Initialize(key, 10) && journal.Sell(journal.Find(key)!, seller), "vacate " + group);
            return journal.Find(key)!;
        }
        var a = Vacate("clocklane.loft");
        var b = Vacate("clocklane.studio");
        var original = rows.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        bool Unchanged() => rows.Count == original.Count && original.All(p => rows[p.Key].SequenceEqual(p.Value));
        check(!journal.CanAcquire(journal.Find(world)!, 20, 2) && !journal.CanAcquire(journal.Find(shared)!, 20, 2),
            "world and owned titles unavailable");
        check(!journal.CanAcquire(a, 20, 1) && journal.CanAcquire(a, 20, 2), "orphan counts and co-owner grant does not");
        check(!journal.CanAcquire(a, 0, 2) && !journal.CanAcquire(a, 30, 0)
            && journal.ReserveAcquisition(a, 20, 2, seller) == null, "invalid buyer, zero cap and mismatched session");
        check(!journal.CanAcquire(new PropertySnapshot(a.Key, a.Revision, null, false, []), 20, 2), "copied snapshot denied");
        var hold = journal.ReserveAcquisition(a, 20, 2, buyer)!;
        check(hold.IsCurrent(a, 20, 2) && !hold.IsCurrent(b, 20, 2) && !hold.IsCurrent(a, 30, 2), "exact reservation");
        check(journal.ReserveAcquisition(a, 30, 2) == null && journal.ReserveAcquisition(b, 20, 2) == null,
            "key and last buyer slot reserved independently");
        check(!hold.IsCurrent(a, 20, 1) && !hold.IsCurrent(a, 20, 0), "revalidate reduced cap");
        using (var parallel = journal.ReserveAcquisition(b, 20, 3, buyer)!)
        {
            check(!hold.IsCurrent(a, 20, 2) && !parallel.IsCurrent(b, 20, 2), "two pending holds exceed reduced cap");
        }
        check(hold.IsCurrent(a, 20, 2), "cancellation returns capacity");
        hold.Dispose();
        var next = journal.ReserveAcquisition(a, 30, 1)!;
        hold.Dispose();
        check(next.IsCurrent(a, 30, 1) && !hold.IsCurrent(a, 20, 2), "old disposal cannot release replacement");
        journal.Recover();
        check(!next.IsCurrent(a, 30, 1) && !journal.CanAcquire(a, 20, 2) && Unchanged(), "successful replay invalidates holds without writes");
        a = journal.Find(a.Key)!;
        var interrupted = journal.ReserveAcquisition(a, 20, 2, buyer)!;
        var tail = rows.Keys.Order().Last();
        rows.Remove(tail);
        try { journal.Recover(); throw new Exception("accepted truncated journal"); }
        catch (InvalidOperationException)
        {
            check(!journal.Ready && !interrupted.IsCurrent(a, 20, 2) && !journal.CanAcquire(a, 20, 2), "failed replay closes claims");
        }
        rows[tail] = original[tail].ToArray();
        journal.Recover();
        a = journal.Find(a.Key)!;
        b = journal.Find(b.Key)!;
        var request = new PropertyAcquisition(Guid.NewGuid(), a.Key, a.Revision, 20);
        PropertyJournal.AcquisitionReservation Reserve() => journal.ReserveAcquisition(a, 20, 2, buyer)!;
        check(journal.CommitAcquisition(request, Reserve(), () => 1) == Rejected && Unchanged(), "lower cap at commit");
        var canceled = Reserve();
        check(journal.CommitAcquisition(request, canceled, () => { canceled.Dispose(); return 2; }) == Rejected
            && Unchanged(), "withdrawal during authorization");
        check(journal.CommitAcquisition(request, Reserve(), () => { sessions.Remove(buyer); return 2; }) == Rejected
            && Unchanged(), "disconnect during authorization");
        buyer = Guid.NewGuid();
        sessions[buyer] = new(20, false);
        var live = Reserve();
        journal.LoseReply = true;
        try { journal.CommitAcquisition(request, live, () => 2); throw new Exception("missing simulated lost acknowledgement"); }
        catch (IOException)
        {
            check(journal.AcquisitionStatus(request) == Unavailable && rows.Count == original.Count + 1, "uncertain acquisition requires replay");
        }
        var reopened = new TitleRows(Resolve, rows);
        reopened.Recover();
        check(reopened.Find(a.Key) is { Owner:20, Revision:3 } && !reopened.CanAcquire(reopened.Find(b.Key)!, 20, 2)
            && reopened.AcquisitionStatus(request) == AlreadyCommitted, "recovered receipt consumes one slot");
        check(reopened.AcquisitionStatus(request with { Buyer = 30 }) == Conflict
            && reopened.AcquisitionStatus(request with { Key = b.Key }) == Conflict
            && reopened.AcquisitionStatus(request with { VacantRevision = 1 }) == Conflict, "receipt bound to buyer, property and revision");
        check(reopened.Transfer(reopened.Find(a.Key)!, buyer, 30), "transfer acquired title");
        sessions.Remove(buyer);
        reopened.Recover();
        check(reopened.CommitAcquisition(request, live, () => 0) == AlreadyCommitted && reopened.Find(a.Key)!.Owner == 30
            && rows.Count == original.Count + 2, "retry after transfer and disconnect cannot grant twice");
        var competitor = Guid.NewGuid();
        sessions[competitor] = new(30, false);
        var studio = reopened.Find(b.Key)!;
        using var last = reopened.ReserveAcquisition(studio, 30, 2, competitor)!;
        var purchase = new PropertyAcquisition(Guid.NewGuid(), b.Key, studio.Revision, 30);
        var result = reopened.CommitAcquisition(purchase, last, () =>
        {
            check(reopened.ReserveAcquisition(studio, 40, 2) == null, "nested buyer cannot enter during authorization");
            return 2;
        });
        check(result == Committed && reopened.Find(b.Key)!.Owner == 30 && rows.Count == original.Count + 3,
            "valid commit consumes reservation and appends exactly once");
        check(reopened.CommitAcquisition(purchase, last, () => 2) == AlreadyCommitted
            && rows.Count == original.Count + 3, "immediate duplicate commit returns receipt without a row");

        // The former co-owner must be distinct from both the seller and the next buyer.
        var guest = Guid.NewGuid();
        sessions[guest] = new(20,false);
        check(reopened.SetCoOwner(reopened.Find(shared)!,seller,20,PropertyAction.Lock,true),"grant lock alongside use");
        var granted = reopened.Find(shared)!;
        var actions = new[] { PropertyAction.Use, PropertyAction.Lock };
        check(actions.All(action => reopened.Check(granted,guest,action) == PropertyDecision.CoOwner)
            && reopened.Sell(granted,seller),"both rights active immediately before sale");
        var vacant = reopened.Find(shared)!;
        check(vacant is { Owner:null, Grants.Count:0 }
            && actions.All(action => reopened.Check(vacant,guest,action) == PropertyDecision.Denied),
            "vacancy immediately clears use and lock");
        using var claim = reopened.ReserveAcquisition(vacant,30,3,competitor)!;
        var nextSale = new PropertyAcquisition(Guid.NewGuid(),shared,vacant.Revision,30);
        check(reopened.CommitAcquisition(nextSale,claim,() => 3) == Committed,"distinct owner acquires former shared title");
        bool Cleared(TitleRows ledger)
        {
            var current = ledger.Find(shared)!;
            return current is { Owner:30, Grants.Count:0 } && actions.All(action =>
                ledger.Check(current,competitor,action) == PropertyDecision.Owner
                && ledger.Check(current,guest,action) == PropertyDecision.Denied
                && ledger.Check(current,seller,action) == PropertyDecision.Denied
                && ledger.Check(granted,guest,action) == PropertyDecision.Denied);
        }
        check(Cleared(reopened),"new owner inherits neither grant");
        var count = rows.Count;
        var cold = new TitleRows(Resolve,rows);
        cold.Recover();
        check(Cleared(cold) && cold.AcquisitionStatus(nextSale) == AlreadyCommitted && rows.Count == count,
            "cold title replay retains purchase and never resurrects sold grants");
    }
}
