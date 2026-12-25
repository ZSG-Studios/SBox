using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace DarkRPNext;

/// <summary>
/// Host side of staff administration. Every request: paced per caller, capability checked at execution through
/// <see cref="StaffAccess"/>, role hierarchy checked (staff act only on groups and people ranked below them, never
/// on themselves), then written to <see cref="StaffAudit"/>. Reads by permitted staff are not audited (the audit
/// page would fill with its own reads); every change, camera, map, cleanup and diagnostics action is, and so is
/// every refusal (once a minute per caller and request kind, so a spamming client can't flush the log).
/// </summary>
public sealed partial class DrnStaffAdmin
{
	private const int PacePerSecond = 8;
	private readonly Dictionary<Guid, (DrnStaffView Mode, Guid Target)> views = new();
	private readonly HashSet<Guid> diagnostics = new();
	private readonly Dictionary<Guid, (RealTimeSince Window, int Count)> pace = new();
	private readonly Dictionary<(Guid, string), RealTimeSince> refusals = new();
	private RealTimeSince sinceSample, sinceRecheck;
	private float frameTotal;
	private int frameCount;
	private static readonly DateTimeOffset Started = DateTimeOffset.UtcNow;
	private bool changingMap;

	partial void Start()
	{
		Listen( Stage.StartUpdate, 0, Frame, "DrnStaffAdmin" );
	}

	private StaffAccess Access => StaffAccess.Get( Scene );

	private bool Has( Connection actor, string capability ) =>
		Application.IsDedicatedServer && Networking.IsHost && Access?.Has( actor, capability ) == true;

	private int RankOf( Connection actor ) => Access?.Rank( actor ) ?? 0;

	private static long UptimeSeconds => (long)(DateTimeOffset.UtcNow - Started).TotalSeconds;

