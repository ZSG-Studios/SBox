using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Staff administration audit log (UI-Plan §31). Every staff admin request is recorded on the host, accepted or
/// refused, with who, what, on whom and the outcome. Kept in memory and saved to <c>drn_staff/audit.json</c>
/// (copied once from the old <c>darkrp/staff-audit.json</c> when only that exists, R-55)
/// (the newest <see cref="Limit"/> records) a few seconds after a change, so it survives restarts and map changes.
/// Only readers holding <c>drn.audit.read</c> can page through it. Nothing here can be edited or cleared from the game.
/// </summary>
internal static partial class StaffAudit
{
	internal const string FileName = "audit.json";
	internal const string LegacyPath = "darkrp/staff-audit.json";
	internal const int Limit = 2000;
	internal const int PageSize = 25;

	private static readonly List<DrnStaffAuditRow> rows = new();
	private static bool loaded, dirty;
	private static RealTimeSince sinceChange;

	internal static int Count { get { Load(); return rows.Count; } }

	// Activity log (Docs/Logging.md): staff actions show in the same search.
	static partial void Mirror( Connection actor, string action, string target, string detail, bool ok );
	/// <summary>Record one action. <paramref name="actor"/> null is the host console.</summary>
	internal static void Write( Connection actor, string action, string target, string detail, bool ok )
	{
		Load();
		var row = new DrnStaffAuditRow( DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
			Clip( actor?.DisplayName ?? "Server console", 64 ), actor is null ? "" : actor.SteamId.Value.ToString(),
			Clip( action, 48 ), Clip( target, 96 ), Clip( detail, 200 ), ok );
		rows.Add( row );
		Mirror( actor, action, target, detail, ok );
		if ( rows.Count > Limit ) rows.RemoveRange( 0, rows.Count - Limit );
		dirty = true;
		sinceChange = 0;
		Log.Info( $"[staff audit] {row.Actor} {(ok ? "" : "(refused) ")}{row.Action} {row.Target} {row.Detail}".TrimEnd() );
	}

	/// <summary>Newest first. <paramref name="filter"/> matches actor, action or target, case-insensitive.</summary>
	internal static DrnStaffAuditPage Read( int page, string filter )
	{
		Load();
		page = Math.Max( 0, page );
		IEnumerable<DrnStaffAuditRow> query = Enumerable.Reverse( rows );
		if ( !string.IsNullOrWhiteSpace( filter ) )
		{
			var f = filter.Trim();
			query = query.Where( r => Contains( r.Actor, f ) || Contains( r.Action, f ) || Contains( r.Target, f ) || r.ActorAccount == f );
		}
		var list = query.ToList();
		var slice = list.Skip( page * PageSize ).Take( PageSize ).ToArray();
		return new DrnStaffAuditPage( slice, page, (page + 1) * PageSize < list.Count, list.Count );
	}

	/// <summary>Newest records naming this SteamID64 as the target (staff actions on them) or as the actor.</summary>
	internal static DrnStaffAuditRow[] About( string account, int count )
	{
		Load();
		return Enumerable.Reverse( rows ).Where( r => r.ActorAccount == account || Contains( r.Target, account ) ).Take( count ).ToArray();
	}

	internal static DrnStaffAuditRow[] Recent( int count )
	{
		Load();
		return Enumerable.Reverse( rows ).Take( count ).ToArray();
	}

	/// <summary>Called by <see cref="DrnStaffAdmin"/> each frame on the host: saves a few seconds after the last change.</summary>
	internal static void Flush( bool now = false )
	{
		if ( !dirty || (!now && sinceChange < 3) ) return;
		dirty = false;
		StaffStore.Write( FileName, rows );
	}

	private static void Load()
	{
		if ( loaded ) return;
		loaded = true;
		var saved = StaffStore.Read<List<DrnStaffAuditRow>>( FileName, LegacyPath );
		if ( saved is null ) return;
		rows.InsertRange( 0, saved.Where( r => r is not null ).TakeLast( Limit ) );
	}

	private static bool Contains( string text, string part ) => text?.Contains( part, StringComparison.OrdinalIgnoreCase ) == true;

	private static string Clip( string text, int max ) => text is null ? "" : text.Length > max ? text[..max] : text;
}
