// Staff behaviour StaffRows does not assert (R-40, R-41, R-42, P-30, P-42, U4-33), through the real staff handler.
// Screens, the Scoreboard buttons, a real map load and a second machine are not covered here.
using System.Text.Json;

var count = 0;
var row = "";
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( $"{row}: {label}" ); count++; }

return GuardedRunner.Run( () =>
{
	var owner = new Connection( 76561198000000001, "Olive" );
	var admin = new Connection( 76561198000000002, "Ada" );
	var mod = new Connection( 76561198000000003, "Max" );
	var pat = new Connection( 76561198000000004, "Pat" );
	var eve = new Connection( 76561198000000005, "Eve" );
	Connection.All = new() { owner, admin, mod, pat, eve };
	var scene = new Scene();
	Game.ActiveScene = scene;
	scene.Components.Add( new MapInstance() );

	// Files a server left behind, written before the first read: what a restart sees.
	var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
	const long banned = 76561198000000021, expired = 76561198000000022, forever = 76561198000000023, lifted = 76561198000000024;
	static string Entry( string id, long account, DrnSanctionKind kind, long until, string revoked = null ) =>
		JsonSerializer.Serialize( new { Id = id, Account = account.ToString(), Name = "Old " + id, Kind = (int)kind, Reason = "saved " + id, Issuer = "Olive", IssuerAccount = "", At = 1000L, Until = until, RevokedBy = revoked } );
	FileSystem.Data.Files["drn_staff/sanctions.json"] = "[" + string.Join( ",",
		Entry( "timed", banned, DrnSanctionKind.Ban, now + 3600 ), Entry( "gone", expired, DrnSanctionKind.Ban, now - 1 ),
		Entry( "quiet", expired, DrnSanctionKind.Mute, now - 1 ), Entry( "perm", forever, DrnSanctionKind.Ban, 0 ),
		Entry( "lift", lifted, DrnSanctionKind.Ban, 0, "Olive" ) ) + "]";
	FileSystem.Data.Files["drn_staff/players.json"] = JsonSerializer.Serialize( new[] { new { Account = banned.ToString(), Name = "Barry", First = 10L, Last = 20L, Visits = 3 } } );

	var access = StaffAccess.Current = new StaffAccess { Scene = scene };
	Check( access.Groups.TryChange( g =>
	{
		g.First( x => x.Id == "owner" ).Members.Add( new() { Account = owner.SteamId.Value.ToString() } );
		g.First( x => x.Id == "admin" ).Members.Add( new() { Account = admin.SteamId.Value.ToString() } );
		g.First( x => x.Id == "moderator" ).Members.Add( new() { Account = mod.SteamId.Value.ToString() } );
		return null;
	}, out var problem ), problem );
	var staff = new DrnStaffAdmin { Scene = scene };
	bool Audited( string action, bool ok ) => StaffAudit.Recent( 1 ) is [var a] && a.Action == action && a.Ok == ok;
	static T Read<T>( string json ) => JsonSerializer.Deserialize<T>( json );
	static string Ask( DrnSanctionKind kind, int minutes, string reason ) => JsonSerializer.Serialize( new DrnSanctionRequest( kind, minutes, reason ) );
	void Later() => RealTimeSince.Clock += 130; // past the once-a-minute refusal audit

	// ---- saved sanctions and players after a restart, and expiry ----
	row = "R-40 restart";
	Check( !staff.Accepts( new Connection( banned, "Barry" ), out var why ) && why.Contains( "saved timed" ), "a saved timed ban still refuses, with its reason" );
	Check( !staff.Accepts( new Connection( forever, "Finn" ), out why ) && why.Contains( "permanently" ), "a saved permanent ban still refuses" );
	Check( staff.Accepts( new Connection( expired, "Edie" ), out _ ), "a ban whose time has passed lets the player in" );
	Check( !DrnStaffAdmin.IsStaffMuted( new Connection( expired, "Edie" ) ), "an expired mute no longer mutes" );
	Check( staff.Accepts( new Connection( lifted, "Lou" ), out _ ), "a lifted ban stays lifted" );
	row = "R-41 restart";
	var found = Read<DrnStaffLookupMatches>( staff.Send( mod, DrnStaffOp.Lookup, "barr" ).Json ).Matches.Single();
	Check( found is { Name: "Barry", Visits: 3, Online: false } && found.Sanctions is [{ Active: true, Reason: "saved timed" }], "a saved player is found by name with their sanction" );

	// ---- success audit rows ----
	row = "R-40 audit";
	Check( staff.Send( mod, DrnStaffOp.Sanction, pat.Id.ToString(), Ask( DrnSanctionKind.Mute, 10, "spam" ) ).Ok && Audited( "sanction.mute", true ), "a mute is audited" );
	Check( staff.Send( mod, DrnStaffOp.Sanction, pat.Id.ToString(), Ask( DrnSanctionKind.Kick, 0, "cool off" ) ).Ok && Audited( "sanction.kick", true ), "a kick is audited" );
	Check( staff.Send( admin, DrnStaffOp.Sanction, eve.Id.ToString(), Ask( DrnSanctionKind.Ban, 60, "grief" ) ).Ok && Audited( "sanction.ban", true ), "a ban is audited" );

	// ---- a player who is not staff ----
	row = "P-42";
	var access0 = staff.Send( pat, DrnStaffOp.Access );
	Check( access0.Ok && access0.To == pat.Id && Read<DrnStaffAccess>( access0.Json ) is { Open: false, Rank: 0, Group: "", Capabilities.Length: 0 }, "access says nothing to a player" );
	foreach ( var op in new[] { DrnStaffOp.Overview, DrnStaffOp.Audit, DrnStaffOp.Groups, DrnStaffOp.Players, DrnStaffOp.Lookup, DrnStaffOp.Maps, DrnStaffOp.Settings, DrnStaffOp.Addons } )
	{
		var reply = staff.Send( pat, op, "pa" );
		Check( reply is { Ok: false, Json: "" } && reply.To == pat.Id, "no data for a player: " + op );
	}
	var mine = Read<DrnStaffAccess>( staff.Send( mod, DrnStaffOp.Access ).Json );
	Check( mine is { Open: true, Rank: 50 } && !mine.Capabilities.Contains( DrnStaffCapability.Ban ), "staff see their own capabilities only" );

	// ---- the saved map list decides what may be loaded ----
	row = "R-42";
	Check( staff.Send( owner, DrnStaffOp.SaveMaps, "[\"facepunch.flatgrass\"]" ).Ok, "save a list" );
	Check( !staff.Send( owner, DrnStaffOp.ChangeMap, "facepunch.construct" ).Ok && Audited( "map.change", false ), "an unlisted map is refused" );
	Check( !staff.Send( mod, DrnStaffOp.ChangeMap, "facepunch.flatgrass" ).Ok && !staff.Send( mod, DrnStaffOp.RestartMap ).Ok, "a moderator changes nothing" );
	Check( staff.Send( owner, DrnStaffOp.ChangeMap, "facepunch.flatgrass" ).Ok && Audited( "map.change", true ), "a listed map is accepted and audited" );
	Later();
	Check( staff.Send( owner, DrnStaffOp.RestartMap ) is { Ok: false, Message: "A map change is already under way." }, "one change at a time" );

	// ---- groups through the handler ----
	row = "U4-33 groups";
	static string Edit( string id, string title, int rank, params string[] caps ) => JsonSerializer.Serialize( new DrnStaffGroupEdit( id, title, rank, "", caps ) );
	Check( !staff.Send( admin, DrnStaffOp.SaveGroup, Edit( "helper", "Helper", 10, DrnStaffCapability.View ) ).Ok, "an admin has no group management" );
	Check( staff.Send( owner, DrnStaffOp.SaveGroup, Edit( "helper", "Helper", 10, DrnStaffCapability.View, DrnStaffCapability.Spectate ) ).Ok
		&& Audited( "group.create", true ) && access.Groups.Find( "helper" ) is { Rank: 10 }, "the owner creates a group" );
	Check( !staff.Send( owner, DrnStaffOp.SaveGroup, Edit( "boss", "Boss", 100, DrnStaffCapability.View ) ).Ok, "no group at your own rank" );
	Later();
	Check( !staff.Send( owner, DrnStaffOp.SaveGroup, Edit( "owner", "Mine", 50 ) ).Ok, "your own group cannot be edited" );
	Check( staff.Send( owner, DrnStaffOp.Assign, pat.SteamId.Value.ToString(), "helper" ).Ok && access.Groups.RankOf( pat.SteamId.Value ) == 10 && Audited( "assign", true ), "assign" );
	Check( !staff.Send( owner, DrnStaffOp.Assign, owner.SteamId.Value.ToString(), "helper" ).Ok, "not yourself" );
	Later();
	Check( !staff.Send( owner, DrnStaffOp.Assign, eve.SteamId.Value.ToString(), "owner" ).Ok, "not into your own rank" );

	// ---- spectate, free cam and their end ----
	row = "U4-33 camera";
	Check( staff.Send( pat, DrnStaffOp.Spectate, mod.Id.ToString() ) is { Ok: false }, "nobody watches a higher rank" );
	Check( staff.Send( pat, DrnStaffOp.Spectate, eve.Id.ToString() ).Ok && Audited( "spectate", true ), "a helper spectates a player" );
	Check( !staff.Send( mod, DrnStaffOp.FreeCam ).Ok && staff.Send( admin, DrnStaffOp.FreeCam ).Ok && Audited( "freecam", true ), "free cam needs its own capability" );
	Check( staff.Send( owner, DrnStaffOp.Revoke, pat.SteamId.Value.ToString() ).Ok, "the helper is removed" );
	Check( StaffAudit.Recent( 3 ).Any( a => a.Action == "view.stop" && a.Detail == "access changed" ), "their camera ends at once, and that is audited" );
	Check( staff.Send( owner, DrnStaffOp.DeleteGroup, "helper" ).Ok && access.Groups.Find( "helper" ) is null && Audited( "group.delete", true ), "delete the group" );
	Check( !staff.Send( owner, DrnStaffOp.DeleteGroup, "moderator" ).Ok, "a group another inherits cannot be deleted" );

	// ---- cleanup ----
	row = "U4-33 cleanup";
	var props = new[] { new Ownable { Owner = eve }, new Ownable { Owner = eve }, new Ownable { Owner = owner } };
	foreach ( var prop in props ) scene.Components.Add( prop );
	var cleaned = new List<Connection>();
	CleanupSystem.PlayerCleanup = c => { cleaned.Add( c ); scene.Components.RemoveAll( o => o is Ownable p && p.Owner == c ); };
	CleanupSystem.Current = new CleanupSystem();
	Check( !staff.Send( mod, DrnStaffOp.CleanupPlayer, eve.Id.ToString() ).Ok && !staff.Send( mod, DrnStaffOp.CleanupAll ).Ok && cleaned.Count == 0, "a moderator cannot clean up" );
	Check( !staff.Send( admin, DrnStaffOp.CleanupPlayer, owner.Id.ToString() ).Ok && cleaned.Count == 0, "nor an admin a higher rank's props" );
	Check( staff.Send( admin, DrnStaffOp.CleanupPlayer, eve.Id.ToString() ) is { Ok: true, Message: "Removed 2 of Eve's props." }
		&& cleaned.Single() == eve && Audited( "cleanup.player", true ), "one player's props, counted and audited" );
	CleanupSystem.Current.HasBaseline = false;
	Check( !staff.Send( admin, DrnStaffOp.CleanupAll ).Ok, "no full cleanup before the map is ready" );
	CleanupSystem.Current.HasBaseline = true;
	Check( staff.Send( owner, DrnStaffOp.CleanupAll ).Ok && Audited( "cleanup.all", true ), "full cleanup, audited" );

	Console.WriteLine( $"StaffGaps passed {count} checks" );
} );
