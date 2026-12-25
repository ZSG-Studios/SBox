using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server-owned role assignments. No implicit privileges, inheritance or gameplay actions.</summary>
internal sealed class ModerationRoles
{
	internal const string Path = "darkrp/moderation-roles.json";

	// Public-universe individual account, desktop instance, nonzero 32-bit account number.
	private const long IndividualBase = 0x0110000100000000L;

	internal static IReadOnlyList<string> SupportedCapabilities { get; } = new List<string>
	{
		"drn.audit.read",
		"drn.custody.detain",
		"drn.custody.release",
		"drn.reports.read",
		"drn.reports.resolve",
		"drn.staff.message",
		// Staff Admin (UI-Plan section 31): the staff page, groups, spectate and free camera, diagnostics, live settings and map tools.
		"drn.admin.view",
		"drn.groups.manage",
		"drn.spectate",
		"drn.freecam",
		"drn.diagnostics",
		"drn.settings.live",
		"drn.map.manage",
		"drn.map.cleanup",
		"drn.players.lookup",
		"drn.sanctions.warn",
		"drn.sanctions.mute",
		"drn.sanctions.kick",
		"drn.sanctions.ban",
		// Activity log (Docs/Logging.md): search, and separately private messages.
		"drn.logs.read",
		"drn.logs.messages"
	}.AsReadOnly();

	internal static bool Supports( string capability )
	{
		for ( var i = 0; i < SupportedCapabilities.Count; i++ )
			if ( string.Equals( SupportedCapabilities[i], capability, StringComparison.Ordinal ) ) return true;
		return false;
	}

	private IReadOnlyDictionary<long, HashSet<string>> active = new Dictionary<long, HashSet<string>>();

	/// <summary>Check one exact capability for a trusted server-resolved account at execution time.</summary>
	internal bool Has( long account, string capability ) => Supports( capability )
		&& active.TryGetValue( account, out var grants ) && grants.Contains( capability );

	/// <summary>Count individual holders in the last accepted assignments, including offline accounts.</summary>
	internal int CountApplied( string capability )
	{
		if ( !Supports( capability ) ) return 0;
		var count = 0;
		foreach ( var grants in active.Values )
			if ( grants.Contains( capability ) ) count++;
		return count;
	}

	/// <summary>
	/// Replace all assignments on the game thread. An absent file clears every grant.
	/// A read or validation failure retains the last complete snapshot and returns a redacted error.
	/// </summary>
	internal bool TryReload( out string error )
	{
		if ( !TryReadCandidate( out var candidate, out _, out error ) ) return false;
		active = candidate;
		return true;
	}

	/// <summary>Compare effective grants without publishing the candidate or identifying any account.</summary>
	internal bool TryPreview( out string summary )
	{
		if ( !TryReadCandidate( out var candidate, out var present, out summary ) ) return false;
		var current = active;
		var gaining = CountAccountsWithExtraGrants( candidate, current );
		var losing = CountAccountsWithExtraGrants( current, candidate );
		summary = $"Moderation preview · {PreviewSource( present )} Accounts gaining capabilities = {gaining} · Accounts losing capabilities = {losing}. No changes applied.";

		// Claims and outcomes require both grants on the same account. Basic closure checks resolve alone.
		var paired = false;
		var missingRead = 0;
		foreach ( var grants in candidate.Values )
		{
			if ( !grants.Contains( "drn.reports.resolve" ) ) continue;
			if ( grants.Contains( "drn.reports.read" ) ) paired = true;
			else missingRead++;
		}
		if ( !paired )
			summary += " Warning · No account has both report read and resolve permissions for claims and outcomes.";
		if ( missingRead > 0 )
			summary += $" Warning · Report resolvers without read access = {missingRead}. Closing by ID without an outcome only requires the resolve permission.";
		return true;
	}

	private static string PreviewSource( bool present ) =>
		present ? "File valid." : "File absent. Reload would clear all assignments.";

	/// <summary>Compare one exact grant, including transfers that leave the holder count unchanged.</summary>
	internal bool TryPreviewCapability( string capability, out string summary )
	{
		if ( !Supports( capability ) )
		{
			summary = "Expected one exact supported moderation capability.";
			return false;
		}
		if ( !TryReadCandidate( out var candidate, out var present, out summary ) ) return false;

		var current = active;
		var before = CountApplied( capability );
		var after = 0;
		var retained = 0;
		foreach ( var (account, grants) in candidate )
		{
			if ( !grants.Contains( capability ) ) continue;
			after++;
			if ( current.TryGetValue( account, out var prior ) && prior.Contains( capability ) ) retained++;
		}

		summary = $"Capability preview · {PreviewSource( present )} Accounts before = {before} · After = {after}"
			+ $" · Gaining = {after - retained} · Losing = {before - retained}. No changes applied.";
		return true;
	}

