using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.Platform;

namespace DarkRPNext.Client;

/// <summary>Builds the scoreboard rows from live connections. Presentation only, no authority.</summary>
internal static class DrnRosterModel
{
	internal enum SortKey { Job, Name, Ping }
	internal enum Scope { Everyone, Staff, Friends }

	internal sealed record Row( Connection Player, Guid Id, long Account, string Name, string Job, int JobOrder,
		int Ping, bool Staff, bool Self, bool Friend, bool Muted, int? Kills, int? Deaths )
	{
		/// <summary>True when another live player shares this display name.</summary>
		internal bool Duplicate { get; init; }
		/// <summary>In the local player's party (Parties d360153): another member, or this player's own row while in a party.</summary>
		internal bool Party { get; init; }
		/// <summary>Marked away for inactivity by the host (Activities 1b16448), while that feature is on.</summary>
		internal bool Away { get; init; }
		internal bool Individual => Account > 0 && Player.SteamId.AccountType == SteamId.AccountTypes.Individual;
		/// <summary>Short visible tag that tells namesakes apart.</summary>
		internal string Tag => Duplicate ? (Individual ? $"#{Account % 100000:D5}" : $"#{(Id.GetHashCode() & 0x7FFFFFFF) % 100000:D5}") : "";
	}

	internal sealed record Group( string Title, int Order, string Color, Row[] Rows );

	/// <summary>Display text for players whose public job is not yet known to this client.</summary>
	internal const string UnknownJob = "Other players";

	/// <summary>Editor-only sample rows for layout checks. Never set outside the editor.</summary>
	internal static int PreviewCount { get; private set; }

	[ConCmd( "rp_roster_preview", Help = "Editor only: pad the roster with N sample rows for layout checks. 0 clears." )]
	public static void Preview( int count )
	{
		if ( !Application.IsEditor ) return;
		PreviewCount = Math.Clamp( count, 0, 200 );
	}

	private static IEnumerable<Row> PreviewRows( Connection local )
	{
		string[] names = { "Alex Morgan", "Jamie Carter", "Taylor Reed", "Jordan Lee", "Casey Brooks", "Riley Quinn",
			"Morgan Hale", "Avery Stone", "Sam Patel", "Drew Ellis", "A very long player name that must truncate cleanly" };
		for ( int i = 0; i < PreviewCount; i++ )
		{
			var job = (i % 5) switch { 0 or 1 => ("Citizen", 0), 2 => ("Courier", 1), 3 => ("Hospital · Doctor", 50), _ => (UnknownJob, int.MaxValue) };
			yield return new Row( local, new Guid( i + 1, 0, 0, new byte[8] ), 76561190000000001 + i, names[i % names.Length], job.Item1, job.Item2,
				20 + (i * 37) % 190, i % 9 == 4, false, i % 7 == 3, i % 6 == 5, i % 3, i % 4 );
		}
	}

	// In the editor dev session (rp_dev_session 1) play is offline, so the local connection never reports IsActive.
	internal static bool Active( Connection c ) => c is { IsActive: true } || (DrnDevSession.Active && c != null && ReferenceEquals( c, Connection.Local ));
	internal static bool Live( Connection c ) => Active( c ) && ReferenceEquals( Connection.Find( c.Id ), c );

	internal static Row[] Snapshot()
	{
		var local = Connection.Local;
		var rows = Connection.All.Where( Live ).Select( c =>
		{
			var job = DrnRosterJobs.For( c );
			var data = PlayerData.For( c );
			var self = ReferenceEquals( c, local );
			return new Row( c, c.Id, c.SteamId.Value, (c.DisplayName ?? "").Trim(), job.Title, job.Order,
				c.Ping.CeilToInt(), IsStaff( c ), self,
				!self && c.SteamId.Value > 0 && new Friend( c.SteamId ).IsFriend,
				!self && VoiceChat.IsMuted( c ), data?.Kills, data?.Deaths ) { Party = InMyParty( c.SteamId.Value, self ), Away = DrnActivities.AfkOn && DrnActivities.IsAway( c.Id ) };
		} ).ToArray();
		if ( PreviewCount > 0 && local != null ) rows = rows.Concat( PreviewRows( local ) ).ToArray();

		var shared = rows.GroupBy( r => r.Name, StringComparer.OrdinalIgnoreCase )
			.Where( g => g.Count() > 1 ).Select( g => g.Key ).ToHashSet( StringComparer.OrdinalIgnoreCase );
		for ( int i = 0; i < rows.Length; i++ )
			if ( shared.Contains( rows[i].Name ) ) rows[i] = rows[i] with { Duplicate = true };
		return rows;
	}

	/// <summary>Only the local player's own party is known to this client; other parties stay private.</summary>
	internal static bool InMyParty( long account, bool self )
	{
#if !SERVER
		return self ? GameManager.LocalParty is not null : GameManager.IsLocalPartyMember( account );
#else
		return false;
#endif
	}

