using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Staff permission groups (UI-Plan §31): named groups with a rank, capabilities, an optional parent they inherit
/// from, and members (one group per account). Saved to <c>darkrp/staff-groups.json</c> on the host. Groups add to
/// the moderation role file (<see cref="ModerationRoles"/>); neither removes the other's grants.
/// Hierarchy rules, checked by <see cref="DrnStaffAdmin"/> before any change: staff act only on groups ranked below
/// their own rank and on people whose rank is below theirs, never on themselves, and grant only capabilities they hold.
/// A parent always ranks below its child, so inheritance can't loop.
/// </summary>
internal sealed class StaffGroups
{
	internal const string Path = "darkrp/staff-groups.json";
	internal const int MaxGroups = 32;
	internal const int MaxMembers = 256;
	internal const int MaxRank = 100;
	private const int MaxDepth = 8;

	internal sealed class Group
	{
		public string Id { get; set; } = "";
		public string Title { get; set; } = "";
		public int Rank { get; set; }
		public string Inherits { get; set; }
		public List<string> Capabilities { get; set; } = new();
		public List<Member> Members { get; set; } = new();
	}

	internal sealed class Member
	{
		public string Account { get; set; } = "";
		public string Name { get; set; } = "";
	}

	private sealed class FileShape
	{
		public List<Group> Groups { get; set; } = new();
	}

	private List<Group> groups = Defaults();
	private Dictionary<long, Group> byAccount = new();
	private Dictionary<string, HashSet<string>> effective = new( StringComparer.Ordinal );

	internal IReadOnlyList<Group> All => groups;

	internal StaffGroups() => Index();

	/// <summary>Starting groups when no file exists: empty, so nobody gains anything until the host assigns them.</summary>
	private static List<Group> Defaults() =>
	[
		new() { Id = "owner", Title = "Owner", Rank = 100, Inherits = "admin",
			Capabilities = [DrnStaffCapability.Groups, DrnStaffCapability.Maps, DrnStaffCapability.Settings] },
		new() { Id = "admin", Title = "Admin", Rank = 80, Inherits = "moderator",
			Capabilities = [DrnStaffCapability.FreeCam, DrnStaffCapability.Diagnostics, DrnStaffCapability.Cleanup, DrnStaffCapability.Audit, DrnStaffCapability.Ban, DrnStaffCapability.LogMessages, "drn.custody.release"] },
		new() { Id = "moderator", Title = "Moderator", Rank = 50, Inherits = null,
			Capabilities = [DrnStaffCapability.View, DrnStaffCapability.Spectate, DrnStaffCapability.Lookup, DrnStaffCapability.Warn, DrnStaffCapability.Mute, DrnStaffCapability.Kick, "drn.reports.read", "drn.reports.resolve", "drn.staff.message", "drn.custody.detain", DrnStaffCapability.Logs] }
	];

	internal Group Find( string id ) => groups.FirstOrDefault( g => string.Equals( g.Id, id, StringComparison.Ordinal ) );

	internal Group GroupOf( long account ) => byAccount.TryGetValue( account, out var g ) ? g : null;

	/// <summary>The account's rank: its group's rank, 0 when it has none.</summary>
	internal int RankOf( long account ) => GroupOf( account )?.Rank ?? 0;

	internal bool Has( long account, string capability ) =>
		GroupOf( account ) is { } g && effective.TryGetValue( g.Id, out var caps ) && caps.Contains( capability );

	internal IReadOnlyCollection<string> Effective( string id ) =>
		effective.TryGetValue( id ?? "", out var caps ) ? caps : (IReadOnlyCollection<string>)Array.Empty<string>();

	/// <summary>Read the file. An absent file keeps the starting groups; a bad file keeps what is loaded.</summary>
	internal bool TryLoad( out string error )
	{
		error = null;
		try
		{
			if ( !FileSystem.Data.FileExists( Path ) ) { groups = Defaults(); Index(); return true; }
			var shape = JsonSerializer.Deserialize<FileShape>( FileSystem.Data.ReadAllText( Path ) );
			var candidate = shape?.Groups ?? new List<Group>();
			if ( Validate( candidate ) is { } problem ) { error = "Invalid staff groups file: " + problem + " Previous groups kept."; return false; }
			groups = candidate;
			GrantUnheld( groups );
			Index();
			return true;
		}
		catch ( Exception )
		{
			error = "Could not read staff groups. Previous groups kept.";
			return false;
		}
	}

