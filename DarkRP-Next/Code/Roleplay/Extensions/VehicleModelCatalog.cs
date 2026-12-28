namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using Sandbox;

	/// <summary>Immutable vehicle with no reference to the mounted resource.</summary>
	public sealed class VehicleModel
	{
		public string Id { get; }
		public string DisplayName { get; }
		public string ModelPath { get; }

		/// <summary>The drivable prefab's resource path, or null when the pack ships metadata only.</summary>
		public string PrefabPath { get; }

		internal VehicleModel( VehicleModelResource asset )
		{
			Id = asset.VehicleId;
			DisplayName = asset.DisplayName;
			ModelPath = asset.Model.ResourcePath;
			PrefabPath = string.IsNullOrWhiteSpace( asset.Prefab ) ? null : asset.Prefab;
		}
	}

	/// <summary>Public vehicle metadata only. Grants no spawn or usage rights.</summary>
	public static class VehicleModelCatalog
	{
		/// <summary>Rebuild from current mounts. The caller owns the returned snapshot.</summary>
		public static bool TryDiscover( out IReadOnlyList<VehicleModel> vehicles, out string error ) =>
			TryBuild( ResourceLibrary.GetAll<VehicleModelResource>(), out vehicles, out error );

		/// <summary>Return every vehicle in ordinal ID order or an empty list and an error.</summary>
		public static bool TryBuild( IEnumerable<VehicleModelResource> resources,
			out IReadOnlyList<VehicleModel> vehicles, out string error )
		{
			vehicles = Array.Empty<VehicleModel>();
			error = "Missing vehicle resources.";
			if ( resources is null ) return false;
			resources = AddonReplacements.Apply( "vehicle", resources, x => x?.VehicleId, x => x?.Replaces, out var replaceError );
			if ( resources is null ) { error = replaceError; return false; }

			var candidate = new List<VehicleModel>();
			string previous = null;
			foreach ( var asset in resources.OrderBy( x => x?.VehicleId, StringComparer.Ordinal ) )
			{
				error = "Expected a vehicle ID of the form pack.vehicle.";
				if ( asset is null || !AddonMetadata.ValidId( asset.VehicleId ) ) return false;
				var id = asset.VehicleId;
				error = $"Duplicate vehicle ID {id}.";
				if ( previous == id ) return false;
				error = $"Invalid display name for {id}.";
				if ( !AddonMetadata.Plain( asset.DisplayName, 48 ) ) return false;

				error = $"Missing or invalid vehicle model for {id}.";
				if ( asset.Model is not { IsValid: true, IsError: false } model
					|| string.IsNullOrWhiteSpace( model.ResourcePath )
					|| !model.ResourcePath.EndsWith( ".vmdl", StringComparison.OrdinalIgnoreCase ) ) return false;

				error = $"Invalid vehicle prefab for {id}.";
				if ( !string.IsNullOrWhiteSpace( asset.Prefab ) && !ValidPrefabPath( asset.Prefab ) ) return false;

				candidate.Add( new VehicleModel( asset ) );
				previous = id;
			}

			vehicles = candidate.AsReadOnly();
			error = null;
			return true;
		}

		// A relative .prefab path: not rooted, no drive, no backslashes, no empty, "." or ".." segments, no outer spaces.
		private static bool ValidPrefabPath( string path ) =>
			path.Length <= 260 && path == path.Trim() && path.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase )
			&& !path.Contains( '\\' ) && !path.Contains( ':' )
			&& !path.Split( '/' ).Any( part => part is "" or "." or ".." );
	}
}