	/// <summary>The local party's name for the tag's tooltip, or null outside a party.</summary>
	internal static string PartyName
	{
		get
		{
#if !SERVER
			return GameManager.LocalParty?.Name is { Length: > 0 } name ? name.Trim() : null;
#else
			return null;
#endif
		}
	}

	/// <summary>Public staff marker. Only what the host already replicates to every client.</summary>
	internal static bool IsStaff( Connection c ) =>
		PlayerData.For( c )?.Permissions is { } granted && granted.Contains( Permissions.Admin );

	/// <summary>Whether the local viewer may see staff actions. The server rechecks every action.</summary>
	internal static bool ViewerIsStaff => Connection.Local is { } local && Permissions.Has( local, Permissions.Admin );

	internal static bool Matches( Row row, string term ) => term.Length == 0
		|| row.Name.Contains( term, StringComparison.OrdinalIgnoreCase )
		|| row.Job.Contains( term, StringComparison.OrdinalIgnoreCase )
		|| (row.Tag.Length > 0 && row.Tag.Contains( term, StringComparison.OrdinalIgnoreCase ))
		|| (row.Account > 0 && row.Account.ToString() == term);

	internal static bool InScope( Row row, Scope scope ) => scope switch
	{
		Scope.Staff => row.Staff,
		Scope.Friends => row.Friend || row.Self,
		_ => true
	};

	internal static IEnumerable<Row> Order( IEnumerable<Row> rows, SortKey sort, bool descending )
	{
		var names = StringComparer.OrdinalIgnoreCase;
		IOrderedEnumerable<Row> ordered = sort switch
		{
			SortKey.Ping => descending ? rows.OrderByDescending( r => r.Ping ) : rows.OrderBy( r => r.Ping ),
			_ => descending ? rows.OrderByDescending( r => r.Name, names ) : rows.OrderBy( r => r.Name, names )
		};
		// Equal values must not inherit the unordered network enumeration.
		return ordered.ThenBy( r => r.Name, names ).ThenBy( r => r.Account ).ThenBy( r => r.Id );
	}

	/// <summary>Groups by public job. Sorting by name or ping orders rows inside each job.</summary>
	internal static Group[] Build( Row[] rows, string term, Scope scope, SortKey sort, bool descending )
	{
		var shown = rows.Where( r => InScope( r, scope ) && Matches( r, term ) );
		var within = sort == SortKey.Job ? SortKey.Name : sort;
		var jobDescending = sort == SortKey.Job && descending;
		var groups = shown.GroupBy( r => (r.JobOrder, r.Job) )
			.Select( g => new Group( g.Key.Job, g.Key.JobOrder, DrnRosterJobs.ColorFor( g.Key.Job, g.Key.JobOrder ),
				Order( g, within, sort != SortKey.Job && descending ).ToArray() ) );
		var ordered = jobDescending
			? groups.OrderByDescending( g => g.Order ).ThenByDescending( g => g.Title, StringComparer.OrdinalIgnoreCase )
			: groups.OrderBy( g => g.Order ).ThenBy( g => g.Title, StringComparer.OrdinalIgnoreCase );
		return ordered.ToArray();
	}
}

/// <summary>
/// Public job lookup for the roster and nameplates: the on-duty business and role, else the host-synced PlayerData public job. Players whose job
/// is unknown (none yet, jobs disabled, unresolved title) show under <see cref="DrnRosterModel.UnknownJob"/>.
/// </summary>
internal static class DrnRosterJobs
{
	internal readonly record struct PublicJob( string Title, int Order );

	private static readonly string[] BuiltInOrder = { "drn.citizen", "drn.courier" };

	/// <summary>On-duty business staff sort after the built-in jobs and before addon jobs (100).</summary>
	private const int BusinessOrder = 50;

	internal static PublicJob For( Connection c )
	{
		var data = PlayerData.For( c );
		// On duty for a business (Server b4043b0): "Hospital · Doctor", grouped after the built-in jobs.
		if ( data?.PublicBusinessName is { } business && !string.IsNullOrWhiteSpace( business ) )
		{
			var role = data.PublicBusinessRole?.Trim();
			return new( string.IsNullOrEmpty( role ) ? business.Trim() : $"{business.Trim()} · {role}", BusinessOrder );
		}
		var title = data?.PublicJobLabel;
		if ( string.IsNullOrWhiteSpace( title ) ) return new( DrnRosterModel.UnknownJob, int.MaxValue );
		title = title.Trim();
		var id = data.PublicJobId ?? "";
		var index = Array.FindIndex( BuiltInOrder, j => j.Equals( id, StringComparison.OrdinalIgnoreCase ) );
		return new( title, index >= 0 ? index : 100 );
	}

	internal static string ColorFor( string job, int order )
	{
		var colors = DrnTheme.Current;
		if ( order == int.MaxValue ) return colors.Raised;
		var palette = new[] { colors.Success, colors.Warning, colors.Accent };
		var hash = 0;
		foreach ( var ch in job.ToLowerInvariant() ) hash = unchecked( hash * 31 + ch );
		return palette[(order < palette.Length ? order : Math.Abs( hash )) % palette.Length];
	}
}