	partial void Handle( Connection caller, Guid request, string op, string first, string second, int value )
	{
		if ( !Networking.IsHost || caller is null || request == Guid.Empty || Connection.Find( caller.Id ) != caller ) return;
		// Reads share Server's read budget (R-45); actions keep this system's own pace.
		var paced = ReadOnly( op ) ? GameManager.Current?.TakeReadBudget( caller ) == true : Paced( caller );
		if ( !paced ) { Answer( caller, request, false, "Too many requests. Wait a moment." ); return; }

		switch ( op )
		{
			case DrnStaffOp.Access: SendAccess( caller, request ); return;
			case DrnStaffOp.Overview: if ( Require( caller, request, DrnStaffCapability.View, op ) ) Overview( caller, request ); return;
			case DrnStaffOp.Audit: if ( Require( caller, request, DrnStaffCapability.Audit, op ) ) Answer( caller, request, true, "", StaffAudit.Read( value, first ) ); return;
			case DrnStaffOp.Groups: if ( Require( caller, request, DrnStaffCapability.Groups, op ) ) Answer( caller, request, true, "", GroupsView( caller ) ); return;
			case DrnStaffOp.Assign: if ( Require( caller, request, DrnStaffCapability.Groups, op, first ) ) Assign( caller, request, first, second ); return;
			case DrnStaffOp.Revoke: if ( Require( caller, request, DrnStaffCapability.Groups, op, first ) ) Assign( caller, request, first, null ); return;
			case DrnStaffOp.SaveGroup: if ( Require( caller, request, DrnStaffCapability.Groups, op ) ) SaveGroup( caller, request, first ); return;
			case DrnStaffOp.DeleteGroup: if ( Require( caller, request, DrnStaffCapability.Groups, op, first ) ) DeleteGroup( caller, request, first ); return;
			case DrnStaffOp.Players: if ( Require( caller, request, DrnStaffCapability.View, op ) ) Answer( caller, request, true, "", Players( caller ) ); return;
			case DrnStaffOp.Spectate: if ( Require( caller, request, DrnStaffCapability.Spectate, op, first ) ) Spectate( caller, request, first ); return;
			case DrnStaffOp.FreeCam: if ( Require( caller, request, DrnStaffCapability.FreeCam, op ) ) SetView( caller, request, DrnStaffView.FreeCam, Guid.Empty, "Free camera on" ); return;
			case DrnStaffOp.StopView: StopView( caller, request ); return;
			case DrnStaffOp.Settings: if ( Require( caller, request, DrnStaffCapability.Settings, op ) ) Answer( caller, request, true, "", StaffLiveSettings.Read() ); return;
			case DrnStaffOp.SetSetting: if ( Require( caller, request, DrnStaffCapability.Settings, op, first ) ) SetSetting( caller, request, first, value ); return;
			case DrnStaffOp.Safeguard: if ( Require( caller, request, DrnStaffCapability.Settings, op ) ) Answer( caller, request, true, "", SafeguardView() ); return;
			case DrnStaffOp.SetSafeguard: if ( Require( caller, request, DrnStaffCapability.Settings, op, first ) ) SetSafeguard( caller, request, first, value ); return;
			case DrnStaffOp.Maps: if ( Require( caller, request, DrnStaffCapability.Maps, op ) ) Answer( caller, request, true, "", new DrnStaffMaps( CurrentMap(), StaffMaps.Allowed( CurrentMap() ) ) ); return;
			case DrnStaffOp.ChangeMap: if ( Require( caller, request, DrnStaffCapability.Maps, op, first ) ) ChangeMap( caller, request, first ); return;
			case DrnStaffOp.RestartMap: if ( Require( caller, request, DrnStaffCapability.Maps, op ) ) ChangeMap( caller, request, CurrentMap(), restart: true ); return;
			case DrnStaffOp.CleanupAll: if ( Require( caller, request, DrnStaffCapability.Cleanup, op ) ) CleanupAll( caller, request ); return;
			case DrnStaffOp.CleanupPlayer: if ( Require( caller, request, DrnStaffCapability.Cleanup, op, first ) ) CleanupPlayer( caller, request, first ); return;
			case DrnStaffOp.DiagnosticsOn: if ( Require( caller, request, DrnStaffCapability.Diagnostics, op ) ) DiagnosticsOn( caller, request ); return;
			case DrnStaffOp.DiagnosticsOff: DiagnosticsOff( caller, request ); return;
			case DrnStaffOp.Sanction: Sanction( caller, request, first, second ); return;
			case DrnStaffOp.RevokeSanction: RevokeSanction( caller, request, first ); return;
			case DrnStaffOp.Lookup: if ( Require( caller, request, DrnStaffCapability.Lookup, op ) ) Lookup( caller, request, first ); return;
			case DrnStaffOp.SaveMaps: if ( Require( caller, request, DrnStaffCapability.Maps, op ) ) SaveMaps( caller, request, first ); return;
			case DrnStaffOp.SettingsPreview: if ( Require( caller, request, DrnStaffCapability.Settings, op ) ) SettingsPreview( caller, request ); return;
			case DrnStaffOp.SettingsStatus: if ( Require( caller, request, DrnStaffCapability.Settings, op ) ) SettingsStatus( caller, request ); return;
			case DrnStaffOp.SettingsReload: if ( Require( caller, request, DrnStaffCapability.Settings, op ) ) SettingsReload( caller, request ); return;
			case DrnStaffOp.Addons: if ( Require( caller, request, DrnStaffCapability.View, op ) ) AddonList( caller, request ); return;
			default:
				var handled = false;
				AddonSettings( caller, request, op, first, second, ref handled );
				if ( !handled ) Refuse( caller, request, op, "", "Unknown request." );
				return;
		}
	}

	// ---- replies, pacing, permission ----

	private void Answer( Connection actor, Guid request, bool ok, string message, object payload = null )
	{
		var json = payload is null ? "" : JsonSerializer.Serialize( payload, payload.GetType() );
		using ( Rpc.FilterInclude( actor ) )
			Reply( actor.Id, request, ok, message ?? "", json );
	}

	private static bool ReadOnly( string op ) => op is DrnStaffOp.Access or DrnStaffOp.Overview or DrnStaffOp.Audit or DrnStaffOp.Groups
		or DrnStaffOp.Players or DrnStaffOp.Settings or DrnStaffOp.Maps or DrnStaffOp.Lookup or DrnStaffOp.Addons
		or DrnStaffOp.SettingsPreview or DrnStaffOp.SettingsStatus or DrnStaffOp.Safeguard or DrnStaffOp.AddonSettings;

