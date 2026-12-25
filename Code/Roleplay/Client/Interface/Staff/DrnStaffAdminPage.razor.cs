using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Staff admin page (UI-Plan §31): Overview, Players (spectate, free camera, prop cleanup), Audit, Groups, Settings,
/// Map and Diagnostics. Shows only the tabs the host granted (<see cref="DrnStaffAdminAccess"/>); every button is a
/// request the host checks and audits (<c>DrnStaffAdmin</c>). Replies to an older request or another tab are ignored.
/// When the host reports an access change the page reloads and drops tabs and drafts you no longer hold.
/// </summary>
public partial class DrnStaffAdminPage
{
	private DrnPage.Status state = DrnPage.Status.Loading;
	private string stateTitle = "Loading staff admin…", stateDetail, stateIcon;
	private DrnStaffAccess access = DrnStaffAccess.None;
	private string tab = "overview";
	private int revision, seenAccess = -1;
	private bool busy, started;
	// Form validation only; the host's answers go to DrnNotify.
	private string notice;
	private Guid reading, acting, groupPlayers;
	private bool checkingAccess;
	private bool CurrentAccess => this.IsValid() && !IsDeleting && seenAccess == DrnStaffAdminAccess.Revision;
	private bool CanRead => CurrentAccess && !checkingAccess && access.Open;

	private DrnStaffOverview overview;
	private DrnStaffPlayer[] players;
	private DrnStaffAuditPage auditPage;
	private DrnStaffGroups groups;
	private DrnStaffSettings settings;
	private DrnStaffMaps maps;

	private string playerQuery = "";
	private sealed record PlayerChoice( DrnStaffPlayer Row, Connection Peer );
	private PlayerChoice selection;
	private Guid playerSelected => selection?.Row.Id ?? Guid.Empty;
	private string auditFilter = "";
	private RealTimeSince sinceFilter;
	private bool filterPending;
	private string groupSelected;
	private DrnStaffGroup edit;
	private bool editNew;
	private string editTitle = "", editRank = "", editInherits = "";
	private HashSet<string> editCaps = new();
	private string memberAccount = "";
	private string mapSelected;
	private readonly Dictionary<string, string> drafts = new();
	private string lookupQuery = "";
	private DrnStaffLookup[] lookups;
	private string lookupSelected;
	private string lookupMessage;
	private List<string> mapDraft;
	private string mapAdd = "";
	private DrnStaffSettingsText settingsText;
	private DrnStaffAddons addons;

	private string Subtitle => access.Open ? (access.Group.Length > 0 ? $"{access.Group} · rank {access.Rank}" : "Staff") : null;

	private IReadOnlyList<DrnTabs.Tab> TabItems()
	{
		var list = new List<DrnTabs.Tab> { new( "overview", "Overview", "dashboard" ) };
		if ( access.Has( DrnStaffCapability.Spectate ) || access.Has( DrnStaffCapability.FreeCam ) || access.Has( DrnStaffCapability.Cleanup ) || AnySanction )
			list.Add( new( "players", "Players", "group" ) );
		if ( access.Has( DrnStaffCapability.Lookup ) ) list.Add( new( "lookup", "Lookup", "person_search" ) );
		if ( access.Has( DrnStaffCapability.Audit ) ) list.Add( new( "audit", "Audit", "history" ) );
		if ( access.Has( DrnStaffCapability.Logs ) ) list.Add( new( "logs", "Logs", "receipt_long" ) );
		if ( access.Has( DrnStaffCapability.Groups ) ) list.Add( new( "groups", "Groups", "admin_panel_settings" ) );
		if ( access.Has( DrnStaffCapability.Settings ) ) list.Add( new( "settings", "Settings", "tune" ) );
		if ( access.Has( DrnStaffCapability.Settings ) ) list.Add( new( "safeguard", "Prop safety", "shield" ) );
		if ( access.Has( DrnStaffCapability.Maps ) || access.Has( DrnStaffCapability.Cleanup ) ) list.Add( new( "map", "Map", "map" ) );
		if ( access.Has( DrnStaffCapability.Diagnostics ) ) list.Add( new( "diagnostics", "Diagnostics", "monitoring" ) );
		list.Add( new( "addons", "Addons", "extension" ) );
		return list;
	}

