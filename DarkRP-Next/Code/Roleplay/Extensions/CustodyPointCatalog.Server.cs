#if SERVER
namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using Sandbox;

	/// <summary>Detached world pose from a map marker. It carries no authority over players.</summary>
	public readonly record struct CustodyPoint( string PointId, CustodyPointPurpose Purpose, Vector3 Position, Rotation Rotation );

	public static class CustodyPointCatalog
	{
		/// <summary>Read the trusted launch map's active descendants in ordinal PointId order.</summary>
		public static bool TryDiscover( Scene scene, GameObject mapRoot, out IReadOnlyList<CustodyPoint> points )
		{
			points = Array.Empty<CustodyPoint>();
			var map = CurrentMap( scene, mapRoot );
			if ( map is null ) return false;
			var name = map.MapName;

			var ids = new HashSet<string>( StringComparer.Ordinal );
			var owners = new HashSet<GameObject>();
			var result = new List<CustodyPoint>();
			foreach ( var marker in mapRoot.GetComponentsInChildren<CustodyPointMarker>() )
			{
				if ( !marker.IsValid() || marker.Scene != scene ) return false;
				var owner = marker.GameObject;
				if ( !owner.IsValid() || owner.IsDestroyed ) return false;
				if ( !marker.Active || !owner.Active ) continue;

				if ( owner == mapRoot || !mapRoot.IsDescendant( owner ) || !owners.Add( owner )
					|| !AddonMetadata.ValidId( marker.PointId ) || !ids.Add( marker.PointId )
					|| marker.Purpose is not (CustodyPointPurpose.Detention or CustodyPointPurpose.Release) )
					return false;

				var pose = owner.WorldTransform;
				if ( !pose.IsValid || !pose.Position.IsFinite || !pose.Rotation.IsFinite ) return false;
				result.Add( new( marker.PointId, marker.Purpose, pose.Position, pose.Rotation ) );
			}

			if ( CurrentMap( scene, mapRoot ) != map || map.MapName != name ) return false;
			result.Sort( ( a, b ) => string.CompareOrdinal( a.PointId, b.PointId ) );
			points = result.AsReadOnly();
			return true;
		}

		private static MapInstance CurrentMap( Scene scene, GameObject root )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| !scene.IsValid() || scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene
				|| !root.IsValid() || root.IsDestroyed || !root.Active || root == scene || root.Scene != scene )
				return null;

			MapInstance current = null;
			foreach ( var map in scene.GetAllComponents<MapInstance>() )
			{
				if ( !map.IsValid() || map.Scene != scene || !map.Active || !map.UseMapFromLaunch || !map.IsLoaded )
					continue;
				if ( current is not null || map.GameObject != root ) return null;
				current = map;
			}
			return current;
		}
	}
}
#endif
