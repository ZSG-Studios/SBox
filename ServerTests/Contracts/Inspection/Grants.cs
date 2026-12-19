using System.IO;

static class RealTime { internal static double NowDouble = 100; }
static class Permissions
{
    internal const string Admin = "admin";
    internal static Action OnNextCheck;
    internal static bool Has(Connection actor, string permission)
    {
        var callback = OnNextCheck;
        OnNextCheck = null;
        callback?.Invoke();
        return actor.IsHost;
    }
}

namespace Sandbox
{
    sealed partial class MemoryData
    {
        internal readonly Dictionary<string,MemoryStream> Rows = new();
        internal IEnumerable<string> FindFile(string directory, string pattern, bool recursive) =>
            Rows.Keys.Where(p => p.StartsWith(directory + "/")).Select(p => Path.GetFileName(p));
        internal Func<MemoryStream> CreateStream { get; set; } = () => new MemoryStream();
        internal string FailedReadback { get; set; }
        internal Action<string> BeforeRead { get; set; }
        internal byte[] ReadAllBytes(string path)
        {
            BeforeRead?.Invoke(path);
            return path == FailedReadback ? throw new IOException("readback interrupted") : Rows[path].ToArray();
        }
        internal Stream OpenWrite(string path, FileMode mode)
        {
            if (mode != FileMode.CreateNew) throw new IOException("Expected create-only journal row");
            var stream = CreateStream();
            Rows.Add(path, stream);
            return stream;
        }
    }
}

