using System.Security.Cryptography;
using System.Text.Json;
using Approval = DarkRPNext.PropertyContinuitySet.CancellationApproval;
using Proof = DarkRPNext.PropertyContinuitySet.CancellationVerification;

public sealed partial class GameManager
{
    private void ExerciseCancellation(bool interrupt = false, bool changeProfile = false, bool beforeHold = false)
    {
        var lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        var titles = lookup.RecoveryJournal;
        var intents = new PropertyIntentStore();
        var funds = new PropertyFundsStore();
        var buyer = owner.SteamId.Value;
        var opening = new AccountPosition(buyer,0,500,Guid.Empty);
        var journal = new TestJournal { PropertyRoster = () => [buyer.ToString()] };
        var profiles = new Profiles(journal);
        Check(profiles.Open(buyer,owner.Id,500),"cancellation opening");
        profiles.Close(buyer,owner.Id);
        var locks = new PropertyRecoveryLocks(profiles,lookup,intents,funds);
        intents.Recover();
        funds.Recover([opening],[]);
        var key = new PropertyKey("drn.old-town","clocklane.loft");
        var id = Guid.NewGuid();
        var terms = new PropertyIntent(id,buyer,key.MapId,key.GroupId,1,350);
        var hold = Guid.NewGuid();
        var cancel = Guid.NewGuid();
        var lease = Guid.NewGuid();
        var held = new AccountPosition(buyer,1,500,hold);
        Check(titles.ProvisionVacant(titles.ObserveMissing(key)) && intents.Record(terms) == PropertyIntentResult.Recorded,
            "record purchase before funding");

        static byte[] Tip(object row) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(row));
        byte[] empty = [];
        var titleTip = Tip(new { Version = 3, Sequence = 1, Previous = empty, key.MapId, key.GroupId,
            Revision = 1, Owner = (long?)null, World = false, Grants = Array.Empty<PropertyGrant>() });
        var intentTip = Tip(new { Version = 1, Sequence = 1, Previous = empty, Intent = terms });
        var fundsTip = Tip(new { Version = 1, Sequence = 1, Previous = empty, Terms = terms, State = PropertyFundsState.Held,
            Posting = hold, Before = opening, After = held, Title = (PropertyTitleReceipt?)null, CancellationFinal = false });
        PropertyContinuitySet Evidence(int count = 1) => PropertyContinuitySet.Create(intents,titles,funds,
            PropertyIntentJournal.ContinuityMatch.Compare(intents,1,intentTip),
            PropertyJournal.ContinuityMatch.Compare(titles,1,titleTip),
            PropertyFundsJournal.ContinuityMatch.Compare(funds,count,fundsTip));
        bool Restore(PropertyContinuitySet set, Guid release = default) =>
            locks.TryRestoreInstallation(set,journal,[opening],[],release);
        PropertyDebitResult Probe(Guid tx, Guid posting) => journal.CheckPropertyDebit(new(opening,tx,posting,350));
        if (beforeHold)
        {
            var after = new AccountPosition(buyer,1,500,cancel);
            var terminal = new PropertyPosting.Phase(opening,after,terms,PropertyEvidence<PropertyIntent>.Found(id,terms),
                PropertyEvidence<PropertyTitleReceipt>.Missing(id),PropertyFundsState.Cancelled,cancel,CancellationFinal:true);
            Check(funds.Transition(terminal) == PropertyFundsResult.Applied,"seed terminal cancellation with no held row");
            fundsTip = Tip(new { Version = 1, Sequence = 1, Previous = empty, Terms = terms, State = PropertyFundsState.Cancelled,
                Posting = cancel, Before = opening, After = after, Title = (PropertyTitleReceipt?)null, CancellationFinal = true });
            funds = new PropertyFundsStore();
            funds.Recover([opening],[]);
            locks = new PropertyRecoveryLocks(profiles,lookup,intents,funds);
            var cold = Evidence();
            PropertyContinuitySet.PreHoldApproval Manifest() => new(terms,opening,hold,new(1,intentTip),new(1,titleTip),new(0,empty));
            var proof = new PropertyContinuitySet.UnusedHoldVerification(Manifest(),cancel,lease,1,true,true);
            bool Admit(PropertyContinuitySet.UnusedHoldVerification result) =>
                locks.TryRestoreInstallation(cold,journal,[opening],[],unusedHold:
                    new PropertyRecoveryLocks.UnusedHoldEvidence(Manifest(),lease,(request,posting) =>
                        request.HoldPosting == hold && posting == cancel ? result : null));
            Check(!Restore(cold) && !Admit(null) && !Admit(proof with { PermanentlyRetired = false })
                && !Admit(proof with { ApprovalCount = 2 }) && !Admit(proof with { Lease = Guid.NewGuid() })
                && !Admit(proof with { CancellationPosting = hold })
                && !Admit(proof with { Original = Manifest() with { HoldPosting = Guid.NewGuid() } }),
                "cold unheld cancellation needs exact original, current lease and permanent retirement");
            Check(Admit(proof) && !profiles.IsPropertyBlocked(buyer) && journal.Load(buyer).Balance == 500,
                "verified original manifest restores uncharged buyer");
            foreach (var reserved in new[] { hold,cancel,id })
                Check(Probe(reserved,Guid.NewGuid()) == PropertyDebitResult.Conflict
                    && Probe(Guid.NewGuid(),reserved) == PropertyDebitResult.Conflict,"cold unheld identity reserved in both roles");
            lookup.Dispose();
            FileSystem.Data.Rows.Clear();
            return;
        }
        Check(new PropertyRecoveryBoundary(intents,titles,funds).TryPrepareFunding(terms,PropertyFundsState.Held,hold,out var phase)
            && funds.Transition(phase) == PropertyFundsResult.Applied,"pending purchase for cancellation");
        var set = Evidence();
        Check(Restore(set) && profiles.IsPropertyBlocked(buyer),"pending title holds buyer");
        Check(Probe(id,hold) == PropertyDebitResult.Conflict && Probe(id,cancel) == PropertyDebitResult.Missing,
            "hold reserved while pending transaction remains postable");

