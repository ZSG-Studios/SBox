using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Operator duration only. Does not authorize custody or modify timers.</summary>
internal sealed class CustodyPolicy
{
	internal static CustodyPolicy Defaults { get; } = new( 120 );

	private CustodyPolicy( int durationSeconds ) => DurationSeconds = durationSeconds;

	internal int DurationSeconds { get; }

	internal static CustodyPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a custody policy object." );

		int? duration = null;
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( duration.HasValue || !field.NameEquals( nameof( DurationSeconds ) ) )
				throw new JsonException( "Unknown or repeated custody policy field." );
			duration = PolicyValidation.Integer( field, 1, 900 );
		}
		return new CustodyPolicy( duration ?? Defaults.DurationSeconds );
	}
}

/// <summary>Game-thread policy store. Only a validated file replaces the last accepted duration.</summary>
internal sealed class CustodyConfig
{
	internal const string Path = "darkrp/custody-policy.json";

	internal CustodyPolicy Current { get; private set; } = CustodyPolicy.Defaults;

	internal bool TryReload( out string error )
	{
		error = null;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current == CustodyPolicy.Defaults ) return true;
				error = $"Missing {Path}. Use {{}} to restore defaults.";
				return false;
			}

			var json = data.ReadAllText( Path );
			if ( json is null )
			{
				error = $"Cannot read {Path}.";
				return false;
			}

			var candidate = CustodyPolicy.Parse( json );
			Current = candidate;
			return true;
		}
		catch ( JsonException )
		{
			error = $"Invalid {Path}. Use {{}} or one DurationSeconds integer from 1 to 900.";
			return false;
		}
		catch ( Exception )
		{
			error = $"Cannot read {Path}.";
			return false;
		}
	}
}
