using System.Security.Cryptography;
using System.Text.Json;

public sealed partial class GameManager
{
    public GameManager() { }
    private GameManager(Scene scene, TestJournal ledger)
    {
        Scene = scene;
        profiles = new Profiles(ledger);
    }

    private void ExercisePurchaseStart(Connection host, GameObject target, GameObject sibling, TestJournal ledger = null)
    {
        const string path = "darkrp/property-prices/drn.old-town.json";
        var data = FileSystem.Data;
        var original = data[path];
        data[path] = """{"clocklane.loft":{"Price":500}}""";
        PropertyBindings.RefreshCommand(host);
        var key = new PropertyKey("drn.old-town","clocklane.loft");
        var tip = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            Version = 3, Sequence = 1, Previous = Array.Empty<byte>(), key.MapId, key.GroupId, Revision = 1,
            Owner = (long?)null, World = false, Grants = Array.Empty<PropertyGrant>() }));
        foreach (var retire in new[] { false,true })
        {
            if (ledger != null && !retire) continue;
            var caller = new Connection { SteamId = retire ? 3201 : 3202 };
            Connection.All.Add(caller);
            additionalPlayers[caller] = new Actor();
            Check(OpenProfile(caller) && data.Rows.Count == 0,"fresh purchase fixture");
            var buyer = profiles.Get(caller.Id);
            var opening = new AccountPosition(buyer.Account,0,500,Guid.Empty);
            Connection contender = null;
            AccountPosition[] openings = [opening];
            if (retire && ledger == null)
            {
                contender = new Connection { SteamId = 3203 };
                Connection.All.Add(contender);
                additionalPlayers[contender] = new Actor();
                Check(OpenProfile(contender) && profiles.Get(contender.Id).Balance == 500, "second funded buyer admitted");
                openings = [opening, new(3203,0,500,Guid.Empty)];
            }
            var writes = LocalStore.Writes.Count;
            var lookup = new PropertyTitleLookup(Scene);
            ((ISceneStartup)lookup).OnHostInitialize();
            var titles = lookup.RecoveryJournal;
            Check(titles.ProvisionVacant(titles.ObserveMissing(key)),"purchase vacancy");
            var intents = new PropertyIntentStore();
            var funds = new PropertyFundsStore();
            intents.Recover();
            funds.Recover(openings,[]);
            var evidence = PropertyContinuitySet.Create(intents,titles,funds,
                PropertyIntentJournal.ContinuityMatch.Compare(intents,0,[],true),
                PropertyJournal.ContinuityMatch.Compare(titles,1,tip,false),
                PropertyFundsJournal.ContinuityMatch.Compare(funds,0,[],true));
            Guid Offer()
            {
                Scene.Trace.GameObject = target;
                Scene.Trace.HitPosition = new(100);
                Time.NowDouble++;
                Check(TryQuoteProperty(caller,out var code,out var price) && price == 500,"purchase offer");
                Time.NowDouble++;
                return code;
            }
            if (!retire)
            {
                Scene.Trace.GameObject = target;
                Scene.Trace.HitPosition = new(100);
                Time.NowDouble++;
                Check(RpConfig.Current is { MaxProperties: > 0 } && RpConfig.ActiveMapSettings == null
                    && RpConfig.SettingsForMap(key.MapId) == null && ReserveAimedProperty(caller) == null,
                    "base-only settings cannot reserve an otherwise eligible vacancy");
                Time.NowDouble++;
                Check(RpConfig.SelectMap("4100000001") && RpConfig.Current.MaxProperties > 0
                    && RpConfig.SettingsForMap(key.MapId) == null && ReserveAimedProperty(caller) == null,
                    "positive cap for another map cannot authorize this title");
                CheckMapSelection();
                const string mapPath = "darkrp/maps/drn.old-town.json";
                foreach (var broken in new[] { mapPath, path })
                {
                    var settings = RpConfig.Current;
                    var priceFile = data[path];
                    Time.NowDouble++;
                    using (var prior = ReserveAimedProperty(caller))
                    {
                        Check(prior != null, "fresh reservation before rejected refresh " + broken);
                        Scene.Trace.OnHit = () =>
                        {
                            Scene.Trace.OnHit = null;
                            data[broken] = "{";
                            if (broken == mapPath) Check(!RpConfig.SelectMap(key.MapId), "invalid same-map settings refused");
                            else PropertyBindings.RefreshCommand(host);
                        };
                        Check(!StillAimingAtProperty(caller,target,prior.Observation,buyer) && Scene.Trace.OnHit == null,
                            "rejected refresh inside final trace closes aim " + broken);
                        Check(!StillAimingAtProperty(caller,target,prior.Observation,buyer),
                            "retained inspection snapshot cannot authorize final aim " + broken);
                    }
                    Time.NowDouble++;
                    Check(ReferenceEquals(settings,RpConfig.SettingsForMap(key.MapId))
                        && lookup.Lookup(target,out var readable) == PropertyLookupStatus.Found
                        && readable.Price == 500 && readable.Title.Key == key && ReserveAimedProperty(caller) == null,
                        "same-map failure preserves inspection but blocks uncontended reservation " + broken);
                    data.Remove(mapPath);
                    data[path] = priceFile;
                    if (broken == mapPath) Check(RpConfig.SelectMap(key.MapId), "same-map settings retry");
                    else PropertyBindings.RefreshCommand(host);
                    Time.NowDouble++;
                    using var retry = ReserveAimedProperty(caller);
                    Check(retry != null && StillAimingAtProperty(caller,target,retry.Observation,buyer)
                        && data.Rows.Count == 1 && LocalStore.Writes.Count == writes && buyer.Balance == 500,
                        "valid retry restores fresh hold and aim without mutation " + broken);
                }
                var match = RpConfig.SettingsForMap(key.MapId);
                Time.NowDouble++;
                using var hold = ReserveAimedProperty(caller);
                Check(match != null && ReferenceEquals(match, RpConfig.Current) && hold != null && hold.IsCurrent(caller,target)
                    && StillAimingAtProperty(caller,target,hold.Observation,buyer), "matching selected map permits current aimed hold");
                Check(RpConfig.SelectMap("4100000001") && !hold.IsCurrent(caller,target)
                    && !StillAimingAtProperty(caller,target,hold.Observation,buyer), "map switch invalidates existing claim and final aim");
                Check(RpConfig.SelectMap(key.MapId) && !ReferenceEquals(match,RpConfig.SettingsForMap(key.MapId))
                    && !hold.IsCurrent(caller,target) && data.Rows.Count == 1 && LocalStore.Writes.Count == writes,
                    "return to matching map requires fresh reservation without title or balance change");
            }
            var code = Offer();
            PropertyPurchase purchase = null;
            PropertyStart Begin(Guid token, Func<PropertyIntent,AccountPosition,Guid,bool> approve,
                Func<PropertyIntent,Guid,bool> retirement) =>
                BeginPropertyPurchase(caller,token,intents,funds,evidence,approve,retirement,out purchase);
            bool Clean() => purchase == null && data.Rows.Count == 1 && !profiles.IsPropertyBlocked(buyer.Account);
            Check(Begin(code,(_,_,_) => true,null) == PropertyStart.Denied && Clean(),
                "absent retirement callback blocks before approval");
            Check(Begin(Guid.NewGuid(),(_,_,_) => true,(_,_) => true) == PropertyStart.Denied && Clean(),
                "unknown confirmation cannot start purchase");
            var called = false;
            Check(Begin(code,(_,_,_) => { called = true; return false; },(_,_) => true) == PropertyStart.Denied
                && called && Clean() && Begin(code,(_,_,_) => true,(_,_) => true) == PropertyStart.Denied && Clean(),
                "refused approval consumes consent and releases pre-write exclusion");
            code = Offer();
            Check(Begin(code,(_,_,_) => { Scene.Trace.GameObject = sibling; return true; },(_,_) => true)
                == PropertyStart.Denied && Clean(),"sibling target during approval aborts before append");
            code = Offer();
            Guid rivalCode = default;
            if (contender != null)
            {
                Time.NowDouble++;
                Check(TryQuoteProperty(contender,out rivalCode,out var price) && price == 500 && rivalCode != code,
                    "both buyers quote same vacancy before approval");
                Time.NowDouble++;
            }
            var terms = sessions[caller.Id].PropertyOffer.Terms;
            Guid posting = default;
            bool exact = false, retired = false;
            var result = Begin(code,(candidate,before,id) =>
            {
                if (contender != null)
                {
                    var rivalApproved = false;
                    var rival = BeginPropertyPurchase(contender,rivalCode,intents,funds,evidence,
                        (_,_,_) => rivalApproved = true,(_,_) => true,out var second);
                    Check(rival == PropertyStart.Denied && second == null && !rivalApproved
                        && !profiles.IsPropertyBlocked(3203) && data.Rows.Count == 1,
                        "competing purchase inside first approval cannot append or reserve funds");
                }
                posting = id;
                exact = candidate == terms && before == opening && id != Guid.Empty && id != terms.TransactionId
                    && profiles.IsPropertyBlocked(buyer.Account) && data.Rows.Count == 1
                    && Begin(code,(_,_,_) => true,(_,_) => true) == PropertyStart.Denied;
                return true;
            },(candidate,id) =>
            {
                retired = candidate == terms && id == posting && data.Rows.Count == 2
                    && intents.Status(terms) == PropertyIntentResult.AlreadyRecorded && funds.Balance(buyer.Account)?.Holds == 0;
                return retire;
            });
            Check(exact && retired && profiles.IsPropertyBlocked(buyer.Account) && ReferenceEquals(buyer,profiles.Get(caller.Id))
                && LocalStore.Writes.Count == writes,"exact approval, intent and retirement order without profile charge");
            if (retire)
            {
                Check(result == PropertyStart.Held && purchase.Terms == terms && purchase.Buyer == buyer
                    && purchase.Vacancy.IsCurrent(caller,target) && purchase.HeldBoundary.IsCurrent
                    && data.Rows.Count == 3,"successful start retains current vacancy and durable hold");
                if (ledger != null)
                {
                    ExerciseSettlement(caller,target,lookup,intents,funds,purchase,tip,posting,ledger);
                    additionalPlayers.Remove(caller);
                    Connection.All.Remove(caller);
                    lookup.Dispose();
                    data.Rows.Clear();
                    continue;
                }
                purchase.Dispose();
                Check(!purchase.Vacancy.Valid && profiles.IsPropertyBlocked(buyer.Account),"claim disposal never releases funds");
            }
            else Check(result == PropertyStart.RecoveryRequired && purchase == null && data.Rows.Count == 2,
                "failed retirement keeps intent and account block without a funding write");
            intents.Recover();
            funds.Recover(openings,[]);
            if (contender != null)
            {
                Check(BeginPropertyPurchase(contender,rivalCode,intents,funds,evidence,(_,_,_) => true,(_,_) => true,
                    out var replay) == PropertyStart.Denied && replay == null && data.Rows.Count == 3
                    && funds.Balance(3203) is { Holds:0, Spendable:500 } && !profiles.IsPropertyBlocked(3203)
                    && profiles.Get(contender.Id).Balance == 500 && LocalStore.Writes.Count == writes,
                    "recovered first hold rejects stale competing confirmation without charging second buyer");
                CloseProfile(contender);
                additionalPlayers.Remove(contender);
                Connection.All.Remove(contender);
            }
            Check(intents.Status(terms) == PropertyIntentResult.AlreadyRecorded
                && funds.Balance(buyer.Account) is { Posted:500 } balance && balance.Holds == (retire ? 1 : 0)
                && balance.Spendable == (retire ? 0 : 500) && titles.Find(key).Owner == null
                && profiles.IsPropertyBlocked(buyer.Account),"restart preserves hold state without title or profile mutation");
            CloseProfile(caller);
            additionalPlayers.Remove(caller);
            Connection.All.Remove(caller);
            lookup.Dispose();
            data.Rows.Clear();
        }
        data[path] = original;
        PropertyBindings.RefreshCommand(host);
    }

    private void ExerciseSettlement(Connection caller, GameObject target, PropertyTitleLookup lookup,
        PropertyIntentStore intents, PropertyFundsStore funds, PropertyPurchase purchase, byte[] vacancyTip,
        Guid holdId, TestJournal ledger)
    {
        static byte[] Tip(object row) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(row));
        var terms = purchase.Terms;
        var block = purchase.Block;
        var before = new AccountPosition(terms.Buyer,0,500,Guid.Empty);
        var held = new AccountPosition(terms.Buyer,1,500,holdId);
        var approved = new PropertyDebit(before,terms.TransactionId,Guid.NewGuid(),500);
        var titles = lookup.RecoveryJournal;
        var locks = new PropertyRecoveryLocks(profiles,lookup,intents,funds);
        var intentTip = Tip(new { Version = 1, Sequence = 1, Previous = Array.Empty<byte>(), Intent = terms });
        var titleTip = Tip(new { Version = 2, Sequence = 2, Previous = vacancyTip, terms.MapId, terms.GroupId,
            Revision = 2, Owner = terms.Buyer, World = false, Grants = Array.Empty<PropertyGrant>(), terms.TransactionId });
        var holdTip = Tip(new { Version = 1, Sequence = 1, Previous = Array.Empty<byte>(), Terms = terms,
            State = PropertyFundsState.Held, Posting = holdId, Before = before, After = held,
            Title = (PropertyTitleReceipt?)null, CancellationFinal = false });
        var settleTip = Tip(new { Version = 1, Sequence = 2, Previous = holdTip, Terms = terms,
            State = PropertyFundsState.Settled, Posting = approved.PostingId, Before = held,
            After = new AccountPosition(terms.Buyer,2,0,approved.PostingId),
            Title = PropertyTitleReceipt.From(terms), CancellationFinal = false });
        PropertyContinuitySet Evidence(bool settled) => PropertyContinuitySet.Create(intents,titles,funds,
            PropertyIntentJournal.ContinuityMatch.Compare(intents,1,intentTip),
            PropertyJournal.ContinuityMatch.Compare(titles,2,titleTip),
            PropertyFundsJournal.ContinuityMatch.Compare(funds,settled ? 2 : 1,settled ? settleTip : holdTip));
        bool Access(PropertyDecision decision) => lookup.Lookup(target,out var door) == PropertyLookupStatus.Found
            && door.Title.Owner == terms.Buyer && lookup.Check(caller,target,door,PropertyAction.Use) == decision;
        Check(CommitHeldProperty(caller,purchase,locks) && !purchase.Vacancy.Valid
            && Access(PropertyDecision.Denied) && profiles.HoldsPropertyBlock(block),"title acquired under closed gate");
        var checkpoint = Evidence(false);
        Check(checkpoint != null && !locks.TrySettleHeld(checkpoint,terms,block,approved with { PostingId = holdId })
            && !locks.TrySettleHeld(checkpoint,terms,block,approved with { Price = 499 })
            && !locks.TrySettleHeld(checkpoint,terms,block,approved with { Before = before with { Balance = 501 } })
            && !locks.TrySettleHeld(checkpoint,terms,new(terms.Buyer,terms.TransactionId,false,before),approved)
            && Access(PropertyDecision.Denied),"settlement rejects hold reuse, changed price, position and copied exclusion");
        Check(locks.TrySettleHeld(checkpoint,terms,block,approved) && profiles.HoldsPropertyBlock(block)
            && !locks.TrySettleHeld(checkpoint,terms,block,approved) && Access(PropertyDecision.Denied)
            && ledger.Data.Count == 1 && funds.Balance(terms.Buyer) is { Posted:0, Holds:0 },
            "settlement consumes hold exactly once and leaves profile untouched");
        var settled = Evidence(true);
        Check(settled != null && !locks.TryFinishPurchase(checkpoint,terms,block,approved,ledger.CheckPropertyDebit)
            && !locks.TryFinishPurchase(settled,terms,block,approved with { PostingId = Guid.NewGuid() },ledger.CheckPropertyDebit)
            && ledger.Data.Count == 1,"stale checkpoint and switched settlement ID cannot post");
        Check(!locks.TryFinishPurchase(settled,terms,block,approved,_ => throw new System.IO.IOException())
            && profiles.HoldsPropertyBlock(block) && Access(PropertyDecision.Denied)
            && ledger.Data.Count == 2 && profiles.Get(caller.Id) is { Sequence:1, Balance:0 } posted
            && posted.Receipt == approved.PostingId,"lost independent readback keeps gate and exclusion after debit");
        Check(locks.TryFinishPurchase(settled,terms,block,approved,ledger.CheckPropertyDebit)
            && !locks.TryFinishPurchase(settled,terms,block,approved,ledger.CheckPropertyDebit)
            && !profiles.IsPropertyBlocked(terms.Buyer) && ledger.Data.Count == 2 && Access(PropertyDecision.Denied),
            "exact retry releases once without duplicate or premature title access");
        Check(!locks.TryRestoreVerified(settled,[],ledger.CheckPropertyDebits) && Access(PropertyDecision.Denied)
            && locks.TryRestoreVerified(settled,[approved],ledger.CheckPropertyDebits) && Access(PropertyDecision.Owner),
            "only full approved manifest opens paid title");
        CloseProfile(caller);
        var cold = new TestJournal { PropertyRoster = ledger.PropertyRoster };
        foreach (var pair in ledger.Data) cold.Data.Add(pair.Key,pair.Value);
        var reopened = new Profiles(cold);
        intents = new PropertyIntentStore();
        intents.Recover();
        funds = new PropertyFundsStore();
        funds.Recover([before],[]);
        Check(lookup.TryRecover() && Access(PropertyDecision.Denied),"title replay closes previous authorization");
        lookup.Dispose();
        lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        titles = lookup.RecoveryJournal;
        locks = new PropertyRecoveryLocks(reopened,lookup,intents,funds);
        Check(!locks.TryRestoreVerified(settled,[approved],cold.CheckPropertyDebits) && Access(PropertyDecision.Denied)
            && locks.TryRestoreVerified(Evidence(true),[approved],cold.CheckPropertyDebits) && Access(PropertyDecision.Owner)
            && reopened.Open(terms.Buyer,caller.Id,500) && reopened.Get(caller.Id) is { Balance:0, Sequence:1 } row
            && row.Receipt == approved.PostingId && cold.Data.Count == 2,"cold profile and journals reopen one exact debit");
        var expected = new AccountPosition(terms.Buyer,1,0,approved.PostingId);
        bool Restore(ProfileJournal writer, AccountPosition[] roster, PropertyDebit[] debits) =>
            locks.TryRestoreInstallation(Evidence(true),writer,roster,debits);
        Check(!Restore(cold,[expected],[approved]) && Access(PropertyDecision.Denied),
            "installation restore requires paused admission without attached profiles");
        reopened.Close(terms.Buyer,caller.Id);
        Check(!Restore(ledger,[expected],[approved]) && !Restore(null,[expected],[approved])
            && !Restore(cold,null,[approved]) && !Restore(cold,[expected],null)
            && !Restore(cold,[expected],[]) && Access(PropertyDecision.Denied),
            "identical foreign store and incomplete settlement manifest fail closed");
        Check(!Restore(cold,[],[approved]) && !Restore(cold,[expected,expected],[approved])
            && !Restore(cold,[expected with { Receipt = holdId }],[approved])
            && !Restore(cold,[expected],[approved with { Price = 499 }])
            && Access(PropertyDecision.Denied),"wrong roster, receipt or debit cannot admit");
        Check(Restore(cold,[expected],[approved]) && Access(PropertyDecision.Owner),
            "same paused writer and exact approved posting reopen title");
        var initialRoster = cold.PropertyRoster;
        cold.PropertyRoster = () => { intents.Recover(); return initialRoster(); };
        Check(!Restore(cold,[expected],[approved]) && Access(PropertyDecision.Denied),
            "intent replay inside roster enumeration invalidates admission");
        cold.PropertyRoster = initialRoster;
        Check(Restore(cold,[expected],[approved]) && Access(PropertyDecision.Owner),"fresh installation checkpoint retry");

        // A second well-formed profile posting with no corresponding settlement is not approved.
        const long extra = 3210;
        var session = Guid.NewGuid();
        var orphan = new PropertyDebit(new(extra,0,100,Guid.Empty),Guid.NewGuid(),Guid.NewGuid(),20);
        Check(reopened.Open(extra,session,100),"independent extra account");
        cold.PropertyRoster = () => [terms.Buyer.ToString(),extra.ToString()];
        Check(reopened.TryBeginProperty(session,reopened.Get(session),orphan.TransactionId,out var token)
            && reopened.PostPropertyDebit(token,orphan) == PropertyDebitResult.Applied && reopened.TryReleaseProperty(token),
            "extra debit exists only in profile journal");
        reopened.Close(extra,session);
        AccountPosition[] both = [new(extra,1,80,orphan.PostingId),expected];
        Check(!Restore(cold,[expected],[approved]) && !Restore(cold,both,[approved])
            && !Restore(cold,both,[approved,orphan]) && Access(PropertyDecision.Denied)
            && cold.Data.Count == 4,"unknown extra debit denied even with exact positions or invented approval");
        lookup.Dispose();
    }
}
