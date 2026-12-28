using System.IO;
using static DarkRPNext.PropertyFundsState;
using static DarkRPNext.PropertyPaymentDecision;

public sealed partial class GameManager
{
    public static void CheckFundingBoundary()
    {
        var data = FileSystem.Data;
        var rows = data.Rows;
        var writes = LocalStore.Writes.Count;
        var session = Guid.NewGuid();
        var key = new PropertyKey("drn.old-town","clocklane.loft");
        var terms = new PropertyIntent(Guid.NewGuid(),101,key.MapId,key.GroupId,1,350);
        var request = new PropertyAcquisition(terms.TransactionId,key,1,terms.Buyer);
        var opening = new AccountPosition(terms.Buyer,0,500,Guid.Empty);
        LocalPropertyJournal Titles() => new(id => id == session ? new PropertyActor(terms.Buyer) : default);
        var titles = Titles();
        var intents = new PropertyIntentStore();
        var funds = new PropertyFundsStore();
        PropertyRecoveryBoundary Begin() => new(intents,titles,funds);
        void RecoverFunds() => funds.Recover([opening],[]);
        bool Closed(PropertyRecoveryBoundary prior) => !prior.IsCurrent && prior.Assess().BlocksAll
            && !prior.TryPrepareFunding(terms,Held,Guid.NewGuid(),out _);
        bool Pending(PropertyPaymentDecision expected)
        {
            var plan = Begin().Assess();
            return !plan.BlocksAll && plan.BlocksKey(new(key.MapId,key.GroupId)) && plan.BlocksAccount(terms.Buyer)
                && !plan.BlocksAccount(102) && plan.Entries.Single() == new PropertyRecoveryEntry(terms.TransactionId,expected);
        }
        Check(rows.Count == 0 && Closed(Begin()), "funding boundary starts without verified evidence");
        titles.Recover();
        intents.Recover();
        var cold = Begin();
        RecoverFunds();
        Check(Closed(cold) && Begin().Assess().Status == PropertyRecoveryStatus.Clear, "all three recoveries required");
        Check(titles.ProvisionVacant(titles.ObserveMissing(key)), "vacant funding fixture");
        var vacant = Begin();
        Check(!vacant.TryPrepareFunding(terms,Held,Guid.NewGuid(),out _) &&
            intents.Record(terms) == PropertyIntentResult.Recorded && Closed(vacant) && Pending(PendingHold),
            "recorded intent invalidates old attempt and blocks buyer");
        var ready = Begin();
        var changed = terms with { Price = 349 };
        Check(!ready.TryPrepareFunding(changed,Held,Guid.NewGuid(),out _)
            && !ready.TryPrepareFunding(terms,PropertyFundsState.Settled,Guid.NewGuid(),out _)
            && !ready.TryPrepareFunding(terms,Held,terms.TransactionId,out _)
            && !ready.TryPrepareFunding(terms,Held,Guid.Empty,out _) && rows.Count == 2,
            "reject changed price, premature settlement and unusable postings");
        var holdId = Guid.NewGuid();
        Check(ready.TryPrepareFunding(terms,Held,holdId,out var hold) && hold.Before == opening
            && hold.After == new AccountPosition(terms.Buyer,1,500,holdId), "hold candidate preserves posted balance");
        Check(funds.Transition(hold) == PropertyFundsResult.Applied && Closed(ready) && Pending(PendingTitle)
            && funds.Balance(101) is { Posted:500, Reserved:350, Spendable:150, Holds:1 },
            "durable hold freezes exact amount");
        var held = Begin();
        Check(funds.Transition(hold) == PropertyFundsResult.Repeated && held.IsCurrent && rows.Count == 3
            && !held.TryPrepareFunding(terms,PropertyFundsState.Settled,Guid.NewGuid(),out _), "hold retry cannot debit before acquisition");
        var detached = PropertyRecoverySnapshot<PropertyFundsReceipt>.Capture(held.Id,0,[]);
        Check(held.Assess(detached).BlocksAll, "durable boundary rejects detached override");
        using (var claim = titles.ReserveAcquisition(titles.Find(key),terms.Buyer,1,session))
        {
            Check(titles.CommitAcquisition(request,claim,() => Closed(held) ? 1 : 0) == AcquisitionResult.Committed
                && Closed(held) && Pending(PendingSettlement), "busy title journal suspends assessment until commit");
        }
        var settling = Begin();
        var posting = Guid.NewGuid();
        Check(!settling.TryPrepareFunding(changed,PropertyFundsState.Settled,posting,out _), "changed settlement price rejected");
        Check(settling.TryPrepareFunding(terms,PropertyFundsState.Settled,posting,out var settle) && settle.Before == hold.After
            && settle.After == new AccountPosition(101,2,150,posting), "exact acquisition permits one debit");
        const string last = "drn_property/funds/0000000002.json";
        data.FailedReadback = last;
        try { funds.Transition(settle); throw new Exception("missing readback failure"); }
        catch (IOException)
        {
            Check(rows.ContainsKey(last) && Closed(settling) && !funds.Ready && funds.Balance(101) == null
                && funds.Transition(settle) == PropertyFundsResult.Unavailable, "lost acknowledgement hides uncertain debit");
        }
        finally { data.FailedReadback = null; }
        RecoverFunds();
        bool Paid() => Begin().Assess().Status == PropertyRecoveryStatus.Clear && titles.Find(key).Owner == terms.Buyer
            && funds.Balance(101) is { Reserved:0, Spendable:150, Holds:0 } balance && balance.Position == settle.After;
        Check(Paid() && funds.Transition(settle) == PropertyFundsResult.Repeated && rows.Count == 5,
            "lost settlement acknowledgement replays exactly once");
        var backup = rows.ToDictionary(p => p.Key,p => p.Value.ToArray());
        foreach (var recover in new Action[] { intents.Recover, titles.Recover, RecoverFunds })
        {
            var previous = Begin();
            recover();
            Check(Closed(previous) && Paid(), "same-byte recovery replaces generation " + recover.Method.Name);
        }
        foreach (var source in new[] { "intents", "titles", "funds" })
        {
            var path = backup.Keys.Where(p => p.StartsWith("drn_property/" + source + "/")).Order().First();
            var damaged = backup[path].ToArray();
            var digit = Array.FindIndex(damaged,b => b >= '0' && b <= '9');
            damaged[digit] ^= 1;
            rows[path] = new MemoryStream(damaged);
            var previous = Begin();
            Action recover = source switch { "intents" => intents.Recover, "titles" => titles.Recover, _ => RecoverFunds };
            try { recover(); throw new Exception("accepted damaged " + source); }
            catch (InvalidOperationException)
            {
                Check(Closed(previous) && Closed(Begin()) && rows[path].ToArray().SequenceEqual(damaged),
                    "changed bytes prevent recovery and publication " + source);
            }
            rows[path] = new MemoryStream(backup[path]);
            recover();
            Check(Paid(), "exact backup restores reconciled " + source);
        }
        titles = Titles();
        intents = new();
        funds = new();
        titles.Recover();
        intents.Recover();
        RecoverFunds();
        Check(Paid() && !Begin().TryPrepareFunding(terms,PropertyFundsState.Settled,Guid.NewGuid(),out _)
            && funds.Transition(settle) == PropertyFundsResult.Repeated && rows.Count == backup.Count
            && rows.All(p => p.Value.ToArray().SequenceEqual(backup[p.Key])) && LocalStore.Writes.Count == writes,
            "cold restart preserves three journals and rejects second debit");
        rows.Clear();
    }
}
