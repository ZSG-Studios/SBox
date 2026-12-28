using DarkRPNext;
using static DarkRPNext.PropertyDecision;
using static DarkRPNext.PropertyAction;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
int checks = 0;
void Check( bool ok, string name )
{
	if ( !ok ) throw new InvalidOperationException( name );
	checks++;
}

var sessions = new Dictionary<Guid, PropertyActor>();
Guid Connect( long id, bool staff = false )
{
	var session = Guid.NewGuid();
	sessions.Add( session, new( id, staff ) );
	return session;
}
PropertyActor Resolve( Guid session ) => sessions.GetValueOrDefault( session );

var owner = Connect( 10 );
var peer = Connect( 20 );
var staff = Connect( 30, true );
var property = new PropertyAccess( 10, Resolve );
var world = new PropertyAccess( null, Resolve );
var initial = property.Title;
Check( property.Check( initial, owner, Use ) == Owner, "owner" );
Check( property.Check( initial, peer, Use ) == Denied && property.Check( initial, peer, Use, true ) == Denied, "stranger" );
Check( property.Check( initial, staff, Use ) == Denied && property.Check( initial, staff, Use, true ) == StaffOverride, "explicit staff use" );
Check( !property.SetCoOwner( initial, staff, 20, Use, true ), "staff cannot grant" );
Check( !property.SetCoOwner( initial, owner, 10, Use, true ) && !property.SetCoOwner( initial, owner, 0, Use, true ), "invalid recipients" );
Check( property.SetCoOwner( initial, owner, 20, Use, true ) && property.Check( initial, peer, Use ) == CoOwner, "explicit co-owner" );
Check( !property.SetCoOwner( initial, peer, 30, Use, true ), "no regrant" );
Check( property.SetCoOwner( initial, owner, 20, Use, false ) && property.Check( initial, peer, Use ) == Denied, "revocation" );
Check( world.Check( world.Title, owner, Use ) == Denied && world.Check( world.Title, staff, Use, true ) == Denied, "world protected" );
Check( !world.SetCoOwner( world.Title, owner, 20, Use, true ), "world cannot be shared" );
foreach ( var action in Enum.GetValues<PropertyAction>() )
{
	Check( property.Check( initial, owner, action ) == Owner, $"owner can {action}" );
	Check( world.Check( world.Title, staff, action, true ) == Denied, $"world denies {action}" );
}
Check( property.SetCoOwner( initial, owner, 20, PropertyAction.Lock, true ), "lock grant" );
Check( property.Check( initial, peer, PropertyAction.Lock ) == CoOwner && property.Check( initial, peer, Use ) == Denied, "lock alone" );
Check( property.SetCoOwner( initial, owner, 20, Use, true ) && property.SetCoOwner( initial, owner, 20, PropertyAction.Lock, false )
	&& property.Check( initial, peer, Use ) == CoOwner && property.Check( initial, peer, PropertyAction.Lock ) == Denied, "independent rights" );
foreach ( var action in new[] { Grant, Sell, Transfer } )
{
	Check( !property.SetCoOwner( initial, owner, 20, action, true ), $"cannot delegate {action}" );
	Check( property.Check( initial, peer, action ) == Denied, $"co-owner cannot {action}" );
	Check( property.Check( initial, staff, action, true ) == Denied, $"staff cannot override {action}" );
}
Check( !property.Transfer( initial, peer, 40 ) && !property.Sell( initial, peer ), "co-owner cannot change title" );
Check( !property.Transfer( initial, owner, 10 ) && !property.Transfer( initial, owner, 0 )
	&& property.Title == initial && property.Check( initial, peer, Use ) == CoOwner, "rejected transfer keeps grants" );
var buyer = Connect( 40 );
Check( property.Transfer( initial, owner, 40 ), "transfer succeeds" );
var transferred = property.Title;
Check( transferred != initial && transferred.Owner == 40 && property.Check( transferred, buyer, Grant ) == Owner, "new owner" );
Check( property.Check( transferred, peer, Use ) == Denied && property.Check( transferred, owner, PropertyAction.Lock ) == Denied, "previous rights cleared" );
Check( property.SetCoOwner( transferred, buyer, 20, PropertyAction.Lock, true ) && property.Sell( transferred, buyer ), "sell after grant" );
Check( property.Title.Owner is null && !property.Title.IsWorld && property.Check( property.Title, peer, PropertyAction.Lock ) == Denied,
	"vacant title denies former grants" );

Check( !property.Sell( transferred, buyer ) && !property.Transfer( transferred, buyer, 10 ), "sold title cannot be replayed" );
Check( !world.Sell( world.Title, owner ) && !world.Transfer( world.Title, staff, 30 ), "world title immutable" );
var home = new PropertyAccess( 10, Resolve );
var shop = new PropertyAccess( 10, Resolve );
var original = home.Title;
Check( home.Check( shop.Title, owner, Use ) == Denied && !home.Sell( shop.Title, owner ), "unrelated title, same owner" );
Check( !home.SetCoOwner( new PropertyTitle( 10, false ), owner, 20, Use, true ), "matching values cannot forge a title" );
Check( home.SetCoOwner( original, owner, 20, Use, true ) && home.SetCoOwner( original, owner, 20, Use, true ), "grant retry" );
Check( shop.Check( shop.Title, peer, Use ) == Denied, "grants stay local" );
Check( shop.SetCoOwner( shop.Title, owner, 20, PropertyAction.Lock, true ), "independent shop grant" );