	public override void Tick()
	{
		base.Tick();
		DrnStaffAdminLink.Pump();
		if ( !started ) { started = true; Load(); }
		// Hooks the host's access-changed push and rereads access at most every 30 s.
		DrnStaffAdminAccess.Refresh();
		// The host changed our access: reload, and leave a tab we no longer hold.
		if ( seenAccess != DrnStaffAdminAccess.Revision ) Load();
		if ( selection != null && !CurrentPlayer( selection ) ) selection = null;
		if ( filterPending && CanRead && tab == "audit" && sinceFilter > 0.4f ) { filterPending = false; AuditPage( 0 ); }
	}

	private bool LostAccess( DrnStaffAccess next ) => !next.Open || access.Rank > next.Rank ||
		(access.Capabilities ?? []).Any( c => !next.Has( c ) );

	private void ClearRestricted( DrnStaffAccess next )
	{
		DrnStaffAdminLink.Cancel( acting );
		DrnStaffAdminLink.Cancel( groupPlayers );
		acting = groupPlayers = Guid.Empty;
		busy = filterPending = false;
		notice = lookupMessage = null;
		overview = null;
		players = null;
		selection = null;
		auditPage = null;
		groups = null;
		settings = null;
		settingsText = null;
		safeguard = null;
		maps = null;
		lookups = null;
		addons = null;
		logPlayer = "";
		playerQuery = auditFilter = lookupQuery = "";
		lookupSelected = null;
		if ( !next.Has( DrnStaffCapability.Groups ) || access.Rank > next.Rank )
		{
			edit = null;
			editNew = false;
			groupSelected = null;
			editTitle = editRank = editInherits = memberAccount = "";
			editCaps.Clear();
		}
		if ( !next.Has( DrnStaffCapability.Settings ) ) drafts.Clear();
		if ( !next.Has( DrnStaffCapability.Maps ) ) { mapSelected = null; mapDraft = null; mapAdd = ""; }
		revision++;
	}

	private void Load()
	{
		DrnStaffAdminLink.Cancel( reading );
		DrnStaffAdminLink.Cancel( groupPlayers );
		if ( seenAccess >= 0 && seenAccess != DrnStaffAdminAccess.Revision )
		{
			var refreshed = DrnStaffAdminAccess.Current;
			if ( LostAccess( refreshed ) )
			{
				ClearRestricted( refreshed );
				access = DrnStaffAccess.None;
			}
		}
		seenAccess = DrnStaffAdminAccess.Revision;
		checkingAccess = true;
		state = DrnPage.Status.Loading;
		stateTitle = "Loading staff admin…";
		stateDetail = null;
		reading = DrnStaffAdminLink.Send( DrnStaffOp.Access, r =>
		{
			if ( !CurrentAccess ) return;
			reading = Guid.Empty;
			checkingAccess = false;
			if ( !r.Ok ) { Fail( r.Message ); return; }
			var next = r.Read<DrnStaffAccess>() ?? DrnStaffAccess.None;
			if ( LostAccess( next ) )
				ClearRestricted( next );
			access = next;
			access = access with { Group = access.Group ?? "", Capabilities = access.Capabilities ?? [] };
			seenAccess = DrnStaffAdminAccess.Revision;
			if ( !access.Open )
			{
				state = DrnPage.Status.Empty;
				stateIcon = "lock";
				stateTitle = "Staff only";
				stateDetail = null;
				revision++;
				return;
			}
			if ( !TabItems().Any( t => t.Id == tab ) ) tab = "overview";
			if ( !historyOpened && !string.IsNullOrEmpty( HistoryOf ) && access.Has( DrnStaffCapability.Logs ) )
			{
				historyOpened = true;
				logPlayer = HistoryOf;
				tab = "logs";
			}
			// Drafts are kept only while you still hold the permission behind them.
			if ( !access.Has( DrnStaffCapability.Groups ) ) { edit = null; groups = null; }
			if ( !access.Has( DrnStaffCapability.Settings ) ) drafts.Clear();
			ReadTab();
		} );
	}