	static partial void LogStaffPace( Connection actor );
	private bool Paced( Connection actor )
	{
		var entry = pace.GetValueOrDefault( actor.Id );
		if ( entry.Window > 1 ) entry = (0, 0);
		entry.Count++;
		pace[actor.Id] = entry;
		if ( entry.Count > PacePerSecond ) LogStaffPace( actor );
		return entry.Count <= PacePerSecond;
	}

	/// <summary>Capability check at execution. A refusal is answered and audited.</summary>
	private bool Require( Connection actor, Guid request, string capability, string op, string target = "" )
	{
		if ( Has( actor, capability ) ) return true;
		Refuse( actor, request, op, target, "You don't have permission for that." );
		return false;
	}

	private void Refuse( Connection actor, Guid request, string op, string target, string reason )
	{
		var key = (actor.Id, op ?? "");
		if ( !refusals.TryGetValue( key, out var since ) || since > 60 )
		{
			refusals[key] = 0;
			StaffAudit.Write( actor, op, target, reason, false );
		}
		Answer( actor, request, false, reason );
	}

	private void Done( Connection actor, Guid request, string op, string target, string detail, string message, object payload = null )
	{
		StaffAudit.Write( actor, op, target, detail, true );
		Answer( actor, request, true, message, payload );
	}

	private void SendAccess( Connection actor, Guid request )
	{
		if ( !Has( actor, DrnStaffCapability.View ) ) { Answer( actor, request, true, "", DrnStaffAccess.None ); return; }
		var group = Access.Groups.GroupOf( actor.SteamId.Value );
		Answer( actor, request, true, "", new DrnStaffAccess( true, RankOf( actor ), group?.Title ?? "", Access.Capabilities( actor ) ) );
	}

	private static Connection FindConnection( string id ) =>
		Guid.TryParse( id, out var guid ) ? Connection.Find( guid ) : null;

	private static Connection Online( long account ) => Connection.All.FirstOrDefault( c => c.SteamId.Value == account );

	private static string Name( Connection c ) => c?.DisplayName ?? "";

	/// <summary>Staff act on people ranked below them; anyone outside a group is rank 0.</summary>
	private bool Outranks( Connection actor, Connection target ) => target == actor || RankOf( target ) < RankOf( actor ) || RankOf( target ) == 0;

	// ---- overview, players ----

	private void Overview( Connection actor, Guid request )
	{
		var connections = Connection.All.Where( c => c.IsActive ).ToList();
		var recent = Has( actor, DrnStaffCapability.Audit ) ? StaffAudit.Recent( 5 ) : [];
		Answer( actor, request, true, "", new DrnStaffOverview( CurrentMap(), connections.Count,
			connections.Count( c => Has( c, DrnStaffCapability.View ) ), UptimeSeconds, Access.Groups.All.Count,
			Has( actor, DrnStaffCapability.Audit ) ? StaffAudit.Count : -1, PropCounts().Sum( p => p.Value ), recent ) );
	}

	private Dictionary<Guid, int> PropCounts()
	{
		var counts = new Dictionary<Guid, int>();
		foreach ( var o in Scene.GetAllComponents<Ownable>() )
			if ( o.Owner is { } owner ) counts[owner.Id] = counts.GetValueOrDefault( owner.Id ) + 1;
		return counts;
	}

	private DrnStaffPlayer[] Players( Connection actor )
	{
		var props = PropCounts();
		return Connection.All.Where( c => c.IsActive ).OrderBy( c => Name( c ), StringComparer.OrdinalIgnoreCase )
			.Select( c => new DrnStaffPlayer( c.Id, Name( c ), c.SteamId.Value.ToString(), props.GetValueOrDefault( c.Id ),
				(int)c.Ping, RankOf( c ), c == actor ) ).Take( 256 ).ToArray();
	}

	// ---- groups ----

