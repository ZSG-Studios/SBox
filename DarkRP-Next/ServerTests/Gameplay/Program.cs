using DarkRPNext;
using DarkRPNext.Api;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
if ( args.Contains( "--benchmark" ) )
{
	JournalBenchmark.Run();
	return;
}

int checks = 0;
void Check( bool condition, string name )
{
	if ( !condition ) throw new Exception( name );
	checks++;
}

HungerChecks.Run( Check );
LoadoutChecks.Run( Check );
ItemEffectChecks.Run( Check );
EquipmentChecks.Run( Check, Source );
StartingLoadoutChecks.Run( Check, Source );
BankingChecks.Run( Check, Source );
CashJournalChecks.Run( Check );
BusinessLedgerChecks.Run( Check );

foreach ( var release in new[] { false, true } )
{
	var disk = new MemoryStore();
	disk.Rows.Add( 1, new( 1, 1, JobId.Citizen, 510 ) );
	disk.Rows.Add( 2, new( 1, 2, JobId.Citizen, 620 ) );
	disk.OnSave = () => throw new Exception( "nested admission wrote existing profile" );
	var accounts = new Profiles( disk );
	var session = Guid.NewGuid();
	disk.OnLoad = () =>
	{
		disk.OnLoad = null;
		if ( release ) accounts.Close( 1, session );
		Check( accounts.Open( 2, session, 0 ) == release, "nested ID requires explicit release " + release );
	};
	Check( accounts.Open( 1, session, 0 ) == !release, "outer admission honors lease " + release );
	var expected = release ? 2 : 1;
	Check( accounts.Get( session ) == disk.Rows[expected] && accounts.Open( 3 - expected, Guid.NewGuid(), 0 ),
		"nested admission retains exact winner and frees other account " + release );
}

var store = new MemoryStore();
var profiles = new Profiles( store );
var id = Guid.NewGuid();
var other = Guid.NewGuid();
Check( !profiles.Open( 0, id, 500 ), "anonymous" );
store.OnLoad = () =>
{
	Check( profiles.Get( id ) is null, "not ready while loading" );
	profiles.Close( 1, id );
	Check( !profiles.Open( 1, other, 500 ), "load in flight" );
};
Check( !profiles.Open( 1, id, 500 ) && store.Rows.Count == 0, "disconnected during load" );
store.OnLoad = null;
Check( profiles.Open( 1, id, 500 ) && profiles.Open( 1, id, 900 ), "idempotent join" );
Check( !profiles.Open( 1, other, 500 ), "duplicate account" );
Check( profiles.Open( 2, other, 200 ), "second owner" );
var citizen = profiles.Get( id );
Check( citizen.Balance == 500 && citizen.Job == JobId.Citizen, "defaults" );
var courier = citizen with { Job = JobId.Courier };
Check( !profiles.Commit( other, citizen, courier ), "wrong actor" );
Check( !profiles.Commit( id, citizen, citizen with { Job = (JobId)99 } ), "bad job" );
var route = new Delivery<int>();
var start = route.Ticket;
Check( !route.Start( start, citizen, 1, 500, 0 ), "job requirement" );
Check( profiles.Commit( id, citizen, courier ), "switch job" );
Check( !profiles.Commit( id, citizen, courier ), "stale write" );
Check( !route.Start( start, courier, 1, 200, 0 ) && !route.Start( start, courier, 1, float.NaN, 0 ), "invalid target" );
Check( route.Start( start, courier, 1, 500, 0 ) && !route.Start( start, courier, 1, 500, 0 ), "pickup retry" );
var ticket = route.Ticket;
bool Finish( Guid token, float reach = 90, float error = 10, double now = 4, int pay = 75 ) =>
	route.Finish( token, profiles, id, reach, error, now, pay );
Check( !Finish( start ) && !Finish( ticket, now: 2 ), "stale or early" );
Check( !Finish( ticket, 111 ) && !Finish( ticket, error: 41 ) && !Finish( ticket, float.NaN ), "wrong spot" );
Check( !Finish( ticket, pay: int.MaxValue ) && !Finish( ticket, pay: 0 ), "invalid credit" );
Check( Finish( ticket ) && !Finish( ticket ) && profiles.Get( id ).Balance == 575, "one reward" );
Check( profiles.Get( other ).Balance == 200, "other account unchanged" );
Check( route.Start( route.Ticket, profiles.Get( id ), 2, 400, 10 ) && !Finish( ticket, now: 20 ), "previous route retry" );
store.OnSave = () =>
{
	profiles.Close( 1, id );
	Check( !profiles.Open( 1, Guid.NewGuid(), 500 ), "save in flight" );
};
Check( !Finish( route.Ticket, now: 20 ) && profiles.Get( id ) is null, "no stale callback" );
store.OnSave = null;
var fresh = Guid.NewGuid();
Check( profiles.Open( 1, fresh, 999 ) && profiles.Get( fresh ) is { Job: JobId.Citizen, Balance: 650, Sequence: 2 }, "reconnect" );
profiles.Close( 1, id );
Check( profiles.Get( fresh ) is not null, "stale disconnect" );
store.OnSave = () => throw new IOException();
try { profiles.Commit( fresh, profiles.Get( fresh ), Rewards.Credit( profiles.Get( fresh ), 75, Guid.NewGuid() ) ); throw new Exception( "expected failure" ); }
catch ( IOException ) { Check( profiles.Get( fresh ) is null, "ambiguous write closes session" ); }
store.Rows[3] = citizen;
Check( !profiles.Open( 3, fresh, 500 ), "account mismatch" );