	private void Fail( string message )
	{
		state = DrnPage.Status.Error;
		stateIcon = "cloud_off";
		stateTitle = "Staff admin didn't load";
		stateDetail = message;
		revision++;
	}

	/// <summary>An account whose history to open first (from a report); taken once, after access is known.</summary>
	[Parameter] public string HistoryOf { get; set; }
	private bool historyOpened;

	/// <summary>Player the Logs tab opens on; empty for everything.</summary>
	private string logPlayer = "";

	/// <summary>"Show this player's history": the Logs tab, filtered to the account.</summary>
	private void ShowHistory( string account )
	{
		if ( !access.Has( DrnStaffCapability.Logs ) ) return;
		logPlayer = account ?? "";
		Switch( "logs" );
	}
	/// <summary>Switch to a tab you hold (dev probe and staff desk deep links). Unknown or unheld ids are ignored.</summary>
	internal void ShowTab( string id )
	{
		if ( TabItems().Any( t => t.Id == id ) ) Switch( id );
	}

	private void Switch( string id )
	{
		if ( !CanRead || id == tab || !TabItems().Any( t => t.Id == id ) ) return;
		tab = id;
		notice = null;
		ReadTab();
	}

	/// <summary>Read the open tab's data. A reply for another tab or an older read is dropped.</summary>
	private void ReadTab()
	{
		if ( !CanRead ) return;
		selection = null;
		DrnStaffAdminLink.Cancel( groupPlayers );
		DrnStaffAdminLink.Cancel( reading );
		var forTab = tab;
		state = DrnPage.Status.Loading;
		stateTitle = "Loading…";
		void Read( string op, Action<DrnStaffAdminLink.Result> apply, string first = "", int value = 0 ) =>
			reading = DrnStaffAdminLink.Send( op, r =>
			{
				reading = Guid.Empty;
				if ( !CanRead || forTab != tab ) return;
				if ( !r.Ok ) { Fail( r.Message ); return; }
				apply( r );
				state = DrnPage.Status.Ready;
				revision++;
			}, first, "", value );

		switch ( tab )
		{
			case "players": Read( DrnStaffOp.Players, r => players = r.Read<DrnStaffPlayer[]>() ?? [] ); break;
			case "audit": Read( DrnStaffOp.Audit, r => auditPage = r.Read<DrnStaffAuditPage>(), auditFilter, auditPage?.Page ?? 0 ); break;
			case "groups":
				Read( DrnStaffOp.Groups, r => { groups = r.Read<DrnStaffGroups>(); RefreshEdit(); } );
				// Online players for quick adding; a failure here only leaves that list empty.
				groupPlayers = DrnStaffAdminLink.Send( DrnStaffOp.Players, r => { if ( CanRead && r.Ok && forTab == tab ) { players = r.Read<DrnStaffPlayer[]>() ?? []; revision++; } } );
				break;
			case "settings": Read( DrnStaffOp.Settings, r => settings = r.Read<DrnStaffSettings>() ); break;
			case "safeguard": Read( DrnStaffOp.Safeguard, r => safeguard = r.Read<DrnStaffSafeguard>() ); break;
			case "lookup":
				if ( lookupQuery.Trim().Length >= 2 ) Read( DrnStaffOp.Lookup, ApplyLookup, lookupQuery.Trim() );
				else { state = DrnPage.Status.Ready; revision++; }
				break;
			case "addons": Read( DrnStaffOp.Addons, r => addons = r.Read<DrnStaffAddons>() ); break;
			case "map":
				if ( access.Has( DrnStaffCapability.Maps ) ) Read( DrnStaffOp.Maps, r => { maps = r.Read<DrnStaffMaps>(); mapSelected ??= maps?.Current; mapDraft = null; } );
				else { state = DrnPage.Status.Ready; revision++; }
				break;
			case "logs": state = DrnPage.Status.Ready; revision++; break;
			case "diagnostics": state = DrnPage.Status.Ready; revision++; break;
			default: Read( DrnStaffOp.Overview, r => overview = r.Read<DrnStaffOverview>() ); break;
		}
	}

