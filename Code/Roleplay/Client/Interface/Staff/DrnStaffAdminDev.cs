#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Editor dev session stand-in for the staff admin host (used only through <see cref="DrnStaffAdminLink"/> while
/// <see cref="DrnDevSession.Active"/>, which is always false on a server and outside the editor). You are an Owner
/// (rank 100) with every capability; sample groups, players, audit rows, settings and maps live in memory so every
/// tab and state can be seen. It applies the same rank and grant rules as the host and writes its own audit rows.
/// Spectating a sample player orbits your own player (there is no second player in the editor). Nothing is saved.
/// <c>rp_dev_staff_reset</c> reseeds it; <c>rp_dev_staff_access 0</c> turns your staff access off (the player view).
/// </summary>
internal static class DrnStaffAdminDev
{
	internal readonly record struct Answer( bool Ok, string Message, string Json );

	private sealed class Group
	{
		public string Id, Title, Inherits;
		public int Rank;
		public List<string> Caps = new();
		public List<(string Account, string Name)> Members = new();
	}

	private static List<Group> groups;
	private static List<DrnStaffAuditRow> audit;
	private static List<DrnStaffSetting> settings;
	private static readonly Dictionary<string, string> addonSettings = new() { ["stack.max_per_stack"] = "20", ["blueprint.paste_cooldown"] = null, ["safeguard.picking"] = "0" };
	private static string currentMap = "thieves.rpdowntown3t";
	private static bool diagnostics;
	private static RealTimeSince sinceSample;
	private static readonly DateTimeOffset started = DateTimeOffset.UtcNow;
	private static bool staff = true;
	/// <summary>rp_dev_staff_state: ok (default), fail (every request but access is refused) or hold (no answers).</summary>
	internal static string State { get; private set; } = "ok";

	[ConCmd( "rp_dev_staff_state", Help = "Editor dev session: ok, fail (requests refused: error state) or hold (no answers: loading, then timeout)." )]
	public static void SetState( string state )
	{
		if ( !DrnDevSession.Active ) return;
		State = state is "fail" or "hold" ? state : "ok";
		Log.Info( $"Dev staff admin answers: {State}." );
	}
	private const int MyRank = 100;

	[ConCmd( "rp_dev_staff_reset", Help = "Editor dev session: reseed the staff admin sample data." )]
	public static void Reset()
	{
		if ( !DrnDevSession.Active ) return;
		groups = null;
		Log.Info( "Dev staff admin reseeded." );
		DrnStaffAdmin.DevChanged();
	}

	[ConCmd( "rp_dev_staff_access", Help = "Editor dev session: 1 = you are an Owner in staff admin, 0 = an ordinary player." )]
	public static void SetAccess( int on )
	{
		if ( !DrnDevSession.Active ) return;
		staff = on != 0;
		DrnStaffAdmin.DevChanged();
	}

	private static string MyAccount => (Connection.Local?.SteamId.Value ?? 76561190000000001).ToString();
	private static string MyName => Connection.Local?.DisplayName ?? "You";

