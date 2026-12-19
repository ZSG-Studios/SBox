using System;
using System.Text.Json;
using DarkRPNext.Api;
using Sandbox;

namespace DarkRPNext;

/// <summary>Shared by built-in and approved addon uniform suggestions. Excludes the restore action.</summary>
internal static class JobTint
{
	internal static int Read( JsonProperty field, int? previous )
	{
		if ( previous.HasValue || field.Value.ValueKind != JsonValueKind.Number
			|| !field.Value.TryGetInt32( out var value ) || value is not (1 or 2 or 3 or 5 or 6 or 7 or 8 or 9 or 10 or 12 or 13 or 14) )
			throw new JsonException( $"Expected one supported clothing tint for {field.Name}." );
		return value;
	}
}

/// <summary>Citizen remains the fallback. Uniform suggestions never select jobs or apply clothing.</summary>
internal sealed class BuiltinJobPolicy
{
	internal static BuiltinJobPolicy Defaults { get; } = new( true, null, 3, null, 0 );

	private BuiltinJobPolicy( bool courierEnabled, int? courierLimit, int deliverySeconds, int? deliveryGoal, int courierWatchSeconds,
		int? citizenTint = null, int? courierTint = null, bool allowOperatorDemotion = false, int demotionRejoinSeconds = 0 )
	{
		CourierEnabled = courierEnabled;
		CourierLimit = courierLimit;
		DeliverySeconds = deliverySeconds;
		DeliveryGoal = deliveryGoal;
		CourierWatchSeconds = courierWatchSeconds;
		CitizenTint = citizenTint;
		CourierTint = courierTint;
		AllowOperatorDemotion = allowOperatorDemotion;
		DemotionRejoinSeconds = demotionRejoinSeconds;
	}

	internal bool CourierEnabled { get; }
	internal int? CourierLimit { get; }
	internal int CourierWatchSeconds { get; }
	internal int? CitizenTint { get; }
	internal int? CourierTint { get; }
	/// <summary>Opt in to explicit dedicated operator returns to Citizen. No automatic job change.</summary>
	internal bool AllowOperatorDemotion { get; }
	/// <summary>Capture only on successful operator demotion, for the vacated role alone.</summary>
	internal int DemotionRejoinSeconds { get; }

	/// <summary>Capture the minimum travel time when starting a new Courier route.</summary>
	internal int DeliverySeconds { get; }

	/// <summary>Optional display target for successful Courier deliveries in this session only.</summary>
	internal int? DeliveryGoal { get; }

	private static int ReadInteger( JsonProperty field, int? previous, int minimum, int maximum )
	{
		if ( previous.HasValue || field.Value.ValueKind != JsonValueKind.Number
			|| !field.Value.TryGetInt32( out var value ) || value < minimum || value > maximum )
			throw new JsonException( $"Expected one {field.Name} integer from {minimum} to {maximum}." );
		return value;
	}

	internal static BuiltinJobPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a built-in job policy object." );

		bool? courier = null;
		bool? allowOperatorDemotion = null;
		int? demotionRejoinSeconds = null;
		int? limit = null;
		int? seconds = null;
		int? goal = null;
		int? watch = null;
		int? citizenTint = null, courierTint = null;
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( field.NameEquals( nameof( AllowOperatorDemotion ) ) )
			{
				if ( allowOperatorDemotion.HasValue || field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
					throw new JsonException( "Expected one AllowOperatorDemotion boolean." );
				allowOperatorDemotion = field.Value.GetBoolean();
				continue;
			}
			if ( field.NameEquals( nameof( DemotionRejoinSeconds ) ) )
			{
				demotionRejoinSeconds = ReadInteger( field, demotionRejoinSeconds, 0, 3600 );
				continue;
			}
			if ( field.NameEquals( nameof( CitizenTint ) ) )
			{
				citizenTint = JobTint.Read( field, citizenTint );
				continue;
			}
			if ( field.NameEquals( nameof( CourierTint ) ) )
			{
				courierTint = JobTint.Read( field, courierTint );
				continue;
			}
			if ( field.NameEquals( nameof( CourierLimit ) ) )
			{
				limit = ReadInteger( field, limit, 1, 64 );
				continue;
			}

			if ( field.NameEquals( nameof( CourierWatchSeconds ) ) )
			{
				watch = ReadInteger( field, watch, 0, 3600 );
				continue;
			}

			if ( field.NameEquals( nameof( DeliverySeconds ) ) )
			{
				seconds = ReadInteger( field, seconds, 3, 120 );
				continue;
			}

			if ( field.NameEquals( nameof( DeliveryGoal ) ) )
			{
				goal = ReadInteger( field, goal, 1, 1000 );
				continue;
			}

			if ( courier.HasValue || !field.NameEquals( Rp.Jobs.GetCanonicalId( JobId.Courier ) )
				|| field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
				throw new JsonException( "Expected a single Courier boolean override." );

			courier = field.Value.GetBoolean();
		}
		return new BuiltinJobPolicy( courier ?? Defaults.CourierEnabled, limit, seconds ?? Defaults.DeliverySeconds, goal,
			watch ?? Defaults.CourierWatchSeconds, citizenTint, courierTint, allowOperatorDemotion ?? Defaults.AllowOperatorDemotion,
			demotionRejoinSeconds ?? Defaults.DemotionRejoinSeconds );
	}
}

/// <summary>Game-thread store. A missing file is optional only before the first accepted file.</summary>
internal sealed partial class BuiltinJobConfig
{
	internal const string Path = "darkrp/builtin-jobs.json";

	internal int? CourierLimit => Current.CourierLimit;

	internal BuiltinJobPolicy Current { get; private set; } = BuiltinJobPolicy.Defaults;

	partial void CaptureDoctorRegistration( ref Action accepted );

	internal bool TryReload( out string error )
	{
		Action accepted = null;
		CaptureDoctorRegistration( ref accepted );
		if ( !TryLoad( out error ) )
		{
			error += $" AllowOperatorDemotion remains {Current.AllowOperatorDemotion}.";
			error += $" DemotionRejoinSeconds remains {Current.DemotionRejoinSeconds}.";
			return false;
		}
		accepted?.Invoke();
		return true;
	}

	private bool TryLoad( out string error )
	{
		error = null;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current == BuiltinJobPolicy.Defaults ) return true;
				error = $"Missing {Path}. Use {{}} to restore defaults.";
				return false;
			}

			var json = data.ReadAllText( Path );
			if ( json is null )
			{
				error = $"Cannot read {Path}.";
				return false;
			}

			Current = BuiltinJobPolicy.Parse( json );
			return true;
		}
		catch ( JsonException )
		{
			error = $"Invalid {Path}. Use optional {Rp.Jobs.GetCanonicalId( JobId.Courier )} and AllowOperatorDemotion (booleans), CourierLimit (integer 1 to 64), CourierWatchSeconds and DemotionRejoinSeconds (integers 0 to 3600), DeliverySeconds (integer 3 to 120), DeliveryGoal (integer 1 to 1000), CitizenTint and CourierTint (integers 1–3, 5–10 or 12–14) once each.";
			return false;
		}
		catch ( Exception )
		{
			error = $"Cannot read {Path}.";
			return false;
		}
	}
}