	/// <summary>One action. The host answers with a short message; the tab then reloads to show the result.</summary>
	private void Act( string op, string first = "", string second = "", int value = 0 )
	{
		if ( busy || !CanRead || state != DrnPage.Status.Ready ) return;
		busy = true;
		notice = null;
		var forTab = tab;
		acting = DrnStaffAdminLink.Send( op, r =>
		{
			acting = Guid.Empty;
			busy = false;
			if ( !CanRead || forTab != tab ) return;
			var preview = op == DrnStaffOp.SettingsPreview || op == DrnStaffOp.SettingsStatus;
			if ( !preview || !r.Ok || r.Message.Length > 0 ) Result( r.Ok, r.Message );
			if ( r.Ok && op == DrnStaffOp.Assign ) memberAccount = "";
			if ( r.Ok && op == DrnStaffOp.SetSetting ) drafts.Remove( first );
			if ( r.Ok && op == DrnStaffOp.SetSafeguard ) drafts.Remove( "safeguard." + first );
			if ( r.Ok && op == DrnStaffOp.SaveGroup && editNew ) { editNew = false; groupSelected = TryReadId( first ); }
			if ( r.Ok && op == DrnStaffOp.DeleteGroup ) { edit = null; groupSelected = null; }
			if ( r.Ok && op == DrnStaffOp.SaveMaps ) { mapDraft = null; mapAdd = ""; }
			// Preview and status answer with text to show; nothing to reload.
			if ( preview )
			{
				settingsText = r.Read<DrnStaffSettingsText>();
				revision++;
				return;
			}
			ReadTab();
		}, first, second, value );
	}

	private static void Result( bool ok, string message ) => DrnNotify.Show( ok ? DrnNotifyKind.Success : DrnNotifyKind.Warning,
		message.Length > 0 ? message : ok ? "Done." : "Refused.", key: "staff-admin" );

	private static string TryReadId( string json )
	{
		try { return JsonSerializer.Deserialize<DrnStaffGroupEdit>( json )?.Id; }
		catch ( Exception ) { return null; }
	}

	// ---- players ----

	private IEnumerable<DrnStaffPlayer> FilteredPlayers() => (players ?? []).Where( p =>
		playerQuery.Length == 0 || p.Name.Contains( playerQuery, StringComparison.OrdinalIgnoreCase ) || p.Account.Contains( playerQuery ) );

	private DrnStaffPlayer SelectedPlayer => selection?.Row;

	private void SelectPlayer( DrnStaffPlayer row )
	{
		if ( tab != "players" || state != DrnPage.Status.Ready || (!DrnDevSession.Active && row.Id == Guid.Empty) ||
			players?.Any( p => ReferenceEquals( p, row ) ) != true ) return;
		selection = new( row, DrnDevSession.Active ? null : Connection.Find( row.Id ) );
		if ( !CurrentPlayer( selection ) ) selection = null;
		revision++;
	}

	private bool CurrentPlayer( PlayerChoice shown )
	{
		if ( shown == null || !ReferenceEquals( selection, shown ) || tab != "players" ||
			!this.IsValid() || IsDeleting || !access.Open || seenAccess != DrnStaffAdminAccess.Revision ||
			state != DrnPage.Status.Ready || players?.Any( p => ReferenceEquals( p, shown.Row ) ) != true ) return false;
		if ( DrnDevSession.Active ) return shown.Peer == null;
		return shown.Peer is { IsActive: true } peer && ReferenceEquals( peer, Connection.Find( shown.Row.Id ) ) &&
			peer.SteamId.Value.ToString() == shown.Row.Account;
	}