var journal = new TestJournal();
var first = new Profiles( journal );
Check( first.Open( 15, id, 500 ), "journal initialization" );
for ( int i = 1; i <= 17; i++ )
{
	var current = first.Get( id );
	var receipt = Guid.NewGuid();
	Check( first.Commit( id, current, Rewards.Credit( current, 75, receipt ) )
		&& journal.Load( 15 ).Receipt == receipt, "journal tail " + i );
}
var restart = new Profiles( journal );
Check( restart.Open( 15, other, 0 ) && restart.Get( other ).Balance == 1775, "restart from serialized receipts" );
try { journal.Save( restart.Get( other ) ); throw new Exception( "overwrote receipt" ); }
catch ( InvalidOperationException ) { Check( true, "immutable receipt" ); }
journal.Corrupt = true;
try { journal.Load( 15 ); throw new Exception( "accepted bad receipt" ); }
catch ( InvalidOperationException ) { Check( true, "bad tail" ); }

JournalRecovery.Run( Check );
SamplerChecks.Run( Check );
LocalStoreChecks.Run( Check );
WriterLockChecks.Run( Check );
TransferRules.Run( Check );
TransferRecovery.Run( Check );
JournalBenchmark.CheckPair( Check );
JournalBenchmark.CheckAdmission( Check );
ProfileTransfers.Run( Check );
PropertyBlocks.Run( Check );
PropertyPostingChecks.Run( Check );
SalaryRotationChecks.Run( Check );
SessionIndexes.Run( Check );
PaymentRequests.Run( Check );
BallotChecks.Run( Check );
GameManager.CheckPayments( Check );
PurchaseJournal.Run( Check );
PurchaseSessions.Run( Check );
PurchaseRecovery.Run( Check );
PropertyMarketChecks.Run( Check, Source );

string Source( string file ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "source", file + ".cs" ) );
var server = Source( "GameManager.Roleplay.Server" );
var shared = Source( "GameManager.Commands" );
CommandRegistryChecks.Run( Check, Source );
StartupGuardChecks.Run( Check, Source );
ProcessingChecks.Run( Check );
ProcessingHostChecks.Run( Check, Source );
InventoryRoomChecks.Run( Check );
DiscardReasonChecks.Run( Check, Source );
RepoRuleChecks.Run( Check );
LayoutStoreChecks.Run( Check, Source );
EquipmentStoreChecks.Run( Check );
SaveLifecycleChecks.Run( Check );
Check( shared.Contains( "RunRoleplay( Rpc.Caller, action, ticket )" ), "caller binding" );
var delivery = server.ReplaceLineEndings( "\n" );
Check( delivery.Contains( "var recipient = owner.Id;\n\t\tvar account = owner.SteamId.Value;\n\t\tvar admission = sessions[recipient];\n\t\tvar route = admission.Route;" )
	&& delivery.Contains( "var ticket = route.Ticket;\n\t\tbool SameAudience() => owner.IsActive && owner.Id == recipient && owner.SteamId.Value == account" )
	&& delivery.Contains( "ReferenceEquals( Connection.Find( recipient ), owner ) && Connection.All.Contains( owner )" )
	&& delivery.Contains( "ProfileReady( owner ) && ReferenceEquals( sessions[recipient], admission )\n\t\t\t&& ReferenceEquals( admission.Route, route ) && route.Ticket == ticket;" )
	&& delivery.Contains( "using ( Rpc.FilterInclude( owner ) )\n\t\t{\n\t\t\tif ( !SameAudience() || !current() || !SameAudience() ) return;\n\t\t\tvar message = render();\n\t\t\tif ( message is null || !SameAudience() ) return;\n\t\t\tReceiveRoleplay( recipient, ticket, ReplyStatus( owner ) + message );\n\t\t}" )
	&& server.Split( "ReceiveRoleplay(" ).Length == 2 && shared.Contains( "Connection.Local?.Id != recipient" )
	&& shared.Contains( "NetFlags.HostOnly" ) && shared.Contains( "HasLocalRecipient( recipient )" )
	&& shared.Contains( "AcceptLocalTicket( recipient, ticket )" ) && shared.Contains( "HasLocalRecipient( local.Id )" )
	&& shared.Contains( "RequestRoleplay( action, manager.CurrentLocalTicket( local ) )" ), "owner-only snapshot and request wiring" );
