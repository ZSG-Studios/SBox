using static DarkRPNext.PropertyDecision;

public sealed partial class GameManager
{
    private void ExerciseTitleAccess(Connection peer, GameObject stairs, GameObject balcony, GameObject studio)
    {
        var lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        var rows = FileSystem.Data.Rows;
        var count = rows.Count;
        var writes = LocalStore.Writes.Count;
        var buyer = profiles.Get(owner.Id);
        var staff = new Connection { IsHost = true, SteamId = 808 };
        Connection.All.Add(staff);
        PropertyDoorTitle Observe(GameObject target)
        {
            if (lookup.Lookup(target,out var title) != PropertyLookupStatus.Found)
                throw new Exception("missing title access fixture");
            return title;
        }
        var loft = Observe(stairs).Title.Key;
        bool unresolved = true;
        bool Allowed(PropertyKey key) => key != loft || !unresolved;
        Check(!lookup.BindAccessGate(null) && lookup.BindAccessGate(Allowed), "unresolved loft access gate installed");

        PropertyAcquisition Request(GameObject target)
        {
            var title = Observe(target).Title;
            return new(Guid.NewGuid(),title.Key,title.Revision,buyer.Account);
        }
        var request = Request(stairs);
        AcquisitionResult Commit(GameObject target, PropertyAcquisition purchase, Action interrupt = null)
        {
            Time.NowDouble++;
            Scene.Trace.GameObject = target;
            Scene.Trace.HitPosition = new(110);
            using var hold = ReserveAimedProperty(owner);
            if (hold == null) throw new Exception("missing aimed hold");
            var next = sessions[owner.Id].NextRequest;
            var repliesBefore = replies.Count;
            var traces = 0;
            var nested = false;
            var contender = target == stairs ? studio : stairs;
            var competing = Observe(contender);
            Scene.Trace.OnHit = () => { traces++; interrupt?.Invoke(); };
            var result = hold.CommitAcquisition(owner,target,purchase,() =>
            {
                nested = lookup.ReserveVacancy(peer,contender,competing) == null;
                return StillAimingAtProperty(owner,target,hold.Observation,buyer);
            });
            Scene.Trace.OnHit = null;
            Check(traces == 1 && nested && !hold.Valid && sessions[owner.Id].NextRequest == next
                && replies.Count == repliesBefore && LocalStore.Writes.Count == writes,
                "busy writer checks aim once without cooldown, reply or profile mutation");
            return result;
        }

        using (var hold = lookup.ReserveVacancy(owner,stairs,Observe(stairs)))
        {
            Check(hold.CommitAcquisition(peer,stairs,request,() => true) == AcquisitionResult.Rejected
                && hold.CommitAcquisition(owner,balcony,request,() => true) == AcquisitionResult.Rejected && hold.Valid,
                "foreign caller and sibling cannot consume claim");
            Check(hold.CommitAcquisition(owner,stairs,request,null) == AcquisitionResult.Rejected && !hold.Valid,
                "matching attempt requires authorization and consumes claim");
        }
        using (var hold = lookup.ReserveVacancy(owner,stairs,Observe(stairs)))
            Check(hold.CommitAcquisition(owner,stairs,request,() => { hold.Dispose(); return true; })
                == AcquisitionResult.Rejected && rows.Count == count, "withdrawal inside writer prevents title append");
        Check(Commit(stairs,request,() => actor.Health = 0) == AcquisitionResult.Rejected && rows.Count == count,
            "death during final trace rejects acquisition without write");
        actor.Health = 100;
        const string settings = "darkrp/settings.json";
        var original = FileSystem.Data[settings];
        var withdrawals = 0;
        var refused = Commit(stairs,request,() => Permissions.OnNextCheck = () =>
        {
            withdrawals++;
            FileSystem.Data[settings] = """{"MaxProperties":0}""";
            RpConfig.ReloadCommand(staff);
        });
        Check(withdrawals == 1 && RpConfig.Current.MaxProperties == 0 && refused == AcquisitionResult.Rejected
            && rows.Count == count && Observe(stairs).Title.Owner == null,"cap withdrawn during final actor resolution");
        FileSystem.Data[settings] = original;
        RpConfig.ReloadCommand(staff);
        var mapPath = $"darkrp/maps/{loft.MapId}.json";
        var prior = RpConfig.ValidatedSettingsForMap(loft.MapId);
        var rejectedReload = false;
        withdrawals = 0;
        refused = Commit(stairs,request,() => Permissions.OnNextCheck = () =>
        {
            withdrawals++;
            FileSystem.Data[mapPath] = "{";
            rejectedReload = !RpConfig.SelectMap(loft.MapId);
        });
        FileSystem.Data.Remove(mapPath);
        Check(withdrawals == 1 && rejectedReload && prior is { MaxProperties: > 0 }
            && ReferenceEquals(prior,RpConfig.SettingsForMap(loft.MapId))
            && RpConfig.ValidatedSettingsForMap(loft.MapId) == null,
            "malformed same-map selection during actor resolution retains inspection only");
        Check(refused == AcquisitionResult.Rejected && rows.Count == count && Observe(stairs).Title.Owner == null,
            "failed final settings validation prevents title append");
        Check(RpConfig.SelectMap(loft.MapId) && RpConfig.ValidatedSettingsForMap(loft.MapId) != null,
            "fresh map validation before acquisition retry");
        Check(Commit(stairs,request) == AcquisitionResult.Committed && rows.Count == count + 1,
            "fresh hold retries same transaction at exact reach");
        Check(Commit(studio,Request(studio)) == AcquisitionResult.Committed && rows.Count == count + 2,
            "independent studio acquisition while loft unresolved");
        count += 2;
        bool Grant(bool allow) => lookup.SetCoOwner(owner,stairs,Observe(stairs),peer.SteamId.Value,PropertyAction.Use,allow);
        PropertyDecision Access(Connection who, PropertyAction action, bool admin = false) =>
            lookup.Check(who,balcony,Observe(balcony),action,admin);
        Check(Access(owner,PropertyAction.Use) == Denied && Access(staff,PropertyAction.Lock,true) == Denied
            && !Grant(true) && rows.Count == count && lookup.Check(owner,studio,Observe(studio),PropertyAction.Use) == Owner,
            "unresolved loft blocks owner, override and grant but not studio");
        unresolved = false;
        Check(Access(owner,PropertyAction.Lock) == Owner && Access(staff,PropertyAction.Lock,true) == StaffOverride
            && Grant(true) && rows.Count == count + 1 && Access(peer,PropertyAction.Use) == CoOwner,
            "settled key restores owner, explicit override and grant");
        count++;
        unresolved = true;
        Check(lookup.TryRecover() && Access(peer,PropertyAction.Use) == Denied && Access(owner,PropertyAction.Grant) == Denied
            && !Grant(false) && rows.Count == count, "replay cannot clear pending gate or revoke existing grant");
        unresolved = false;
        Check(Access(peer,PropertyAction.Use) == CoOwner, "settlement restores original grant");

        var deniedNested = false;
        lookup.BindAccessGate(_ => deniedNested = Access(peer,PropertyAction.Use) == Denied);
        Check(Access(owner,PropertyAction.Lock) == Owner && deniedNested, "gate recursion cannot authorize nested use");
        void Interrupt(Func<bool> change, string label)
        {
            var calls = 0;
            lookup.BindAccessGate(_ => ++calls == 1 || change());
            Check(!Grant(false) && calls == 2 && rows.Count == count, label);
        }
        Interrupt(() => false,"second gate check rejects revoke");
        Interrupt(() => throw new Exception("gate fault"),"gate fault leaves grant unchanged");
        Interrupt(() => lookup.BindAccessGate(Allowed),"gate replacement invalidates in-flight grant change");
        Interrupt(() => { Connection.All.Remove(owner); return true; },"disconnect before grant append");
        Connection.All.Add(owner);
        lookup.BindAccessGate(Allowed);
        Check(Access(peer,PropertyAction.Use) == CoOwner && Grant(false) && rows.Count == count + 1
            && Access(peer,PropertyAction.Use) == Denied && LocalStore.Writes.Count == writes,
            "fresh grant retry succeeds once without profile changes");
        ExerciseDoorInteraction(lookup, stairs, balcony, peer, Grant);
        lookup.Dispose();
        Check(!lookup.BindAccessGate(Allowed), "disposed lookup rejects access gate");
        Connection.All.Remove(staff);
    }
}