	// A file saved before the activity log has no group that may read it, and nobody can grant what nobody holds:
	// then the highest group gets both log permissions, in memory. Once any group holds Logs, the file is obeyed.
	private static void GrantUnheld( List<Group> loaded )
	{
		if ( loaded.Count == 0 || loaded.Any( g => g.Capabilities.Contains( DrnStaffCapability.Logs ) ) ) return;
		var top = loaded.OrderByDescending( g => g.Rank ).First();
		top.Capabilities.Add( DrnStaffCapability.Logs );
		if ( !loaded.Any( g => g.Capabilities.Contains( DrnStaffCapability.LogMessages ) ) ) top.Capabilities.Add( DrnStaffCapability.LogMessages );
	}

	private bool Save( out string error )
	{
		error = null;
		try
		{
			FileSystem.Data.CreateDirectory( "darkrp" );
			FileSystem.Data.WriteAllText( Path, JsonSerializer.Serialize( new FileShape { Groups = groups }, new JsonSerializerOptions { WriteIndented = true } ) );
			return true;
		}
		catch ( Exception )
		{
			error = "Could not save staff groups.";
			return false;
		}
	}

	/// <summary>Apply a change to a copy, validate it, save it, then publish it. Nothing changes on failure.</summary>
	internal bool TryChange( Func<List<Group>, string> change, out string error )
	{
		var copy = JsonSerializer.Deserialize<List<Group>>( JsonSerializer.Serialize( groups ) );
		error = change( copy ) ?? Validate( copy );
		if ( error != null ) return false;
		var previous = groups;
		groups = copy;
		if ( !Save( out error ) ) { groups = previous; return false; }
		Index();
		return true;
	}

	/// <summary>Null when valid, else a short English reason.</summary>
	internal static string Validate( List<Group> candidate )
	{
		if ( candidate.Count > MaxGroups ) return $"At most {MaxGroups} groups.";
		var ids = new HashSet<string>( StringComparer.Ordinal );
		var accounts = new HashSet<long>();
		var members = 0;
		foreach ( var g in candidate )
		{
			if ( g is null || !ValidId( g.Id ) ) return "Group ids are 1-32 lowercase letters, digits or _.";
			if ( !ids.Add( g.Id ) ) return "Group ids must be unique.";
			g.Title = (g.Title ?? "").Trim();
			if ( g.Title.Length is < 1 or > 32 ) return "Group names are 1-32 characters.";
			if ( g.Rank is < 1 or > MaxRank ) return $"Ranks are 1-{MaxRank}.";
			g.Capabilities ??= new();
			g.Members ??= new();
			if ( g.Capabilities.Any( c => !DrnStaffCapability.Known( c ) ) ) return "Unknown capability.";
			g.Capabilities = g.Capabilities.Distinct( StringComparer.Ordinal ).ToList();
			foreach ( var m in g.Members )
			{
				long account;
				try { account = ModerationRoles.ReadIndividualAccount( m?.Account ); }
				catch ( JsonException ) { return "Members need a SteamID64."; }
				if ( !accounts.Add( account ) ) return "An account can be in one group only.";
				m.Name = (m.Name ?? "").Length > 64 ? m.Name[..64] : m.Name ?? "";
				members++;
			}
		}
		if ( members > MaxMembers ) return $"At most {MaxMembers} members.";
		foreach ( var g in candidate )
		{
			if ( string.IsNullOrEmpty( g.Inherits ) ) { g.Inherits = null; continue; }
			var parent = candidate.FirstOrDefault( p => p.Id == g.Inherits );
			if ( parent is null ) return $"{g.Title} inherits a group that doesn't exist.";
			if ( parent.Rank >= g.Rank ) return $"{g.Title} can only inherit a group ranked below it.";
		}
		return null;
	}

	internal static bool ValidId( string id )
	{
		if ( string.IsNullOrEmpty( id ) || id.Length > 32 || id[0] is < 'a' or > 'z' ) return false;
		foreach ( var c in id )
			if ( c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') ) return false;
		return true;
	}

	private void Index()
	{
		var accounts = new Dictionary<long, Group>();
		var caps = new Dictionary<string, HashSet<string>>( StringComparer.Ordinal );
		foreach ( var g in groups )
		{
			foreach ( var m in g.Members )
			{
				try { accounts[ModerationRoles.ReadIndividualAccount( m.Account )] = g; }
				catch ( JsonException ) { }
			}
			var set = new HashSet<string>( StringComparer.Ordinal );
			var at = g;
			for ( var depth = 0; at != null && depth < MaxDepth; depth++ )
			{
				set.UnionWith( at.Capabilities );
				at = string.IsNullOrEmpty( at.Inherits ) ? null : groups.FirstOrDefault( p => p.Id == at.Inherits && p.Rank < at.Rank );
			}
			caps[g.Id] = set;
		}
		byAccount = accounts;
		effective = caps;
	}
}