// eba9ec7: Sandbox's GameLoop/GameManager.cs is upstream again; DarkRP Next's join, respawn and forced-spawn rules live on
// Sandbox's own events in GameManager.SandboxHooks.Server.cs and OnPlayerSpawned (GameManager.JobTitle.Server.cs).
var hooks = Source( "GameManager.SandboxHooks.Server" ).ReplaceLineEndings( "\n" );
var spawned = Source( "GameManager.JobTitle.Server" ).ReplaceLineEndings( "\n" );
// D-78 (4c48a3c, paced in 24d0e77, listings facf3ac): the rolling verifier runs from the roleplay tick on the dedicated host only, at 200 rows
// a second and at most 16 a tick, skips (never marks) on an exception, and logs a change once. The journal checks drive
// VerifyRolling directly with a fixed step size.
var verifier = Source( "GameManager.JournalVerifier.Server" ).ReplaceLineEndings( "\n" );
Check( verifier.Contains( "internal const int JournalVerifyRowsPerSecond = 200;" ) && verifier.Contains( "internal const int JournalVerifyMaxPerTick = 16;" )
	&& InOrder( verifier, "if ( !Application.IsDedicatedServer || !Networking.IsHost || profiles is null ) return;",
		"journalVerifyCredit = Math.Min( JournalVerifyMaxPerTick, journalVerifyCredit + (now - journalVerifyLast) * JournalVerifyRowsPerSecond );",
		"journalVerifyCredit -= Math.Max( 0, budget );",
		// D-78 step 4 (facf3ac): payments use the writer's own name sets, so the driver lists and compares four folders a second.
		"var listing = now >= journalListingNext;", "if ( listing ) journalListingNext = now + 0.25;", "if ( budget <= 0 && !listing ) return;",
		"try { intact = (budget <= 0 || profiles.VerifyJournalRolling( budget )) && (!listing || profiles.VerifyJournalListing()); }",
		"catch ( Exception e ) { Log.Warning(", "return; }",
		"if ( intact || journalChangeLogged ) return;", "journalChangeLogged = true;", "Log.Error(" )
	&& hooks.Contains( "AdvanceJournalVerifier();" ) && hooks.Contains( "partial void AdvanceJournalVerifier();" ),
	"journal verifier: dedicated host only, 200 rows a second and at most 16 a tick, four folder listings a second, exception skips, a change is logged once (D-78)" );
bool InOrder( string text, params string[] steps )
{
	var offset = 0;
	foreach ( var step in steps )
	{
		var index = text.IndexOf( step, offset, StringComparison.Ordinal );
		if ( index < 0 ) return false;
		offset = index + step.Length;
	}
	return true;
}
Check( InOrder( spawned, "void Global.IPlayerEvents.OnPlayerSpawned( Player player )\n\t{\n\t\tif ( RemoveUnprofiledSpawn( player ) ) return;" )
	&& InOrder( hooks, "private bool RemoveUnprofiledSpawn( Player player )",
		"if ( player.Network.Owner is { } owner && ProfileReady( owner ) ) return false;", "player.GameObject.Destroy();", "return true;" ),
	"forced spawn guards: a spawn without a ready profile is removed before any job setup" );
Check( InOrder( hooks, "void Global.IPlayerEvents.OnPlayerRespawning( PlayerRespawnEvent e )",
		"if ( owner is null || !ProfileReady( owner ) ) { e.Cancelled = true; return; }",
		"if ( !TryJobSpawnLocation( owner, out var location ) ) return;", "e.SpawnLocation = location;" ),
	"job spawn preserves native fallback: no profile cancels, a job point replaces the default, otherwise upstream's location stays" );
Check( InOrder( hooks, "void Global.IConnectionEvents.OnConnecting( ConnectingEvent e )", "AdmissionOpen() ) return;", "e.Cancelled = true;" )
	&& InOrder( hooks, "void Global.IConnectionEvents.OnPlayerJoined( PlayerData playerData )",
		"if ( !AdmissionOpen() ) { ProfileUnavailable( owner ); return; }", "if ( !ProfileReady( owner ) && !OpenProfile( owner ) ) return;" )
	&& InOrder( hooks, "void Global.IConnectionEvents.OnPlayerLeft( PlayerData playerData )", "CloseProfile( owner );" ),
	"admission waits for the map, join opens the profile, leave closes it" );
Console.WriteLine( $"Passed {checks} gameplay checks including 5 source checks." );
}

sealed class MemoryStore : IProfileStore
{
	internal readonly Dictionary<long, Profile> Rows = new();
	internal Action OnLoad, OnSave;
	public Profile Load( long account )
	{
		OnLoad?.Invoke();
		return Rows.GetValueOrDefault( account );
	}
	public void Save( Profile profile )
	{
		Rows[profile.Account] = profile;
		OnSave?.Invoke();
	}
}
