using static DarkRPNext.PropertyFundsState;
using static DarkRPNext.PropertyFundsResult;

public sealed partial class GameManager
{
    public static void CheckFunds()
    {
        var a = new AccountPosition(101,0,500,Guid.Empty);
        var b = new AccountPosition(102,0,50,Guid.Empty);
        var terms = new PropertyIntent(Guid.NewGuid(), a.Account, "drn.old-town", "clocklane.loft", 1, 350);
        var hold = Guid.NewGuid();
        var terminal = Guid.NewGuid();
        var opening = PropertyIntentFunds.Start([a,b], []);
        PropertyBalance Buyer(PropertyIntentFunds state) => state.Balance(a.Account).Value;
        PropertyIntentFunds Step(PropertyIntentFunds state, PropertyFundsState phase, Guid posting,
            PropertyFundsResult expected, string label, bool acquired = false, bool final = false,
            AccountPosition position = null, PropertyIntent? request = null)
        {
            var row = request ?? terms;
            var intent = PropertyEvidence<PropertyIntent>.Found(row.TransactionId,row);
            var title = acquired ? PropertyEvidence<PropertyTitleReceipt>.Found(row.TransactionId,PropertyTitleReceipt.From(row))
                : PropertyEvidence<PropertyTitleReceipt>.Missing(row.TransactionId);
            var result = state.Transition(position ?? Buyer(state).Position,row,intent,title,phase,posting,out var next,final);
            Check(result == expected && ReferenceEquals(state,next) == (expected != Applied), label);
            return next;
        }

        Check(PropertyIntentFunds.Start([a,a],[]) == null && PropertyIntentFunds.Start([a],[hold,hold]) == null
            && PropertyIntentFunds.Start([a with { Sequence = 1, Receipt = hold }],[]) == null, "invalid opening evidence");
        Check(opening.Transition(a,terms,default,default,Held,hold,out var untouched) == Unavailable
            && ReferenceEquals(opening,untouched), "unavailable evidence cannot reserve funds");
        Step(opening,Held,terms.TransactionId,Conflict,"transaction cannot be a posting");
        Step(opening,Held,hold,Rejected,"hold exceeds spendable", request: terms with { Price = 501 });
        var held = Step(opening,Held,hold,Applied,"exact hold");
        var h = Buyer(held).Position;
        Check(Buyer(opening) == new PropertyBalance(a,0,0) && Buyer(held) is { Posted:500, Reserved:350, Spendable:150, Holds:1 }
            && h.Sequence == 1 && h.Receipt == hold, "hold preserves posted and original state");
        Step(held,Held,hold,Repeated,"exact hold retry", position:a);
        Step(held,Held,terminal,Conflict,"hold retry with another posting");
        Step(held,Held,terminal,Conflict,"changed terms", request:terms with { Price = 349 });
        Check(held.Purchase(h,151,Guid.NewGuid()) == null && held.TransferTo(h,b,151,Guid.NewGuid()) == null,
            "purchase and transfer cannot consume reserved amount");
        Check(held.Purchase(a,1,Guid.NewGuid()) == null && held.Credit(h,1,hold) == null
            && held.TransferTo(h,b,1,terms.TransactionId) == null, "stale position and reused identifiers");
        var bought = held.Purchase(h,150,Guid.NewGuid());
        Check(Buyer(bought) is { Posted:350, Reserved:350, Spendable:0 }, "purchase can use exact remainder");
        var payment = Guid.NewGuid();
        var paid = held.TransferTo(h,b,150,payment);
        Check(Buyer(paid) is { Posted:350, Reserved:350, Spendable:0 }
            && paid.Balance(b.Account).Value.Position == new AccountPosition(b.Account,1,200,payment)
            && Buyer(paid).Position.Receipt == payment, "paired transfer keeps hold and matching receipts");
        Step(paid,Settled,terminal,Rejected,"settlement needs title");
        Step(paid,Settled,terminal,Rejected,"stale settlement after spending",true,position:h);
        Step(paid,Cancelled,terminal,Rejected,"release needs final exclusion");
        Step(paid,Cancelled,terminal,Rejected,"held purchase with title cannot cancel",true,true);
        var settled = Step(paid,Settled,terminal,Applied,"settle against exact title",true);
        Check(Buyer(settled) is { Posted:0, Reserved:0, Spendable:0, Holds:0 }
            && settled.Lookup(terms.TransactionId).Value == new PropertyFundsReceipt(terms,Settled)
            && settled.Balance(b.Account) == paid.Balance(b.Account), "settle once without changing counterparty");
        Step(settled,Settled,terminal,Repeated,"settlement retry",true,position:h);
        Step(settled,Held,hold,Repeated,"historical hold replay cannot reopen",true);
        Step(settled,Settled,Guid.NewGuid(),Conflict,"different settlement receipt",true);
        var cancelled = Step(paid,Cancelled,terminal,Applied,"final cancellation",final:true);
        Check(Buyer(cancelled) is { Posted:350, Reserved:0, Spendable:350, Holds:0 }
            && Buyer(paid).Spendable == 0, "cancellation releases without credit");
        Step(cancelled,Cancelled,terminal,Repeated,"exact cancellation retry",final:true);
        var early = Step(opening,Cancelled,terminal,Applied,"final cancellation before hold",final:true);
        Step(early,Held,hold,Conflict,"never reopen cancelled intent");

        var full = b with { Balance = int.MaxValue };
        var high = PropertyIntentFunds.Start([a,full],[]);
        Check(high.Credit(full,1,Guid.NewGuid()) == null && high.TransferTo(a,full,1,Guid.NewGuid()) == null,
            "recipient overflow refuses both legs");
        var last = a with { Sequence = int.MaxValue - 3, Receipt = Guid.NewGuid() };
        var limited = PropertyIntentFunds.Start([last,b],[last.Receipt]);
        var reserved = Step(limited,Held,hold,Applied,"reserve last terminal position");
        var edge = Buyer(reserved).Position;
        Check(reserved.Purchase(edge,1,Guid.NewGuid()) == null && reserved.TransferTo(b,edge,1,Guid.NewGuid()) == null,
            "competing debit and incoming transfer preserve terminal capacity");
        Step(limited.Credit(last,1,Guid.NewGuid()),Held,hold,Rejected,"insufficient sequence room for terminal");
        var end = Step(reserved,Settled,terminal,Applied,"terminal fits at sequence limit",true);
        Check(Buyer(end).Position.Sequence == int.MaxValue - 1 && end.Credit(Buyer(end).Position,1,Guid.NewGuid()) == null,
            "no sequence wraparound");
    }
}
