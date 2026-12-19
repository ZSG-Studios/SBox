using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server-only salary quotes. No scheduler, role assignment or balance changes.</summary>
internal sealed class SalaryPolicy
{
	internal static SalaryPolicy Defaults { get; } = new();

	private readonly Dictionary<string, int> amounts = new( StringComparer.Ordinal );

	private SalaryPolicy() { }

	internal int IntervalSeconds { get; private set; } = 300;
	internal bool PayAutomatically { get; private set; }

	/// <summary>Require a current trusted job set even when an earlier policy is retained.</summary>
	internal bool TryGetAmount( string jobId, IReadOnlySet<string> activeJobIds, out int amount )
	{
		amount = 0;
		if ( jobId is null || activeJobIds is null || !amounts.TryGetValue( jobId, out var value ) )
			return false;

		// The supplied set may use a case-insensitive comparer. Require the canonical ID itself.
		foreach ( var id in activeJobIds )
		{
			if ( id != jobId ) continue;
			amount = value;
			return true;
		}
		return false;
	}

	internal static SalaryPolicy Parse( string json, IEnumerable<string> activeJobIds )
	{
		if ( activeJobIds is null ) throw new InvalidOperationException( "Missing active jobs." );
		var ids = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var id in activeJobIds )
			if ( !NamespacedId.IsValid( id ) || !ids.Add( id ) )
				throw new InvalidOperationException( "Invalid or duplicate active job ID." );

		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a salary policy object." );

		var candidate = new SalaryPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate salary field." );
			switch ( field.Name )
			{
				case nameof( IntervalSeconds ):
					candidate.IntervalSeconds = PolicyValidation.Integer( field, 60, 86400 );
					break;
				case nameof( PayAutomatically ):
					if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
						throw new JsonException( "PayAutomatically must be a boolean." );
					candidate.PayAutomatically = field.Value.GetBoolean();
					break;
				case "Amounts":
					if ( field.Value.ValueKind != JsonValueKind.Object )
						throw new JsonException( "Expected salary amounts keyed by job ID." );
					foreach ( var job in field.Value.EnumerateObject() )
					{
						if ( !NamespacedId.IsValid( job.Name ) || !ids.Contains( job.Name ) )
							throw new JsonException( "Invalid or inactive salary job ID." );
						if ( !candidate.amounts.TryAdd( job.Name, PolicyValidation.Integer( job, 1, 1_000_000 ) ) )
							throw new JsonException( $"Duplicate salary for {job.Name}." );
					}
					break;
				default: throw new JsonException( "Unknown salary field." );
			}
		}
		return candidate;
	}
}

/// <summary>Game-thread salary policy store. No file writes or automatic job discovery.</summary>
internal sealed class SalaryConfig
{
	internal const string Path = "darkrp/salaries.json";

	internal SalaryPolicy Current { get; private set; } = SalaryPolicy.Defaults;

	/// <summary>Pass all currently active canonical IDs, including active built-ins. Use {} to clear.</summary>
	internal bool TryReload( IEnumerable<string> activeJobIds, out string error )
	{
		error = $"Cannot check {Path}. Check server access to the DATA directory.";
		try
		{
			var data = FileSystem.Data;
			bool present = data.FileExists( Path );
			if ( !present && Current != SalaryPolicy.Defaults )
			{
				error = $"Missing {Path}. Restore the file or use {{}} to clear salaries.";
				return false;
			}

			error = $"Cannot read {Path}. Check server read access.";
			var json = present ? data.ReadAllText( Path ) : "{}";
			if ( json is null ) return false;

			// Even an absent initial file must validate the active job set.
			error = $"Invalid {Path} or job catalog. Check active job IDs, unique Amounts, IntervalSeconds and boolean PayAutomatically.";
			var candidate = SalaryPolicy.Parse( json, activeJobIds );
			if ( present ) Current = candidate;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
