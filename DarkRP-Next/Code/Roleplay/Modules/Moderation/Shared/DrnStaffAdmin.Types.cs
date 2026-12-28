using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>
/// Staff administration capabilities (UI-Plan §31). Exact ids, granted by the moderation role file or by staff
/// groups, and always checked on the host when an action runs. A client never decides what it may do.
/// </summary>
public static class DrnStaffCapability
{
	public const string View = "drn.admin.view";
	public const string Audit = "drn.audit.read";
	public const string Groups = "drn.groups.manage";
	public const string Spectate = "drn.spectate";
	public const string FreeCam = "drn.freecam";
	public const string Diagnostics = "drn.diagnostics";
	public const string Settings = "drn.settings.live";
	public const string Maps = "drn.map.manage";
	public const string Cleanup = "drn.map.cleanup";
	public const string Warn = "drn.sanctions.warn";
	public const string Mute = "drn.sanctions.mute";
	public const string Kick = "drn.sanctions.kick";
	public const string Ban = "drn.sanctions.ban";
	public const string Lookup = "drn.players.lookup";
	/// <summary>Search the activity log (Docs/Logging.md).</summary>
	public const string Logs = "drn.logs.read";
	/// <summary>Also see private messages, letters, asides and how people voted in the activity log.</summary>
	public const string LogMessages = "drn.logs.messages";

	/// <summary>The capability a sanction kind needs.</summary>
	public static string ForSanction( DrnSanctionKind kind ) => kind switch
	{
		DrnSanctionKind.Warn => Warn,
		DrnSanctionKind.Mute => Mute,
		DrnSanctionKind.Kick => Kick,
		_ => Ban
	};

	/// <summary>The staff administration capabilities, in page order.</summary>
	public static IReadOnlyList<string> Admin { get; } = [View, Audit, Groups, Lookup, Warn, Mute, Kick, Ban, Spectate, FreeCam, Diagnostics, Settings, Maps, Cleanup, Logs, LogMessages];

	/// <summary>Every capability a staff group may grant: administration plus reports, staff messages and custody.</summary>
	public static IReadOnlyList<string> All { get; } =
	[
		View, Audit, Groups, Lookup, Warn, Mute, Kick, Ban, Spectate, FreeCam, Diagnostics, Settings, Maps, Cleanup,
		"drn.reports.read", "drn.reports.resolve", "drn.staff.message", "drn.custody.detain", "drn.custody.release", Logs, LogMessages
	];

	public static bool Known( string id )
	{
		foreach ( var c in All )
			if ( string.Equals( c, id, StringComparison.Ordinal ) ) return true;
		return false;
	}

	/// <summary>Short English name for the staff page.</summary>
	public static string Label( string id ) => id switch
	{
		View => "Open staff admin",
		Audit => "Read the audit log",
		Groups => "Manage groups",
		Spectate => "Spectate players",
		FreeCam => "Free camera",
		Diagnostics => "Diagnostics overlay",
		Settings => "Change live settings",
		Maps => "Change or restart the map",
		Cleanup => "Clean up props",
		Warn => "Warn players",
		Mute => "Mute players",
		Kick => "Kick players",
		Ban => "Ban players",
		Lookup => "Look up players",
		Logs => "Read the activity log",
		LogMessages => "Read private messages and votes in the log",
		"drn.reports.read" => "Read reports",
		"drn.reports.resolve" => "Resolve reports",
		"drn.staff.message" => "Message players",
		"drn.custody.detain" => "Detain",
		"drn.custody.release" => "Release from custody",
		_ => id ?? ""
	};
}

/// <summary>Request names sent with <see cref="DrnStaffAdmin"/>. Anything else is refused by the host.</summary>
public static class DrnStaffOp
{
	public const string Access = "access";
	public const string Overview = "overview";
	public const string Audit = "audit";
	public const string Groups = "groups";
	public const string Assign = "assign";
	public const string Revoke = "revoke";
	public const string SaveGroup = "group.save";
	public const string DeleteGroup = "group.delete";
	public const string Players = "players";
	public const string Spectate = "spectate";
	public const string FreeCam = "freecam";
	public const string StopView = "view.stop";
	public const string Settings = "settings";
	public const string SetSetting = "setting.set";
	public const string Maps = "maps";
	public const string ChangeMap = "map.change";
	public const string RestartMap = "map.restart";
	public const string CleanupAll = "cleanup.all";
	public const string CleanupPlayer = "cleanup.player";
	public const string DiagnosticsOn = "diag.on";
	public const string DiagnosticsOff = "diag.off";
	public const string Sanction = "sanction";
	public const string RevokeSanction = "sanction.revoke";
	public const string Lookup = "lookup";
	public const string SaveMaps = "maps.save";
	public const string SettingsPreview = "settings.preview";
	public const string SettingsStatus = "settings.status";
	public const string SettingsReload = "settings.reload";
	public const string Addons = "addons";
	public const string Safeguard = "safeguard";
	public const string SetSafeguard = "safeguard.set";
	public const string AddonSettings = "addon.settings";
	public const string SetAddonSetting = "addon.setting.set";
}

/// <summary>What the caller may do. Ranks order groups: staff act only on groups and people ranked below them.</summary>
public sealed record DrnStaffAccess( bool Open, int Rank, string Group, string[] Capabilities )
{
	public static readonly DrnStaffAccess None = new( false, 0, "", [] );
	public bool Has( string capability ) => Open && Array.IndexOf( Capabilities ?? [], capability ) >= 0;
}