	private string CameraText => DrnStaffCamera.Mode switch
	{
		DrnStaffView.Spectate => DrnStaffCamera.TargetName.Length > 0 ? $"Spectating {DrnStaffCamera.TargetName}" : "Spectating",
		DrnStaffView.FreeCam => "Free camera: mouse looks, WASD flies, Run is faster",
		_ => "Your own view"
	};

	private void ConfirmCleanupPlayer( Panel from, PlayerChoice shown )
	{
		if ( busy || !CurrentPlayer( shown ) || !access.Has( DrnStaffCapability.Cleanup ) ) return;
		var p = shown.Row;
		DrnConfirm.Open( from, $"Remove {p.Name}'s props?", $"{DrnFormat.Count( p.Props, "prop" )} will be deleted. This can't be undone.",
			"Remove", () =>
			{
				if ( CurrentPlayer( shown ) && access.Has( DrnStaffCapability.Cleanup ) )
					Act( DrnStaffOp.CleanupPlayer, p.Id.ToString() );
			} );
	}

	// ---- audit ----

	private static string AuditTitle( DrnStaffAuditRow r ) =>
		$"{r.Actor} · {ActionName( r.Action )}{(r.Target.Length > 0 ? " · " + r.Target : "")}";

	private static string AuditDetail( DrnStaffAuditRow r )
	{
		var when = DateTimeOffset.FromUnixTimeSeconds( r.At ).ToLocalTime().ToString( "d MMM HH:mm" );
		var detail = r.Detail.Length > 0 ? " · " + r.Detail : "";
		return r.Ok ? when + detail : $"{when} · Refused{detail}";
	}

	private static string ActionName( string op ) => op switch
	{
		DrnStaffOp.Assign => "assigned a group",
		DrnStaffOp.Revoke => "removed from group",
		DrnStaffOp.SaveGroup => "edited a group",
		"group.create" => "created a group",
		DrnStaffOp.DeleteGroup => "deleted a group",
		DrnStaffOp.Spectate => "spectated",
		DrnStaffOp.FreeCam => "free camera",
		DrnStaffOp.StopView => "camera off",
		DrnStaffOp.SetSetting => "changed a setting",
		DrnStaffOp.ChangeMap => "changed the map",
		DrnStaffOp.RestartMap => "restarted the map",
		DrnStaffOp.CleanupAll => "cleaned up the map",
		DrnStaffOp.CleanupPlayer => "removed props",
		DrnStaffOp.DiagnosticsOn => "diagnostics on",
		DrnStaffOp.DiagnosticsOff => "diagnostics off",
		DrnStaffOp.SaveMaps => "edited the map list",
		DrnStaffOp.SettingsReload => "reloaded settings",
		"sanction.warn" => "warned",
		"sanction.mute" => "muted",
		"sanction.kick" => "kicked",
		"sanction.ban" => "banned",
		"sanction.revoke.mute" => "lifted a mute",
		"sanction.revoke.ban" => "lifted a ban",
		_ => op
	};

	private void SetAuditFilter( string q )
	{
		auditFilter = q ?? "";
		sinceFilter = 0;
		filterPending = true;
	}

	private void AuditPage( int page )
	{
		auditPage = auditPage is null ? null : auditPage with { Page = Math.Max( 0, page ) };
		if ( auditPage is null ) auditPage = new DrnStaffAuditPage( [], Math.Max( 0, page ), false, 0 );
		ReadTab();
	}

	// ---- groups ----

	private DrnStaffGroup SelectedGroup => groups?.Groups?.FirstOrDefault( g => g.Id == groupSelected );

	private bool EditLocked => edit != null && !editNew && !edit.Editable;

	private static string GroupDetail( DrnStaffGroup g ) =>
		$"Rank {g.Rank}{(g.Inherits.Length > 0 ? " · inherits " + g.Inherits : "")} · {DrnFormat.Count( g.Members?.Length ?? 0, "member" )}";

