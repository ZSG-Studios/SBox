using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Ordered route ranges and optional session best tracking. No job, clock, payment or progress changes.</summary>
internal sealed class CourierRunConfig
{
	internal const string Path = "darkrp/courier-run.json";
	private sealed record Snapshot( IReadOnlyList<int> Minimum, IReadOnlyList<int> Maximum, bool TrackPersonalBest );
	private static readonly Snapshot disabled = new( Array.Empty<int>(), Array.Empty<int>(), false );
	private Snapshot current;
	private bool loading;

	internal IReadOnlyList<int> MinimumDistances => (current ?? disabled).Minimum;
	internal IReadOnlyList<int> MaximumDistances => (current ?? disabled).Maximum;
	internal bool TrackPersonalBest => (current ?? disabled).TrackPersonalBest;
	internal bool Enabled => MinimumDistances.Count > 0;

	private static List<int> ReadDistances( JsonElement value )
	{
		if ( value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is < 2 or > 6 ) return null;
		var distances = new List<int>( value.GetArrayLength() );
		foreach ( var leg in value.EnumerateArray() )
		{
			if ( leg.ValueKind != JsonValueKind.Number || !leg.TryGetInt32( out var distance )
				|| distance is < 300 or > 900 ) return null;
			distances.Add( distance );
		}
		return distances;
	}

	internal bool TryReload( out string error )
	{
		error = "Courier run reload already in progress.";
		if ( loading ) return false;
		loading = true;
		try
		{
			error = $"Cannot check {Path}.";
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( current is not null )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Enabled and TrackPersonalBest must be booleans. Use 2 to 6 integer MinimumDistances from 300 to 900. An enabled run requires distances. Optional MaximumDistances must match the count and stay between each minimum and 900.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null, trackPersonalBest = null;
			List<int> minimum = null, maximum = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( TrackPersonalBest ) when !trackPersonalBest.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						trackPersonalBest = field.Value.GetBoolean();
						break;
					case nameof( MinimumDistances ) when minimum is null:
						minimum = ReadDistances( field.Value );
						if ( minimum is null ) return false;
						break;
					case nameof( MaximumDistances ) when maximum is null:
						maximum = ReadDistances( field.Value );
						if ( maximum is null ) return false;
						break;
					default: return false;
				}
			}

			if ( enabled == true && minimum is null ) return false;
			if ( maximum is not null )
			{
				if ( minimum is null || minimum.Count != maximum.Count ) return false;
				for ( int i = 0; i < minimum.Count; i++ )
					if ( minimum[i] > maximum[i] ) return false;
			}
			else if ( enabled == true )
			{
				maximum = new List<int>( minimum.Count );
				for ( int i = 0; i < minimum.Count; i++ ) maximum.Add( 900 );
			}

			current = enabled == true
				? new Snapshot( minimum.AsReadOnly(), maximum.AsReadOnly(), trackPersonalBest ?? false )
				: disabled;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
		finally
		{
			loading = false;
		}
	}
}