public sealed record DrnStaffOverview( string Map, int Players, int StaffOnline, long UptimeSeconds, int Groups, int AuditEntries, int Props, DrnStaffAuditRow[] Recent );

/// <summary>One audit record. <c>At</c> is Unix seconds (UTC). <c>Ok</c> is false for a refused request.</summary>
public sealed record DrnStaffAuditRow( long At, string Actor, string ActorAccount, string Action, string Target, string Detail, bool Ok );

public sealed record DrnStaffAuditPage( DrnStaffAuditRow[] Rows, int Page, bool More, int Total );

public sealed record DrnStaffMember( string Account, string Name, bool Online, bool Editable );

/// <summary>A permission group. <c>Effective</c> includes everything inherited from <c>Inherits</c>.</summary>
public sealed record DrnStaffGroup( string Id, string Title, int Rank, string Inherits, string[] Capabilities, string[] Effective, DrnStaffMember[] Members, bool Editable );

/// <summary>Groups, plus what the caller may grant (only capabilities they hold) and their rank.</summary>
public sealed record DrnStaffGroups( DrnStaffGroup[] Groups, int MyRank, string[] Grantable );

/// <summary>An edit or a new group. Rank must stay below the editor's; the parent must rank below the group.</summary>
public sealed record DrnStaffGroupEdit( string Id, string Title, int Rank, string Inherits, string[] Capabilities );

public sealed record DrnStaffPlayer( Guid Id, string Name, string Account, int Props, int Ping, int Rank, bool Self );

public sealed record DrnStaffSetting( string Key, string Label, bool IsModule, int Value, int Min, int Max );

public sealed record DrnStaffSettings( bool Available, DrnStaffSetting[] Rows );

public sealed record DrnStaffRule( string Key, int Value );

public sealed record DrnStaffSafeguard( bool Available, DrnStaffRule[] Rows );

public sealed record DrnStaffMaps( string Current, string[] Maps );

public sealed record DrnStaffPropCount( string Name, int Count );

/// <summary>
/// One diagnostics sample sent about once a second to staff who turned the overlay on. Network figures are the host's
/// totals over every connection (KB/s); memory is the host process's approximate working set (MB, -1 when the engine
/// doesn't report it). <c>Missing</c> says in words what the host can't measure, so the overlay never shows a guess.
/// </summary>
public sealed record DrnStaffDiagnostics( float ServerFps, float FrameMs, int Players, int Objects, int Props, long UptimeSeconds, int AvgPing, DrnStaffPropCount[] TopProps,
	float NetInKBps = 0, float NetOutKBps = 0, long MemoryMB = -1, string Missing = "" );

/// <summary>Staff camera modes the host grants. The client camera follows only a granted mode.</summary>
public enum DrnStaffView { None = 0, Spectate = 1, FreeCam = 2 }

/// <summary>Staff sanctions. Warn and kick are one-off; mute and ban last <c>Minutes</c> (ban 0 = permanent).</summary>
public enum DrnSanctionKind { Warn = 0, Mute = 1, Kick = 2, Ban = 3 }

/// <summary>A sanction request from the staff page or the staff desk. The host checks capability, rank, limits and audits it.</summary>
public sealed record DrnSanctionRequest( DrnSanctionKind Kind, int Minutes, string Reason );

/// <summary>One sanction as kept on the host. <c>Until</c> is Unix seconds, 0 for one-off or permanent. <c>Active</c> is computed now.</summary>
public sealed record DrnStaffSanction( string Id, string Account, string Name, DrnSanctionKind Kind, string Reason, string Issuer,
	long At, long Until, bool Active, string RevokedBy, bool Revocable );

/// <summary>A player record for staff lookup (online or not): names seen, group, sanctions and audit rows about them.</summary>
public sealed record DrnStaffLookup( string Account, string Name, bool Online, long FirstSeen, long LastSeen, int Visits, string Group, int Rank,
	DrnStaffSanction[] Sanctions, DrnStaffAuditRow[] Audit, bool Actionable );

/// <summary>Several players matching a lookup by name.</summary>
public sealed record DrnStaffLookupMatches( DrnStaffLookup[] Matches );

/// <summary>Plain text from the settings tools (preview diff, status) or the module switches.</summary>
public sealed record DrnStaffSettingsText( string Title, string Text, bool Ok );

public sealed record DrnStaffModule( string Name, bool On );

/// <summary>An addon or content pack as the host reports it. Empty until Addons provides the list.</summary>
public sealed record DrnStaffAddon( string Id, string Title, string Kind, bool Enabled, string Detail );

public sealed record DrnStaffAddons( bool Available, DrnStaffAddon[] Rows );

/// <summary>One add-on limit as the host has it. <c>Value</c> is null while the owner has set none, <c>Default</c> when only the add-on knows it.</summary>
public sealed record DrnStaffAddonSetting( string Id, string Value, string Default );

public sealed record DrnStaffAddonSettings( DrnStaffAddonSetting[] Rows )
{
	private static readonly string[] Addons = ["access.", "align.", "blueprint.", "circuit.", "safeguard.", "stack."];

	/// <summary>The settings staff may see and change: our add-ons', without the switch for Safeguard's own action rules, which are off here.</summary>
	public static bool Offered( string id ) =>
		id is not null && id != "safeguard.actions" && Array.Exists( Addons, a => id.StartsWith( a, StringComparison.Ordinal ) );
}
