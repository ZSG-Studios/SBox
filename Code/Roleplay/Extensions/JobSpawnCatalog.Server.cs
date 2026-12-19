#if SERVER
namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using Sandbox;

	/// <summary>Detached world pose from one active map marker. No scene references or admission rights.</summary>
	public readonly record struct JobSpawnPoint( string JobId, string PointId, Vector3 Position, Rotation Rotation );

	public static class JobSpawnCatalog
	{
		/// <summary>Validate a trusted map subtree and list approved points in ordinal PointId order.</summary>
		public static bool TryDiscover( Scene scene, GameObject mapRoot, IEnumerable<string> approvedJobIds,
			out IReadOnlyList<JobSpawnPoint> points )
		{
			points = Array.Empty<JobSpawnPoint>();
			if ( approvedJobIds is null || !IsCurrent( scene, mapRoot ) ) return false;

			var approved = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var id in approvedJobIds )
				if ( !AddonMetadata.ValidId( id ) || !approved.Add( id ) ) return false;

			// The supplied approval sequence may be lazy. Recheck the root before traversing it.
			if ( !IsCurrent( scene, mapRoot ) ) return false;

			var ids = new HashSet<string>( StringComparer.Ordinal );
			var owners = new HashSet<GameObject>();
			var result = new List<JobSpawnPoint>();
			foreach ( var marker in mapRoot.GetComponentsInChildren<JobSpawnMarker>() )
			{
				if ( !marker.IsValid() || marker.Scene != scene ) return false;
				var owner = marker.GameObject;
				if ( !owner.IsValid() || owner.IsDestroyed || !mapRoot.IsDescendant( owner ) ) return false;
				if ( !marker.Active || !owner.Active ) continue;

				// Check uniqueness across the whole active map before filtering by approval.
				if ( !AddonMetadata.ValidId( marker.JobId ) || !AddonMetadata.ValidId( marker.PointId )
					|| !ids.Add( marker.PointId ) || !owners.Add( owner ) ) return false;

				var pose = owner.WorldTransform;
				if ( !pose.IsValid || !pose.Position.IsFinite || !pose.Rotation.IsFinite ) return false;
				if ( approved.Contains( marker.JobId ) )
					result.Add( new( marker.JobId, marker.PointId, pose.Position, pose.Rotation ) );
			}

			result.Sort( ( a, b ) => string.CompareOrdinal( a.PointId, b.PointId ) );
			points = result.AsReadOnly();
			return true;
		}

		private static bool IsCurrent( Scene scene, GameObject root ) =>
			Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor && scene == Game.ActiveScene
			&& root.IsValid() && !root.IsDestroyed && root.Active && root != scene && root.Scene == scene;
	}
}
#endif