	private static void Seed()
	{
		if ( groups != null ) return;
		groups =
		[
			new() { Id = "owner", Title = "Owner", Rank = 100, Inherits = "admin", Caps = [DrnStaffCapability.Groups, DrnStaffCapability.Maps, DrnStaffCapability.Settings], Members = [(MyAccount, MyName)] },
			new() { Id = "admin", Title = "Admin", Rank = 80, Inherits = "moderator", Caps = [DrnStaffCapability.FreeCam, DrnStaffCapability.Diagnostics, DrnStaffCapability.Cleanup, DrnStaffCapability.Audit, DrnStaffCapability.Ban, "drn.custody.release"], Members = [("76561190000000011", "Sample admin")] },
			new() { Id = "moderator", Title = "Moderator", Rank = 50, Caps = [DrnStaffCapability.View, DrnStaffCapability.Spectate, DrnStaffCapability.Lookup, DrnStaffCapability.Warn, DrnStaffCapability.Mute, DrnStaffCapability.Kick, "drn.reports.read", "drn.reports.resolve", "drn.staff.message", "drn.custody.detain"], Members = [("76561190000000012", "Sample moderator"), ("76561190000000013", "Sample helper")] }
		];
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		audit =
		[
			new( now - 3600, "Sample admin", "76561190000000011", DrnStaffOp.CleanupPlayer, "Sample player 2", "14 props removed", true ),
			new( now - 2400, "Sample moderator", "76561190000000012", DrnStaffOp.Spectate, "Sample player 1", "", true ),
			new( now - 1800, "Sample player 3", "76561190000000023", DrnStaffOp.ChangeMap, "", "You don't have permission for that.", false ),
			new( now - 600, "Sample admin", "76561190000000011", DrnStaffOp.DiagnosticsOn, "", "", true )
		];
		maps = ["facepunch.flatgrass", "facepunch.construct"];
		sanctions =
		[
			new( "a1b2c3d4e5f6", "76561190000000032", "Banned sample", DrnSanctionKind.Ban, "Prop killing after two warnings", "Sample admin", now - 7200, now + 86400 * 3, true, "", true ),
			new( "b2c3d4e5f6a1", "76561190000000022", "Sample player 2", DrnSanctionKind.Warn, "Spamming the advert channel", "Sample moderator", now - 5400, 0, false, "", false ),
			new( "c3d4e5f6a1b2", "76561190000000031", "Offline sample", DrnSanctionKind.Mute, "Slurs in chat", "Sample moderator", now - 90000, now - 86400, false, "", false )
		];
		settings =
		[
			new( "MaxProps", "Props per player", false, 50, 0, 1000 ),
			new( "VoteDurationSeconds", "Vote length (seconds)", false, 60, 10, 600 ),
			new( "CashDropOnDeathPercent", "Cash dropped on death (%)", false, 100, 0, 100 ),
			new( "Building", "Building", true, 1, 0, 1 ),
			new( "Voting", "Voting", true, 1, 0, 1 )
		];
	}

	private static string[] Effective( Group g )
	{
		var set = new HashSet<string>();
		for ( var at = g; at != null; at = groups.FirstOrDefault( p => p.Id == at.Inherits && p.Rank < at.Rank ) )
			set.UnionWith( at.Caps );
		return DrnStaffCapability.All.Where( set.Contains ).ToArray();
	}

	private static string[] MyCaps => staff ? DrnStaffCapability.All.ToArray() : [];

	// Sample values: each rule's lowest value, or on for a switch.
	private static readonly Dictionary<string, int> devRules = new();
	private static DrnStaffSafeguard DevSafeguard() => new( true, DrnSafeguardCatalog.Rules
		.Select( r => new DrnStaffRule( r.Key, devRules.TryGetValue( r.Key, out var v ) ? v : r.IsSwitch ? 1 : r.Min ) ).ToArray() );

	private static Answer Json( object payload, string message = "" ) => new( true, message, JsonSerializer.Serialize( payload, payload.GetType() ) );

	private static DrnStaffAddonSettings AddonSample() => new( addonSettings
		.Select( s => new DrnStaffAddonSetting( s.Key, s.Value, s.Key == "stack.max_per_stack" ? "50" : "1" ) ).ToArray() );

	private static Answer Write( string op, string target, string detail, bool ok, string message )
	{
		audit.Add( new DrnStaffAuditRow( DateTimeOffset.UtcNow.ToUnixTimeSeconds(), MyName, MyAccount, op, target ?? "", ok ? detail ?? "" : message, ok ) );
		return new Answer( ok, message, "" );
	}

	private static Answer Refuse( string op, string target, string reason ) => Write( op, target, "", false, reason );