	private void PickGroup( DrnStaffGroup g )
	{
		groupSelected = g.Id;
		editNew = false;
		edit = g;
		editTitle = g.Title;
		editRank = g.Rank.ToString();
		editInherits = g.Inherits ?? "";
		editCaps = new HashSet<string>( g.Capabilities ?? [] );
		memberAccount = "";
		notice = null;
	}

	/// <summary>After a reload keep the open group in step (or close it if it's gone).</summary>
	private void RefreshEdit()
	{
		if ( editNew ) return;
		if ( SelectedGroup is { } g ) PickGroup( g );
		else { edit = null; groupSelected = null; }
	}

	internal void NewGroup()
	{
		if ( groups == null ) return;
		editNew = true;
		groupSelected = null;
		edit = new DrnStaffGroup( "", "New group", 1, "", [], [], [], true );
		editTitle = "";
		editRank = Math.Max( 1, Math.Min( 10, groups.MyRank - 1 ) ).ToString();
		editInherits = "";
		editCaps = new HashSet<string>();
	}

	private IReadOnlyList<DrnTabs.Tab> ParentTabs()
	{
		var list = new List<DrnTabs.Tab> { new( "none", "None" ) };
		var rank = int.TryParse( editRank, out var r ) ? r : 0;
		foreach ( var g in groups?.Groups ?? [] )
			if ( g.Id != edit?.Id && g.Rank < rank ) list.Add( new( g.Id, g.Title ) );
		return list;
	}

	private HashSet<string> InheritedCaps() =>
		new( groups?.Groups?.FirstOrDefault( g => g.Id == editInherits )?.Effective ?? [] );

	private bool CanToggle( string cap ) => !EditLocked && ((groups?.Grantable ?? []).Contains( cap ) || editCaps.Contains( cap ));

	private void ToggleCap( string cap )
	{
		if ( EditLocked ) return;
		if ( editCaps.Contains( cap ) ) editCaps.Remove( cap );
		else if ( CanToggle( cap ) ) editCaps.Add( cap );
	}

	private void SaveGroup()
	{
		var title = (editTitle ?? "").Trim();
		if ( title.Length == 0 ) { notice = "Give the group a name."; return; }
		if ( !int.TryParse( editRank, out var rank ) ) { notice = "Rank is a number."; return; }
		var id = editNew ? MakeId( title ) : edit.Id;
		var json = JsonSerializer.Serialize( new DrnStaffGroupEdit( id, title, rank, editInherits, editCaps.ToArray() ) );
		Act( DrnStaffOp.SaveGroup, json );
	}

