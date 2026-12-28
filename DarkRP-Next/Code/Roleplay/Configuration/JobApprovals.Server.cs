using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Unlisted and disabled jobs both deny admission.</summary>
internal enum JobApprovalStatus { Unlisted, Disabled, Approved }

/// <summary>Server policy paired with the metadata from one successful discovery.</summary>
internal readonly record struct JobApproval( string Id, string DisplayName, int? MaxOccupants )
{
	internal JobApprovalStatus Status => Id is null ? JobApprovalStatus.Unlisted
		: MaxOccupants is null ? JobApprovalStatus.Disabled : JobApprovalStatus.Approved;

	/// <summary>Check capacity only. The caller supplies the current server count.</summary>
	internal bool HasRoom( int occupied ) => Status == JobApprovalStatus.Approved
		&& occupied >= 0 && occupied < MaxOccupants;
}

/// <summary>Optional operator policy for addon jobs. Never changes built-in jobs or player state.</summary>
internal sealed class JobApprovals
{
	internal const string Path = "darkrp/job-approvals.json";

	private IReadOnlyDictionary<string, JobApproval> active;

	/// <summary>Exact lookup. Missing, malformed and built-in IDs return the unlisted default.</summary>
	internal JobApproval Resolve( string id ) =>
		active is not null && id is not null && active.TryGetValue( id, out var job ) ? job : default;

	/// <summary>
	/// Call on the game thread with IDs and names from a successful trusted discovery.
	/// A failed refresh never publishes partial metadata or replaces the last valid policy.
	/// </summary>
	internal bool TryReload( IEnumerable<(string Id, string DisplayName)> mountedJobs, out string error )
	{
		const string discoveryError = "Check discovered addon jobs for invalid, reserved or repeated IDs and invalid display names.";
		error = discoveryError;
		if ( mountedJobs is null ) return false;
		try
		{
			error = $"Cannot read {Path}. Check server read access.";
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( active is not null )
				{
					error = $"Missing {Path}. Restore the file or use {{}} to clear approvals.";
					return false;
				}
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use unique addon job IDs with one positive integer MaxOccupants or Enabled set to false.";
			var rules = Parse( json );

			error = discoveryError;
			var names = new Dictionary<string, string>( StringComparer.Ordinal );
			foreach ( var (id, name) in mountedJobs )
			{
				if ( !ValidJobId( id ) || !names.TryAdd( id, name ) ) return false;
				if ( string.IsNullOrWhiteSpace( name ) || name.Length > 48 || name != name.Trim() ) return false;
				foreach ( var c in name )
					if ( char.IsControl( c ) || c is '<' or '>' ) return false;
			}

			error = $"Check that every job in {Path}, including disabled jobs, has a mounted or registered definition.";
			var candidate = new Dictionary<string, JobApproval>( StringComparer.Ordinal );
			foreach ( var rule in rules )
			{
				if ( !names.TryGetValue( rule.Key, out var name ) ) return false;
				candidate.Add( rule.Key, new JobApproval( rule.Key, name, rule.Value ) );
			}

			active = candidate;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

	private static bool ValidJobId( string id ) => NamespacedId.IsValid( id )
		&& id is not ( "drn.citizen" or "drn.courier" );

	private static Dictionary<string, int?> Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected an object keyed by addon job ID." );

		var rules = new Dictionary<string, int?>( StringComparer.Ordinal );
		foreach ( var job in document.RootElement.EnumerateObject() )
		{
			if ( !ValidJobId( job.Name ) ) throw new JsonException( "Invalid or reserved addon job ID." );
			if ( !rules.TryAdd( job.Name, ReadRule( job ) ) )
				throw new JsonException( $"Duplicate job approval for {job.Name}." );
		}
		return rules;
	}

	private static int? ReadRule( JsonProperty job )
	{
		if ( job.Value.ValueKind != JsonValueKind.Object )
			throw new JsonException( $"Expected a rule object for {job.Name}." );
		var fields = job.Value.EnumerateObject();
		if ( !fields.MoveNext() ) throw new JsonException( $"Empty rule for {job.Name}." );
		var field = fields.Current;
		if ( fields.MoveNext() ) throw new JsonException( $"Expected exactly one field for {job.Name}." );
		if ( field.Name == "Enabled" && field.Value.ValueKind == JsonValueKind.False ) return null;
		if ( field.Name == "MaxOccupants" && field.Value.ValueKind == JsonValueKind.Number
			&& field.Value.TryGetInt32( out var cap ) && cap > 0 ) return cap;
		throw new JsonException( $"Expected a positive integer MaxOccupants or Enabled set to false for {job.Name}." );
	}
}