sessions.Remove( owner );
Check( home.Check( original, owner, Use ) == Denied && !home.Sell( original, owner )
	&& !home.Transfer( original, owner, 40 ) && !home.SetCoOwner( original, owner, 20, Use, false ), "disconnected owner cannot mutate" );
Check( home.Check( original, peer, Use ) == CoOwner, "owner disconnect preserves explicit access" );
var returningOwner = Connect( 10 );
Check( home.Check( original, returningOwner, Use ) == Owner && home.Check( original, owner, Use ) == Denied, "owner reconnect" );
sessions.Remove( peer );
Check( home.Check( original, peer, Use ) == Denied, "disconnected co-owner" );
Check( home.SetCoOwner( original, returningOwner, 20, Use, false )
	&& home.SetCoOwner( original, returningOwner, 20, Use, false ), "offline revoke and retry" );
var returningPeer = Connect( 20 );
Check( home.Check( original, returningPeer, Use ) == Denied, "offline revocation survives reconnect" );
Check( shop.Check( shop.Title, returningPeer, PropertyAction.Lock ) == CoOwner, "unrelated grant survives reconnect" );

Check( home.SetCoOwner( original, returningOwner, 20, Use, true ) && home.Transfer( original, returningOwner, 40 ), "title changes after grant" );
Check( home.Check( original, buyer, Use ) == Denied && !home.Transfer( original, returningOwner, 40 ), "stale request after transfer" );
Check( home.Transfer( home.Title, buyer, 10 ), "transfer back" );
Check( home.Title != original && home.Title.Owner == original.Owner && home.Check( original, returningOwner, Use ) == Denied,
	"first title stays stale after round trip" );
Check( !home.SetCoOwner( original, returningOwner, 20, Use, true ) && !home.Sell( original, returningOwner )
	&& !home.Transfer( original, returningOwner, 40 ), "stale title blocks every mutation" );
Check( home.Check( home.Title, returningPeer, Use ) == Denied, "prior grants never revive" );
Check( shop.Check( shop.Title, returningPeer, PropertyAction.Lock ) == CoOwner, "other title unaffected by transfer" );

Check( home.Check( home.Title, staff, PropertyAction.Lock, true ) == StaffOverride, "explicit staff lock" );
Check( home.Check( home.Title, staff, PropertyAction.Lock ) == Denied, "no sticky override" );
Check( !home.Transfer( home.Title, staff, 30 ) && !home.Sell( home.Title, staff ), "staff cannot directly change title" );
sessions[staff] = new( 30, false );
Check( home.Check( home.Title, staff, Use, true ) == Denied, "staff permission withdrawn" );
sessions.Remove( staff );
Check( home.Check( home.Title, staff, Use, true ) == Denied, "disconnected staff" );
Check( home.Check( home.Title, Connect( 0, true ), Use, true ) == Denied, "invalid staff account" );
Check( home.Check( home.Title, Guid.Empty, Use ) == Denied && home.Check( home.Title, Guid.NewGuid(), Use ) == Denied,
	"missing and unknown sessions" );
Check( home.Check( home.Title, returningOwner, default ) == Denied
	&& home.Check( home.Title, returningOwner, (PropertyAction)999 ) == Denied, "unknown operations denied" );

foreach ( var invalid in new long[] { -1, 0 } )
{
	bool rejected = false;
	try { _ = new PropertyAccess( invalid, Resolve ); }
	catch ( ArgumentOutOfRangeException ) { rejected = true; }
	Check( rejected, "invalid title owner" );
}