	private DrnStaffGroups GroupsView( Connection actor )
	{
		var mine = RankOf( actor );
		var self = actor.SteamId.Value.ToString();
		var rows = Access.Groups.All.OrderByDescending( g => g.Rank ).Select( g => new DrnStaffGroup(
			g.Id, g.Title, g.Rank, g.Inherits ?? "", g.Capabilities.ToArray(), Access.Groups.Effective( g.Id ).ToArray(),
			g.Members.Select( m =>
			{
				var online = long.TryParse( m.Account, out var a ) ? Online( a ) : null;
				return new DrnStaffMember( m.Account, online is null ? m.Name : Name( online ), online is not null,
					g.Rank < mine && m.Account != self );
			} ).ToArray(), g.Rank < mine ) ).ToArray();
		return new DrnStaffGroups( rows, mine, Access.Capabilities( actor ) );
	}

	private void Assign( Connection actor, Guid request, string accountText, string groupId )
	{
		var op = groupId is null ? DrnStaffOp.Revoke : DrnStaffOp.Assign;
		long account;
		try { account = ModerationRoles.ReadIndividualAccount( accountText ); }
		catch ( JsonException ) { Refuse( actor, request, op, accountText, "That isn't a SteamID64." ); return; }
		if ( account == actor.SteamId.Value ) { Refuse( actor, request, op, accountText, "You can't change your own group." ); return; }

		var mine = RankOf( actor );
		var groups = Access.Groups;
		var current = groups.GroupOf( account );
		if ( current is not null && current.Rank >= mine ) { Refuse( actor, request, op, accountText, "They rank at or above you." ); return; }
		StaffGroups.Group target = null;
		if ( groupId is not null )
		{
			target = groups.Find( groupId );
			if ( target is null ) { Refuse( actor, request, op, accountText, "That group doesn't exist." ); return; }
			if ( target.Rank >= mine ) { Refuse( actor, request, op, accountText, "You can only assign groups ranked below yours." ); return; }
		}
		else if ( current is null ) { Refuse( actor, request, op, accountText, "They aren't in a group." ); return; }

		var name = Name( Online( account ) );
		if ( !ApplyGroups( list =>
		{
			string keep = null;
			foreach ( var g in list )
			{
				var found = g.Members.FirstOrDefault( m => m.Account == account.ToString() );
				if ( found is null ) continue;
				keep = found.Name;
				g.Members.Remove( found );
			}
			if ( target is not null )
				list.First( g => g.Id == target.Id ).Members.Add( new StaffGroups.Member { Account = account.ToString(), Name = name.Length > 0 ? name : keep ?? "" } );
			return null;
		}, out var error ) ) { Refuse( actor, request, op, accountText, error ); return; }

		var who = name.Length > 0 ? $"{name} ({account})" : account.ToString();
		Done( actor, request, op, who, target is null ? $"from {current.Title}" : $"{current?.Title ?? "no group"} → {target.Title}",
			target is null ? $"{who} left {current.Title}." : $"{who} is now in {target.Title}." );
	}

	private void SaveGroup( Connection actor, Guid request, string json )
	{
		const string op = DrnStaffOp.SaveGroup;
		DrnStaffGroupEdit edit;
		try { edit = JsonSerializer.Deserialize<DrnStaffGroupEdit>( json ); }
		catch ( Exception ) { edit = null; }
		if ( edit is null || !StaffGroups.ValidId( edit.Id ) ) { Refuse( actor, request, op, "", "That group isn't valid." ); return; }

		var mine = RankOf( actor );
		var existing = Access.Groups.Find( edit.Id );
		if ( existing is not null && existing.Rank >= mine ) { Refuse( actor, request, op, edit.Id, "You can only edit groups ranked below yours." ); return; }
		if ( edit.Rank >= mine ) { Refuse( actor, request, op, edit.Id, "A group's rank must stay below yours." ); return; }
		var held = Access.Capabilities( actor ).ToHashSet();
		var caps = (edit.Capabilities ?? []).Distinct().ToList();
		var adding = caps.Where( c => existing?.Capabilities.Contains( c ) != true ).ToList();
		if ( adding.Any( c => !held.Contains( c ) ) ) { Refuse( actor, request, op, edit.Id, "You can only grant what you have yourself." ); return; }

		if ( !ApplyGroups( list =>
		{
			var g = list.FirstOrDefault( x => x.Id == edit.Id );
			if ( g is null )
			{
				if ( list.Count >= StaffGroups.MaxGroups ) return $"At most {StaffGroups.MaxGroups} groups.";
				list.Add( g = new StaffGroups.Group { Id = edit.Id } );
			}
			g.Title = edit.Title;
			g.Rank = edit.Rank;
			g.Inherits = string.IsNullOrEmpty( edit.Inherits ) ? null : edit.Inherits;
			g.Capabilities = caps;
			return null;
		}, out var error ) ) { Refuse( actor, request, op, edit.Id, error ); return; }

		var removed = existing?.Capabilities.Except( caps ).ToList() ?? [];
		var detail = $"rank {edit.Rank}{(string.IsNullOrEmpty( edit.Inherits ) ? "" : ", inherits " + edit.Inherits)}"
			+ (adding.Count > 0 ? $", +{string.Join( " +", adding )}" : "") + (removed.Count > 0 ? $", -{string.Join( " -", removed )}" : "");
		Done( actor, request, existing is null ? "group.create" : op, edit.Title, detail, existing is null ? $"{edit.Title} created." : $"{edit.Title} saved." );
	}

