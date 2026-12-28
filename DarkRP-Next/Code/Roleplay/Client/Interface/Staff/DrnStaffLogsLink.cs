using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Client side of the log search: one request at a time is waited for, with the same timeout as staff admin. In the
/// editor dev session sample entries answer; a real server is the only source otherwise.
/// </summary>
internal static class DrnStaffLogsLink
{
	internal readonly record struct Result( bool Ok, string Message, DrnLogPage Page );

	private static Guid waiting;
	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void ForgetScene() => done = null;

	private static Action<Result> done;
#if !SERVER
	private static RealTimeUntil deadline;
	private static bool hooked;
	private static RealTimeSince sinceSent = 2;
	private static string queued;
#endif

	/// <summary>Ask for a page. <paramref name="answered"/> runs once; a newer request drops an older one.</summary>
	internal static void Send( DrnLogQuery query, Action<Result> answered )
	{
#if SERVER
		answered?.Invoke( new Result( false, "Not connected to a server.", null ) );
#else
		Hook();
		waiting = Guid.NewGuid();
		done = answered;
		deadline = 8;
		if ( DrnDevSession.Active )
		{
			// rp_dev_staff_state: hold leaves the tab loading (then timed out), fail shows its error state.
			if ( DrnStaffAdminDev.State == "hold" ) return;
			if ( DrnStaffAdminDev.State == "fail" ) { DrnLogLink.DevReply( waiting, false, "Refused by the dev session.", "" ); return; }
			DrnLogLink.DevReply( waiting, true, "", JsonSerializer.Serialize( Sample( query ) ) );
			return;
		}
		queued = JsonSerializer.Serialize( query );
		Flush();
#endif
	}

	/// <summary>Fail a request past its deadline. Call from a Tick.</summary>
	internal static void Pump()
	{
#if !SERVER
		Flush();
		if ( waiting != Guid.Empty && deadline <= 0 ) Finish( new Result( false, "The server didn't answer.", null ) );
#endif
	}

	private static void Finish( Result result )
	{
		var callback = done;
		waiting = Guid.Empty;
		done = null;
		callback?.Invoke( result );
	}

#if !SERVER
	// The host answers one search a second from each caller.
	private static void Flush()
	{
		if ( queued is null || sinceSent < 1.1f ) return;
		var json = queued;
		queued = null;
		sinceSent = 0;
		if ( !DrnLogLink.Send( waiting, json ) ) Finish( new Result( false, "Not connected to a server.", null ) );
	}

	private static void Hook()
	{
		if ( hooked ) return;
		hooked = true;
		DrnLogLink.Replied += ( id, ok, message, json ) =>
		{
			if ( id != waiting ) return;
			DrnLogPage page = null;
			try { if ( !string.IsNullOrEmpty( json ) ) page = JsonSerializer.Deserialize<DrnLogPage>( json ); }
			catch ( JsonException ) { }
			Finish( new Result( ok && page is not null, message, page ) );
		};
	}

	private static DrnLogPage Sample( DrnLogQuery query )
	{
		var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		var rows = new (DrnLogCategory Category, string Action, string Actor, string Target, string Detail)[]
		{
			(DrnLogCategory.Combat, "killed", "Sample player", "Sample helper", "with pistol"),
			(DrnLogCategory.Chat, "local", "Sample player", "", "anyone selling a door?"),
			(DrnLogCategory.Money, "transfer", "Sample helper", "Sample player", "$250 bank"),
			(DrnLogCategory.Building, "spawned", "Sample player", "", "Crate, 1 object(s)"),
			(DrnLogCategory.Message, "private message", "Sample helper", "Sample player", "meet at the bank"),
			(DrnLogCategory.Suspicious, "rate limit", "Sample player", "", "Too many requests.")
		};
		// Enough entries, four minutes apart, for two pages, the time filter and a player's history.
		static string Account( string name ) => name.Length == 0 ? "" : name == "Sample player" ? "76561190000000012" : "76561190000000013";
		var player = (query.Player ?? "").Trim();
		var found = Enumerable.Range( 0, 48 ).Select( i =>
			{
				var r = rows[i % rows.Length];
				return new DrnLogEntry
				{
					Time = now - i * 240_000L, Category = r.Category, Action = r.Action, ActorName = r.Actor, TargetName = r.Target,
					Actor = Account( r.Actor ), Target = Account( r.Target ), Position = "120 -48 16", Detail = r.Detail,
					ActorState = r.Actor.Length == 0 ? null : "citizen · 80 hp · 0 armor",
					TargetState = r.Target.Length == 0 ? null : "courier · 100 hp · 25 armor"
				};
			} )
			.Where( e => query.Categories == 0 || (query.Categories & (1 << (int)e.Category)) != 0 )
			.Where( e => query.From <= 0 || e.Time / 1000 >= query.From )
			.Where( e => query.To <= 0 || e.Time / 1000 <= query.To )
			.Where( e => string.IsNullOrEmpty( query.Text ) || e.Detail.Contains( query.Text, StringComparison.OrdinalIgnoreCase ) )
			.Where( e => player.Length == 0 || e.Actor == player || e.Target == player
				|| e.ActorName.Contains( player, StringComparison.OrdinalIgnoreCase ) || e.TargetName.Contains( player, StringComparison.OrdinalIgnoreCase ) )
			.Where( e => string.IsNullOrEmpty( query.With ) || e.ActorName.Contains( query.With, StringComparison.OrdinalIgnoreCase )
				|| e.TargetName.Contains( query.With, StringComparison.OrdinalIgnoreCase ) || e.Actor == query.With || e.Target == query.With )
			.Where( e => string.IsNullOrEmpty( query.With ) || (e.Actor.Length > 0 && e.Target.Length > 0) )
			.ToArray();
		var page = Math.Max( 0, query.Page );
		return new DrnLogPage( found.Skip( page * DrnLogQuery.PageSize ).Take( DrnLogQuery.PageSize ).ToArray(), page,
			found.Length > (page + 1) * DrnLogQuery.PageSize, false, false );
	}
#endif
}