// A host lookup may synchronously run a callback that changes the title before it returns.
Action? duringLookup = null;
var changing = new PropertyAccess( 10, session =>
{
	var callback = duringLookup;
	duringLookup = null;
	callback?.Invoke();
	return Resolve( session );
} );
var beforeLookup = changing.Title;
duringLookup = () => Check( changing.Transfer( beforeLookup, returningOwner, 40 ), "nested transfer" );
Check( !changing.Sell( beforeLookup, returningOwner ) && changing.Title.Owner == 40, "stale outer sale rejected after lookup" );
{
    var key = new PropertyKey("drn.old-town", "clocklane.loft");
    var working = new PropertyAccess(10, Resolve);
    var tenant = Connect(81);
    var firstRevision = working.Capture(key, 1);
    Check(firstRevision.Follows(null) && working.SetCoOwner(working.Title, returningOwner, 81, Use, true),
        "initial title grants use");
    var granted = working.Capture(key, 2);
    Check(granted.Follows(firstRevision) && working.SetCoOwner(working.Title, returningOwner, 81, Use, false),
        "revocation after capture");
    var revoked = working.Capture(key, 3);
    var saved = PropertyAccess.Restore(granted, Resolve);
    var latest = PropertyAccess.Restore(revoked, Resolve);
    Check(revoked.Follows(granted) && firstRevision.Grants.Count == 0 && granted.Grants.Count == 1
        && saved.Check(saved.Title, tenant, Use) == CoOwner && latest.Check(latest.Title, tenant, Use) == Denied,
        "immutable earlier grant and later revocation restore separately");
    Check(!new PropertySnapshot(key, 3, 90, false, granted.Grants).Follows(granted)
        && new PropertySnapshot(key, 3, 90, false, []).Follows(granted), "transfer must clear all grants");
    Check(!new PropertySnapshot(key, 4, 10, false, []).Follows(granted)
        && !new PropertySnapshot(new("4100000001", key.GroupId), 3, 10, false, []).Follows(granted),
        "revision gap and map substitution rejected");
    void RejectSnapshot(PropertyKey candidate, params PropertyGrant[] entries)
    {
        try { _ = new PropertySnapshot(candidate, 2, 10, false, entries); }
        catch (InvalidOperationException) { Check(true, "invalid title snapshot denied"); return; }
        throw new Exception("accepted invalid title snapshot");
    }
    RejectSnapshot(key, new PropertyGrant(10, Use));
    RejectSnapshot(key, new PropertyGrant(81, Use), new PropertyGrant(81, Use));
    RejectSnapshot(key, new PropertyGrant(81, Sell));
    RejectSnapshot(new("../map", key.GroupId));
    RejectSnapshot(new(key.MapId, "not_namespaced"));
}
// PROP-19: use the production encoder and recovery path, replacing only file operations.
{
    var rows = new Dictionary<string,byte[]>();
    var journal = new TitleRows(Resolve, rows);
    var key = new PropertyKey("drn.old-town", "clocklane.studio");
    Check(!journal.Initialize(key,10), "no writes before recovery");
    journal.Recover();
    Check(journal.Initialize(key,10) && !journal.Initialize(key,10), "single initial title");
    var staleWriter = new TitleRows(Resolve, rows);
    staleWriter.Recover();
    var issuedTitle = journal.Find(key)!;
    Check(journal.SetCoOwner(issuedTitle, returningOwner, 81, Use, true)
        && !journal.Transfer(issuedTitle, returningOwner, 90), "stale title refused");
    try { staleWriter.Sell(staleWriter.Find(key)!, returningOwner); throw new Exception("stale writer accepted"); }
    catch (ArgumentException) { Check(!staleWriter.Ready && rows.Count == 2, "create-only collision disables stale writer"); }
    var granted = journal.Find(key)!;
    journal.LoseReply = true;
    try { journal.Transfer(granted, returningOwner, 90); throw new Exception("acknowledged interrupted transfer"); }
    catch (IOException) { Check(!journal.Ready && journal.Find(key) == null, "uncertain title hidden"); }
    journal.Recover();
    Check(journal.Find(key) is { Owner:90, Revision:3, Grants.Count:0 }
        && !journal.Transfer(granted, returningOwner, 90) && rows.Count == 3, "durable title recovered once without grants");

    var names = rows.Keys.Order().ToArray();
    void RejectHistory(string label)
    {
        try { journal.Recover(); throw new Exception("accepted " + label); }
        catch (Exception e) when (e is InvalidOperationException or System.Text.Json.JsonException)
        {
            Check(!journal.Ready && journal.Find(key) == null && !journal.Initialize(key,10), label);
        }
    }
    var middle = rows[names[1]];
    rows.Remove(names[1]);
    RejectHistory("gap blocks publication");
    rows[names[1]] = rows[names[0]];
    RejectHistory("wrong sequence blocks publication");
    rows[names[1]] = middle[..^1];
    RejectHistory("partial row blocks publication");
    rows[names[1]] = middle;
    var tail = rows[names[2]];
    rows.Remove(names[2]);
    RejectHistory("known tail truncation blocks publication");
    rows[names[2]] = tail;
    var reopened = new TitleRows(Resolve, rows);
    reopened.Recover();
    Check(reopened.Find(key) is { Owner:90, Revision:3 } && reopened.Check(granted,returningOwner,Use) == Denied,
        "clean restart preserves orphan and rejects old handle");
}
AcquisitionChecks.Run( Check );
ProvisioningChecks.Run( Check );
ContinuityChecks.Run( Check );
DoorBindingChecks.Run( Check );
DowntownKeyChecks.Run( Check );
DowntownLockdownChecks.Run( Check );
Console.WriteLine( $"{checks} property checks passed" );
}

sealed class TitleRows(Func<Guid,PropertyActor> resolve, Dictionary<string,byte[]> rows) : PropertyJournal(resolve)
{
    internal bool LoseReply;
    protected override IEnumerable<string> Files() => rows.Keys.Select(path => Path.GetFileName(path)).Reverse();
    protected override byte[] Read(string path) => rows[path];
    protected override void Create(string path, byte[] bytes)
    {
        rows.Add(path, bytes);
        if (LoseReply) throw new IOException();
    }
}
