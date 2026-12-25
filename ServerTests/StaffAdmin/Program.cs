using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using DarkRPNext;

// Staff Admin (UI-Plan §31, brief staff-admin-qa-brief.md): groups, sanctions, the audit log and the drn_staff store
// compiled as they are; the host handler, console commands and client screens checked as source (contract tests).
return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	// The R-55 copy runs first: StaffAudit loads its rows once per process.
	StoreChecks.Run( Check );
	GroupChecks.Run( Check );
	SanctionChecks.Run( Check );
	ContractChecks.Run( Check );
	Console.WriteLine( $"StaffAdmin passed {checks} checks" );
}

static class Ids
{
	internal const long Owner = 76561198000000001, Admin = 76561198000000002, Mod = 76561198000000003, Player = 76561198000000004;
	internal static string S( long a ) => a.ToString();
}

static class StoreChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var files = FileSystem.Data.Files;
		var legacy = JsonSerializer.Serialize( new[] { new DrnStaffAuditRow( 100, "Old", "", "assign", "x", "", true ), new DrnStaffAuditRow( 101, "Old", "", "revoke", "y", "", false ) } );
		files[StaffAudit.LegacyPath] = legacy;
		check( StaffAudit.Count == 2 && files.ContainsKey( "drn_staff/audit.json" ) && files[StaffAudit.LegacyPath] == legacy,
			"R-55: with only darkrp/staff-audit.json, the first load copies its rows into drn_staff/audit.json and leaves the old file as it was" );
		files["drn_staff/audit.json"] = "[]";
		files[StaffAudit.LegacyPath] = "[]";
		check( StaffStore.Read<List<DrnStaffAuditRow>>( "audit.json", StaffAudit.LegacyPath )?.Count == 0
			&& StaffStore.Read<List<DrnStaffAuditRow>>( "missing.json", "darkrp/none.json" ) is null, "once copied, drn_staff wins; nothing to read is null" );
		files["drn_staff/broken.json"] = "{";
		Log.Lines.Clear();
		check( StaffStore.Read<List<string>>( "broken.json" ) is null && Log.Lines.Any( l => l.StartsWith( "Warning" ) ), "a broken store file starts empty with a warning" );
		FileSystem.Data.FailWrite = true;
		check( !StaffStore.Write( "x.json", new[] { 1 } ), "a failed write reports false" );
		FileSystem.Data.FailWrite = false;

		// The audit log: newest first, 25 a page, filter on actor, action, target or account, clipped fields, 2000 kept.
		var actor = new Connection( Ids.Admin, "Alice" );
		for ( var i = 0; i < 30; i++ ) StaffAudit.Write( actor, "cleanup.player", $"Bob {i}", "", true );
		StaffAudit.Write( null, "assign", "Carol", new string( 'd', 300 ), false );
		var first = StaffAudit.Read( 0, "" );
		check( first.Rows.Length == StaffAudit.PageSize && first.More && first.Total == 33 && first.Rows[0] is { Actor: "Server console", ActorAccount: "", Ok: false }
			&& first.Rows[0].Detail.Length == 200, "audit page: newest first, 25 rows, more flag, the console as actor, refusals kept, detail clipped to 200" );
		check( StaffAudit.Read( 1, "" ) is { Rows.Length: 8, More: false } && StaffAudit.Read( -3, "" ).Page == 0, "audit pages end; a negative page is the first" );
		check( StaffAudit.Read( 0, "bob 29" ).Total == 1 && StaffAudit.Read( 0, "bob 2" ).Total == 11 && StaffAudit.Read( 0, "BOB" ).Total == 30 && StaffAudit.Read( 0, Ids.S( Ids.Admin ) ).Total == 30
			&& StaffAudit.Read( 0, "nobody" ).Total == 0, "audit filter: actor, action or target (any case), or the exact account" );
		check( StaffAudit.Recent( 2 ) is [{ Target: "Carol" }, { Target: "Bob 29" }] && StaffAudit.About( Ids.S( Ids.Admin ), 3 ).Length == 3, "recent rows and rows about an account" );
		StaffAudit.Flush( now: true );
		check( JsonSerializer.Deserialize<List<DrnStaffAuditRow>>( files["drn_staff/audit.json"] ).Count == 33, "Flush saves the log to drn_staff/audit.json" );
		for ( var i = 0; i < StaffAudit.Limit + 10; i++ ) StaffAudit.Write( actor, "x", "", "", true );
		check( StaffAudit.Count == StaffAudit.Limit && StaffAudit.Limit == 2000, "the log keeps the newest 2000" );

		// Players seen (lookup of offline people).
		StaffPlayers.Record( new Connection( Ids.Player, "Pat" ) );
		StaffPlayers.Record( new Connection( Ids.Player, "Patricia" ) );
		StaffPlayers.Record( new Connection( 0, "Nobody" ) );
		check( StaffPlayers.Get( Ids.S( Ids.Player ) ) is { Name: "Patricia", Visits: 2 } && StaffPlayers.Get( "0" ) is null
			&& StaffPlayers.ByName( "PAT", 8 ).Count() == 1 && StaffPlayers.ByName( "zzz", 8 ).Count() == 0, "players seen: one row per SteamID64, last name, visits; search by name" );
	}
}

