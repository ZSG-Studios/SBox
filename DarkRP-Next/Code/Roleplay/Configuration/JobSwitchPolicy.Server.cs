using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Optional server timing gate. Never grants a job, changes membership or stores player data.</summary>
internal sealed class JobSwitchPolicy
{
	private const int MaxDisabledWatchJobs = 64;
	internal static JobSwitchPolicy Defaults { get; } = new( 0, 300 );

	private JobSwitchPolicy( int cooldownSeconds, int watchSeconds, int? maxWatchSeconds = null,
		HashSet<string> disabledWatchJobs = null )
	{
		CooldownSeconds = cooldownSeconds;
		WatchSeconds = watchSeconds;
		MaxWatchSeconds = watchSeconds == 0 ? 0 : (maxWatchSeconds ?? watchSeconds);
		DisabledWatchJobs = disabledWatchJobs ?? new HashSet<string>( StringComparer.Ordinal );
	}

	internal int CooldownSeconds { get; }

	/// <summary>Duration of a requested optional-role vacancy alert. Zero disables new requests.</summary>
	internal int WatchSeconds { get; }

	/// <summary>Effective limit for player-selected durations only. Zero disables custom requests.</summary>
	internal int MaxWatchSeconds { get; }

	private IReadOnlySet<string> DisabledWatchJobs { get; }

	private static bool IsOptionalJobId( string id ) =>
		NamespacedId.IsValid( id ) && id is not ("drn.citizen" or "drn.courier");

	/// <summary>Alert policy only. The caller still checks current approval and occupancy.</summary>
	internal bool IsWatchAllowed( string id ) =>
		WatchSeconds > 0 && IsOptionalJobId( id ) && !DisabledWatchJobs.Contains( id );

	/// <summary>Whole seconds to wait, or null for an invalid clock. First admission has no wait.</summary>
	internal int? RemainingSeconds( double? elapsedSeconds )
	{
		if ( elapsedSeconds is not double elapsed ) return 0;
		if ( !double.IsFinite( elapsed ) || elapsed < 0 ) return null;
		if ( elapsed >= CooldownSeconds ) return 0;

		// Subtract completed seconds so rounding cannot hide a fraction just before a boundary.
		return CooldownSeconds - (int)elapsed;
	}

	/// <summary>
	/// Supply server elapsed seconds since this account's last successful non-Citizen admission.
	/// Null elapsed time means first admission. Removal without a destination is server-only.
	/// </summary>
	internal bool CanSwitch( string destinationJobId, double? elapsedSeconds, bool forcedRemoval = false )
	{
		if ( destinationJobId == "drn.citizen" ) return true;
		if ( forcedRemoval ) return destinationJobId is null;
		if ( !NamespacedId.IsValid( destinationJobId ) ) return false;

		return RemainingSeconds( elapsedSeconds ) == 0;
	}

	internal static JobSwitchPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a job switch policy object." );

		int? cooldown = null;
		int? watch = null;
		int? maxWatch = null;
		HashSet<string> disabled = null;
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			switch ( field.Name )
			{
				case nameof( CooldownSeconds ) when !cooldown.HasValue:
					cooldown = PolicyValidation.Integer( field, 0, 3600 );
					break;
				case nameof( WatchSeconds ) when !watch.HasValue:
					watch = PolicyValidation.Integer( field, 0, 3600 );
					break;
				case nameof( MaxWatchSeconds ) when !maxWatch.HasValue:
					maxWatch = PolicyValidation.Integer( field, 0, 3600 );
					break;
				case nameof( DisabledWatchJobs ) when disabled is null:
					if ( field.Value.ValueKind != JsonValueKind.Array || field.Value.GetArrayLength() > MaxDisabledWatchJobs )
						throw new JsonException( $"DisabledWatchJobs must be an array of at most {MaxDisabledWatchJobs} optional job IDs." );
					disabled = new HashSet<string>( StringComparer.Ordinal );
					foreach ( var item in field.Value.EnumerateArray() )
					{
						var id = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
						if ( !IsOptionalJobId( id ) || !disabled.Add( id ) )
							throw new JsonException( "DisabledWatchJobs requires unique canonical addon job IDs." );
					}
					break;
				default:
					throw new JsonException( "Unknown or repeated job switch field." );
			}
		}
		return new JobSwitchPolicy( cooldown ?? Defaults.CooldownSeconds, watch ?? Defaults.WatchSeconds, maxWatch, disabled );
	}
}

/// <summary>Game-thread server policy store. A missing initial file adds no job cooldown.</summary>
internal sealed class JobSwitchConfig
{
	internal const string Path = "darkrp/job-switch.json";

	internal JobSwitchPolicy Current { get; private set; } = JobSwitchPolicy.Defaults;

	/// <summary>Replace the full snapshot only after successful validation. Use {} to reset.</summary>
	internal bool TryReload( out string error )
	{
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != JobSwitchPolicy.Defaults )
					throw new InvalidOperationException( "Missing job switch policy file. Use {} to restore defaults." );
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable job switch policy file." );
			var candidate = JobSwitchPolicy.Parse( json );
			Current = candidate;
			error = null;
			return true;
		}
		catch ( Exception exception )
		{
			error = $"Cannot load {Path}. {exception.Message}";
			return false;
		}
	}
}