	private void DeleteGroup( Connection actor, Guid request, string id )
	{
		const string op = DrnStaffOp.DeleteGroup;
		var g = Access.Groups.Find( id );
		if ( g is null ) { Refuse( actor, request, op, id, "That group doesn't exist." ); return; }
		if ( g.Rank >= RankOf( actor ) ) { Refuse( actor, request, op, g.Title, "You can only delete groups ranked below yours." ); return; }
		if ( Access.Groups.All.FirstOrDefault( x => x.Inherits == id ) is { } child ) { Refuse( actor, request, op, g.Title, $"{child.Title} inherits it. Change that first." ); return; }
		var members = g.Members.Count;
		if ( !ApplyGroups( list => { list.RemoveAll( x => x.Id == id ); return null; }, out var error ) ) { Refuse( actor, request, op, g.Title, error ); return; }
		Done( actor, request, op, g.Title, $"{members} members removed", $"{g.Title} deleted." );
	}

	/// <summary>Change groups, then retire access everywhere it shrank: report choices, cameras, diagnostics and open pages.</summary>
	private bool ApplyGroups( Func<List<StaffGroups.Group>, string> change, out string error )
	{
		var access = Access;
		var invalidate = GameManager.Current?.CaptureStaffChoiceInvalidation( access, a => access.HasAccount( a, "drn.reports.read" ) );
		var before = Connection.All.ToDictionary( c => c.Id, c => access.Capabilities( c ) );
		if ( !access.Groups.TryChange( change, out error ) ) return false;
		invalidate?.Invoke();
		GameManager.Current?.PruneReportClaims( staffReloaded: true );
		foreach ( var c in Connection.All )
			if ( !before.TryGetValue( c.Id, out var caps ) || !caps.SequenceEqual( access.Capabilities( c ) ) )
				NotifyChanged( c );
		Recheck();
		return true;
	}

	private void NotifyChanged( Connection c )
	{
		using ( Rpc.FilterInclude( c ) )
			Changed( c.Id );
	}

	/// <summary>Host console bootstrap (<c>rp_staff_assign</c>, <c>rp_staff_revoke</c>): no rank applies, it is audited as the console.</summary>
	internal static void ConsoleAssign( StaffAccess access, string accountText, string groupId )
	{
		long account;
		try { account = ModerationRoles.ReadIndividualAccount( accountText ); }
		catch ( JsonException ) { Log.Warning( "Expected one canonical individual SteamID64." ); return; }
		if ( groupId is not null && access.Groups.Find( groupId ) is null ) { Log.Warning( "No such staff group. rp_staff_groups lists them." ); return; }
		var system = Get( access.Scene );
		var name = Name( Online( account ) );
		Func<List<StaffGroups.Group>, string> change = list =>
		{
			foreach ( var g in list ) g.Members.RemoveAll( m => m.Account == account.ToString() );
			if ( groupId is not null ) list.First( g => g.Id == groupId ).Members.Add( new StaffGroups.Member { Account = account.ToString(), Name = name } );
			return null;
		};
		string error;
		var ok = system is not null ? system.ApplyGroups( change, out error ) : access.Groups.TryChange( change, out error );
		if ( !ok ) { Log.Warning( error ); return; }
		StaffAudit.Write( null, groupId is null ? DrnStaffOp.Revoke : DrnStaffOp.Assign, name.Length > 0 ? $"{name} ({account})" : account.ToString(), groupId ?? "", true );
		Log.Info( groupId is null ? "Removed from staff groups." : $"Assigned to {groupId}." );
	}