	internal static Answer Handle( string op, string first, string second, int value )
	{
		Seed();
		if ( op == DrnStaffOp.Access )
			return Json( staff ? new DrnStaffAccess( true, MyRank, "Owner", MyCaps ) : DrnStaffAccess.None );
		if ( !staff ) return Refuse( op, first, "You don't have permission for that." );

		switch ( op )
		{
			case DrnStaffOp.Overview:
				return Json( new DrnStaffOverview( currentMap, 4, 3, (long)(DateTimeOffset.UtcNow - started).TotalSeconds, groups.Count, audit.Count, 37,
					Enumerable.Reverse( audit ).Take( 5 ).ToArray() ) );
			case DrnStaffOp.Audit:
			{
				IEnumerable<DrnStaffAuditRow> rows = Enumerable.Reverse( audit );
				if ( first.Length > 0 ) rows = rows.Where( r => (r.Actor + r.Action + r.Target).Contains( first, StringComparison.OrdinalIgnoreCase ) );
				var list = rows.ToList();
				return Json( new DrnStaffAuditPage( list.Skip( value * 25 ).Take( 25 ).ToArray(), value, (value + 1) * 25 < list.Count, list.Count ) );
			}
			case DrnStaffOp.Groups:
				return Json( new DrnStaffGroups( groups.OrderByDescending( g => g.Rank ).Select( g => new DrnStaffGroup( g.Id, g.Title, g.Rank, g.Inherits ?? "",
					g.Caps.ToArray(), Effective( g ), g.Members.Select( m => new DrnStaffMember( m.Account, m.Name, m.Account == MyAccount,
						g.Rank < MyRank && m.Account != MyAccount ) ).ToArray(), g.Rank < MyRank ) ).ToArray(), MyRank, MyCaps ) );
			case DrnStaffOp.Assign:
			case DrnStaffOp.Revoke:
			{
				if ( first == MyAccount ) return Refuse( op, first, "You can't change your own group." );
				if ( first.Length != 17 || !first.All( char.IsDigit ) ) return Refuse( op, first, "That isn't a SteamID64." );
				var current = groups.FirstOrDefault( g => g.Members.Any( m => m.Account == first ) );
				var target = op == DrnStaffOp.Assign ? groups.FirstOrDefault( g => g.Id == second ) : null;
				if ( op == DrnStaffOp.Assign && target is null ) return Refuse( op, first, "That group doesn't exist." );
				if ( target is { Rank: >= MyRank } ) return Refuse( op, first, "You can only assign groups ranked below yours." );
				if ( op == DrnStaffOp.Revoke && current is null ) return Refuse( op, first, "They aren't in a group." );
				var name = current?.Members.First( m => m.Account == first ).Name ?? Players().FirstOrDefault( p => p.Account == first )?.Name ?? "";
				current?.Members.RemoveAll( m => m.Account == first );
				target?.Members.Add( (first, name) );
				var who = name.Length > 0 ? name : first;
				return Write( op, who, target is null ? $"from {current.Title}" : $"{current?.Title ?? "no group"} → {target.Title}", true,
					target is null ? $"{who} left {current.Title}." : $"{who} is now in {target.Title}." );
			}
			case DrnStaffOp.SaveGroup:
			{
				DrnStaffGroupEdit edit;
				try { edit = JsonSerializer.Deserialize<DrnStaffGroupEdit>( first ); } catch ( Exception ) { edit = null; }
				if ( edit is null || string.IsNullOrEmpty( edit.Id ) ) return Refuse( op, "", "That group isn't valid." );
				if ( edit.Rank is < 1 or >= MyRank ) return Refuse( op, edit.Id, "A group's rank must stay below yours." );
				if ( string.IsNullOrWhiteSpace( edit.Title ) || edit.Title.Trim().Length > 32 ) return Refuse( op, edit.Id, "Group names are 1-32 characters." );
				var parent = string.IsNullOrEmpty( edit.Inherits ) ? null : groups.FirstOrDefault( g => g.Id == edit.Inherits );
				if ( !string.IsNullOrEmpty( edit.Inherits ) && (parent is null || parent.Rank >= edit.Rank) ) return Refuse( op, edit.Id, $"{edit.Title} can only inherit a group ranked below it." );
				var g = groups.FirstOrDefault( x => x.Id == edit.Id );
				var created = g is null;
				if ( created ) groups.Add( g = new Group { Id = edit.Id } );
				g.Title = edit.Title.Trim();
				g.Rank = edit.Rank;
				g.Inherits = parent?.Id;
				g.Caps = (edit.Capabilities ?? []).Where( DrnStaffCapability.Known ).Distinct().ToList();
				return Write( created ? "group.create" : op, g.Title, $"rank {g.Rank}", true, created ? $"{g.Title} created." : $"{g.Title} saved." );
			}
			case DrnStaffOp.DeleteGroup:
			{
				var g = groups.FirstOrDefault( x => x.Id == first );
				if ( g is null ) return Refuse( op, first, "That group doesn't exist." );
				if ( g.Rank >= MyRank ) return Refuse( op, g.Title, "You can only delete groups ranked below yours." );
				if ( groups.FirstOrDefault( x => x.Inherits == g.Id ) is { } child ) return Refuse( op, g.Title, $"{child.Title} inherits it. Change that first." );
				groups.Remove( g );
				return Write( op, g.Title, $"{g.Members.Count} members removed", true, $"{g.Title} deleted." );
			}
			case DrnStaffOp.Players:
				return Json( Players() );
			case DrnStaffOp.Spectate:
			{
				var p = Players().FirstOrDefault( x => x.Id.ToString() == first );
				if ( p is null ) return Refuse( op, first, "That player left." );
				if ( p.Self ) return Refuse( op, p.Name, "You can't spectate yourself." );
				if ( p.Rank >= MyRank ) return Refuse( op, p.Name, "They rank at or above you." );
				// No second player in the editor: the camera orbits your own player.
				DrnStaffAdmin.DevGrant( DrnStaffView.Spectate, Connection.Local?.Id ?? Guid.Empty );
				return Write( op, p.Name, "", true, $"Spectating {p.Name}." );
			}
			case DrnStaffOp.FreeCam:
				DrnStaffAdmin.DevGrant( DrnStaffView.FreeCam, Guid.Empty );
				return Write( op, "", "", true, "Free camera on." );
			case DrnStaffOp.StopView:
				DrnStaffAdmin.DevGrant( DrnStaffView.None, Guid.Empty );
				return Write( op, "", "", true, "Camera back to you." );
			case DrnStaffOp.Settings:
				return Json( new DrnStaffSettings( true, settings.ToArray() ) );
			case DrnStaffOp.SetSetting:
			{
				var i = settings.FindIndex( s => s.Key == first );
				if ( i < 0 ) return Refuse( op, first, "That setting can't be changed live." );
				var s = settings[i];
				if ( value < s.Min || value > s.Max ) return Refuse( op, first, $"Use {s.Min}–{s.Max}." );
				settings[i] = s with { Value = value };
				return Write( op, first, $"{s.Value} → {value}", true, "Setting saved." );
			}
			case DrnStaffOp.Maps:
				return Json( MapsView() );
			case DrnStaffOp.ChangeMap:
			case DrnStaffOp.RestartMap:
			{
				var map = op == DrnStaffOp.RestartMap ? currentMap : first;
				if ( !MapsView().Maps.Contains( map ) ) return Refuse( op, first, "That map isn't on the server's list." );
				// The dev session never changes the editor's scene.
				return Write( op, map, "dev session: not loaded", true, op == DrnStaffOp.RestartMap
					? "Restarting the map in 10 seconds. (Dev session: nothing reloads.)" : $"Changing to {map} in 10 seconds. (Dev session: nothing reloads.)" );
			}
			case DrnStaffOp.CleanupAll:
				return Write( op, "map", "0 props removed", true, "Map cleaned up. 0 props removed. (Dev session: nothing removed.)" );
			case DrnStaffOp.CleanupPlayer:
			{
				var p = Players().FirstOrDefault( x => x.Id.ToString() == first );
				if ( p is null ) return Refuse( op, first, "That player left." );
				if ( !p.Self && p.Rank >= MyRank ) return Refuse( op, p.Name, "They rank at or above you." );
				return Write( op, p.Name, $"{p.Props} props removed", true, $"Removed {p.Props} of {p.Name}'s props. (Dev session: nothing removed.)" );
			}
			case DrnStaffOp.DiagnosticsOn:
				diagnostics = true;
				sinceSample = 1;
				DrnStaffOverlay.Ensure();
				return Write( op, "", "", true, "Diagnostics on." );
			case DrnStaffOp.DiagnosticsOff:
				diagnostics = false;
				DrnStaffAdmin.DevSample( null );
				return Write( op, "", "", true, "Diagnostics off." );
			case DrnStaffOp.Sanction:
				return DevSanction( first, second );
			case DrnStaffOp.RevokeSanction:
			{
				var e = sanctions.FirstOrDefault( s => s.Id == first );
				if ( e is null || !e.Active ) return Refuse( op, first, "That sanction isn't active." );
				sanctions[sanctions.IndexOf( e )] = e with { Active = false, RevokedBy = MyName, Revocable = false };
				var who = e.Name.Length > 0 ? e.Name : e.Account;
				return Write( $"{op}.{e.Kind.ToString().ToLowerInvariant()}", who, $"was: {e.Reason}", true,
					e.Kind == DrnSanctionKind.Ban ? $"{who} is no longer banned." : $"{who} is no longer muted." );
			}
			case DrnStaffOp.Lookup:
			{
				var text = (first ?? "").Trim();
				if ( text.Length < 2 ) return new Answer( false, "Type at least 2 characters or a SteamID64.", "" );
				var rows = Known().Where( k => k.Account == text || k.Name.Contains( text, StringComparison.OrdinalIgnoreCase ) ).Take( 8 )
					.Select( k => LookupRow( k.Account, k.Name, k.Online, k.Rank, k.Group ) ).ToArray();
				if ( rows.Length == 0 && text.Length == 17 && text.All( char.IsDigit ) ) rows = [LookupRow( text, "", false, 0, "" )];
				return Json( new DrnStaffLookupMatches( rows ), rows.Length == 0 ? "Nobody by that name or SteamID64 has been seen on this server." : "" );
			}
			case DrnStaffOp.SaveMaps:
			{
				string[] asked;
				try { asked = JsonSerializer.Deserialize<string[]>( first ?? "" ); } catch ( Exception ) { asked = null; }
				if ( asked is null ) return Refuse( op, "", "That map list isn't valid." );
				var clean = asked.Select( m => (m ?? "").Trim().ToLowerInvariant() ).ToList();
				var bad = clean.FirstOrDefault( m => m.Split( '.' ) is not { Length: 2 } parts || parts.Any( p => p.Length < 2 ) );
				if ( bad is not null ) return Refuse( op, bad, $"\"{bad}\" isn't a map id (org.map)." );
				clean = clean.Distinct().ToList();
				if ( clean.Count == 0 ) return Refuse( op, "", "Keep at least one map." );
				if ( clean.Count > 32 ) return Refuse( op, "", "At most 32 maps." );
				maps = clean;
				Write( op, "map list", string.Join( " ", clean ), true, "Map list saved." );
				return Json( MapsView(), "Map list saved." );
			}
			case DrnStaffOp.SettingsPreview:
				return Json( new DrnStaffSettingsText( "Preview", "Dev session: the settings files on disk match what's running. Nothing would change.", true ) );
			case DrnStaffOp.SettingsStatus:
				return Json( new DrnStaffSettingsText( "Status", "Dev session sample\nSettings: darkrp/settings.json (loaded)\nMap file: none\n\nModules\n"
					+ string.Join( "\n", settings.Where( s => s.IsModule ).Select( s => $"{s.Key}: {(s.Value != 0 ? "on" : "off")}" ) ), true ) );
			case DrnStaffOp.Safeguard:
				return Json( DevSafeguard() );
			case DrnStaffOp.SetSafeguard:
				devRules[first] = value;
				Write( op, first, value.ToString(), true, "" );
				return Json( DevSafeguard(), "Changed. (Dev session: no rules applied.)" );
			case DrnStaffOp.SettingsReload:
				Write( op, "settings", "", true, "Settings reloaded." );
				return Json( new DrnStaffSettings( true, settings.ToArray() ), "Settings reloaded. (Dev session: nothing read from disk.)" );
			case DrnStaffOp.SetAddonSetting:
			{
				if ( !addonSettings.ContainsKey( first ) ) return Refuse( op, first, "That setting can't be changed." );
				addonSettings[first] = second.Length == 0 ? null : second;
				Write( op, first, second.Length == 0 ? "default" : second, true, "Setting saved." );
				return Json( AddonSample(), "Setting saved." );
			}
			case DrnStaffOp.AddonSettings:
				return Json( AddonSample() );
			case DrnStaffOp.Addons:
				return Json( new DrnStaffAddons( true, [
					new( "drn.taxi_driver", "Taxi driver", "job", true, "drn.taxi_driver · From the sample_jobs pack" ),
					new( "drn.burger", "Burger", "product", true, "drn.burger · From a compiled server module" ),
					new( "", "Rejected vehicle catalogue", "vehicle", false, "Rejected: sample vehicle id 'car 1' is not a valid id." )] ) );
			default:
				return Refuse( op, "", "Unknown request." );
		}
	}

