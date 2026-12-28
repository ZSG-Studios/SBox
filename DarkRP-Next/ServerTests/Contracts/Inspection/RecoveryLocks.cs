using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using static DarkRPNext.PropertyFundsState;
using static DarkRPNext.PropertyDecision;

public sealed partial class GameManager
{
    private void ExerciseRecoveryLocks(GameObject stairs, GameObject front, Connection peer, bool large = false)
    {
        var rows = FileSystem.Data.Rows;
        if (rows.Count != 0) throw new Exception("expected fresh in-memory installation");
        var lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        var titles = lookup.RecoveryJournal;
        var intents = new PropertyIntentStore();
        var funds = new PropertyFundsStore();
        var buyer = owner.SteamId.Value;
        var opening = new AccountPosition(buyer,0,1000,Guid.Empty);
        var journal = new TestJournal { PropertyRoster = () => [buyer.ToString()] };
        var admission = new Profiles(journal);
        Check(admission.Open(buyer,owner.Id,opening.Balance),"seed independent profile opening");
        admission.Close(buyer,owner.Id);
        var locks = new PropertyRecoveryLocks(admission,lookup,intents,funds);
        void ReplayFunds() => funds.Recover([opening],[]);
        intents.Recover();
        ReplayFunds();

        // Independent synthetic expectations from the inputs below, never from storage or writer exports.
        static byte[] Tip(object row) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(row));
        byte[] intentTip = [], titleTip = [], fundsTip = [];
        int ic = 0, tc = 0, fc = 0;
        PropertyContinuitySet Evidence() => PropertyContinuitySet.Create(intents,titles,funds,
            PropertyIntentJournal.ContinuityMatch.Compare(intents,ic,intentTip,ic == 0),
            PropertyJournal.ContinuityMatch.Compare(titles,tc,titleTip,tc == 0),
            PropertyFundsJournal.ContinuityMatch.Compare(funds,fc,fundsTip,fc == 0));
        bool Restore(Func<PropertyIntent,bool> verify) => locks.TryRestore(Evidence(),verify);
        Check(!locks.TryRestore(null,_ => true) && Restore(_ => false), "empty installation needs three approved matches");
        var empty = Evidence();
        var position = opening;
        void Prepared(bool ok, string label)
        {
            if (!large || !ok) Check(ok,label);
        }
        void Post(PropertyIntent terms, PropertyFundsState state)
        {
            var posting = Guid.NewGuid();
            var boundary = new PropertyRecoveryBoundary(intents,titles,funds);
            Prepared(boundary.TryPrepareFunding(terms,state,posting,out var phase)
                && funds.Transition(phase) == PropertyFundsResult.Applied, "recovery lock funding " + state);
            var after = new AccountPosition(buyer,position.Sequence + 1,
                position.Balance - (state == Settled ? terms.Price : 0),posting);
            PropertyTitleReceipt? receipt = state == Settled ? PropertyTitleReceipt.From(terms) : null;
            fundsTip = Tip(new { Version = 1, Sequence = ++fc, Previous = fundsTip, Terms = terms, State = state,
                Posting = posting, Before = position, After = after, Title = receipt, CancellationFinal = false });
            position = after;
        }
        PropertyIntent Acquire(string group, int price)
        {
            var key = new PropertyKey("drn.old-town",group);
            var terms = new PropertyIntent(Guid.NewGuid(),buyer,key.MapId,key.GroupId,1,price);
            Prepared(titles.ProvisionVacant(titles.ObserveMissing(key))
                && intents.Record(terms) == PropertyIntentResult.Recorded, "vacancy and agreement " + group);
            titleTip = Tip(new { Version = 3, Sequence = ++tc, Previous = titleTip, key.MapId, key.GroupId,
                Revision = 1, Owner = (long?)null, World = false, Grants = Array.Empty<PropertyGrant>() });
            intentTip = Tip(new { Version = 1, Sequence = ++ic, Previous = intentTip, Intent = terms });
            Post(terms,Held);
            var cap = large ? 257 : 2;
            using var claim = titles.ReserveAcquisition(titles.Find(key),buyer,cap,owner.Id);
            Prepared(titles.CommitAcquisition(new(terms.TransactionId,key,1,buyer),claim,() => cap)
                == AcquisitionResult.Committed, "title acquisition " + group);
            titleTip = Tip(new { Version = 2, Sequence = ++tc, Previous = titleTip, key.MapId, key.GroupId,
                Revision = 2, Owner = buyer, World = false, Grants = Array.Empty<PropertyGrant>(), terms.TransactionId });
            return terms;
        }
        if (large)
        {
            var approvals = new List<PropertyDebit>();
            var beforeDebit = opening;
            for (int i = 0; i < 257; ++i)
            {
                var item = Acquire(i == 0 ? "clocklane.studio" : $"batch.unit{i}",1);
                Post(item,Settled);
                var debit = new PropertyDebit(beforeDebit,item.TransactionId,position.Receipt,1);
                Prepared(admission.TryRestoreProperty(buyer,item.TransactionId,out var token)
                    && admission.PostPropertyDebit(token,debit) == PropertyDebitResult.Applied
                    && admission.TryReleaseProperty(token),"seed large profile history");
                approvals.Add(debit);
                beforeDebit = new(buyer,i + 1,999 - i,position.Receipt);
            }
            approvals.Reverse();
            var sizes = new List<int>();
            bool allowTail = false;
            IReadOnlyList<PropertyDebitResult> Read(PropertyDebit[] batch)
            {
                sizes.Add(batch.Length);
                return !allowTail && sizes.Count == 2 ? [] : journal.CheckPropertyDebits(batch);
            }
            bool Open() => lookup.Lookup(front,out var door) == PropertyLookupStatus.Found
                && lookup.Check(owner,front,door,PropertyAction.Use) == Owner;
            var manifest = approvals.ToArray();
            var baseline = rows.Count;
            Check(!locks.TryRestoreVerified(Evidence(),manifest,Read) && sizes.SequenceEqual([256,1]) && !Open(),
                "missing final result closes access despite first 256 exact approvals");
            sizes.Clear();
            allowTail = true;
            Check(locks.TryRestoreVerified(Evidence(),manifest,Read) && sizes.SequenceEqual([256,1]) && Open()
                && journal.Load(buyer).Balance == 743 && journal.Data.Count == 258 && rows.Count == baseline,
                "complete reversed 257-debit manifest admits after two exact read-only batches");
            lookup.Dispose();
            rows.Clear();
            return;
        }
        var held = Acquire("clocklane.loft",500);
        var paid = Acquire("clocklane.studio",400);
        var settlement = new PropertySettlement(intents,titles,funds);
        var holdPosition = position;
        var beforeSettlement = Evidence();
        bool Denied(PropertyContinuitySet evidence, PropertyIntent terms, AccountPosition profile) =>
            !settlement.TryResolve(evidence,terms,profile,out var absent) && absent == default;
        Check(beforeSettlement != null && Denied(beforeSettlement,paid,opening),
            "title plus held funds cannot produce profile debit");
        Post(paid,Settled);
        var expected = new PropertyDebit(opening,paid.TransactionId,position.Receipt,paid.Price);
        bool Exact() => settlement.TryResolve(Evidence(),paid,opening,out var resolved) && resolved == expected;
        var matched = Evidence();
        Check(Exact() && expected.PostingId != holdPosition.Receipt && expected.PostingId != paid.TransactionId
            && expected.Before.Sequence == 0 && holdPosition.Sequence == 2, "settlement posting uses independent profile position");
        Check(Denied(null,paid,opening) && Denied(beforeSettlement,paid,opening) && Denied(matched,held,opening),
            "missing continuity, pre-settlement tips and unrelated pending hold cannot resolve");
        Check(Denied(matched,paid with { Price = 399 },opening)
            && Denied(matched,paid with { GroupId = held.GroupId },opening)
            && Denied(matched,paid with { VacantRevision = 2 },opening)
            && Denied(matched,paid with { TransactionId = position.Receipt },opening),
            "settlement rejects changed consideration, door, revision or transaction identity");
        Check(Denied(matched,paid,null) && Denied(matched,paid,opening with { Account = peer.SteamId.Value })
            && Denied(matched,paid,opening with { Balance = 999 }) && Denied(matched,paid,holdPosition)
            && Denied(matched,paid,holdPosition with { Receipt = expected.PostingId })
            && Denied(matched,paid,holdPosition with { Receipt = paid.TransactionId }),
            "wrong buyer, balance and conflicting prior receipts rejected");
        bool Permitted(GameObject door) => lookup.Lookup(door,out var observation) == PropertyLookupStatus.Found
            && lookup.Check(owner,door,observation,PropertyAction.Use) == Owner;
        bool Closed() => !Permitted(front) && !Permitted(stairs);
        bool Verified(PropertyIntent item) => item == paid;
        bool Restored() => Restore(Verified) && !Permitted(stairs) && Permitted(front) && admission.IsPropertyBlocked(buyer);
        Check(Evidence() != null && !locks.TryRestore(empty,Verified) && Closed(), "appends invalidate original matches");
        Check(PropertyFundsJournal.ContinuityMatch.Compare(funds,ic,fundsTip) == null,
            "physical phase count required instead of transaction count");
        Check(!Restore(null) && Closed(), "missing verification closes both keys");
        Check(!Restore(_ => false) && Closed(), "failed debit verification closes both keys");
        Check(!Restore(_ => throw new Exception("verification fault")) && Closed(), "verification exception fails closed");
        Check(!Restore(item => { intents.Recover(); return Verified(item); }) && Closed(), "replay inside verification");
        Check(!Restore(item => { lookup.BindAccessGate(_ => true); return Verified(item); }) && Closed(),
            "replaced gate cannot authorize failed restoration");
        // Paused offline writer. Exercise a refused create, then lose the reply after durable create.
        PropertyDebitResult Recover() => locks.RecoverSettlement(Evidence(),paid,expected);
        bool Release(Func<PropertyDebit,PropertyDebitResult> read) =>
            locks.TryReleaseSettlement(Evidence(),paid,expected,read);
        // The release hook requires an independent read of the same backing rows, outside the writer's warm index.
        FreshDebitReader Readback(string fault = null) => new(journal.Data,journal.PropertyRoster,fault);
        bool Blocked() => Closed() && admission.IsPropertyBlocked(buyer) && !admission.Open(buyer,owner.Id,500);
        Check(locks.RecoverSettlement(beforeSettlement,paid,expected) == PropertyDebitResult.Rejected
            && locks.RecoverSettlement(Evidence(),paid,expected with { Price = 399 }) == PropertyDebitResult.Rejected
            && !admission.IsPropertyBlocked(buyer) && journal.Data.Count == 1,"reject stale and unapproved debit before block");
        journal.WriteOverride = (_,_) => throw new IOException("refused create");
        Check(Recover() == PropertyDebitResult.Unavailable && Blocked() && journal.Data.Count == 1
            && !Release(Readback().CheckPropertyDebit),"failed post and missing readback retain both exclusions");
        string postedPath = null;
        bool reentryDenied = false;
        journal.WriteOverride = (path,row) =>
        {
            journal.Data.Add(path,row);
            postedPath = path;
            reentryDenied = Recover() == PropertyDebitResult.Unavailable && !Release(Readback().CheckPropertyDebit);
            throw new IOException("lost reply");
        };
        Check(Recover() == PropertyDebitResult.Unavailable && reentryDenied && Blocked()
            && journal.Data.Count == 2,"lost acknowledgement after one write keeps exclusion");
        journal.WriteOverride = null;
        Check(Recover() == PropertyDebitResult.Repeated && Recover() == PropertyDebitResult.Repeated
            && Blocked() && journal.Data.Count == 2 && journal.Load(buyer).Balance == 600,
            "repeated recovery leaves exactly one historical debit");
        var faultedReadback = Readback(postedPath);
        Check(!Release(faultedReadback.CheckPropertyDebit) && faultedReadback.Reads > 0 && faultedReadback.HitFault
            && Blocked() && journal.Data.Count == 2, "lost durable debit readback retains account and title exclusions");
        Check(!Release(_ => PropertyDebitResult.Applied) && !Release(_ => PropertyDebitResult.Conflict)
            && !Release(_ => throw new IOException()) && Blocked(),"release requires exact independent historical repeat");
        Check(!Release(request => { ReplayFunds(); return Readback().CheckPropertyDebit(request); }) && Blocked(),
            "funds generation changed during independent readback");
        var freshReadback = Readback();
        var duplicateReadbackCalls = 0;
        Check(Release(request => request == expected ? freshReadback.CheckPropertyDebit(request) : PropertyDebitResult.Rejected)
            && freshReadback.Reads > 0 && !Release(request =>
            {
                duplicateReadbackCalls++;
                return Readback().CheckPropertyDebit(request);
            }) && duplicateReadbackCalls == 0 && !admission.IsPropertyBlocked(buyer) && Closed() && journal.Data.Count == 2,
            "release exactly once, keys remain closed until fresh sweep");

