// Behaviour checks for Status rows R-40, R-41, R-42, R-43 and R-57, sent through the real staff request handler.
// The staff screens, the Scoreboard buttons and real network figures are not covered here.
using System.Text.Json;

var count = 0;
var row = "";
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( $"{row}: {label}" ); count++; }

return GuardedRunner.Run( () =>
{
	var owner = new Connection( 76561198000000001, "Olive" );
	var mod = new Connection( 76561198000000003, "Max" );
	var pat = new Connection( 76561198000000004, "Pat" );
	Connection.All = new() { owner, mod, pat };
	var scene = new Scene();
	Game.ActiveScene = scene;
	scene.Components.Add( new MapInstance() );
	var access = StaffAccess.Current = new StaffAccess { Scene = scene };
	Check( access.Groups.TryChange( g =>
	{
		g.First( x => x.Id == "owner" ).Members.Add( new() { Account = owner.SteamId.Value.ToString() } );
		g.First( x => x.Id == "moderator" ).Members.Add( new() { Account = mod.SteamId.Value.ToString() } );
		return null;
	}, out var problem ), problem );
	var staff = new DrnStaffAdmin { Scene = scene };
	bool Audited( string action, bool ok ) => StaffAudit.Recent( 1 ) is [var a] && a.Action == action && a.Ok == ok;
	static T Read<T>( string json ) => JsonSerializer.Deserialize<T>( json );
	static string Ask( DrnSanctionKind kind, int minutes, string reason ) => JsonSerializer.Serialize( new DrnSanctionRequest( kind, minutes, reason ) );

	// ---- R-40: warn, mute, kick, ban; rank checked and audited ----
	row = "R-40";
	var id = pat.Id.ToString();
	Check( !staff.Send( pat, DrnStaffOp.Sanction, mod.Id.ToString(), Ask( DrnSanctionKind.Warn, 0, "rude" ) ).Ok && Audited( "sanction.warn", false ), "a player cannot sanction, and the refusal is audited" );
	Check( staff.Send( mod, DrnStaffOp.Sanction, id, Ask( DrnSanctionKind.Warn, 0, "rude" ) ).Ok && Audited( "sanction.warn", true )
		&& DarkRPNext.Client.DrnNotify.Shown[^1] is var warned && warned.To == (object)pat && warned.Kind == DarkRPNext.Client.DrnNotifyKind.Warning && warned.Title.Contains( "rude" ), "a moderator warns: the player is told and it is audited" );
	Check( staff.Send( mod, DrnStaffOp.Sanction, id, Ask( DrnSanctionKind.Mute, 10, "spam" ) ).Ok && DrnStaffAdmin.IsStaffMuted( pat ), "mute for ten minutes" );
	staff.Tick();
	Check( staff.Muted.Contains( pat.Id.ToString( "N" ) ), "voice mute is sent out" );
	Check( staff.Send( mod, DrnStaffOp.Sanction, id, Ask( DrnSanctionKind.Kick, 0, "cool off" ) ).Ok && GameManager.Current.Kicked.Single() == (pat, "cool off"), "kick" );
	Check( !staff.Send( mod, DrnStaffOp.Sanction, id, Ask( DrnSanctionKind.Ban, 60, "grief" ) ).Ok && staff.Accepts( pat, out _ ), "a moderator cannot ban" );
	Check( !staff.Send( mod, DrnStaffOp.Sanction, owner.Id.ToString(), Ask( DrnSanctionKind.Warn, 0, "no way" ) ).Ok, "nobody acts on a higher rank" );
	Check( !staff.Send( owner, DrnStaffOp.Sanction, owner.Id.ToString(), Ask( DrnSanctionKind.Warn, 0, "self" ) ).Ok, "or on themselves" );
	Check( staff.Send( owner, DrnStaffOp.Sanction, id, Ask( DrnSanctionKind.Ban, 60, "grief" ) ).Ok && !staff.Accepts( pat, out var why ) && why.Contains( "grief" ), "a ban refuses the next join with its reason" );
	var ban = StaffSanctions.ActiveBan( pat.SteamId.Value );
	Check( !staff.Send( mod, DrnStaffOp.RevokeSanction, ban.Id ).Ok && staff.Send( owner, DrnStaffOp.RevokeSanction, ban.Id ).Ok && staff.Accepts( pat, out _ )
		&& Audited( "sanction.revoke.ban", true ), "only someone who may ban lifts it, and that is audited" );

	// ---- R-41: offline player lookup ----
	row = "R-41";
	staff.Active( pat );
	Connection.All.Remove( pat );
	var account = pat.SteamId.Value.ToString();
	var found = Read<DrnStaffLookupMatches>( staff.Send( mod, DrnStaffOp.Lookup, account ).Json ).Matches.Single();
	Check( found is { Online: false, Name: "Pat", Visits: 1 } && found.Sanctions.Length == 4 && found.Account == account, "by SteamID64, offline: name, visits and all four sanctions" );
	Check( Read<DrnStaffLookupMatches>( staff.Send( mod, DrnStaffOp.Lookup, "pa" ).Json ).Matches.Single().Account == account, "by part of the name" );
	Check( found.Audit.Length == 0 && Read<DrnStaffLookupMatches>( staff.Send( owner, DrnStaffOp.Lookup, account ).Json ).Matches.Single().Audit.Length > 0, "the history is shown only to who may read the audit" );
	Check( !staff.Send( new Connection( 76561198000000009, "Eve" ), DrnStaffOp.Lookup, account ).Ok, "a player cannot look anyone up" );
	Check( staff.Send( mod, DrnStaffOp.Sanction, account, Ask( DrnSanctionKind.Mute, 5, "later" ) ).Ok == false, "an active mute is not stacked" );

	// ---- R-42: the map list ----
	row = "R-42";
	Check( !staff.Send( mod, DrnStaffOp.SaveMaps, "[\"facepunch.flatgrass\"]" ).Ok && !FileSystem.Data.Files.ContainsKey( StaffMaps.Path ), "a moderator cannot edit maps" );
	Check( !staff.Send( owner, DrnStaffOp.SaveMaps, "[\"not a map\"]" ).Ok && !staff.Send( owner, DrnStaffOp.SaveMaps, "[]" ).Ok && !staff.Send( owner, DrnStaffOp.SaveMaps, "{" ).Ok, "bad ids, an empty list and bad text are refused" );
	var saved = staff.Send( owner, DrnStaffOp.SaveMaps, "[\"facepunch.flatgrass\",\"facepunch.flatgrass\"]" );
	Check( saved.Ok && Read<string[]>( FileSystem.Data.Files[StaffMaps.Path] ) is ["facepunch.flatgrass"] && Audited( "maps.save", true ), "saved once each and audited" );
	Check( Read<DrnStaffMaps>( staff.Send( owner, DrnStaffOp.Maps ).Json ).Maps is ["thieves.rpdowntown3t", "facepunch.flatgrass"], "the running map is always listed" );
	FileSystem.Data.FailWrite = true;
	Check( !staff.Send( owner, DrnStaffOp.SaveMaps, "[\"facepunch.construct\"]" ).Ok, "a failed write is reported" );
	FileSystem.Data.FailWrite = false;

	// ---- R-43: diagnostics ----
	row = "R-43";
	owner.Stats.InBytesPerSecond = 2048;
	owner.Stats.OutBytesPerSecond = 1024;
	Check( !staff.Send( mod, DrnStaffOp.DiagnosticsOn ).Ok, "a moderator has no diagnostics" );
	Check( staff.Send( owner, DrnStaffOp.DiagnosticsOn ).Ok, "diagnostics on" );
	staff.Tick();
	var sample = Read<DrnStaffDiagnostics>( staff.Samples[^1].Json );
	Check( staff.Samples[^1].To == owner.Id && sample.MemoryMB == 512 && sample.Missing.StartsWith( "Not shown: CPU use, GPU, disk" ), "memory in MB and a plain line about what it cannot show" );
	Check( sample is { Players: 2, NetInKBps: 2, NetOutKBps: 1 }, "network in and out in KB per second" );
	Sandbox.Diagnostics.PerformanceStats.ApproximateProcessMemoryUsage = 0;
	staff.Tick();
	Check( Read<DrnStaffDiagnostics>( staff.Samples[^1].Json ) is { MemoryMB: -1 } blind && blind.Missing.Contains( "and memory" ), "unknown memory is said, not shown as a number" );
	Check( staff.Send( owner, DrnStaffOp.DiagnosticsOff ).Ok && staff.Samples[^1].Json == "", "off clears the overlay" );

	// ---- R-57: settings preview, status, reload and live change ----
	row = "R-57";
	foreach ( var op in new[] { DrnStaffOp.SettingsPreview, DrnStaffOp.SettingsStatus, DrnStaffOp.SettingsReload, DrnStaffOp.Settings } )
		Check( !staff.Send( mod, op ).Ok, "a moderator is refused " + op );
	Check( !staff.Send( mod, DrnStaffOp.SetSetting, "salary", value: 200 ).Ok && RpConfig.Salary == 100 && RpConfig.Reloads == 0, "and changes nothing" );
	Check( Read<DrnStaffSettingsText>( staff.Send( owner, DrnStaffOp.SettingsPreview ).Json ) is { Ok: true } preview && preview.Text.Contains( "120" ), "preview" );
	RpConfig.Preview = null;
	Check( Read<DrnStaffSettingsText>( staff.Send( owner, DrnStaffOp.SettingsPreview ).Json ) is { Ok: false }, "preview says when the files do not load" );
	Check( Read<DrnStaffSettingsText>( staff.Send( owner, DrnStaffOp.SettingsStatus ).Json ).Text is var status && status.Contains( "Custody: on" ) && status.Contains( "Parties: off" ), "status with the module list" );
	Check( staff.Send( owner, DrnStaffOp.SettingsReload ).Ok && RpConfig.Reloads == 1 && Audited( "settings.reload", true ), "reload, audited" );
	RpConfig.ReloadError = "settings.json line 3";
	Check( staff.Send( owner, DrnStaffOp.SettingsReload ) is { Ok: false, Message: "settings.json line 3" } && Audited( "settings.reload", false ), "a failed reload says why" );
	Check( staff.Send( owner, DrnStaffOp.SetSetting, "salary", value: 200 ).Ok && RpConfig.Salary == 200 && Audited( "setting.set", true ) && StaffAudit.Recent( 1 )[0].Detail.Contains( "100" ), "a live change records old and new" );
	Check( !staff.Send( owner, DrnStaffOp.SetSetting, "salary", value: 9000 ).Ok && !staff.Send( owner, DrnStaffOp.SetSetting, "secret", value: 1 ).Ok && RpConfig.Salary == 200, "out of range and unlisted keys are refused" );

	Console.WriteLine( $"StaffRows passed {count} checks" );
} );
