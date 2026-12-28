using static DarkRPNext.PropertyRecoveryStatus;
using static DarkRPNext.PropertyPaymentDecision;

public sealed partial class GameManager
{
    public static void CheckRecovery()
    {
        var boundary = Guid.NewGuid();
        PropertyRecoverySnapshot<T> Snap<T>(params T[] rows) where T : struct =>
            PropertyRecoverySnapshot<T>.Capture(boundary, rows.Length, rows);
        var a = new PropertyIntent(Guid.NewGuid(), 101, "drn.old-town", "clocklane.loft", 1, 50);
        var b = a with { TransactionId = Guid.NewGuid(), Buyer = 99, GroupId = "clocklane.studio" };
        var c = a with { TransactionId = Guid.NewGuid(), Buyer = 102, MapId = "4100000001" };
        var ta = PropertyTitleReceipt.From(a);
        var tb = PropertyTitleReceipt.From(b);
        var fa = new PropertyFundsReceipt(a, PropertyFundsState.Held);
        var fb = new PropertyFundsReceipt(b, PropertyFundsState.Held);
        var fc = new PropertyFundsReceipt(c, PropertyFundsState.Settled);
        var i = Snap<PropertyIntent>();
        var t = Snap<PropertyTitleReceipt>();
        var f = Snap<PropertyFundsReceipt>();
        var ka = new PropertyRecoveryKey(a.MapId, a.GroupId);
        var kb = new PropertyRecoveryKey(b.MapId, b.GroupId);
        var kc = new PropertyRecoveryKey(c.MapId, c.GroupId);
        void Closed(PropertyRecoveryPlan plan, PropertyRecoveryStatus expected, string label) =>
            Check(plan.Status == expected && plan.BlocksAll && plan.BlocksAccount(999) && plan.BlocksKey(kc)
                && plan.Entries.Count == 0 && plan.Boundary == Guid.Empty, label);
        var clear = PropertyRecoveryPlan.Build(i,t,f);
        Check(clear.Status == Clear && clear.Boundary == boundary && !clear.BlocksAll && clear.Entries.Count == 0,
            "verified empty boundary is clear");
        Closed(PropertyRecoveryPlan.Build(default,t,f), PropertyRecoveryStatus.Unavailable, "intents unavailable");
        Closed(PropertyRecoveryPlan.Build(i,default,f), PropertyRecoveryStatus.Unavailable, "titles unavailable");
        Closed(PropertyRecoveryPlan.Build(i,t,default), PropertyRecoveryStatus.Unavailable, "funds unavailable");
        Closed(PropertyRecoveryPlan.Build(i,PropertyRecoverySnapshot<PropertyTitleReceipt>.Capture(Guid.NewGuid(),0,[]),f),
            PropertyRecoveryStatus.Unavailable, "mixed boundaries");
        foreach (var count in new[] {-1,0,2})
            Closed(PropertyRecoveryPlan.Build(PropertyRecoverySnapshot<PropertyIntent>.Capture(boundary,count,[a]),t,f),
                PropertyRecoveryStatus.Unavailable, "incomplete capture count " + count);
        Closed(PropertyRecoveryPlan.Build(Snap(a,a),t,f), Rejected, "duplicate agreement");
        Closed(PropertyRecoveryPlan.Build(i,Snap(ta,ta),f), Rejected, "duplicate acquisition");
        Closed(PropertyRecoveryPlan.Build(i,t,Snap(fa,fa)), Rejected, "duplicate payment");
        Closed(PropertyRecoveryPlan.Build(i,Snap(ta,ta with { TransactionId = b.TransactionId, VacantRevision = 2 }),f),
            Rejected, "overlapping title revisions");
        Closed(PropertyRecoveryPlan.Build(Snap(a,b),Snap(ta),Snap(fa with { Terms = a with { Price = 51 } })),
            Rejected, "one conflict rejects whole plan");
        var orphans = PropertyRecoveryPlan.Build(i,Snap(tb),Snap(fa));
        Check(orphans.Status == Blocked && orphans.Entries.Count == 2 && orphans.Entries.All(e => e.Decision == Orphaned)
            && orphans.BlockedAccounts.SequenceEqual(new long[] {99,101}) && orphans.BlockedKeys.SequenceEqual(new[] {ka,kb})
            && !orphans.BlocksAccount(c.Buyer) && !orphans.BlocksKey(kc), "title and funds only orphans scoped and sorted");
        var pending = PropertyRecoveryPlan.Build(Snap(b,c,a),Snap(ta),Snap(fb,fa));
        Check(pending.Status == Blocked && pending.BlocksKey(ka) && pending.BlocksAccount(b.Buyer)
            && pending.Entries.SequenceEqual(new PropertyRecoveryEntry[] {
                new(a.TransactionId, PendingSettlement), new(b.TransactionId, PendingTitle),
                new(c.TransactionId, PendingHold) }.OrderBy(e => e.TransactionId)), "pending decisions sorted by transaction");
        var done = PropertyRecoveryPlan.Build(Snap(b,c),Snap(PropertyTitleReceipt.From(c)),
            Snap(fc,fb with { State = PropertyFundsState.Cancelled }));
        Check(done.Status == Clear && done.Entries.Count == 2 && !done.BlocksKey(kc) && !done.BlocksAccount(b.Buyer),
            "settled and cancelled rows release blocks");
    }
}
