using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Host side of the staff log search: capability checked on every request through <see cref="StaffAccess"/>, one
/// search a second per caller, and each read (or refusal, once a minute) is written to the log. Private messages,
/// staff entries and reports never leave the host without their own permissions.
/// </summary>
public sealed partial class DrnLogLink
{
	private const int QueryLimit = 1024;
	private readonly Dictionary<Guid, double> paced = new();
	private readonly Dictionary<Guid, double> refused = new();
	private readonly Dictionary<Guid, double> opened = new();
	private readonly Dictionary<Guid, (string Note, double At)> noted = new();

	partial void Handle( Connection caller, Guid request, string queryJson )
	{
		if ( !DrnAdminLog.On || caller is null || request == Guid.Empty || Connection.Find( caller.Id ) != caller ) return;
		var now = RealTime.NowDouble;
		if ( paced.TryGetValue( caller.Id, out var at ) && now - at >= 0 && now - at < 1 )
		{
			Answer( caller, request, false, "Too many requests. Wait a moment.", null );
			return;
		}
		paced[caller.Id] = now;

		var access = StaffAccess.Get( Scene );
		if ( access?.Has( caller, DrnStaffCapability.Logs ) != true )
		{
			if ( !refused.TryGetValue( caller.Id, out var last ) || now - last > 60 )
			{
				refused[caller.Id] = now;
				DrnAdminLog.Write( DrnLogCategory.Suspicious, "logs.search refused", caller, "" );
			}
			Answer( caller, request, false, "You don't have permission for that.", null );
			return;
		}

		DrnLogQuery query = null;
		if ( queryJson is { Length: <= QueryLimit } )
		{
			try { query = JsonSerializer.Deserialize<DrnLogQuery>( queryJson ); }
			catch ( JsonException ) { }
		}
		if ( query is null ) { Answer( caller, request, false, "That search isn't valid.", null ); return; }

		var sight = Sight( access, caller );
		// The owner may keep whole categories for readers with the audit permission.
		var open = DrnAdminLog.OpenCategories;
		if ( (sight & DrnLogSight.Staff) == 0 && open != DrnAdminLog.AllCategories )
		{
			var asked = query.Categories == 0 ? open : query.Categories & open;
			if ( asked == 0 ) { Answer( caller, request, false, "Those categories need another permission.", null ); return; }
			query = query with { Categories = asked };
		}
		// Every search is in the log itself. The audit ring holds 2000 rows, so it only notes that someone started reading.
		if ( !opened.TryGetValue( caller.Id, out var since ) || now - since > 600 )
		{
			opened[caller.Id] = now;
			StaffAudit.Write( caller, "logs.open", "", "Read the activity log.", true );
		}
		// The live view repeats one search every few seconds: the same one is noted once a minute.
		// A moving window ("the last ten minutes") is the same search each time: it is compared by its length.
		var window = query.To > 0 ? $"{query.From}-{query.To}"
			: query.From > 0 ? $"{(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - query.From + 30) / 60}m" : "";
		var key = $"{query.Player}|{query.With}|{query.Categories}|{query.Text}|{query.Page}|{window}";
		var note = $"player '{query.Player}'{(string.IsNullOrEmpty( query.With ) ? "" : $" with '{query.With}'")}, categories {query.Categories}, from {query.From}, to {query.To}, text '{query.Text}', page {query.Page}";
		if ( !noted.TryGetValue( caller.Id, out var before ) || before.Note != key || now - before.At > 60 )
		{
			noted[caller.Id] = (key, now);
			DrnAdminLog.Write( DrnLogCategory.Staff, "logs.search", caller, note );
		}
		_ = SearchAndReply( caller, request, query, sight );
	}

	private static DrnLogSight Sight( StaffAccess access, Connection caller ) =>
		(access.Has( caller, DrnStaffCapability.LogMessages ) ? DrnLogSight.Messages : DrnLogSight.None)
		| (access.Has( caller, DrnStaffCapability.Audit ) ? DrnLogSight.Staff : DrnLogSight.None)
		| (access.Has( caller, "drn.reports.read" ) ? DrnLogSight.Reports : DrnLogSight.None);

	private async Task SearchAndReply( Connection caller, Guid request, DrnLogQuery query, DrnLogSight sight )
	{
		var page = await DrnAdminLog.Search( query, sight );
		// The caller may have left, or lost the permission, while the files were read.
		if ( !DrnAdminLog.On || !Scene.IsValid() || Connection.Find( caller.Id ) != caller ) return;
		var access = StaffAccess.Get( Scene );
		if ( access?.Has( caller, DrnStaffCapability.Logs ) != true
			|| (sight & ~Sight( access, caller )) != 0 ) return;
		Answer( caller, request, page is not null, page is null ? "The log couldn't be searched. Try again." : "", page );
	}

	private void Answer( Connection caller, Guid request, bool ok, string message, DrnLogPage page )
	{
		var json = page is null ? "" : JsonSerializer.Serialize( page );
		using ( Rpc.FilterInclude( caller ) )
			Reply( caller.Id, request, ok, message ?? "", json );
	}
}