        bool Sweep(PropertyDebit[] approved, Func<PropertyDebit[],IReadOnlyList<PropertyDebitResult>> read) =>
            locks.TryRestoreVerified(Evidence(),approved,read);
        var reads = journal.Reads;
        Check(!Sweep(null,journal.CheckPropertyDebits) && !Sweep([],journal.CheckPropertyDebits)
            && !Sweep([expected with { PostingId = Guid.NewGuid() }],journal.CheckPropertyDebits)
            && journal.Reads == reads && Closed(),"missing or mismatched approval refused before debit scan");
        Check(!Sweep([expected],_ => []) && !Sweep([expected],_ => [PropertyDebitResult.Missing])
            && !Sweep([expected],_ => [PropertyDebitResult.Repeated,PropertyDebitResult.Repeated])
            && Closed(),"partial, missing and extra batch results deny admission");
        Check(!Sweep([expected],batch => { var result = journal.CheckPropertyDebits(batch); batch[0] = default; return result; })
            && Closed(),"mutated batch invalidates exact results");
        Check(!Sweep([expected],batch => { intents.Recover(); return journal.CheckPropertyDebits(batch); })
            && Closed(),"intent generation changed inside batch");
        Check(Sweep([expected],journal.CheckPropertyDebits) && Permitted(front) && !Permitted(stairs)
            && admission.IsPropertyBlocked(buyer),"verified sweep clears paid studio and restores unresolved loft hold");
        Check(Restored() && !admission.Open(buyer,Guid.NewGuid(),500) && !admission.IsPropertyBlocked(peer.SteamId.Value),
            "pending buyer blocked before admission and only unsettled key denied");
        Check(lookup.Lookup(front,out var title) == PropertyLookupStatus.Found
            && lookup.SetCoOwner(owner,front,title,peer.SteamId.Value,PropertyAction.Use,true) && Permitted(front)
            && !Permitted(stairs), "ordinary grant retains cleared access and pending restriction");
        titleTip = Tip(new { Version = 1, Sequence = ++tc, Previous = titleTip, paid.MapId, paid.GroupId,
            Revision = 3, Owner = buyer, World = false, Grants = new[] { new PropertyGrant(peer.SteamId.Value,PropertyAction.Use) } });
        foreach (var replay in new Action[] { intents.Recover, ReplayFunds, () => Check(lookup.TryRecover(),"replay titles") })
        {
            var before = Evidence();
            replay();
            Check(Denied(before,paid,opening) && Exact(), "settlement cache rechecks replayed " + replay.Method.Name);
            Check(before != null && Closed() && !locks.TryRestore(before,Verified) && admission.IsPropertyBlocked(buyer)
                && Restored(), "replay requires fresh continuity and assessment " + replay.Method.Name);
        }
        Check(!Restore(_ => false) && Closed() && admission.IsPropertyBlocked(buyer) && Restored(),
            "failed recheck keeps prior account exclusion");
        var earlier = Evidence();
        Post(held,Settled);
        Check(Denied(earlier,paid,opening) && Exact() && Denied(Evidence(),held,opening),
            "intervening phases break loft hold adjacency but preserve original studio resolution");
        Check(Evidence() != null && Closed() && !Restore(item => item == paid || item == held) && Closed()
            && admission.IsPropertyBlocked(buyer), "settlement never silently releases restored exclusion");
        lookup.Dispose();
        rows.Clear();
    }

    private sealed class FreshDebitReader(IReadOnlyDictionary<string,string> rows,
        Func<IEnumerable<string>> roster, string failReadAt) : ProfileJournal
    {
        internal int Reads { get; private set; }
        internal bool HitFault { get; private set; }

        protected override IEnumerable<string> PropertyAccountDirectories() => roster();

        protected override IEnumerable<string> Files(string directory) =>
            rows.Keys.Where(path => path.StartsWith(directory + "/", StringComparison.Ordinal)
                && path.EndsWith(".json", StringComparison.Ordinal)).Select(path => path[(directory.Length + 1)..]);

        protected override string Read(string path)
        {
            Reads++;
            if (path == failReadAt)
            {
                HitFault = true;
                throw new IOException("independent debit readback interrupted");
            }
            return rows[path];
        }

        protected override void Create(string path, byte[] contents) =>
            throw new InvalidOperationException("The independent debit reader is read-only");
    }
}