	private static List<DrnStaffSanction> sanctions;
	private static List<string> maps;

	private static DrnStaffMaps MapsView() => new( currentMap, new[] { currentMap }.Concat( maps ).Distinct().ToArray() );

	/// <summary>Everyone the stand-in "has seen": the sample players online plus two offline accounts.</summary>
	private static IEnumerable<(string Account, string Name, bool Online, int Rank, string Group)> Known()
	{
		foreach ( var p in Players() )
			yield return (p.Account, p.Name, true, p.Rank, groups.FirstOrDefault( g => g.Members.Any( m => m.Account == p.Account ) )?.Title ?? "");
		yield return ("76561190000000031", "Offline sample", false, 0, "");
		yield return ("76561190000000032", "Banned sample", false, 0, "");
	}

	private static DrnStaffLookup LookupRow( string account, string name, bool online, int rank, string group )
	{
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var actionable = account != MyAccount && rank < MyRank;
		var mine = sanctions.Where( s => s.Account == account ).Reverse().Select( s => s with { Revocable = actionable && s.Active } ).ToArray();
		var rows = Enumerable.Reverse( audit ).Where( r => r.ActorAccount == account || r.Target.Contains( account ) || (name.Length > 0 && r.Target.Contains( name )) ).Take( 25 ).ToArray();
		var seen = name.Length > 0;
		return new DrnStaffLookup( account, name, online, seen ? now - 86400 * 12 : 0, seen ? (online ? now : now - 86400 * 2) : 0, seen ? 7 : 0,
			group, rank, mine, rows, actionable );
	}

