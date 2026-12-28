using static DarkRPNext.SalaryBatchStatus;

public sealed partial class GameManager
{
    private static TestJournal SnapshotSalaryJournal(TestJournal disk)
    {
        var copy = new TestJournal { PropertyRoster = disk.PropertyRoster };
        foreach (var row in disk.Data) copy.Data.Add(row.Key,row.Value);
        return copy;
    }

    private static void CheckSalaryEvidenceSizes(AccountPosition[] before, AccountPosition[] final, SalaryPosting[] plan)
    {
        var id = new SalaryBatchIdentity(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        var stop = new SalaryStop(id,SalaryStopKind.BetweenRows,plan.Length,Guid.Empty);
        var cold = new SalaryColdCheckpoint(id,Guid.NewGuid(),true);
        SalaryRecoveryEvidence Build(AccountPosition[] roster, SalaryPosting[] approved,
            SalaryPosting[] submitted, AccountPosition[] verified) =>
            new(id,roster,approved,id,submitted,stop,cold,verified);

        var bystander = new AccountPosition(99999,0,200,Guid.Empty);
        var roster = before.Append(bystander).ToArray();
        var verified = final.Append(bystander).ToArray();
        Check(Build(roster,plan,plan,verified).TryReview(id,cold.CheckpointId,out var empty) && empty.Length == 0,
            "64 payees and an unchanged non-payee form a valid complete roster");
        verified[^1] = bystander with { Balance = 201 };
        Check(!Build(roster,plan,plan,verified).TryReview(id,cold.CheckpointId,out var refused) && refused.Length == 0,
            "changed non-payee invalidates the complete checkpoint");

        const int size = 131072;
        var largePlan = new SalaryPosting[size];
        var largeRoster = new AccountPosition[size];
        var shortRoster = new AccountPosition[size-1];
        void Reject(AccountPosition[] opening, SalaryPosting[] original, SalaryPosting[] attempt, AccountPosition[] positions,
            string reason)
        {
            // Only measure construction. Copying even one large reference array exceeds this bound.
            var start = GC.GetAllocatedBytesForCurrentThread();
            var evidence = Build(opening,original,attempt,positions);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(allocated < (size-1L) * IntPtr.Size
                && !evidence.TryReview(id,cold.CheckpointId,out var suffix) && suffix.Length == 0,
                $"reject {reason} before bulk copy ({allocated} bytes)");
        }
        Reject(largeRoster,largePlan,largePlan,largeRoster,"oversized matching salary plans");
        Reject(largeRoster,plan,largePlan,largeRoster,"oversized submitted plan");
        Reject(largeRoster,largePlan,plan,largeRoster,"oversized approved plan");
        Reject(largeRoster,plan,plan,shortRoster,"missing cold roster entry");
        Reject(shortRoster,plan,plan,largeRoster,"extra cold roster entry");
    }

    private static void CheckSalaryBatches(TestJournal backup, TestJournal individual, AccountPosition[] before,
        AccountPosition[] final, Guid reserved, List<SalaryPaid> facts, int individualReads)
    {
        // Replay the same ordered, independently observed receipts against the untouched opening.
        var plan = facts.Select(f => new SalaryPosting(before.Single(p => p.Account == f.Account),89,f.Receipt)).ToArray();
        CheckSalaryEvidenceSizes(before,final,plan);
        bool Verify(TestJournal disk, AccountPosition[] positions) =>
            disk.TryVerifyProfileCheckpoint(positions,[],[reserved]);
        bool Exact(TestJournal disk) => disk.Data.Count == individual.Data.Count
            && individual.Data.All(row => disk.Data.GetValueOrDefault(row.Key) == row.Value);
        var batch = SnapshotSalaryJournal(backup);
        bool Deny(SalaryPosting[] attempted) => Verify(batch,before)
            && batch.PostSalaryBatch(attempted).Status == Rejected && batch.Data.SequenceEqual(backup.Data);
        Check(batch.PostSalaryBatch(plan).Status == Rejected && Deny([]) && Deny([..plan,plan[0]])
            && Deny([plan[0],plan[0] with { Receipt = Guid.NewGuid() }]),"batch requires checkpoint, bounds and unique accounts");
        foreach (var collision in new[] { reserved, before[0].Receipt, plan[0].Receipt, Guid.Empty })
            Check(Deny([..plan[..^1],plan[^1] with { Receipt = collision }]),"last row receipt collision rejects entire salary plan");
        Check(Deny([..plan[..^1],plan[^1] with { Net = 0 }])
            && Deny([..plan[..^1],plan[^1] with { Net = int.MaxValue }])
            && Deny([..plan[..^1],plan[^1] with { Before = plan[^1].Before with { Balance = 563 } }]),
            "invalid final amount or stale position cannot pay an earlier row");

        batch = SnapshotSalaryJournal(backup);
        Check(Verify(batch,before),"independent batch roster");
        var reads = batch.Reads;
        var result = batch.PostSalaryBatch(plan);
        var batchReads = batch.Reads - reads;
        Console.WriteLine($"Same salary receipts individual {individualReads} / batch {batchReads} reads");
        Check(result == new SalaryBatchResult(Completed,64,Guid.Empty) && Exact(batch)
            && batchReads == 0 && individualReads == 0,
            "warm individual and batch salary writes preserve identical rows without reopening files");
        Check(batch.VerifyRolling(backup.Data.Count * 2 + 128) && batch.Reads > reads,
            "rolling verifier reads the committed payroll after the warm batch");
        Check(batch.PostSalaryBatch(plan).Status == Rejected && Exact(batch)
            && Verify(SnapshotSalaryJournal(batch),final),"batch consumed checkpoint and cold receipts match");

        AccountPosition[] Prefix(int count)
        {
            var paid = plan.Take(count).Select(x => x.Before.Account).ToHashSet();
            return before.Select((prior,i) => paid.Contains(prior.Account) ? final[i] : prior).ToArray();
        }
        // Drive the dormant incremental writer explicitly. Never depend on elapsed time.
        foreach (var mode in new[] { "cancel", "generation", "during fifth create" })
        {
            var disk = SnapshotSalaryJournal(backup);
            var current = true;
            Check(Verify(disk,before),"incremental salary opening " + mode);
            using var writer = disk.BeginSalaryBatch(plan,() => current);
            Check(writer != null && disk.BeginSalaryBatch(plan,() => true) == null,"exclusive salary writer " + mode);
            var creates = 0;
            disk.WriteOverride = (path,row) =>
            {
                disk.Data.Add(path,row);
                if (++creates == 5 && mode == "during fifth create") current = false;
            };
            for (int step = 0; !writer.IsDrained && writer.ConfirmedPrefix < 4 && step < 20000; step++)
            {
                int prior = creates;
                writer.Advance();
                if (creates > prior + 1) throw new Exception("multiple salary creates in one step");
            }
            Check(!writer.IsDrained && creates == 4 && writer.ConfirmedPrefix == 4,"four confirmed salaries " + mode);
            if (mode == "cancel") writer.Cancel();
            if (mode == "generation") current = false;
            writer.Advance();
            current = true;
            writer.Advance();
            var uncertainFifth = mode == "during fifth create";
            var paidCount = uncertainFifth ? 5 : 4;
            var stop = uncertainFifth ? new SalaryBatchResult(Reconcile,4,plan[4].Receipt)
                : new SalaryBatchResult(Stopped,4,Guid.Empty);
            Check(writer.IsDrained && writer.Result == stop && creates == paidCount
                && disk.BeginSalaryBatch(plan,() => true) == null,"incremental salary exact stop " + mode);
            var cold = SnapshotSalaryJournal(disk);
            Check(!Verify(cold,Prefix(uncertainFifth ? 4 : 5)) && Verify(cold,Prefix(paidCount)),
                "only durable prefix verifies " + mode);
            using var resume = cold.BeginSalaryBatch(plan[paidCount..],() => true);
            for (int step = 0; !resume.IsDrained && step < 20000; step++) resume.Advance();
            Check(resume.IsDrained && resume.Result == new SalaryBatchResult(Completed,plan.Length-paidCount,Guid.Empty)
                && Exact(cold) && Verify(SnapshotSalaryJournal(cold),final),"cold salary suffix exactly once " + mode);
        }
        var stale = SnapshotSalaryJournal(backup);
        Check(!Verify(stale,final) && Verify(stale,before) && stale.Data.SequenceEqual(backup.Data),
            "pre-payroll backup verifies only against original positions");
        foreach (var failure in new[] { "before persistence", "after persistence" })
        {
            var writer = SnapshotSalaryJournal(backup);
            Check(Verify(writer,before),"fresh signed writer for " + failure);
            int creates = 0;
            writer.WriteOverride = (path,json) =>
            {
                if (++creates != 5) { writer.Data.Add(path,json); return; }
                if (failure == "after persistence") writer.Data.Add(path,json);
                throw new System.IO.IOException("interrupted create");
            };
            var attempted = plan.ToArray();
            var interrupted = writer.PostSalaryBatch(attempted);
            int paid = failure == "before persistence" ? 4 : 5;
            var prefix = Prefix(paid);
            Check(interrupted == new SalaryBatchResult(Reconcile,4,plan[4].Receipt)
                && creates == 5 && writer.Data.Count == backup.Data.Count + paid,
                "only fifth receipt uncertain after " + failure);
            Check(!Verify(writer,prefix) && writer.PostSalaryBatch(plan[paid..]).Status == Rejected
                && !writer.CapturePropertyCheckpoint()() && creates == 5,"uncertain writer cannot resume " + failure);

            var restart = SnapshotSalaryJournal(writer);
            Check(!Verify(restart,Prefix(paid == 4 ? 5 : 4)) && Verify(restart,prefix)
                && restart.PostSalaryBatch(plan).Status == Rejected && restart.Data.SequenceEqual(writer.Data),
                "cold exact prefix rejects full retry after " + failure);
            var id = new SalaryBatchIdentity(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
            var checkpoint = new SalaryColdCheckpoint(id,Guid.NewGuid(),true);
            var uncertain = new SalaryStop(id,SalaryStopKind.UncertainReceipt,interrupted.ConfirmedPrefix,interrupted.UncertainReceipt);
            var clean = new SalaryStop(id,SalaryStopKind.BetweenRows,4,Guid.Empty);
            SalaryRecoveryEvidence Evidence(SalaryStop stop, SalaryBatchIdentity? approval = null,
                SalaryBatchIdentity? submission = null, SalaryColdCheckpoint? cold = null, SalaryPosting[] order = null) =>
                new(approval ?? id,before,plan,submission ?? id,order ?? attempted,stop,cold ?? checkpoint,prefix);
            bool Refused(SalaryRecoveryEvidence evidence) =>
                !evidence.TryReview(id,checkpoint.CheckpointId,out var rejected) && rejected.Length == 0;
            Check(Evidence(uncertain).TryReview(id,checkpoint.CheckpointId,out var pending)
                && pending.SequenceEqual(plan[paid..]),"ambiguous fifth receipt permits either verified outcome");
            Check(Evidence(clean).TryReview(id,checkpoint.CheckpointId,out var exact) == (paid == 4)
                && (paid == 4 ? exact.SequenceEqual(plan[4..]) : exact.Length == 0),
                "four confirmed with no outstanding write requires exactly four paid");
            Check(Evidence(clean with { ConfirmedCount = paid }).TryReview(id,checkpoint.CheckpointId,out var reviewed)
                && reviewed.SequenceEqual(plan[paid..]) && Refused(Evidence(uncertain with { UncertainReceipt = plan[5].Receipt }))
                && Refused(Evidence(clean with { UncertainReceipt = plan[4].Receipt })),
                "clean count and uncertain receipt cannot substitute for each other");
            var staleId = id with { AttemptId = Guid.NewGuid() };
            var oldAttempt = Evidence(uncertain with { Batch = staleId },staleId,staleId,checkpoint with { Batch = staleId });
            Check(oldAttempt.TryReview(staleId,checkpoint.CheckpointId,out var previous) && previous.SequenceEqual(plan[paid..])
                && Refused(oldAttempt),"internally consistent earlier attempt cannot authorize the current plan");
            Check(Refused(Evidence(uncertain with { Batch = staleId }))
                && Refused(Evidence(clean with { Batch = staleId, ConfirmedCount = paid }))
                && Refused(Evidence(uncertain,submission:staleId))
                && Refused(Evidence(uncertain,approval:id with { InstallationId = Guid.NewGuid() }))
                && Refused(Evidence(uncertain,approval:id with { BeforeCheckpointId = Guid.NewGuid() }))
                && Refused(Evidence(uncertain,cold:checkpoint with { WriterQuiescent = false }))
                && Refused(Evidence(uncertain,cold:checkpoint with { CheckpointId = Guid.NewGuid() })),
                "same prefix cannot authorize stale stop, submission, installation or cold evidence");
            var reordered = attempted.ToArray();
            (reordered[^1],reordered[^2]) = (reordered[^2],reordered[^1]);
            Check(Refused(Evidence(uncertain,order:reordered))
                && Refused(Evidence(clean with { ConfirmedCount = paid },order:reordered))
                && !SalaryReconciliation.TryReview(before,plan,reordered,interrupted,prefix,out var refused)
                && refused.Length == 0 && !SalaryReconciliation.TryReview(before,plan,attempted,interrupted,final,out _),
                "no suffix from changed unpaid order or impossible prefix");
            Check(Verify(restart,prefix) && SalaryReconciliation.TryReview(before,plan,attempted,interrupted,prefix,out var suffix)
                && suffix.SequenceEqual(plan[paid..])
                && restart.PostSalaryBatch(suffix) == new SalaryBatchResult(Completed,64-paid,Guid.Empty)
                && Exact(restart) && Verify(SnapshotSalaryJournal(restart),final),
                "approved suffix alone restores identical cold receipts after " + failure);
        }

        var torn = SnapshotSalaryJournal(backup);
        Check(Verify(torn,before),"fresh signed writer for a silently truncated row");
        var tornCreates = 0;
        string tornPath = null;
        torn.WriteOverride = (path,json) =>
        {
            if (++tornCreates == 5) tornPath = path;
            torn.Data.Add(path,path == tornPath ? json[..^1] : json);
        };
        var tornReads = torn.Reads;
        Check(torn.PostSalaryBatch(plan) == new SalaryBatchResult(Completed,plan.Length,Guid.Empty)
            && tornCreates == plan.Length && torn.Reads == tornReads && !torn.JournalTampered
            && tornPath != null && torn.Data.Count == individual.Data.Count
            && individual.Data.All(row => torn.Data.GetValueOrDefault(row.Key) == (row.Key == tornPath ? row.Value[..^1] : row.Value)),
            "silent truncation completes the warm write with exactly one damaged row");
        Check(!torn.VerifyRolling(torn.Data.Count * 2 + 128) && torn.JournalTampered && torn.Reads > tornReads
            && !torn.VerifyRolling(1),"rolling verification detects the truncated fifth row and remains failed");

        var coldTorn = SnapshotSalaryJournal(torn);
        bool ColdRejectsTruncation()
        {
            try { return !Verify(coldTorn,final); }
            catch (InvalidOperationException ex) when (ex.InnerException is System.Text.Json.JsonException) { return true; }
        }
        Check(ColdRejectsTruncation() && coldTorn.PostSalaryBatch(plan).Status == Rejected
            && coldTorn.Data.SequenceEqual(torn.Data),"cold verification refuses the truncated payroll and leaves stored rows intact");
    }
}