static class GroupChecks
{
	static StaffGroups.Group G( string id, int rank, string inherits = null, string[] caps = null, params long[] members ) => new()
	{
		Id = id, Title = id.ToUpperInvariant(), Rank = rank, Inherits = inherits, Capabilities = (caps ?? []).ToList(),
		Members = members.Select( m => new StaffGroups.Member { Account = Ids.S( m ), Name = "n" } ).ToList()
	};

	internal static void Run( Action<bool, string> check )
	{
		var files = FileSystem.Data.Files;
		files.Remove( StaffGroups.Path );
		var groups = new StaffGroups();
		check( groups.All.Select( g => (g.Id, g.Rank) ).SequenceEqual( new[] { ("owner", 100), ("admin", 80), ("moderator", 50) } )
			&& groups.All.All( g => g.Members.Count == 0 ) && StaffGroups.Validate( groups.All.ToList() ) is null,
			"starting groups: owner 100 > admin 80 > moderator 50, valid, with nobody in them (nobody gains anything)" );
		check( groups.Effective( "owner" ).Contains( DrnStaffCapability.View ) && groups.Effective( "owner" ).Contains( DrnStaffCapability.Ban )
			&& groups.Effective( "owner" ).Contains( DrnStaffCapability.Groups ) && !groups.Effective( "admin" ).Contains( DrnStaffCapability.Groups )
			&& groups.Effective( "moderator" ).Contains( DrnStaffCapability.Warn ) && !groups.Effective( "moderator" ).Contains( DrnStaffCapability.Ban )
			&& groups.Effective( "nope" ).Count == 0, "effective capabilities are the group's own plus its parent chain's" );
		check( groups.RankOf( Ids.Player ) == 0 && !groups.Has( Ids.Player, DrnStaffCapability.View ) && groups.GroupOf( Ids.Player ) is null, "someone in no group: rank 0, nothing" );

		foreach ( var (list, why) in new (List<StaffGroups.Group>, string)[] {
			([G( "a", 10 ), G( "a", 20 )], "duplicate ids"),
			([G( "Bad", 10 )], "uppercase id"),
			([G( "1a", 10 )], "id starting with a digit"),
			([G( new string( 'a', 33 ), 10 )], "id over 32"),
			([G( "a", 0 )], "rank 0"),
			([G( "a", 101 )], "rank 101"),
			([G( "a", 10, caps: ["drn.unknown"] )], "unknown capability"),
			([G( "a", 10, "missing" )], "parent missing"),
			([G( "a", 10, "b" ), G( "b", 10 )], "parent of equal rank"),
			([G( "a", 10, "b" ), G( "b", 20, "a" )], "a loop"),
			([G( "a", 10, null, null, Ids.Mod ), G( "b", 20, null, null, Ids.Mod )], "one account in two groups"),
			([new StaffGroups.Group { Id = "a", Title = "A", Rank = 1, Members = [new() { Account = "123" }] }], "member not a SteamID64"),
			([new StaffGroups.Group { Id = "a", Title = "  ", Rank = 1 }], "blank title"),
			([new StaffGroups.Group { Id = "a", Title = new string( 't', 33 ), Rank = 1 }], "title over 32"),
			(Enumerable.Range( 0, 33 ).Select( i => G( "g" + i, i % 100 + 1 ) ).ToList(), "33 groups"),
			(Enumerable.Range( 0, 2 ).Select( i => G( "g" + i, i + 1, null, null, Enumerable.Range( 0, 129 ).Select( m => 76561198000100000L + i * 1000 + m ).ToArray() ) ).ToList(), "258 members") } )
			check( StaffGroups.Validate( list ) is { Length: > 0 }, $"groups refused: {why}" );
		var fine = new List<StaffGroups.Group> { G( "a", 10, null, [DrnStaffCapability.View, DrnStaffCapability.View] ), G( "b", 20, "a" ) };
		fine[0].Title = "  Padded  ";
		check( StaffGroups.Validate( fine ) is null && fine[0].Title == "Padded" && fine[0].Capabilities.Count == 1 && fine[1].Inherits == "a",
			"a valid list is tidied: titles trimmed, repeated capabilities collapsed" );
		check( StaffGroups.Validate( Enumerable.Range( 0, 32 ).Select( i => G( "g" + i, i + 1 ) ).ToList() ) is null, "32 groups are fine" );

		// Change: validated on a copy, saved, then published; nothing changes on failure.
		check( groups.TryChange( l => { l.First( g => g.Id == "admin" ).Members.Add( new() { Account = Ids.S( Ids.Admin ), Name = "Alice" } ); return null; }, out var error )
			&& error is null && groups.RankOf( Ids.Admin ) == 80 && groups.Has( Ids.Admin, DrnStaffCapability.Warn ) && !groups.Has( Ids.Admin, DrnStaffCapability.Groups )
			&& files.ContainsKey( StaffGroups.Path ), "assign: saved to darkrp/staff-groups.json; rank and inherited capabilities apply" );
		check( !groups.TryChange( l => { l.First( g => g.Id == "moderator" ).Members.Add( new() { Account = Ids.S( Ids.Admin ) } ); return null; }, out error )
			&& error.Length > 0 && groups.GroupOf( Ids.Admin )?.Id == "admin", "an invalid change (two groups) is refused and nothing changes" );
		check( !groups.TryChange( l => "Nope.", out error ) && error == "Nope.", "the change's own refusal is returned" );
		var saved = files[StaffGroups.Path];
		FileSystem.Data.FailWrite = true;
		check( !groups.TryChange( l => { l.First( g => g.Id == "owner" ).Members.Add( new() { Account = Ids.S( Ids.Owner ) } ); return null; }, out error )
			&& groups.RankOf( Ids.Owner ) == 0 && files[StaffGroups.Path] == saved, "a failed save rolls back: the owner is not added" );
		FileSystem.Data.FailWrite = false;

		var loaded = new StaffGroups();
		check( loaded.TryLoad( out error ) && loaded.RankOf( Ids.Admin ) == 80, "the saved file loads back" );
		// A file saved before the activity log existed: the highest group can still hand its permissions out.
		var current = FileSystem.Data.ReadAllText( StaffGroups.Path );
		FileSystem.Data.WriteAllText( StaffGroups.Path, current.Replace( DrnStaffCapability.LogMessages, "drn.staff.message" ).Replace( DrnStaffCapability.Logs, "drn.staff.message" ) );
		var upgraded = new StaffGroups();
		check( upgraded.TryLoad( out error ) && upgraded.Find( "owner" ).Capabilities.Contains( DrnStaffCapability.Logs )
			&& upgraded.Find( "owner" ).Capabilities.Contains( DrnStaffCapability.LogMessages ) && !upgraded.Find( "moderator" ).Capabilities.Contains( DrnStaffCapability.Logs ),
			"an older groups file leaves the log permissions with the highest group" );
		FileSystem.Data.WriteAllText( StaffGroups.Path, current.Replace( DrnStaffCapability.LogMessages, "drn.staff.message" ) );
		var narrowed = new StaffGroups();
		check( narrowed.TryLoad( out error ) && !narrowed.All.Any( g => g.Capabilities.Contains( DrnStaffCapability.LogMessages ) ),
			"an owner who takes message reading from every group keeps it that way" );
		FileSystem.Data.WriteAllText( StaffGroups.Path, current );
		files[StaffGroups.Path] = JsonSerializer.Serialize( new { Groups = new[] { new { Id = "x", Title = "X", Rank = 200 } } } );
		check( !loaded.TryLoad( out error ) && error.Contains( "Previous groups kept" ) && loaded.RankOf( Ids.Admin ) == 80, "an invalid file is refused; the loaded groups stay" );
		files[StaffGroups.Path] = "{";
		check( !loaded.TryLoad( out error ) && loaded.RankOf( Ids.Admin ) == 80, "an unreadable file keeps the loaded groups" );
		files.Remove( StaffGroups.Path );
		check( loaded.TryLoad( out _ ) && loaded.RankOf( Ids.Admin ) == 0 && loaded.All.Count == 3, "no file: the starting groups" );
	}
}