	private static Answer DevSanction( string target, string json )
	{
		DrnSanctionRequest ask;
		try { ask = JsonSerializer.Deserialize<DrnSanctionRequest>( json ?? "" ); } catch ( Exception ) { ask = null; }
		if ( ask is null || ask.Kind is < DrnSanctionKind.Warn or > DrnSanctionKind.Ban ) return Refuse( DrnStaffOp.Sanction, target, "That sanction isn't valid." );
		var op = $"{DrnStaffOp.Sanction}.{ask.Kind.ToString().ToLowerInvariant()}";
		var online = Players().FirstOrDefault( p => p.Id.ToString() == target || p.Account == target );
		var known = Known().FirstOrDefault( k => k.Account == (online?.Account ?? target) );
		if ( online is null && (target.Length != 17 || !target.All( char.IsDigit )) ) return Refuse( op, target, "That player isn't online and isn't a SteamID64." );
		var account = online?.Account ?? target;
		var name = online?.Name ?? known.Name ?? "";
		var who = name.Length > 0 ? $"{name} ({account})" : account;
		if ( account == MyAccount ) return Refuse( op, who, "You can't sanction yourself." );
		if ( (online?.Rank ?? known.Rank) >= MyRank ) return Refuse( op, who, "They rank at or above you." );
		var reason = (ask.Reason ?? "").Trim();
		if ( reason.Length is < 3 or > 200 ) return Refuse( op, who, "Give a reason (3 to 200 characters)." );
		if ( ask.Kind == DrnSanctionKind.Mute && ask.Minutes is < 1 or > 10080 ) return Refuse( op, who, "A mute lasts 1 minute to 7 days." );
		if ( ask.Kind == DrnSanctionKind.Ban && ask.Minutes is < 0 or > 525600 ) return Refuse( op, who, "A ban lasts up to 365 days, or 0 for permanent." );
		if ( ask.Kind is DrnSanctionKind.Warn or DrnSanctionKind.Kick && online is null ) return Refuse( op, who, "They aren't online." );
		if ( ask.Kind is DrnSanctionKind.Mute or DrnSanctionKind.Ban && sanctions.Any( s => s.Account == account && s.Kind == ask.Kind && s.Active ) )
			return Refuse( op, who, ask.Kind == DrnSanctionKind.Ban ? "They're already banned. Lift that ban first." : "They're already muted. Lift that mute first." );
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var timed = ask.Kind is DrnSanctionKind.Mute or DrnSanctionKind.Ban;
		var until = timed && ask.Minutes > 0 ? now + ask.Minutes * 60L : 0;
		sanctions.Add( new DrnStaffSanction( Guid.NewGuid().ToString( "N" )[..12], account, name, ask.Kind, reason, MyName, now, until, timed, "", timed ) );
		var length = !timed ? "" : until == 0 ? "permanent" : DrnFormat.Duration( ask.Minutes * 60L );
		return Write( op, who, length.Length > 0 ? $"{length}: {reason}" : reason, true, ask.Kind switch
		{
			DrnSanctionKind.Warn => $"{name} was warned.",
			DrnSanctionKind.Mute => $"{name} is muted for {length}.",
			DrnSanctionKind.Kick => $"{name} was kicked. (Dev session: nobody left.)",
			_ => until == 0 ? $"{who} is banned permanently." : $"{who} is banned for {length}."
		} );
	}

