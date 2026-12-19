using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Public directory order only. No title, occupancy, access or price data.</summary>
internal sealed class PropertyDirectoryConfig
{
	private const int MaxGroups = 32;
	private sealed record Snapshot( string Map, IReadOnlyList<string> Groups, bool PricedOnly );
	private Snapshot active;
	private bool loading;

	internal bool PricedOnly => active?.PricedOnly ?? false;
	internal IReadOnlyList<string> Groups => active?.Groups ?? Array.Empty<string>();

	/// <summary>Use Groups only on success. A failed same-map reload retains the previous snapshot.</summary>
	internal bool TryReload( string mapId, IEnumerable<(string MapId, string GroupId)> trustedGroups, out string error )
	{
		error = "Property directory reload already in progress.";
		if ( loading ) return false;
		var map = RpConfig.NormalizeMapId( mapId );
		if ( active?.Map != map ) active = null;
		error = "Invalid property map ID.";
		if ( map.Length == 0 ) return false;

		var path = $"darkrp/property-directory/{map}.json";
		const string catalogError = "Check the mounted property catalog for invalid or duplicate groups.";
		error = catalogError;
		if ( trustedGroups is null ) return false;

		loading = true;
		try
		{
			error = $"Cannot check {path}.";
			var data = FileSystem.Data;
			if ( !data.FileExists( path ) )
			{
				active = null;
				error = null;
				return true;
			}

			error = $"Cannot read {path}.";
			var json = data.ReadAllText( path );
			if ( json is null ) return false;

			error = catalogError;
			var bindings = new Dictionary<string, string>( StringComparer.Ordinal );
			foreach ( var group in trustedGroups )
			{
				var groupMap = RpConfig.NormalizeMapId( group.MapId );
				if ( groupMap.Length == 0 || !NamespacedId.IsValid( group.GroupId )
					|| !bindings.TryAdd( group.GroupId, groupMap ) ) return false;
			}

			error = $"Invalid {path}. Use booleans Enabled and PricedOnly and an ordered Groups array of up to {MaxGroups} unique IDs on this map. An enabled directory requires at least one group.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null, pricedOnly = null;
			List<string> groups = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case "Enabled" when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( PricedOnly ) when !pricedOnly.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						pricedOnly = field.Value.GetBoolean();
						break;
					case nameof( Groups ) when groups is null:
						if ( field.Value.ValueKind != JsonValueKind.Array || field.Value.GetArrayLength() > MaxGroups ) return false;
						groups = new List<string>( field.Value.GetArrayLength() );
						foreach ( var element in field.Value.EnumerateArray() )
						{
							if ( element.ValueKind != JsonValueKind.String ) return false;
							var id = element.GetString();
							if ( !bindings.TryGetValue( id, out var bound ) || bound != map || groups.Contains( id ) ) return false;
							groups.Add( id );
						}
						break;
					default: return false;
				}
			}

			if ( enabled == true && groups is not { Count: > 0 } ) return false;
			active = enabled == true ? new Snapshot( map, groups.AsReadOnly(), pricedOnly ?? false ) : null;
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