	// ---- cameras ----

	private void Spectate( Connection actor, Guid request, string targetId )
	{
		var target = FindConnection( targetId );
		if ( target is null || !target.IsActive ) { Refuse( actor, request, DrnStaffOp.Spectate, targetId, "That player left." ); return; }
		if ( target == actor ) { Refuse( actor, request, DrnStaffOp.Spectate, Name( target ), "You can't spectate yourself." ); return; }
		if ( !Outranks( actor, target ) ) { Refuse( actor, request, DrnStaffOp.Spectate, Name( target ), "They rank at or above you." ); return; }
		SetView( actor, request, DrnStaffView.Spectate, target.Id, $"Spectating {Name( target )}", "view and nearby voice" );
	}

	private void SetView( Connection actor, Guid request, DrnStaffView mode, Guid target, string message, string detail = "" )
	{
		views[actor.Id] = (mode, target);
		using ( Rpc.FilterInclude( actor ) )
			Grant( actor.Id, (int)mode, target );
		Done( actor, request, mode == DrnStaffView.Spectate ? DrnStaffOp.Spectate : DrnStaffOp.FreeCam,
			mode == DrnStaffView.Spectate ? Name( Connection.Find( target ) ) : "", detail, message + "." );
	}

	private void StopView( Connection actor, Guid request )
	{
		var had = views.Remove( actor.Id );
		using ( Rpc.FilterInclude( actor ) )
			Grant( actor.Id, 0, Guid.Empty );
		if ( had ) Done( actor, request, DrnStaffOp.StopView, "", "", "Camera back to you." );
		else Answer( actor, request, true, "Camera back to you." );
	}

	// ---- settings, maps, cleanup ----

	private void SetSetting( Connection actor, Guid request, string key, int value )
	{
		if ( !StaffLiveSettings.TryApply( key, value, out var previous, out var error ) ) { Refuse( actor, request, DrnStaffOp.SetSetting, key, error ); return; }
		Done( actor, request, DrnStaffOp.SetSetting, key, $"{previous} → {value}", "Setting saved." );
	}

	// ---- prop safety rules (the host side of Safeguard is wired in Core/Server) ----

	partial void SafeguardRules( ref DrnStaffRule[] rows );
	partial void SafeguardSet( string key, int value, ref bool ok );

	// Add-on limits, in DrnStaffAdmin.AddonSettings.Server.cs.
	partial void AddonSettings( Connection caller, Guid request, string op, string first, string second, ref bool handled );

	private DrnStaffSafeguard SafeguardView()
	{
		DrnStaffRule[] rows = null;
		SafeguardRules( ref rows );
		return new( rows is not null, rows ?? [] );
	}

	private void SetSafeguard( Connection actor, Guid request, string key, int value )
	{
		var rule = DrnSafeguardCatalog.Find( key );
		var before = SafeguardView().Rows.FirstOrDefault( r => r.Key == key );
		if ( rule is null || before is null ) { Refuse( actor, request, DrnStaffOp.SetSafeguard, key, "Prop safety has no such rule here." ); return; }
		if ( value < rule.Min || value > rule.Max ) { Refuse( actor, request, DrnStaffOp.SetSafeguard, key, $"{rule.Label}: use {rule.Min}–{rule.Max}." ); return; }
		var ok = false;
		SafeguardSet( key, value, ref ok );
		if ( !ok ) { Refuse( actor, request, DrnStaffOp.SetSafeguard, key, "Prop safety refused that value. The freeze speed must be 0 or at least the speed cap." ); return; }
		Done( actor, request, DrnStaffOp.SetSafeguard, key, $"{before.Value} → {value}", $"{rule.Label} changed.", SafeguardView() );
	}