	private static DrnStaffPlayer[] Players()
	{
		var self = Connection.Local;
		return
		[
			new( self?.Id ?? Guid.Empty, MyName, MyAccount, 3, 0, MyRank, true ),
			new( new Guid( "00000000-0000-0000-0000-000000000011" ), "Sample admin", "76561190000000011", 0, 42, 80, false ),
			new( new Guid( "00000000-0000-0000-0000-000000000021" ), "Sample player 1", "76561190000000021", 12, 58, 0, false ),
			new( new Guid( "00000000-0000-0000-0000-000000000022" ), "Sample player 2", "76561190000000022", 22, 91, 0, false )
		];
	}

	/// <summary>Diagnostics samples once a second while on. Called by the overlay each frame.</summary>
	internal static void Pump()
	{
		if ( !DrnDevSession.Active || !diagnostics || sinceSample < 1 ) return;
		if ( !staff ) { diagnostics = false; DrnStaffAdmin.DevSample( null ); return; }
		sinceSample = 0;
		var fps = Time.Delta > 0 ? 1f / Time.Delta : 0f;
		DrnStaffAdmin.DevSample( JsonSerializer.Serialize( new DrnStaffDiagnostics( fps, Time.Delta * 1000f, 4,
			Game.ActiveScene?.GetAllObjects( true ).Count() ?? 0, 37, (long)(DateTimeOffset.UtcNow - started).TotalSeconds, 48,
			[new( "Sample player 2", 22 ), new( "Sample player 1", 12 ), new( MyName, 3 )],
			18.4f, 42.7f, 1536, "Not shown: CPU use, GPU, disk and per-system timings (the engine doesn't give them to game code). Dev session: sample figures." ) ) );
	}
}
#endif
