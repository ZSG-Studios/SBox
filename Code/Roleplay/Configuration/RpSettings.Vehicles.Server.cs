using System;
using System.Collections.Generic;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// DisabledVehicles: owned-car model ids (pack.name, like "drn.buggy") server owners switch off. A disabled model can't be
/// granted, sold or given; players who already own one keep it and can still take it out. Ids of packs that aren't mounted
/// are accepted, so one list works across maps and pack sets. Optional; absent means none.
/// </summary>
public sealed partial class RpSettings
{
	internal const int MaxDisabledVehicles = 128;

	private SortedSet<string> disabledVehicles = new( StringComparer.Ordinal );

	/// <summary>The disabled owned-car model ids, in ordinal order.</summary>
	public IReadOnlyCollection<string> DisabledVehicles => disabledVehicles;

	/// <summary>True when the server owner switched this owned-car model off.</summary>
	public bool VehicleDisabled( string modelId ) => modelId is not null && disabledVehicles.Contains( modelId );

	// pack.name: each part a lowercase letter, then up to 31 lowercase letters, digits or underscores.
	private static bool ValidVehicleId( string id )
	{
		var dot = id.IndexOf( '.' );
		return dot > 0 && Part( id.AsSpan( 0, dot ) ) && Part( id.AsSpan( dot + 1 ) );

		static bool Part( ReadOnlySpan<char> part )
		{
			if ( part.Length is < 1 or > 32 || part[0] is < 'a' or > 'z' ) return false;
			foreach ( var c in part )
				if ( c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') ) return false;
			return true;
		}
	}

	private static SortedSet<string> ReadDisabledVehicles( JsonElement value )
	{
		if ( value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaxDisabledVehicles )
			throw new JsonException( $"DisabledVehicles must be an array of up to {MaxDisabledVehicles} vehicle IDs." );
		var ids = new SortedSet<string>( StringComparer.Ordinal );
		foreach ( var entry in value.EnumerateArray() )
		{
			var id = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
			if ( id is null || !ValidVehicleId( id ) || !ids.Add( id ) )
				throw new JsonException( "DisabledVehicles requires unique lowercase pack.name vehicle IDs." );
		}
		return ids;
	}
}
