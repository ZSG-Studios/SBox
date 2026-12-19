using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Display text for trusted groups on one map. Independent of price and title state.</summary>
internal sealed class PropertyLabelsConfig
{
	private sealed record Label( string English, string French );
	private sealed record Snapshot( string Map, IReadOnlyDictionary<string, Label> Labels );
	private Snapshot active;
	private bool loading;

	internal string Get( string mapId, string groupId, bool french )
	{
		var snapshot = active;
		if ( snapshot is null || groupId is null || snapshot.Map != RpConfig.NormalizeMapId( mapId )
			|| !snapshot.Labels.TryGetValue( groupId, out var label ) ) return null;
		return french ? label.French ?? label.English : label.English;
	}

	/// <summary>Only use labels on success. Failed same-map edits retain the last complete snapshot.</summary>
	internal bool TryReload( string mapId, IEnumerable<(string MapId, string GroupId)> trustedGroups, out string error )
	{
		error = "Property label reload already in progress.";
		if ( loading ) return false;
		var map = RpConfig.NormalizeMapId( mapId );
		if ( active?.Map != map ) active = null;
		error = "Invalid property map ID.";
		if ( map.Length == 0 ) return false;

		var path = $"darkrp/property-labels/{map}.json";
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

			error = $"Invalid {path}. Use unique groups on this map with English and optional French labels of 1 to 80 plain characters.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;
			var labels = new Dictionary<string, Label>( StringComparer.Ordinal );
			foreach ( var entry in document.RootElement.EnumerateObject() )
			{
				if ( !bindings.TryGetValue( entry.Name, out var bound ) || bound != map
					|| entry.Value.ValueKind != JsonValueKind.Object ) return false;
				string english = null, french = null;
				foreach ( var field in entry.Value.EnumerateObject() )
				{
					if ( field.Value.ValueKind != JsonValueKind.String ) return false;
					var text = field.Value.GetString();
					if ( !PolicyValidation.Plain( text, 1, 80 ) ) return false;
					switch ( field.Name )
					{
						case nameof( Label.English ) when english is null: english = text; break;
						case nameof( Label.French ) when french is null: french = text; break;
						default: return false;
					}
				}
				if ( english is null || !labels.TryAdd( entry.Name, new Label( english, french ) ) ) return false;
			}

			active = new Snapshot( map, labels );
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