public sealed partial class GameManager
{
    private void ExerciseGrants(GameObject door, GameObject balcony, Connection peer)
    {
        var seed = new LocalPropertyJournal(_ => default);
        seed.Recover();
        Check(seed.Initialize(new PropertyKey("drn.old-town", "clocklane.loft"), owner.SteamId.Value), "seed owned loft");
        var lookup = new PropertyTitleLookup(Scene);
        ((ISceneStartup)lookup).OnHostInitialize();
        Check(!FileSystem.Data.FileExists(PropertySharingConfig.Path) && lookup.CanGrant(PropertyAction.Use)
            && lookup.CanGrant(PropertyAction.Lock), "missing sharing file permits both grant types");
        additionalPlayers[peer] = new Actor();
        var account = peer.SteamId.Value.ToString();
        var rows = FileSystem.Data.Rows;
        const string updated = "Property access updated.";
        const string stale = "No matching access request.";
        const string failed = "Access change unconfirmed. Check the current title before retrying.";
        const string absent = "The recipient must be online for a new grant.";
        string Invoke(Connection caller, GameObject target, Action send)
        {
            Time.NowDouble += 0.5;
            Scene.Trace.HitPosition = new(100);
            Scene.Trace.GameObject = target;
            Rpc.Caller = caller;
            var before = replies.Count;
            send();
            if (replies.Count != before + 1 || recipients.Last() != (caller, caller.Id) || Rpc.Recipient != null)
                throw new Exception("Expected one private access reply");
            return replies.Last().Split(" | ").Last();
        }
        string Preview(string right = "use", string change = "grant")
        {
            var before = rows.Count;
            var text = Invoke(owner, door, () => PreviewAccess(account, right, change));
            var code = accessChanges[owner.Id].Code.ToString("N");
            if (rows.Count != before || text != $"clocklane.loft — {change} {right} for {account}? Aim at this door and enter rp_access_confirm {code} within 30 seconds.")
                throw new Exception("Expected read-only preview with exact terms");
            return code;
        }
        string Confirm(string code, GameObject target = null) =>
            Invoke(owner, target ?? door, () => ConfirmAccess(code));
        bool Has(PropertyAction right) =>
            lookup.Lookup(balcony, out var current) == PropertyLookupStatus.Found &&
            lookup.Check(peer, balcony, current, right) == PropertyDecision.CoOwner;
        Check(Invoke(peer, door, () => PreviewAccess("76561198000000303", "use", "grant"))
            == "Only the current property owner can change access.", "non-owner denied");
        string Mine(Connection caller) => Invoke(caller, door, InspectMyPropertyRights);
        const string unavailable = "Property rights unavailable.";
        Check(Mine(owner) == "Your rights — Use: yes · Lock: yes"
            && Mine(peer) == "Your rights — Use: no · Lock: no", "private self rights omit account and title identifiers");
        const string invalidPage = "No such property access page.";
        const string deniedList = "Property access list unavailable.";
        string ListPage(Connection caller, int page) =>
            Invoke(caller, door, () => BrowsePropertyAccess(page));
        Check(ListPage(owner, 1) == "No shared access for this property." && ListPage(owner, 2) == invalidPage
            && rows.Count == 1, "empty access list has only one private page");
        var old = Preview();
        var code = Preview();
        Check(Confirm(old) == stale && Confirm("invalid") == stale, "superseded and malformed codes");
        Check(Invoke(peer, door, () => ConfirmAccess(code)) == stale, "other caller cannot consume owner code");
        Check(Confirm(code, balcony) == failed && Confirm(code) == stale, "different door in same group consumes failed confirmation");
        code = Preview();
        Check(lookup.TryRecover() && Confirm(code) == failed, "replayed title invalidates observation");
        code = Preview();
        RealTime.NowDouble += 30;
        Check(Confirm(code) == failed, "exclusive 30-second deadline");
        code = Preview();
        CloseProfile(owner);
        Check(OpenProfile(owner) && Confirm(code) == failed, "new profile session invalidates code");
        code = Preview();
        Connection.All.Remove(peer);
        Check(Confirm(code) == failed && Invoke(owner, door, () => PreviewAccess(account, "use", "grant")) == absent
            && rows.Count == 1, "recipient must be present at preview and confirmation");
        Connection.All.Add(peer);
        code = Preview();
        RealTime.NowDouble += 29.999;
        Check(Confirm(code) == updated && Confirm(code) == stale && rows.Count == 2
            && Has(PropertyAction.Use) && !Has(PropertyAction.Lock), "one grant just before expiry across group");
        Check(Mine(peer) == "Your rights — Use: yes · Lock: no" && rows.Count == 2, "self rights show only granted Use");
        Check(Confirm(Preview("lock")) == updated && Has(PropertyAction.Lock) && rows.Count == 3, "independent lock grant");
        CloseProfile(peer);
        Connection.All.Remove(peer);
        Check(Confirm(Preview("use", "revoke")) == updated && rows.Count == 4, "offline revocation");
        additionalPlayers.Remove(peer);
        peer = new Connection { SteamId = peer.SteamId };
        additionalPlayers[peer] = new Actor();
        Connection.All.Add(peer);
        Check(OpenProfile(peer) && lookup.TryRecover() && !Has(PropertyAction.Use) && Has(PropertyAction.Lock),
            "recovered group rights after reconnect");
        code = Preview();
        Check(lookup.Lookup(door, out var observed) == PropertyLookupStatus.Found
            && lookup.SetCoOwner(owner, door, observed, peer.SteamId.Value, PropertyAction.Lock, false),
            "independent title revision");
        Check(!lookup.TryReadMyRights(peer, door, observed, out var use, out var canLock) && !use && !canLock,
            "self rights refuse stale title after revocation");
        Check(Confirm(code) == failed && rows.Count == 5 && !Has(PropertyAction.Use) && !Has(PropertyAction.Lock),
            "stale confirmation cannot overwrite changed title");

        void Restart(string policy)
        {
            lookup.Dispose();
            FileSystem.Data[PropertySharingConfig.Path] = policy;
            lookup = new PropertyTitleLookup(Scene);
            ((ISceneStartup)lookup).OnHostInitialize();
        }
        bool Change(PropertyAction right, bool allow) =>
            lookup.Lookup(door, out var title) == PropertyLookupStatus.Found
            && lookup.SetCoOwner(owner, door, title, peer.SteamId.Value, right, allow);
        Restart("""{"AllowUseGrants":false}""");
        Check(!lookup.CanGrant(PropertyAction.Use) && !Change(PropertyAction.Use, true) && rows.Count == 5
            && Change(PropertyAction.Lock, true) && Has(PropertyAction.Lock), "sharing blocks Use only at final grant");
        Restart("""{"AllowLockGrants":false}""");
        const string disabled = "New grants for this permission are disabled. Existing access can still be revoked.";
        Check(Invoke(owner, door, () => PreviewAccess(account, "lock", "grant")) == disabled
            && !accessChanges.ContainsKey(owner.Id) && rows.Count == 6 && Has(PropertyAction.Lock),
            "opted-out Lock grant denied before quote without disturbing existing access");
        Check(Confirm(Preview("lock", "revoke")) == updated && !Has(PropertyAction.Lock)
            && !Change(PropertyAction.Lock, true) && rows.Count == 7 && Change(PropertyAction.Use, true),
            "sharing preserves existing Lock and allows revocation while blocking new Lock");
        Restart("""{"AllowUseGrants":1}""");
        Check(!lookup.CanGrant(PropertyAction.Use) && !lookup.CanGrant(PropertyAction.Lock)
            && Has(PropertyAction.Use) && Change(PropertyAction.Use, false) && !Has(PropertyAction.Use)
            && !Change(PropertyAction.Use, true) && rows.Count == 9, "invalid sharing policy permits only revocation");
        Restart("{}");
        var original = Preview();
        Scene.Trace.Hit = false;
        var miss = Invoke(owner, door, () => PreviewAccess(account, "lock", "grant"));
        Scene.Trace.Hit = true;
        Check(miss == "Aim directly at a nearby marked property door." && rows.Count == 9,
            "missed replacement preview gives private guidance without writing");
        var result = Confirm(original);
        var afterOldCode = rows.Count;
        var retainedUse = Has(PropertyAction.Use);
        var fresh = Preview("lock");
        Scene.Trace.Hit = false;
        var otherMiss = Invoke(peer, door, () => PreviewAccess(owner.SteamId.Value.ToString(), "use", "grant"));
        Scene.Trace.Hit = true;
        Check(otherMiss == miss && rows.Count == afterOldCode && accessChanges[owner.Id].Code.ToString("N") == fresh,
            "unrelated caller miss leaves owner preview intact");
        Check(Confirm(fresh) == updated && Has(PropertyAction.Lock) && rows.Count == afterOldCode + 1,
            "deliberate new Lock preview succeeds after miss");
        Check(result == stale && afterOldCode == 9 && !retainedUse && !Has(PropertyAction.Use),
            $"missed replacement must retire original access code (got {result}, rows {afterOldCode})");
        // Add four lower accounts out of order. Both rights for one recipient share one row.
        const long first = 76561198000000101;
        foreach (var (offset, right) in new[] { (3, PropertyAction.Use), (0, PropertyAction.Use),
            (2, PropertyAction.Use), (1, PropertyAction.Use), (3, PropertyAction.Lock) })
        {
            Check(lookup.Lookup(door, out var title) == PropertyLookupStatus.Found
                && lookup.SetCoOwner(owner, door, title, first + offset, right, true), "seed access list right");
        }
        var snapshot = rows.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        var pending = Preview("lock", "revoke");
        Check(ListPage(owner, 1) == $"Property access 1/2\n{first} — Use\n{first+1} — Use\n{first+2} — Use\n{first+3} — Use + Lock"
            && ListPage(owner, 2) == $"Property access 2/2\n{account} — Lock",
            "owner access list sorts accounts and groups both rights at fourth row");
        Check(ListPage(peer, 1) == deniedList && ListPage(peer, 3) == deniedList,
            "co-owner cannot read access list or infer page count");
        Check(ListPage(owner, 0) == invalidPage && ListPage(owner, 3) == invalidPage && ListPage(owner, int.MaxValue) == invalidPage
            && accessChanges[owner.Id].Code.ToString("N") == pending, "access list boundaries preserve pending revoke");
        Restart("""{"ShowAccessList":false}""");
        Check(ListPage(owner, 1) == deniedList && Has(PropertyAction.Lock) && lookup.CanGrant(PropertyAction.Use),
            "disabled access list hides owner page without changing rights");
        Check(Mine(peer) == "Your rights — Use: no · Lock: yes", "self rights independent of owner list setting");
        Check(lookup.BindAccessGate(_ => false) && Mine(peer) == unavailable, "blocked title hides self rights");
        Restart("""{"ShowMyRights":false}""");
        Check(Mine(owner) == unavailable && Mine(peer) == unavailable && Has(PropertyAction.Lock),
            "disabled self rights hide both replies without withdrawing Lock");
        Check(rows.Count == snapshot.Count && snapshot.All(pair => rows[pair.Key].ToArray().SequenceEqual(pair.Value)),
            "access list leaves journal bytes unchanged");
        FileSystem.Data.Remove(PropertySharingConfig.Path);
    }
}