	private string CurrentMap()
	{
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
			if ( map.IsValid() && map.UseMapFromLaunch ) return RpConfig.NormalizeMapId( map.MapName );
		return "";
	}

	private void ChangeMap( Connection actor, Guid request, string id, bool restart = false )
	{
		var op = restart ? DrnStaffOp.RestartMap : DrnStaffOp.ChangeMap;
		var map = RpConfig.NormalizeMapId( id );
		if ( changingMap ) { Refuse( actor, request, op, map, "A map change is already under way." ); return; }
		if ( map.Length == 0 || !StaffMaps.Allowed( CurrentMap() ).Contains( map ) ) { Refuse( actor, request, op, id, "That map isn't on the server's list." ); return; }
		changingMap = true;
		Done( actor, request, op, map, "in 10 seconds", restart ? "Restarting the map in 10 seconds." : $"Changing to {map} in 10 seconds." );
		StaffAudit.Flush( now: true );
		_ = LoadMapSoon( map );
	}

	private async Task LoadMapSoon( string map )
	{
		await Task.Delay( 10_000 );
		if ( !Networking.IsHost || Scene != Game.ActiveScene ) { changingMap = false; return; }
		StaffAudit.Flush( now: true );
		LaunchArguments.Map = map;
		if ( !Game.ChangeScene( StaffMaps.StartupScene ) )
		{
			changingMap = false;
			StaffAudit.Write( null, DrnStaffOp.ChangeMap, map, "Scene change failed", false );
			return;
		}
		// The new map loads into this same Scene and keeps this system, so reset what belonged to the old map.
		changingMap = false;
		foreach ( var id in views.Keys.ToArray() )
		{
			views.Remove( id );
			if ( Connection.Find( id ) is not { } actor ) continue;
			using ( Rpc.FilterInclude( actor ) )
				Grant( id, 0, Guid.Empty );
		}
	}

	private void CleanupAll( Connection actor, Guid request )
	{
		var before = PropCounts().Sum( p => p.Value );
		if ( CleanupSystem.Current is not { HasBaseline: true } system ) { Refuse( actor, request, DrnStaffOp.CleanupAll, "map", "Cleanup isn't ready yet." ); return; }
		system.Cleanup();
		var removed = before - PropCounts().Sum( p => p.Value );
		Done( actor, request, DrnStaffOp.CleanupAll, "map", $"{removed} props removed", $"Map cleaned up. {removed} props removed." );
	}

	private void CleanupPlayer( Connection actor, Guid request, string targetId )
	{
		var target = FindConnection( targetId );
		if ( target is null ) { Refuse( actor, request, DrnStaffOp.CleanupPlayer, targetId, "That player left." ); return; }
		if ( !Outranks( actor, target ) ) { Refuse( actor, request, DrnStaffOp.CleanupPlayer, Name( target ), "They rank at or above you." ); return; }
		var before = PropCounts().GetValueOrDefault( target.Id );
		CleanupSystem.CleanupPlayer( target );
		var removed = before - PropCounts().GetValueOrDefault( target.Id );
		Done( actor, request, DrnStaffOp.CleanupPlayer, Name( target ), $"{removed} props removed", $"Removed {removed} of {Name( target )}'s props." );
	}

	// ---- diagnostics ----

	private void DiagnosticsOn( Connection actor, Guid request )
	{
		diagnostics.Add( actor.Id );
		sinceSample = 1;
		Done( actor, request, DrnStaffOp.DiagnosticsOn, "", "", "Diagnostics on." );
	}

	private void DiagnosticsOff( Connection actor, Guid request )
	{
		var had = diagnostics.Remove( actor.Id );
		using ( Rpc.FilterInclude( actor ) )
			Sample( actor.Id, "" );
		if ( had ) Done( actor, request, DrnStaffOp.DiagnosticsOff, "", "", "Diagnostics off." );
		else Answer( actor, request, true, "Diagnostics off." );
	}