        var approval = new Approval(terms,opening,held,cancel,lease);
        static Proof Verified(Approval a) => new(a,true,true,true);
        if (changeProfile)
        {
            // Simulate a second operation on the same writer during retirement verification.
            var prior = journal.CapturePropertyCheckpoint();
            var credit = Guid.NewGuid();
            Check(prior() && !locks.TryCancelHeld(set,approval,lease,a => {
                journal.Save(Rewards.Credit(journal.Load(buyer),1,credit));
                return Verified(a);
            }) && journal.Load(buyer).Receipt == credit && !prior() && profiles.IsPropertyBlocked(buyer)
                && funds.Balance(buyer)?.Reserved == 350 && !locks.TryCancelHeld(set,approval,lease,Verified),
                "actual profile write retires checkpoint before cancellation append");
            lookup.Dispose();
            FileSystem.Data.Rows.Clear();
            return;
        }
        bool Verify(Approval a, Func<Approval,Proof> verify) => set.VerifyCancellation(intents,titles,funds,a,lease,verify);
        Check(Verify(approval,Verified) && !Verify(approval,a => Verified(a) with { AcquisitionRetired = false })
            && !Verify(approval,a => Verified(a) with { PostingExclusive = false })
            && !Verify(approval,a => Verified(a) with { LeaseCurrent = false })
            && !Verify(approval,a => Verified(a with { Posting = Guid.NewGuid() }))
            && !Verify(approval,_ => throw new Exception()),"exact retirement, exclusive posting and current lease");
        Check(!Verify(approval with { Lease = Guid.NewGuid() },Verified)
            && !Verify(approval with { FundsBefore = opening },Verified)
            && !Verify(approval with { Posting = hold },Verified)
            && !Verify(approval with { Terms = terms with { Price = 349 } },Verified),
            "reject stale lease, prior position, hold reuse and changed terms");
        using (var claim = titles.ReserveAcquisition(titles.Find(key),buyer,2,owner.Id))
            Check(claim != null && !Verify(approval,Verified),"competing claim denies proof");
        Check(!Verify(approval,a => {
            using var claim = titles.ReserveAcquisition(titles.Find(key),buyer,2,owner.Id);
            return Verified(a);
        }),"claim acquired and released inside verifier invalidates proof");
        bool nested = true;
        Check(Verify(approval,a => { nested = Verify(a,Verified); return Verified(a); }) && !nested,
            "no nested proof");
        Check(!Verify(approval,a => { funds.Recover([opening],[]); return Verified(a); })
            && !Verify(approval,Verified),"identical replay invalidates proof");
        set = Evidence();
        Check(locks.TryRestoreVerified(set,[],journal.CheckPropertyDebits)
            && !locks.TryCancelHeld(set,approval,lease,Verified),"batch-only verification cannot authorize cancellation");
        foreach (var valid in new[] { false,true })
        {
            bool? observed = null;
            Check(Restore(set) && !locks.TryCancelHeld(set,approval,lease,a => {
                observed = journal.TryVerifyProfileCheckpoint(valid ? [opening] : [],[],[hold]);
                return Verified(a);
            }) && observed == valid && funds.Balance(buyer)?.Reserved == terms.Price,
                "invalidated or replaced checkpoint blocks cancellation");
        }
        Check(Restore(set) && !locks.TryCancelHeld(set,approval,lease,a => Verified(a) with { AcquisitionRetired = false }),
            "no append without retirement");
        var changed = opening with { Balance = 501 };
        Check(!locks.TryCancelHeld(set,approval with { ProfileBefore = changed },lease,Verified)
            && funds.Balance(buyer)?.Reserved == 350,"changed profile cannot authorize cancellation");
        var data = FileSystem.Data;
        var original = data.CreateStream;
        bool? competing = null, readClaim = null;
        var rows = data.Rows.Count;
        data.BeforeRead = path => {
            if (data.Rows.Count == rows) return;
            using var claim = titles.ReserveAcquisition(titles.Find(key),buyer,2,owner.Id);
            readClaim = claim != null;
            if (interrupt) throw new System.IO.IOException("lost cancellation readback");
        };
        data.CreateStream = () => {
            using var claim = titles.ReserveAcquisition(titles.Find(key),buyer,2,owner.Id);
            competing = claim != null;
            return original();
        };
        try
        {
            Check(locks.TryCancelHeld(set,approval,lease,Verified) == !interrupt && competing == false && readClaim == false
                && data.Rows.Count == rows + 1 && profiles.IsPropertyBlocked(buyer) && !Restore(set,id)
                && !locks.TryCancelHeld(set,approval,lease,Verified) && data.Rows.Count == rows + 1,
                "create and readback exclude claims, uncertain or stale retry cannot unblock or append");
        }
        finally { data.CreateStream = original; data.BeforeRead = null; }
        fundsTip = Tip(new { Version = 1, Sequence = 2, Previous = fundsTip, Terms = terms, State = PropertyFundsState.Cancelled,
            Posting = cancel, Before = held, After = new AccountPosition(buyer,2,500,cancel),
            Title = (PropertyTitleReceipt?)null, CancellationFinal = true });
        funds.Recover([opening],[]);
        set = Evidence(2);
        Check(!Verify(approval,Verified) && Restore(set,id) && !profiles.IsPropertyBlocked(buyer),
            "exact cancelled history releases blocked buyer once");
        foreach (var reserved in new[] { hold, cancel, id })
            Check(Probe(reserved,Guid.NewGuid()) == PropertyDebitResult.Conflict
                && Probe(Guid.NewGuid(),reserved) == PropertyDebitResult.Conflict,"terminal reservation in both roles");
        lookup.Dispose();
        FileSystem.Data.Rows.Clear();
    }
}
