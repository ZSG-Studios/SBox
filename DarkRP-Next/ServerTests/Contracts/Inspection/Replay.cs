using static DarkRPNext.PropertyPosting;
using static DarkRPNext.PropertyFundsState;

public sealed partial class GameManager
{
    private static void CheckVerifiedReplay(PropertyRecoveryBoundary boundary, PropertyIntent terms)
    {
        var a = new AccountPosition(terms.Buyer,0,100,Guid.Empty);
        var b = new AccountPosition(202,0,10,Guid.Empty);
        var order = Enumerable.Range(0,5).Select(_ => Guid.NewGuid()).ToArray();
        var h = a with { Sequence = 1, Receipt = order[0] };
        var credit = b with { Sequence = 1, Balance = 20, Receipt = order[1] };
        var bought = h with { Sequence = 2, Balance = 90, Receipt = order[2] };
        var pair = Transfer.Plan(bought,credit,15,order[3]);
        var paid = pair.Debit.After;
        var closed = paid with { Sequence = 4, Balance = 0, Receipt = order[4] };
        var id = terms.TransactionId;
        var intent = PropertyEvidence<PropertyIntent>.Found(id,terms);
        var title = PropertyEvidence<PropertyTitleReceipt>.Found(id,PropertyTitleReceipt.From(terms));
        var hold = new Phase(a,h,terms,intent,PropertyEvidence<PropertyTitleReceipt>.Missing(id),Held,order[0]);
        var settle = new Phase(paid,closed,terms,intent,title,Settled,order[4]);
        PropertyReplayStep[] history = [new(1,hold), new(2,new Credit(b,credit,10,order[1])),
            new(3,new PropertyPosting.Purchase(h,bought,10,order[2])), new(4,new Pair(pair)), new(5,settle)];
        PropertyReplayAccount[] endpoints = [new(a,closed),new(b,pair.Credit.After)];
        PropertyRecoverySnapshot<T> Snap<T>(T[] values) where T : struct =>
            PropertyRecoverySnapshot<T>.Capture(boundary.Id,values.Length,values);
        PropertyFundsReplay Verify(PropertyReplayStep[] steps, Guid[] ids, int count = 1,
            PropertyReplayAccount[] accounts = null) =>
            PropertyFundsReplay.Verify(Snap(accounts ?? endpoints),Snap(steps),Snap(ids),count);

        var final = Verify(history,order);
        Check(final.Balance(a.Account) is { Posted:0, Spendable:0, Holds:0 }
            && final.Balance(b.Account).Value.Position == pair.Credit.After, "mixed replay closes both accounts");
        var proof = final.Capture(boundary.Id);
        Check(proof.Rows.Single() == new PropertyFundsReceipt(terms,Settled)
            && boundary.Assess(proof).Status == PropertyRecoveryStatus.Clear, "one verified terminal receipt clears transferred title");
        Check(final.Capture(Guid.NewGuid()).Rows == null, "verified replay cannot cross attempts");
        var interrupted = Verify(history[..4],order[..4],accounts:[new(a,paid),endpoints[1]]);
        var blocked = boundary.Assess(interrupted.Capture(boundary.Id));
        Check(interrupted.Balance(a.Account) is { Posted:75, Reserved:75, Spendable:0 }
            && blocked.BlocksAccount(a.Account) && !blocked.BlocksAccount(456)
            && blocked.Entries.Single().Decision == PropertyPaymentDecision.PendingSettlement,
            "verified interrupted history retains hold for original buyer");
        Check(Verify(history[..4],order[..4]) == null, "truncation cannot match trusted close");
        Check(Verify(history,order[..4]) == null && Verify(history[..4],order) == null, "partial order or steps refused");
        Check(Verify(history,order,0) == null && Verify(history,order,2) == null, "independent distinct transaction count");
        Check(Verify(history,order,accounts:[endpoints[0]]) == null, "missing counterparty endpoint");
        Check(Verify(history,order,accounts:[endpoints[0],new(b,credit)]) == null, "wrong recipient closing position");
        Check(Verify(history.Reverse().ToArray(),order) == null, "reverse order refused");
        var swapped = history.ToArray();
        swapped[0] = new(1,history[1].Posting);
        swapped[1] = new(2,hold);
        Check(Verify(swapped,order) == null, "renumbered independent events conflict with trusted order");
        Check(Verify([..history,new(6,settle)],[..order,order[4]]) == null, "persisted duplicate differs from request retry");
        Check(Verify([..history[..4],new(5,settle with { Title = default })],order) == null,
            "settlement needs complete title evidence");
        Check(Verify([..history[..4],new(5,settle with { After = closed with { Balance = 1 } })],order) == null,
            "wrong post-state refused");
        Check(PropertyFundsReplay.Verify(Snap(endpoints),Snap(history),
            PropertyRecoverySnapshot<Guid>.Capture(Guid.NewGuid(),order.Length,order),1) == null,
            "independent order from wrong boundary");
        Check(PropertyFundsReplay.Verify(Snap(endpoints),
            PropertyRecoverySnapshot<PropertyReplayStep>.Capture(boundary.Id,5,history[..4]),Snap(order),1) == null,
            "incomplete captured history unavailable");
    }
}
