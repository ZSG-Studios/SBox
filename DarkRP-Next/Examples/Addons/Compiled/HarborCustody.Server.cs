#if SERVER
using System.Linq;
using DarkRPNext;
using Sandbox;

namespace CityExamples;

/// <summary>Explicit local fixture for an empty launch map. The caller owns and destroys the returned group.</summary>
internal static class HarborCustody
{
	internal static bool TryCreate( Scene scene, GameObject mapRoot, Vector3 hall, out GameObject group )
	{
		group = null;
		if ( !hall.IsFinite || !CustodyPointCatalog.TryDiscover( scene, mapRoot, out var existing )
			|| existing.Count != 0 || mapRoot.GetComponentsInChildren<SpawnPoint>().Any() ) return false;

		var layout = new GameObject( mapRoot, false, "Harbor custody example" );
		try
		{
			GameObject Place( string name, float offset )
			{
				var child = new GameObject( layout, true, name );
				child.WorldTransform = new Transform( hall + Vector3.Forward * offset, Rotation.FromYaw( 0 ), 1f );
				return child;
			}

			var detention = Place( "Hall", 0 ).AddComponent<CustodyPointMarker>();
			detention.PointId = "harbor.hall";
			detention.Purpose = CustodyPointPurpose.Detention;

			var release = Place( "Reception", 256 ).AddComponent<CustodyPointMarker>();
			release.PointId = "harbor.reception";
			release.Purpose = CustodyPointPurpose.Release;

			var fallback = Place( "Public square", 512 ).AddComponent<SpawnPoint>();
			layout.Enabled = true;
			if ( !CustodyPointCatalog.TryDiscover( scene, mapRoot, out var points ) || points.Count != 2
				|| points[0].PointId != detention.PointId || points[1].PointId != release.PointId
				|| !fallback.Active || !mapRoot.IsDescendant( fallback.GameObject ) ) return false;

			group = layout;
			return true;
		}
		finally
		{
			if ( group is null && layout.IsValid() ) layout.Destroy();
		}
	}
}
#endif