	/// <summary>A new group's id from its name: lowercase letters, digits and _, unique among the groups shown.</summary>
	private string MakeId( string title )
	{
		var chars = title.ToLowerInvariant().Select( c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') ? c : '_' ).ToArray();
		var id = new string( chars ).Trim( '_' );
		if ( id.Length == 0 || id[0] is < 'a' or > 'z' ) id = "group_" + id;
		if ( id.Length > 28 ) id = id[..28];
		var unique = id;
		for ( var n = 2; groups?.Groups?.Any( g => g.Id == unique ) == true; n++ ) unique = $"{id}_{n}";
		return unique;
	}

	private void ConfirmDeleteGroup( Panel from )
	{
		if ( edit is not { } g ) return;
		DrnConfirm.Open( from, $"Delete {g.Title}?", $"{DrnFormat.Count( g.Members?.Length ?? 0, "member" )} lose its permissions.",
			"Delete", () => Act( DrnStaffOp.DeleteGroup, g.Id ) );
	}

	private void ConfirmRevoke( Panel from, DrnStaffMember m )
	{
		var name = m.Name.Length > 0 ? m.Name : m.Account;
		DrnConfirm.Open( from, $"Remove {name} from {edit?.Title}?", "They lose this group's permissions at once.",
			"Remove", () => Act( DrnStaffOp.Revoke, m.Account ) );
	}

	/// <summary>Online players who aren't in the open group, for quick adding.</summary>
	private IEnumerable<DrnStaffPlayer> CandidatePlayers()
	{
		var inGroup = (SelectedGroup?.Members ?? []).Select( m => m.Account ).ToHashSet();
		return (players ?? []).Where( p => !p.Self && !inGroup.Contains( p.Account ) ).Take( 8 );
	}

	// ---- settings ----

	private string SettingDraft( DrnStaffSetting s ) => drafts.TryGetValue( s.Key, out var d ) ? d : s.Value.ToString();

	private bool SettingChanged( DrnStaffSetting s ) =>
		drafts.TryGetValue( s.Key, out var d ) && int.TryParse( d, out var v ) && v != s.Value;

	private void SaveSetting( DrnStaffSetting s )
	{
		if ( !int.TryParse( SettingDraft( s ), out var v ) ) { notice = "Enter a whole number."; return; }
		if ( v < s.Min || v > s.Max ) { notice = $"{s.Label}: use {DrnFormat.Number( s.Min )}–{DrnFormat.Number( s.Max )}."; return; }
		Act( DrnStaffOp.SetSetting, s.Key, value: v );
	}

	// ---- map ----

	private void ConfirmMap( Panel from, bool restart )
	{
		var target = restart ? maps?.Current : mapSelected;
		if ( string.IsNullOrEmpty( target ) ) return;
		DrnConfirm.Open( from, restart ? "Restart the map?" : $"Change to {target}?",
			"Everyone reloads in 10 seconds. Spawned props are cleared.", restart ? "Restart" : "Change map",
			() => Act( restart ? DrnStaffOp.RestartMap : DrnStaffOp.ChangeMap, target ) );
	}

	/// <summary>The map list being edited: the host's list (running map first) until you change it.</summary>
	private List<string> MapDraft => mapDraft ?? (maps?.Maps ?? []).ToList();

	private bool MapsChanged => mapDraft != null && !mapDraft.SequenceEqual( maps?.Maps ?? [] );

	private void EditMaps( Action<List<string>> change )
	{
		mapDraft ??= new List<string>( maps?.Maps ?? [] );
		change( mapDraft );
		notice = null;
	}

	private void AddMap()
	{
		var id = (mapAdd ?? "").Trim().ToLowerInvariant();
		if ( id.Length == 0 ) return;
		if ( id.Split( '.' ) is not { Length: 2 } parts || parts[0].Length < 2 || parts[1].Length < 2 ) { notice = "Map ids look like org.map (for example facepunch.flatgrass)."; return; }
		if ( MapDraft.Contains( id ) ) { notice = $"{id} is already on the list."; return; }
		if ( MapDraft.Count >= 32 ) { notice = "At most 32 maps."; return; }
		EditMaps( list => list.Add( id ) );
		mapAdd = "";
	}

	private void SaveMaps() => Act( DrnStaffOp.SaveMaps, JsonSerializer.Serialize( MapDraft ) );

	// ---- sanctions and lookup ----

	private bool AnySanction => access.Has( DrnStaffCapability.Warn ) || access.Has( DrnStaffCapability.Mute )
		|| access.Has( DrnStaffCapability.Kick ) || access.Has( DrnStaffCapability.Ban );

	private static readonly DrnSanctionKind[] Kinds = [DrnSanctionKind.Warn, DrnSanctionKind.Mute, DrnSanctionKind.Kick, DrnSanctionKind.Ban];

	private static string KindName( DrnSanctionKind kind ) => kind switch
	{
		DrnSanctionKind.Warn => "Warn",
		DrnSanctionKind.Mute => "Mute",
		DrnSanctionKind.Kick => "Kick",
		_ => "Ban"
	};

	private static string KindIcon( DrnSanctionKind kind ) => kind switch
	{
		DrnSanctionKind.Warn => "warning",
		DrnSanctionKind.Mute => "volume_off",
		DrnSanctionKind.Kick => "logout",
		_ => "gavel"
	};

	/// <summary>Open the sanction dialog; the tab reloads with the host's answer.</summary>
	private void OpenSanction( Panel from, string target, string name, DrnSanctionKind kind )
	{
		if ( busy || !CanRead || !access.Has( DrnStaffCapability.ForSanction( kind ) ) ) return;
		var openedAt = seenAccess;
		var openedTab = tab;
		DrnStaffSanctionDialog.Open( from, target, name, kind, ( ok, message ) =>
		{
			if ( !CanRead || openedAt != seenAccess || openedTab != tab ) return;
			Result( ok, message );
			ReadTab();
		} );
	}

	private void Search( string q )
	{
		lookupQuery = q ?? "";
		lookupMessage = null;
	}

	private void RunLookup()
	{
		if ( lookupQuery.Trim().Length < 2 ) { lookupMessage = "Type at least 2 characters or a SteamID64."; return; }
		lookupSelected = null;
		ReadTab();
	}

	private void ApplyLookup( DrnStaffAdminLink.Result r )
	{
		lookups = r.Read<DrnStaffLookupMatches>()?.Matches ?? [];
		lookupMessage = r.Message.Length > 0 ? r.Message : null;
		if ( lookups.All( l => l.Account != lookupSelected ) ) lookupSelected = lookups.FirstOrDefault()?.Account;
	}

	private DrnStaffLookup SelectedLookup => lookups?.FirstOrDefault( l => l.Account == lookupSelected );

	private static string SeenText( DrnStaffLookup l ) =>
		l.Online ? "Online now" : l.LastSeen > 0 ? $"Last seen {When( l.LastSeen )}" : "Never seen on this server";

	private static string When( long unix ) => DateTimeOffset.FromUnixTimeSeconds( unix ).ToLocalTime().ToString( "d MMM yyyy HH:mm" );

	private static string SanctionTitle( DrnStaffSanction s ) => $"{KindName( s.Kind )} · {s.Reason}";

	private static string SanctionDetail( DrnStaffSanction s )
	{
		var length = s.Kind switch
		{
			DrnSanctionKind.Mute or DrnSanctionKind.Ban when s.Until == 0 => "permanent",
			DrnSanctionKind.Mute or DrnSanctionKind.Ban => s.Active ? $"until {When( s.Until )} ({DrnFormat.Duration( Math.Max( 60, s.Until - DateTimeOffset.UtcNow.ToUnixTimeSeconds() ) )} left)" : $"ended {When( s.Until )}",
			_ => ""
		};
		var lifted = s.RevokedBy.Length > 0 ? $" · lifted by {s.RevokedBy}" : "";
		return $"{When( s.At )} · by {s.Issuer}{(length.Length > 0 ? " · " + length : "")}{lifted}";
	}

	private void ConfirmLift( Panel from, DrnStaffSanction s )
	{
		var who = s.Name.Length > 0 ? s.Name : s.Account;
		DrnConfirm.Open( from, s.Kind == DrnSanctionKind.Ban ? $"Lift {who}'s ban?" : $"Lift {who}'s mute?",
			s.Kind == DrnSanctionKind.Ban ? "They can join again at once." : "They can chat and talk again at once.",
			"Lift", () => Act( DrnStaffOp.RevokeSanction, s.Id ), danger: false );
	}

	// ---- settings tools ----

	private void ConfirmReload( Panel from ) =>
		DrnConfirm.Open( from, "Reload the settings files?", "Every change made on disk applies at once. Check the preview first.",
			"Reload", () => Act( DrnStaffOp.SettingsReload ), danger: false );

	private void ConfirmCleanupAll( Panel from ) =>
		DrnConfirm.Open( from, "Clean up the whole map?", "Every spawned prop is removed for everyone. This can't be undone.",
			"Clean up", () => Act( DrnStaffOp.CleanupAll ) );
}