static class SanctionChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var admin = new Connection( Ids.Admin, "Alice" );
		var player = new Connection( Ids.Player, "Pat" );
		var mute = StaffSanctions.Add( Ids.Player, new string( 'n', 80 ), DrnSanctionKind.Mute, 30, new string( 'r', 250 ), admin );
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		check( mute.Until >= now + 1799 && mute.Until <= now + 1801 && mute.Name.Length == 64 && mute.Reason.Length == 200 && mute.Issuer == "Alice"
			&& mute.IssuerAccount == Ids.S( Ids.Admin ) && mute.Id.Length == 12, "a mute runs its minutes from now; name and reason clipped; issuer recorded" );
		check( StaffSanctions.IsActive( mute ) && StaffSanctions.ActiveMute( Ids.Player ) == mute && StaffSanctions.IsMuted( player ) && !StaffSanctions.IsMuted( admin )
			&& !StaffSanctions.IsMuted( null ), "an active mute mutes that player only" );
		check( StaffSanctions.Remaining( mute ) == "for 30 more minutes", "remaining time in words" );
		mute.Until = now - 1;
		check( !StaffSanctions.IsActive( mute ) && !StaffSanctions.IsMuted( player ) && StaffSanctions.ActiveMute( Ids.Player ) is null, "an expired mute no longer mutes" );

		var ban = StaffSanctions.Add( Ids.Player, "Pat", DrnSanctionKind.Ban, 0, "griefing", null );
		check( ban.Until == 0 && StaffSanctions.IsActive( ban ) && StaffSanctions.ActiveBan( Ids.Player ) == ban && StaffSanctions.Remaining( ban ) == "permanently"
			&& ban.Issuer == "Server console" && ban.IssuerAccount == "", "a ban of 0 minutes is permanent; the console issues as Server console" );
		StaffSanctions.Revoke( ban, admin );
		check( !StaffSanctions.IsActive( ban ) && StaffSanctions.ActiveBan( Ids.Player ) is null && ban.RevokedBy == "Alice" && StaffSanctions.Find( ban.Id ) == ban
			&& StaffSanctions.For( Ids.Player ).Count() == 2, "a lifted ban stays in the history with RevokedBy and stops applying" );
		var timed = StaffSanctions.Add( Ids.Mod, "M", DrnSanctionKind.Ban, 60 * 24 * 3, "x", admin );
		check( StaffSanctions.Remaining( timed ).StartsWith( "for 2 more days" ) || StaffSanctions.Remaining( timed ) == "for 3 more days", "a timed ban counts down in days" );
		foreach ( var kind in new[] { DrnSanctionKind.Warn, DrnSanctionKind.Kick } )
			check( StaffSanctions.Add( Ids.Mod, "M", kind, 50, "x", admin ) is { Until: 0 } e && !StaffSanctions.IsActive( e ), $"a {kind} is one-off: never active, no end time" );
		check( StaffSanctions.MaxMuteMinutes == 10080 && StaffSanctions.MaxBanMinutes == 525600, "limits: mute up to 7 days, ban up to 365 days" );
		check( FileSystem.Data.Files.TryGetValue( "drn_staff/sanctions.json", out var file ) && JsonSerializer.Deserialize<List<StaffSanctions.Entry>>( file ).Count == 5,
			"every sanction and revoke is saved to drn_staff/sanctions.json" );
		check( StaffSanctions.View( timed, true ) is { Active: true, Revocable: true } && StaffSanctions.View( ban, true ) is { Active: false, Revocable: false, RevokedBy: "Alice" },
			"the view offers revoke only for active sanctions" );
	}
}

