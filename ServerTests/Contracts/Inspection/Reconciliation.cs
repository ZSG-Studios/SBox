using IntentEvidence = DarkRPNext.PropertyEvidence<DarkRPNext.PropertyIntent>;
using TitleEvidence = DarkRPNext.PropertyEvidence<DarkRPNext.PropertyTitleReceipt>;
using FundsEvidence = DarkRPNext.PropertyEvidence<DarkRPNext.PropertyFundsReceipt>;
using static DarkRPNext.PropertyPaymentDecision;
using static DarkRPNext.PropertyIntentReconciliation;

public sealed partial class GameManager
{
    public static void CheckReconciliation()
    {
        var id = Guid.NewGuid();
        var other = Guid.NewGuid();
        var terms = new PropertyIntent(id, 123, "drn.old-town", "clocklane.loft", 1, 12500);
        var receipt = PropertyTitleReceipt.From(terms);
        var intent = IntentEvidence.Found(id, terms);
        var title = TitleEvidence.Found(id, receipt);
        FundsEvidence Funds(PropertyFundsState state) => FundsEvidence.Found(id, new(terms, state));
        var held = Funds(PropertyFundsState.Held);
        var settled = Funds(PropertyFundsState.Settled);
        var none = FundsEvidence.Missing(id);
        var absent = TitleEvidence.Missing(id);
        var missing = IntentEvidence.Missing(id);

        // Rows: neither, title only, intent only, both. Columns: missing, held, settled, cancelled.
        PropertyPaymentDecision[,] matrix = {
            { Missing, Orphaned, Orphaned, Orphaned },
            { Orphaned, Orphaned, Orphaned, Conflict },
            { PendingHold, PendingTitle, Orphaned, Cancelled },
            { Orphaned, PendingSettlement, Settled, Conflict }
        };
        FundsEvidence[] columns = [none, held, settled, Funds(PropertyFundsState.Cancelled)];
        for (int row = 0; row < 4; row++)
        for (int col = 0; col < 4; col++)
        {
            var i = row >= 2 ? intent : missing;
            var t = row % 2 == 1 ? title : absent;
            Check(Decide(id, i, t, columns[col]) == matrix[row,col]
                && Decide(id, i, t, columns[col], terms) == matrix[row,col], $"reconciliation {row}/{col}");
        }

        Check(Decide(id, default, title, settled) == Unavailable && Decide(id, intent, default, held) == Unavailable
            && Decide(id, intent, title, default) == Unavailable, "missing implementation is unavailable");
        Check(Decide(id, IntentEvidence.Conflict(id), title, default) == Unavailable, "incomplete evidence takes precedence");
        Check(Decide(Guid.Empty, IntentEvidence.Missing(Guid.Empty), TitleEvidence.Missing(Guid.Empty),
            FundsEvidence.Missing(Guid.Empty)) == Conflict, "empty transaction scope");
        foreach (var evidence in new[] { IntentEvidence.Conflict(id), IntentEvidence.Missing(other), IntentEvidence.Found(other, terms) })
            Check(Decide(id, evidence, title, held) == Conflict, "conflicting intent lookup");
        foreach (var evidence in new[] { TitleEvidence.Conflict(id), TitleEvidence.Missing(other), TitleEvidence.Found(other, receipt) })
            Check(Decide(id, intent, evidence, held) == Conflict, "conflicting title lookup");
        foreach (var evidence in new[] { FundsEvidence.Conflict(id), FundsEvidence.Missing(other),
            FundsEvidence.Found(other, held.Value), Funds(PropertyFundsState.Unknown), Funds((PropertyFundsState)99) })
            Check(Decide(id, intent, title, evidence) == Conflict, "conflicting funds lookup or state");
        foreach (var changed in new[] { terms with { TransactionId = other }, terms with { Buyer = 456 },
            terms with { MapId = "4100000001" }, terms with { GroupId = "clocklane.studio" },
            terms with { VacantRevision = 2 }, terms with { Price = 12501 } })
        {
            Check(Decide(id, intent, title, settled, changed) == Conflict
                && Decide(id, IntentEvidence.Found(id, changed), title, held) == Conflict
                && Decide(id, intent, title, FundsEvidence.Found(id, new(changed, PropertyFundsState.Held))) == Conflict,
                "changed retry, intent or funding terms");
            if (changed.Price == terms.Price)
            {
                var mismatch = TitleEvidence.Found(id, PropertyTitleReceipt.From(changed));
                Check(Decide(id, intent, mismatch, none) == Conflict && Decide(id, missing, mismatch, held) == Conflict,
                    "mismatched historical title identity");
            }
        }
        foreach (var invalid in new[] { terms with { TransactionId = Guid.Empty }, terms with { Buyer = 0 },
            terms with { MapId = "Drn.Bad" }, terms with { GroupId = "bad" }, terms with { VacantRevision = 0 },
            terms with { VacantRevision = long.MaxValue }, terms with { Price = 0 } })
        {
            Check(Decide(id, missing, absent, none, invalid) == Conflict
                && Decide(id, IntentEvidence.Found(id, invalid), absent, none) == Conflict
                && Decide(id, missing, absent, FundsEvidence.Found(id, new(invalid, PropertyFundsState.Held))) == Conflict,
                "invalid original or recovered terms");
            if (invalid.Price > 0)
                Check(Decide(id, missing, TitleEvidence.Found(id, PropertyTitleReceipt.From(invalid)), none) == Conflict,
                    "malformed title alone cannot be orphaned");
        }

        var session = Guid.NewGuid();
        var ledger = new LocalPropertyJournal(s => s == session ? new PropertyActor(terms.Buyer) : default);
        var store = new PropertyIntentStore();
        ledger.Recover();
        store.Recover();
        var key = new PropertyKey(terms.MapId, "clocklane.replay");
        var historical = terms with { GroupId = key.GroupId };
        var request = new PropertyAcquisition(id, key, 1, terms.Buyer);
        Check(ledger.ProvisionVacant(ledger.ObserveMissing(key)) && store.Record(historical) == PropertyIntentResult.Recorded,
            "record original terms before transfer");
        using var hold = ledger.ReserveAcquisition(ledger.Find(key), terms.Buyer, 2, session);
        Check(ledger.CommitAcquisition(request, hold, () => 2) == AcquisitionResult.Committed
            && ledger.Transfer(ledger.Find(key), session, 456), "acquired title transferred");
        ledger.Recover();
        store.Recover();
        var recovered = store.Snapshot().Single(t => t.TransactionId == id);
        Check(ledger.AcquisitionStatus(request) == AcquisitionResult.AlreadyCommitted, "historical title receipt confirmed");
        var saved = IntentEvidence.Found(id, recovered);
        var proof = TitleEvidence.Found(id, new(id, request.Buyer, request.Key.MapId, request.Key.GroupId, request.VacantRevision));
        var original = FileSystem.Data.Rows.ToDictionary(p => p.Key, p => p.Value.ToArray());
        Check(Decide(id, saved, proof, FundsEvidence.Found(id, new(recovered, PropertyFundsState.Held))) == PendingSettlement
            && Decide(id, saved, proof, FundsEvidence.Found(id, new(recovered, PropertyFundsState.Settled))) == Settled
            && Decide(id, saved, proof, default) == Unavailable, "settlement follows historical buyer only");
        Check(ledger.Find(key).Owner == 456 && original.Count == FileSystem.Data.Rows.Count
            && original.All(p => FileSystem.Data.Rows[p.Key].ToArray().SequenceEqual(p.Value)), "classification preserves transferred title and journals");
    }
}