	/// <summary>Preview only the changed capabilities of one canonical individual account.</summary>
	internal bool TryPreviewMember( string account, out string summary )
	{
		long key;
		try { key = ReadIndividualAccount( account ); }
		catch ( JsonException )
		{
			summary = "Expected one canonical individual SteamID64.";
			return false;
		}
		if ( !TryReadCandidate( out var candidate, out var present, out summary ) ) return false;

		active.TryGetValue( key, out var before );
		candidate.TryGetValue( key, out var after );
		summary = $"Member preview · {PreviewSource( present )} Gaining = {Difference( after, before )}"
			+ $" · Losing = {Difference( before, after )}. No changes applied.";
		return true;

		static string Difference( HashSet<string> source, HashSet<string> baseline )
		{
			if ( source is null ) return "none";
			var changes = new List<string>();
			foreach ( var id in source )
				if ( Supports( id ) && baseline?.Contains( id ) != true ) changes.Add( id );
			changes.Sort( StringComparer.Ordinal );
			return changes.Count == 0 ? "none" : string.Join( ", ", changes );
		}
	}

	// Count an account once per direction. Replacing one capability with another counts in both.
	private static int CountAccountsWithExtraGrants( IReadOnlyDictionary<long, HashSet<string>> source,
		IReadOnlyDictionary<long, HashSet<string>> baseline )
	{
		var count = 0;
		foreach ( var (account, grants) in source )
			if ( grants.Count > 0 && (!baseline.TryGetValue( account, out var prior ) || !grants.IsSubsetOf( prior )) )
				count++;
		return count;
	}

	private static bool TryReadCandidate( out Dictionary<long, HashSet<string>> candidate, out bool present, out string error )
	{
		candidate = null;
		present = false;
		try
		{
			var data = FileSystem.Data;
			present = data.FileExists( Path );
			candidate = present
				? Parse( data.ReadAllText( Path ) )
				: new Dictionary<long, HashSet<string>>();
			error = null;
			return true;
		}
		catch ( JsonException )
		{
			error = "Invalid moderation role file. Check JSON, role names, capabilities and unique account assignments.";
			return false;
		}
		catch ( Exception )
		{
			error = "Could not read moderation roles. Previous assignments retained.";
			return false;
		}
	}

	private static Dictionary<long, HashSet<string>> Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected named moderation roles." );

		var roles = new HashSet<string>( StringComparer.Ordinal );
		var assignments = new Dictionary<long, HashSet<string>>();
		foreach ( var role in document.RootElement.EnumerateObject() )
		{
			if ( !ValidRole( role.Name ) || !roles.Add( role.Name ) || role.Value.ValueKind != JsonValueKind.Object )
				throw new JsonException( "Invalid or duplicate moderation role." );

			JsonElement members = default;
			HashSet<string> grants = null;
			foreach ( var field in role.Value.EnumerateObject() )
			{
				if ( field.Value.ValueKind != JsonValueKind.Array )
					throw new JsonException( "Expected an array." );
				if ( field.Name == "Members" && members.ValueKind == JsonValueKind.Undefined )
					members = field.Value;
				else if ( field.Name == "Capabilities" && grants is null )
					grants = ReadCapabilities( field.Value );
				else throw new JsonException( "Unknown or duplicate role field." );
			}
			if ( members.ValueKind == JsonValueKind.Undefined || grants is null )
				throw new JsonException( "Each role requires Members and Capabilities." );

			// No ordering, role rank or union can silently expand an account's privileges.
			foreach ( var member in members.EnumerateArray() )
				if ( !assignments.TryAdd( ReadAccount( member ), grants ) )
					throw new JsonException( "An account can appear only once." );
		}
		return assignments;
	}

	private static bool ValidRole( string name )
	{
		if ( name.Length is < 1 or > 32 || name[0] is < 'a' or > 'z' ) return false;
		foreach ( var c in name )
			if ( c is not ( >= 'a' and <= 'z' or >= '0' and <= '9' or '_' ) ) return false;
		return true;
	}

	private static long ReadAccount( JsonElement member ) =>
		ReadIndividualAccount( member.ValueKind == JsonValueKind.String ? member.GetString() : null );

	internal static long ReadIndividualAccount( string text )
	{
		const string message = "Expected a canonical individual SteamID64 string.";
		if ( text?.Length != 17 ) throw new JsonException( message );
		long account = 0;
		foreach ( var c in text )
		{
			if ( c < '0' || c > '9' ) throw new JsonException( message );
			account = account * 10 + (c - '0');
		}
		if ( account <= IndividualBase || account > IndividualBase + uint.MaxValue )
			throw new JsonException( message );
		return account;
	}

	private static HashSet<string> ReadCapabilities( JsonElement items )
	{
		var grants = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var item in items.EnumerateArray() )
		{
			var id = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
			if ( !Supports( id ) || !grants.Add( id ) )
				throw new JsonException( "Unknown or repeated moderation capability." );
		}
		return grants;
	}
}
