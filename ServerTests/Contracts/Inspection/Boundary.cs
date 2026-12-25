using static DarkRPNext.PropertyRecoveryStatus;

public sealed partial class GameManager
{
    // Run before the map fixtures so the two journals start with a verified empty history.
    public static void CheckBoundary()
    {
        var rows = FileSystem.Data.Rows;
        if (rows.Count != 0) throw new Exception("expected empty recovery fixture");
        var session = Guid.NewGuid();
        var key = new PropertyKey("drn.old-town","clocklane.loft");
        var terms = new PropertyIntent(Guid.NewGuid(),101,key.MapId,key.GroupId,1,75);
        var request = new PropertyAcquisition(terms.TransactionId,key,1,terms.Buyer);
        var titles = new LocalPropertyJournal(id => id == session ? new PropertyActor(terms.Buyer) : default);
        var intents = new PropertyIntentStore();
        PropertyRecoveryBoundary Begin() => new(intents,titles);
        PropertyRecoverySnapshot<PropertyFundsReceipt> Funds(PropertyRecoveryBoundary attempt,
            params PropertyFundsReceipt[] receipts) =>
            PropertyRecoverySnapshot<PropertyFundsReceipt>.Capture(attempt.Id,receipts.Length,receipts);
        bool Closed(PropertyRecoveryPlan plan) =>
            plan.Status == Unavailable && plan.BlocksAll && plan.Entries.Count == 0;
        var cold = Begin();
        intents.Recover();
        titles.Recover();
        Check(!cold.IsCurrent && Closed(cold.Assess(Funds(cold))), "cold attempt stays unavailable after both replays");
        var empty = Begin();
        Check(empty.IsCurrent && Closed(empty.Assess(default)), "missing funds never means empty history");
        Check(empty.Assess(Funds(empty)).Status == Clear, "three verified empty histories");
        Check(Closed(empty.Assess(Funds(Begin()))), "different attempt cannot share funds even on same generation");

        var zero = titles.CurrentGeneration;
        Check(titles.ProvisionVacant(titles.ObserveMissing(key)) && !empty.IsCurrent
            && titles.CaptureAcquisitions(zero) == null && titles.CurrentGeneration.LogicalCount == 0,
            "vacancy invalidates title generation without adding receipt");
        var vacant = Begin();
        Check(intents.Record(terms) == PropertyIntentResult.Recorded && !vacant.IsCurrent
            && Closed(vacant.Assess(Funds(vacant))), "intent append invalidates boundary");
        var pending = Begin();
        var held = new PropertyFundsReceipt(terms,PropertyFundsState.Held);
        Check(pending.Assess(Funds(pending,held)).Entries.Single().Decision == PropertyPaymentDecision.PendingTitle,
            "verified hold awaiting title");
        var generation = titles.CurrentGeneration;
        var before = titles.CaptureAcquisitions(generation);
        using var reservation = titles.ReserveAcquisition(titles.Find(key),terms.Buyer,2,session);
        bool busy = false;
        Check(titles.CommitAcquisition(request,reservation,() =>
        {
            busy = !pending.IsCurrent && titles.CaptureAcquisitions(generation) == null
                && Closed(pending.Assess(Funds(pending,held)));
            return 2;
        }) == AcquisitionResult.Committed && busy, "title writer blocks assessment during callback");
        Check(before.Count == 0 && !pending.IsCurrent && Closed(pending.Assess(Funds(pending,held))),
            "detached export stable and superseded hold cannot assess");
        var acquired = Begin();
        var token = titles.CurrentGeneration;
        var history = titles.CaptureAcquisitions(token);
        Check(token.LogicalCount == 1 && history.Single() == request
            && history is ICollection<PropertyAcquisition> { IsReadOnly:true }
            && titles.CaptureAcquisitions(new PropertyJournal.Generation(1)) == null,
            "exact title token and read-only historical acquisition");
        Check(titles.Transfer(titles.Find(key),session,456) && titles.CurrentGeneration.LogicalCount == 1
            && !acquired.IsCurrent && titles.CaptureAcquisitions(token) == null && history.Single() == request,
            "transfer changes token without rewriting acquisition");
        var transferred = Begin();
        titles.Recover();
        Check(!transferred.IsCurrent && Closed(transferred.Assess(Funds(transferred,held))),
            "unchanged title replay invalidates attempt");
        var replay = Begin();
        intents.Recover();
        Check(!replay.IsCurrent && Closed(replay.Assess(Funds(replay,held))), "unchanged intent replay invalidates attempt");
        var current = Begin();
        var bytes = rows.ToDictionary(p => p.Key,p => p.Value.ToArray());
        CheckVerifiedReplay(current,terms);
        var plan = current.Assess(Funds(current,held));
        Check(plan.Status == Blocked && plan.Boundary == current.Id && plan.BlocksAccount(terms.Buyer)
            && !plan.BlocksAccount(456) && plan.BlocksKey(new(key.MapId,key.GroupId))
            && plan.Entries.Single() == new PropertyRecoveryEntry(terms.TransactionId,PropertyPaymentDecision.PendingSettlement),
            "transferred title blocks historical buyer only");
        Check(Closed(current.Assess(default)) && Closed(current.Assess(Funds(acquired,held))),
            "missing or wrong funds cannot reuse prior plan");
        Check(current.Assess(Funds(current,held with { State = PropertyFundsState.Settled })).Status == Clear,
            "settled evidence reconciles transferred receipt");
        Check(current.IsCurrent && titles.Find(key).Owner == 456 && rows.Count == bytes.Count
            && rows.All(p => p.Value.ToArray().SequenceEqual(bytes[p.Key])), "assessment preserves journals and current owner");
        rows.Clear();
    }
}

// Room rentals (ServerTests/Tenancy covers the rules): no door here is let.
public sealed partial class GameManager
{
	internal void RoomDoorRights( Connection caller, string building, string door, ref bool canUse, ref bool canLock ) { }
}