static class ContractChecks
{
	static string Source( string folder, string file ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, folder, file ) ).ReplaceLineEndings( "\n" );

	static string Body( string text, string signature )
	{
		var start = text.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var end = text.IndexOf( "\n\t}", start, StringComparison.Ordinal );
		return end < 0 ? text[start..] : text[start..end];
	}

	static bool InOrder( string text, params string[] steps )
	{
		var at = 0;
		foreach ( var step in steps )
		{
			var i = text.IndexOf( step, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + step.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		var host = Source( "sources", "DrnStaffAdmin.Server.cs" );
		// The prop safety rules offered to staff match the addon's own names and ranges.
		var ranges = Regex.Matches( Source( "sources", "SafeguardAdminRules.server.csx" ), "key == \"(\\w+)\" && value >= (\\d+) && value <= (\\d+)" )
			.ToDictionary( m => m.Groups[1].Value, m => (int.Parse( m.Groups[2].Value ), int.Parse( m.Groups[3].Value )) );
		// "Protect builds" is kept off by DrnBuildkit, and the collision limit is set by our own DrnSafeguardRules.
		check( ranges.Remove( "Protection" ) && Source( "sources", "DrnBuildkit.server.csx" ).Contains( "safeguard.SetSavedRule( \"Protection\", 0 )" ), "prop safety: Safeguard's own build protection stays off" );
		var ownRule = Regex.Match( Source( "sources", "DrnAddonLimitWriter.server.csx" ), "Collisions = \"(\\w+)\";[\\s\\S]*?value < (\\d+) \\|\\| value > (\\d+)" );
		check( ownRule.Success && ranges.TryAdd( ownRule.Groups[1].Value, (int.Parse( ownRule.Groups[2].Value ), int.Parse( ownRule.Groups[3].Value )) ), "prop safety: the collision limit is ours to set" );
		check( ranges.Count == DrnSafeguardCatalog.Rules.Length && DrnSafeguardCatalog.Rules.All( r => ranges.TryGetValue( r.Key, out var range ) && range == (r.Min, r.Max) ),
			$"prop safety: every Safeguard rule is listed with its range ({ranges.Count})" );
		check( DrnSafeguardCatalog.Rules.All( r => DrnSafeguardCatalog.Groups.Contains( r.Group ) ), "prop safety: every rule is in a shown group" );
		foreach ( var safety in new[] { "Safeguard", "SetSafeguard" } )
			check( Regex.IsMatch( host, $@"case DrnStaffOp\.{safety}: if \( Require\( caller, request, DrnStaffCapability\.Settings," ), $"prop safety: {safety} needs the live settings capability" );
		check( InOrder( Body( host, "private void SetSafeguard(" ), "rule is null", "value < rule.Min", "SafeguardSet( key, value, ref ok )", "Done(" ),
			"prop safety: a change is checked, applied by Safeguard, then audited" );
		var sanctions = Source( "sources", "DrnStaffAdmin.Sanctions.Server.cs" );
		var all = host + sanctions;

		// 1. Every op checks a capability, except the three that only reduce access and the two that check per kind.
		var handle = Body( host, "partial void Handle(" );
		check( InOrder( handle, "if ( !Networking.IsHost || caller is null || request == Guid.Empty || Connection.Find( caller.Id ) != caller ) return;",
				"var paced = ReadOnly( op ) ? GameManager.Current?.TakeReadBudget( caller ) == true : Paced( caller );", "switch ( op )" ),
			"every request: host only, the caller's own live connection, a request id, then pacing (reads share Server's read budget)" );
		var ops = typeof( DrnStaffOp ).GetFields( BindingFlags.Public | BindingFlags.Static ).Where( f => f.IsLiteral ).ToDictionary( f => f.Name, f => (string)f.GetRawConstantValue() );
		var cases = Regex.Matches( handle, @"case DrnStaffOp\.(?<op>\w+):(?<body>[^\n]*)" ).ToDictionary( m => m.Groups["op"].Value, m => m.Groups["body"].Value );
		var addon = Source( "sources", "DrnStaffAdmin.AddonSettings.Server.cs" );
		var elsewhere = Regex.Matches( addon, @"op != DrnStaffOp\.(\w+)" ).Select( m => m.Groups[1].Value ).ToHashSet();
		check( InOrder( Body( addon, "partial void AddonSettings(" ), "handled = true;", "if ( !Require( caller, request, DrnStaffCapability.Settings, op, first ) ) return;", "SetAddonSetting( caller, request, first, second );" ),
			"add-on settings: both ops need the Settings capability before anything is read or changed" );
		check( ops.Count >= 29 && ops.Keys.All( k => cases.ContainsKey( k ) != elsewhere.Contains( k ) ) && cases.Keys.All( ops.ContainsKey ) && elsewhere.All( ops.ContainsKey ), $"every DrnStaffOp has exactly one case in Handle ({ops.Count})" );
		var exempt = new HashSet<string> { "Access", "StopView", "DiagnosticsOff", "Sanction", "RevokeSanction" };
		foreach ( var (op, body) in cases.Where( c => !exempt.Contains( c.Key ) ) )
			check( Regex.IsMatch( body, @"^\s*if \( Require\( caller, request, DrnStaffCapability\.\w+, op[,\s)]" ), $"{op}: Require(…, DrnStaffCapability.…) before acting" );
		check( InOrder( handle, "default:", "AddonSettings( caller, request, op, first, second, ref handled );", "if ( !handled ) Refuse( caller, request, op, \"\", \"Unknown request.\" );", "return;" ), "an unknown op is refused and audited" );
		check( Body( host, "private void SendAccess(" ).Contains( "if ( !Has( actor, DrnStaffCapability.View ) ) { Answer( actor, request, true, \"\", DrnStaffAccess.None ); return; }" ),
			"Access: without View the answer is None (closed)" );
		check( Body( host, "private void StopView(" ).Contains( "views.Remove( actor.Id )" ) && Body( host, "private void DiagnosticsOff(" ).Contains( "diagnostics.Remove( actor.Id )" ),
			"StopView and DiagnosticsOff only remove the caller's own camera or overlay" );
		check( InOrder( Body( sanctions, "private void Sanction(" ), "ask.Kind is < DrnSanctionKind.Warn or > DrnSanctionKind.Ban", "if ( !Require( actor, request, DrnStaffCapability.ForSanction( ask.Kind ), kindOp, targetText ) ) return;", "StaffSanctions.Add(" )
			&& InOrder( Body( sanctions, "private void RevokeSanction(" ), "if ( !Require( actor, request, DrnStaffCapability.ForSanction( entry.Kind ), op, who ) ) return;", "StaffSanctions.Revoke(" ),
			"sanction and revoke require the capability for that kind before anything changes" );
		check( DrnStaffCapability.ForSanction( DrnSanctionKind.Warn ) == DrnStaffCapability.Warn && DrnStaffCapability.ForSanction( DrnSanctionKind.Mute ) == DrnStaffCapability.Mute
			&& DrnStaffCapability.ForSanction( DrnSanctionKind.Kick ) == DrnStaffCapability.Kick && DrnStaffCapability.ForSanction( DrnSanctionKind.Ban ) == DrnStaffCapability.Ban,
			"each sanction kind has its own capability" );
		check( Regex.IsMatch( host, @"private bool Has\( Connection actor, string capability \) =>\s*Application\.IsDedicatedServer && Networking\.IsHost && Access\?\.Has\( actor, capability \) == true;" ),
			"capabilities count only on the dedicated host" );

		// 2. Every change is audited: refusals and successes alike.
		check( InOrder( Body( host, "private void Refuse(" ), "StaffAudit.Write( actor, op, target, reason, false );", "Answer( actor, request, false, reason );" )
			&& InOrder( Body( host, "private void Done(" ), "StaffAudit.Write( actor, op, target, detail, true );", "Answer( actor, request, true, message, payload );" )
			&& InOrder( Body( host, "private bool Require(" ), "if ( Has( actor, capability ) ) return true;", "Refuse( actor, request, op, target," ),
			"Refuse writes a refused audit row, Done an accepted one; a missing capability is a Refuse" );
		foreach ( var method in new[] { "private void Assign(", "private void SaveGroup(", "private void DeleteGroup(", "private void SetView(", "private void SetSetting(",
			"private void ChangeMap(", "private void CleanupAll(", "private void CleanupPlayer(", "private void DiagnosticsOn(", "private void Sanction(", "private void RevokeSanction(",
			"private void SaveMaps(", "private void SettingsReload(" } )
		{
			var body = Body( all, method );
			var done = body.IndexOf( "Done(", StringComparison.Ordinal );
			var exits = body[..Math.Max( 0, done )].Split( '\n' ).Where( l => l.Contains( "return;" ) ).ToList();
			check( done > 0 && exits.All( l => l.Contains( "Refuse(" ) || l.Contains( "Require(" ) ),
				$"{method[13..^1]}: ends in Done, and every earlier exit is an audited Refuse" );
		}
		check( Regex.IsMatch( Body( host, "private void Answer(" ), @"using \( Rpc\.FilterInclude\( actor \) \)\s*Reply\( actor\.Id," ), "answers go only to the caller" );

		// 4. Hierarchy rules.
		var assign = Body( host, "private void Assign(" );
		check( InOrder( assign, "if ( account == actor.SteamId.Value ) { Refuse(", "You can't change your own group.", "if ( current is not null && current.Rank >= mine ) { Refuse(",
				"if ( target.Rank >= mine ) { Refuse(" ), "assign/revoke: never yourself, never someone ranked at or above you, only into groups below you" );
		var save = Body( host, "private void SaveGroup(" );
		check( InOrder( save, "if ( existing is not null && existing.Rank >= mine ) { Refuse(", "if ( edit.Rank >= mine ) { Refuse(",
				"if ( adding.Any( c => !held.Contains( c ) ) ) { Refuse(", "You can only grant what you have yourself." ), "group edit: only below your rank, stays below, grants only what you hold" );
		var delete = Body( host, "private void DeleteGroup(" );
		check( InOrder( delete, "if ( g.Rank >= RankOf( actor ) ) { Refuse(", "if ( Access.Groups.All.FirstOrDefault( x => x.Inherits == id ) is { } child ) { Refuse(", "ApplyGroups(" ),
			"delete: only below your rank, refused while another group inherits it" );
		check( InOrder( Body( host, "private void Spectate(" ), "if ( target == actor ) { Refuse(", "if ( !Outranks( actor, target ) ) { Refuse(", "SetView(" )
			&& Body( host, "private void CleanupPlayer(" ).Contains( "if ( !Outranks( actor, target ) ) { Refuse(" ),
			"spectate never yourself and only lower ranks; cleanup only lower ranks" );
		// Staff Admin (2026-12-19): cleaning up your own props is allowed and audited; only rank is checked.
		check( host.Contains( "private bool Outranks( Connection actor, Connection target ) => target == actor || RankOf( target ) < RankOf( actor ) || RankOf( target ) == 0;" )
			&& InOrder( Body( host, "private void CleanupPlayer(" ), "if ( target is null ) { Refuse(", "if ( !Outranks( actor, target ) ) { Refuse(", "CleanupSystem.CleanupPlayer( target );",
				"Done( actor, request, DrnStaffOp.CleanupPlayer," ) && !Body( host, "private void CleanupPlayer(" ).Contains( "target == actor" ),
			"cleanup: your own props are allowed (Outranks counts yourself) and the result is audited through Done" );
		// R-40 / P-21: the host's voice mute list.
		check( InOrder( Body( sanctions, "private void SyncVoiceMutes()" ), "Connection.All.Where( c => c.IsActive && StaffSanctions.IsMuted( c ) )",
				"if ( ids == sentVoiceMutes && !voiceMutesDirty ) return;", "sentVoiceMutes = ids;", "voiceMutesDirty = false;", "VoiceMutes( ids );" )
			&& host.Contains( "if ( sinceRecheck > 1 ) { sinceRecheck = 0; Recheck(); SyncVoiceMutes(); }" )
			&& InOrder( Body( sanctions, "void Component.INetworkListener.OnActive(" ), "StaffPlayers.Record( connection );", "voiceMutesDirty = true;" ),
			"voice mutes: active mutes of online players, broadcast once a second when they change and again after a join" );
		var sanction = Body( sanctions, "private void Sanction(" );
		check( InOrder( sanction, "if ( account == actor.SteamId.Value ) { Refuse(", "if ( !OutranksAccount( actor, account ) ) { Refuse(", "if ( reason.Length is < 3 or > MaxReason ) { Refuse(",
				"case DrnSanctionKind.Mute when minutes is < 1 or > StaffSanctions.MaxMuteMinutes:", "case DrnSanctionKind.Ban when minutes is < 0 or > StaffSanctions.MaxBanMinutes:",
				"case DrnSanctionKind.Warn or DrnSanctionKind.Kick when online is null:", "case DrnSanctionKind.Mute when StaffSanctions.ActiveMute( account ) is not null:",
				"case DrnSanctionKind.Ban when StaffSanctions.ActiveBan( account ) is not null:", "StaffSanctions.Add(" ) && sanctions.Contains( "private const int MaxReason = 200;" ),
			"sanction: never yourself, only lower ranks, reason 3-200, mute 1-10080 min, ban 0-525600, warn/kick online, one active mute or ban" );
		check( sanction.Contains( "var kindOp = $\"{op}.{ask.Kind.ToString().ToLowerInvariant()}\";" )
			&& Body( sanctions, "private void RevokeSanction(" ).Contains( "var op = $\"{DrnStaffOp.RevokeSanction}.{entry.Kind.ToString().ToLowerInvariant()}\";" ),
			"audit actions are sanction.<kind> and sanction.revoke.<kind>" );
		check( InOrder( Body( sanctions, "private void RevokeSanction(" ), "if ( entry is null || !StaffSanctions.IsActive( entry ) ) { Refuse(", "!OutranksAccount( actor, account ) ) { Refuse(" ),
			"revoke: only active entries, only on lower ranks" );
		check( Regex.IsMatch( sanctions, @"return theirs == 0 \? !HoldsRoleFileAccess\( account \) \|\| RankOf\( actor \) > 0 : theirs < RankOf\( actor \);" ),
			"an offline account: lower group rank, or no group (role-file staff only by ranked staff)" );
		check( InOrder( Body( sanctions, "bool Component.INetworkListener.AcceptConnection(" ), "var ban = StaffSanctions.ActiveBan( connection.SteamId.Value );", "if ( ban is null ) return true;", "return false;" ),
			"a player with an active ban is refused at join; others pass" );
		check( sanctions.Contains( "public static bool IsStaffMuted( Connection connection ) => Networking.IsHost && StaffSanctions.IsMuted( connection );" ), "IsStaffMuted answers only on the host" );
		check( InOrder( Body( host, "private void Recheck()" ), "var lost = !Has( actor, needed )", "Grant( actor.Id, 0, Guid.Empty );", "if ( actor is not null && Has( actor, DrnStaffCapability.Diagnostics ) ) continue;", "Sample( actor.Id, \"\" );" ),
			"lost access ends the camera and the diagnostics overlay" );

		// P-29 timed sanctions (4bc7e9b3): the page shows an active timed mute or ban as "until <date> (<time> left)",
		// never under a minute, and an ended one as "ended <date>"; a banned player's join refusal and a muted player's
		// notice give the time left.
		var page = Source( "client", "DrnStaffAdminPage.razor.cs" );
		check( Body( page, "private static string SanctionDetail( DrnStaffSanction s )" ).Contains(
				"DrnSanctionKind.Mute or DrnSanctionKind.Ban when s.Until == 0 => \"permanent\",\n\t\t\tDrnSanctionKind.Mute or DrnSanctionKind.Ban => s.Active ? $\"until {When( s.Until )} ({DrnFormat.Duration( Math.Max( 60, s.Until - DateTimeOffset.UtcNow.ToUnixTimeSeconds() ) )} left)\" : $\"ended {When( s.Until )}\"," ),
			"P-29: an active timed mute or ban reads \"until <date> (<time> left)\" with at least a minute; an ended one \"ended <date>\"; no end is permanent" );
		check( InOrder( Body( sanctions, "bool Component.INetworkListener.AcceptConnection( Connection connection, ref string reason )" ),
				"var ban = StaffSanctions.ActiveBan( connection.SteamId.Value );", "if ( ban is null ) return true;",
				"reason = $\"You're banned from this server {StaffSanctions.Remaining( ban )}: {ban.Reason}\";", "return false;" )
			&& sanctions.Contains( "$\"You're muted {StaffSanctions.Remaining( mute )}: {mute.Reason}\"" ),
			"P-29: an active ban refuses the join with the time left and reason; a mute notice gives the time left" );

		// 5. Players can't reach it; 6. the dev stand-in never runs on a server.
		var client = Path.Combine( AppContext.BaseDirectory, "client" );
		var concmds = Directory.EnumerateFiles( client ).Where( f => File.ReadAllText( f ).Contains( "[ConCmd(" ) ).Select( Path.GetFileName ).OrderBy( x => x ).ToArray();
		check( concmds.SequenceEqual( new[] { "DrnStaffAdminDev.cs", "DrnStaffAdminProbe.razor" } ), "only the dev stand-in and the dev probe have console commands: " + string.Join( ", ", concmds ) );
		var dev = Source( "client", "DrnStaffAdminDev.cs" );
		check( dev.StartsWith( "#if !SERVER" ) && dev.TrimEnd().EndsWith( "#endif" ), "DrnStaffAdminDev is client-only" );
		// The Active check comes before the command makes or changes anything (the probe may first close its own panel).
		foreach ( Match m in Regex.Matches( dev + Source( "client", "DrnStaffAdminProbe.razor" ), @"\[ConCmd\( ""(?<name>[^""]+)""[^\n]*\n[^\n]*\n\s*\{\s*\n(?<body>.*?)\n\t\}", RegexOptions.Singleline ) )
		{
			var body = m.Groups["body"].Value;
			var active = body.IndexOf( "DrnDevSession.Active", StringComparison.Ordinal );
			var acts = new[] { "new GameObject", "AddComponent", "Create<", "Dev.", "Seed", "Request", "ShowTab", "devAccess", "state =" }
				.Select( a => body.IndexOf( a, StringComparison.Ordinal ) ).Where( i => i >= 0 ).DefaultIfEmpty( int.MaxValue ).Min();
			check( m.Groups["name"].Value.StartsWith( "rp_dev_" ) && active >= 0 && active < acts && body.Split( '\n' ).Take( 3 ).Any( l => l.Contains( "DrnDevSession.Active" ) ),
				$"{m.Groups["name"].Value} is a dev command and checks DrnDevSession.Active before it makes or changes anything" );
		}
		var camera = Source( "client", "DrnStaffCamera.cs" );
		check( Regex.Matches( string.Join( "\n", Directory.EnumerateFiles( client ).Select( File.ReadAllText ) ), @"Create<DrnStaffCamera>" ).Count == 1
			&& Body( camera, "private static void Apply(" ).Contains( "instance = go.Components.Create<DrnStaffCamera>();" ) && camera.Contains( "DrnStaffAdmin.ViewGranted += Apply;" ),
			"the camera is made only when the host grants a view" );
		var overlay = Source( "client", "DrnStaffOverlay.razor.cs" );
		var ensures = Regex.Matches( string.Join( "\n", Directory.EnumerateFiles( client ).Where( f => !f.EndsWith( "DrnStaffOverlay.razor.cs" ) ).Select( File.ReadAllText ) ), @"DrnStaffOverlay\.Ensure\(" ).Count;
		check( overlay.Contains( "DrnStaffAdmin.DiagnosticsReceived += json =>" ) && ensures == 2 && camera.Contains( "DrnStaffOverlay.Ensure();" ) && dev.Contains( "DrnStaffOverlay.Ensure();" ),
			"the overlay is made only from a host diagnostics sample, a granted camera, or the dev stand-in" );
		var accessClient = Source( "client", "DrnStaffAdminAccess.cs" );
		check( Regex.IsMatch( accessClient, @"CanOpen[^\n]*Open" ) && accessClient.Contains( "DrnStaffCamera.End();" ) && accessClient.Contains( "DrnStaffOverlay.Stop();" ),
			"the page opens only when the host says Open; losing access ends the camera and overlay" );

		// 7. Host console.
		var access = Source( "sources", "StaffAccess.Server.cs" );
		check( Regex.IsMatch( access, @"private static bool CurrentOperator\( Connection caller, Scene scene \) =>\s*Application\.IsDedicatedServer && Networking\.IsHost && caller\?\.IsHost == true" ),
			"the console operator is the dedicated host itself" );
		foreach ( var cmd in new[] { "rp_staff_assign", "rp_staff_revoke", "rp_staff_groups" } )
		{
			var at = access.IndexOf( $"[ConCmd( \"{cmd}\", ConVarFlags.Server | ConVarFlags.Admin", StringComparison.Ordinal );
			check( at >= 0 && access.IndexOf( "if ( !CurrentOperator( caller, scene ) || !TryAppliedAccess( scene, out var access ) ) return;", at, StringComparison.Ordinal ) is var gate
				&& gate > at && gate - at < 400, $"{cmd}: server admin command, only for the current operator" );
		}
		check( InOrder( Body( host, "internal static void ConsoleAssign(" ), "ModerationRoles.ReadIndividualAccount( accountText )", "StaffAudit.Write( null," ),
			"console assignment checks the SteamID64 and is audited as the Server console (actor null)" );
	}
}