	private void Frame()
	{
		if ( !Networking.IsHost || !Application.IsDedicatedServer ) return;
		frameTotal += Time.Delta;
		frameCount++;
		StaffAudit.Flush();
		StaffPlayers.Flush();
		if ( sinceRecheck > 1 ) { sinceRecheck = 0; Recheck(); SyncVoiceMutes(); }
		if ( diagnostics.Count == 0 || sinceSample < 1 ) return;
		sinceSample = 0;
		var sample = JsonSerializer.Serialize( BuildSample() );
		frameTotal = 0;
		frameCount = 0;
		foreach ( var id in diagnostics.ToArray() )
		{
			if ( Connection.Find( id ) is not { } c ) { diagnostics.Remove( id ); continue; }
			using ( Rpc.FilterInclude( c ) )
				Sample( c.Id, sample );
		}
	}

	private DrnStaffDiagnostics BuildSample()
	{
		var frame = frameCount > 0 ? frameTotal / frameCount : 0f;
		var props = PropCounts();
		var connections = Connection.All.Where( c => c.IsActive ).ToList();
		var top = props.OrderByDescending( p => p.Value ).Take( 5 )
			.Select( p => new DrnStaffPropCount( Name( Connection.Find( p.Key ) ), p.Value ) ).ToArray();
		var remote = connections.Where( c => c != Connection.Local ).ToList();
		float inBytes = 0, outBytes = 0;
		foreach ( var c in remote )
		{
			var stats = c.Stats;
			inBytes += stats.InBytesPerSecond;
			outBytes += stats.OutBytesPerSecond;
		}
		var memory = Sandbox.Diagnostics.PerformanceStats.ApproximateProcessMemoryUsage;
		return new DrnStaffDiagnostics( frame > 0 ? 1f / frame : 0f, frame * 1000f, connections.Count, Scene.GetAllObjects( true ).Count(),
			props.Values.Sum(), UptimeSeconds, connections.Count == 0 ? 0 : (int)connections.Average( c => c.Ping ), top,
			inBytes / 1024f, outBytes / 1024f, memory > 0 ? (long)(memory / (1024 * 1024)) : -1, DiagnosticsMissing( memory > 0 ) );
	}

	/// <summary>What the host can't measure from game code, said plainly instead of shown as a number.</summary>
	private static string DiagnosticsMissing( bool memoryKnown ) =>
		"Not shown: CPU use, GPU, disk and per-system timings (the engine doesn't give them to game code)"
		+ (memoryKnown ? "." : ", and memory (the engine didn't report it).");

	/// <summary>Retire private controls when access changes or the target leaves: cameras and diagnostics end at once.</summary>
	private void Recheck()
	{
		foreach ( var (id, view) in views.ToArray() )
		{
			var actor = Connection.Find( id );
			if ( actor is null ) { views.Remove( id ); continue; }
			var needed = view.Mode == DrnStaffView.Spectate ? DrnStaffCapability.Spectate : DrnStaffCapability.FreeCam;
			var target = view.Mode == DrnStaffView.Spectate ? Connection.Find( view.Target ) : null;
			var lost = !Has( actor, needed ) || (view.Mode == DrnStaffView.Spectate && (target is null || !Outranks( actor, target )));
			if ( !lost ) continue;
			views.Remove( id );
			using ( Rpc.FilterInclude( actor ) )
				Grant( actor.Id, 0, Guid.Empty );
			StaffAudit.Write( actor, DrnStaffOp.StopView, Name( target ), target is null && view.Mode == DrnStaffView.Spectate ? "target left" : "access changed", true );
		}
		foreach ( var id in diagnostics.ToArray() )
		{
			var actor = Connection.Find( id );
			if ( actor is not null && Has( actor, DrnStaffCapability.Diagnostics ) ) continue;
			diagnostics.Remove( id );
			if ( actor is null ) continue;
			using ( Rpc.FilterInclude( actor ) )
				Sample( actor.Id, "" );
		}
		foreach ( var key in pace.Keys.Where( k => Connection.Find( k ) is null ).ToArray() ) pace.Remove( key );
		foreach ( var key in refusals.Where( r => r.Value > 120 ).Select( r => r.Key ).ToArray() ) refusals.Remove( key );
	}

	public override void Dispose()
	{
		StaffAudit.Flush( now: true );
		StaffPlayers.Flush( now: true );
		base.Dispose();
	}
}
