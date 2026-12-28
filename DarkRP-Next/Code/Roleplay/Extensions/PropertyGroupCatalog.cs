namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using Sandbox;

	/// <summary>One exact marker key and its catalog group on the selected map.</summary>
	public readonly record struct PropertyDoorBinding( string DoorKey, PropertyGroupDefinition Group );

	/// <summary>Validated public definitions across mounted maps. Does not bind scene objects.</summary>
	public sealed class PropertyGroupCatalog
	{
		/// <summary>Immutable snapshot in ordinal group ID order.</summary>
		public IReadOnlyList<PropertyGroupDefinition> Groups { get; }

		private readonly Dictionary<string, PropertyGroupDefinition> _byId;
		private readonly Dictionary<(string Map, string Key), PropertyGroupDefinition> _byDoor;

		private PropertyGroupCatalog( List<PropertyGroupDefinition> groups,
			Dictionary<(string, string), PropertyGroupDefinition> byDoor )
		{
			Groups = groups.AsReadOnly();
			_byId = groups.ToDictionary( group => group.GroupId, StringComparer.Ordinal );
			_byDoor = byDoor;
		}

		/// <summary>Look up the current group for a map-local door. Missing bindings return null.</summary>
		public PropertyGroupDefinition FindDoor( string mapId, string doorKey ) =>
			ValidMap( mapId ) && _byDoor.TryGetValue( (mapId.ToLowerInvariant(), doorKey), out var group ) ? group : null;

		/// <summary>
		/// Match the marker sequence for one canonical map, with the same rules as the game's door binder
		/// (PropertyDoorBinder). Supply one key per marker without deduplication. Only a real conflict rejects the
		/// snapshot: the same key twice. A marker with no group on the map is skipped, and so is a group missing one of
		/// its markers; the matched groups still bind. No scene access or alias lookup.
		/// </summary>
		public bool TryBindDoors( string mapId, IEnumerable<string> markerKeys,
			out IReadOnlyList<PropertyDoorBinding> bindings, out string error ) =>
			TryBindDoors( mapId, markerKeys, out bindings, out _, out error );

		/// <summary>
		/// As <see cref="TryBindDoors(string, IEnumerable{string}, out IReadOnlyList{PropertyDoorBinding}, out string)"/>,
		/// and lists what was skipped, one line each: <c>marker {key} (no property group on {map})</c> or
		/// <c>{group} (no marker {key})</c>. Log the marker lines as warnings.
		/// </summary>
		public bool TryBindDoors( string mapId, IEnumerable<string> markerKeys,
			out IReadOnlyList<PropertyDoorBinding> bindings, out IReadOnlyList<string> skipped, out string error )
		{
			bindings = Array.Empty<PropertyDoorBinding>();
			skipped = Array.Empty<string>();
			error = "Expected a canonical map ID and a marker sequence.";
			if ( !ValidMap( mapId ) || mapId != mapId.ToLowerInvariant() || markerKeys is null ) return false;

			var keys = new HashSet<string>( StringComparer.Ordinal );
			var skips = new List<string>();
			foreach ( var key in markerKeys.Select( x => x ?? string.Empty ).OrderBy( x => x, StringComparer.Ordinal ) )
			{
				if ( !keys.Add( key ) )
				{
					error = $"Duplicate property door marker {key} on {mapId}.";
					return false;
				}
				if ( !ValidDoor( key ) || !_byDoor.ContainsKey( (mapId, key) ) )
					skips.Add( $"marker {key} (no property group on {mapId})" );
			}

			var candidate = new List<PropertyDoorBinding>();
			foreach ( var group in Groups )
			{
				if ( group.MapId != mapId ) continue;
				var missing = group.DoorKeys.FirstOrDefault( key => !keys.Contains( key ) );
				if ( missing is not null )
				{
					skips.Add( $"{group.GroupId} (no marker {missing})" );
					continue;
				}
				foreach ( var key in group.DoorKeys ) candidate.Add( new PropertyDoorBinding( key, group ) );
			}

			bindings = candidate.AsReadOnly();
			skipped = skips.AsReadOnly();
			error = null;
			return true;
		}

		/// <summary>Preserve the supplied identifiers. Never substitute a different map, group or door.</summary>
		public PropertyGroupReference Resolve( string mapId, string groupId, string doorKey = null )
		{
			if ( groupId != null && _byId.TryGetValue( groupId, out var group )
				&& ValidMap( mapId ) && group.MapId == mapId.ToLowerInvariant()
				&& (doorKey is null || group.DoorKeys.Contains( doorKey, StringComparer.Ordinal )) )
				return new PropertyGroupReference( mapId, groupId, doorKey, group );
			return new PropertyGroupReference( mapId, groupId, doorKey, null );
		}

		/// <summary>Discover mounted property resources after mounts finish.</summary>
		public static bool TryDiscover( out PropertyGroupCatalog catalog, out string error ) =>
#if SANDBOX
			TryBuild( ResourceLibrary.GetAll<PropertyGroupResource>().Concat( DowntownBuildings.TradeGroups.Select( group =>
				new PropertyGroupResource
				{
					GroupId = group.GroupId, MapId = DowntownOpenings.MapId, Title = group.Title,
					DoorKeys = group.Doors.Select( DowntownBuildings.DoorKey ).ToArray()
				} ) ), out catalog, out error );
#else
			TryBuild( ResourceLibrary.GetAll<PropertyGroupResource>(), out catalog, out error );
#endif

		/// <summary>Reject the whole candidate on invalid input. Empty sets are valid.</summary>
		public static bool TryBuild( IEnumerable<PropertyGroupResource> resources, out PropertyGroupCatalog catalog, out string error )
		{
			catalog = null;
			error = "Missing property resources.";
			if ( resources is null ) return false;

			var sorted = resources.OrderBy( x => x?.GroupId, StringComparer.Ordinal ).ToList();
			var groups = new List<PropertyGroupDefinition>();
			var byDoor = new Dictionary<(string, string), PropertyGroupDefinition>();
			for ( int i = 0; i < sorted.Count; i++ )
			{
				var item = sorted[i];
				error = "Expected a property ID of the form pack.group.";
				if ( item is null || !AddonMetadata.ValidId( item.GroupId ) ) return false;
				var id = item.GroupId;
				error = $"Duplicate property group {id}.";
				if ( i + 1 < sorted.Count && sorted[i + 1].GroupId == id ) return false;

				error = $"Invalid map ID for {id}.";
				if ( !ValidMap( item.MapId ) ) return false;
				var map = item.MapId.ToLowerInvariant();
				error = $"Invalid title for {id}.";
				var title = item.Title;
				if ( string.IsNullOrWhiteSpace( title ) || title.Length > 80 || title != title.Trim()
					|| title.Any( c => char.IsControl( c ) || c is '<' or '>' or '\u2028' or '\u2029' ) ) return false;

				error = $"Invalid door keys for {id}.";
				if ( item.DoorKeys is not { Length: > 0 } || !item.DoorKeys.All( ValidDoor ) ) return false;
				var keys = item.DoorKeys.OrderBy( key => key, StringComparer.Ordinal ).ToList();
				var group = new PropertyGroupDefinition( id, map, title, keys.AsReadOnly() );
				foreach ( var key in keys )
				{
					if ( byDoor.TryAdd( (map, key), group ) ) continue;
					error = $"Duplicate door {key} on {map} in {byDoor[(map, key)].GroupId} and {id}.";
					return false;
				}
				groups.Add( group );
			}

			catalog = new PropertyGroupCatalog( groups, byDoor );
			error = null;
			return true;
		}

		private static bool ValidDoor( string key ) =>
			key is { Length: >= 1 and <= 64 } && key[0] is >= 'a' and <= 'z'
			&& key.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' );

		private static bool ValidMap( string id )
		{
			if ( string.IsNullOrEmpty( id ) || id.Length > 127 ) return false;
			if ( id.All( c => c is >= '0' and <= '9' ) ) return id[0] != '0' && ulong.TryParse( id, out _ );
			var parts = id.Split( '.' );
			if ( parts.Length != 2 || !parts.All( part => part.Length is >= 2 and <= 63
				&& part.All( c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' ) ) )
				return false;
			var org = parts[0].ToLowerInvariant();
			if ( org is "con" or "prn" or "aux" or "nul" ) return false;
			return !(org.Length == 4 && org[3] is >= '0' and <= '9' && org.Substring( 0, 3 ) is "com" or "lpt");
		}
	}
}
