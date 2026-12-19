using DarkRPNext;

public sealed partial class GameManager
{
	// Keep both the authored and grounded exit outside every active detention marker.
	private static bool OutsideCustodyDetention( IReadOnlyList<CustodyPoint> points, Vector3 position )
	{
		foreach ( var point in points )
		{
			if ( point.Purpose != CustodyPointPurpose.Detention ) continue;
			var distance = position.Distance( point.Position );
			if ( !float.IsFinite( distance ) || distance <= 128f ) return false;
		}
		return true;
	}

	private bool TryCustodyLocation( CustodyPointPurpose purpose, out Transform location )
	{
		location = default;
		if ( purpose is not (CustodyPointPurpose.Detention or CustodyPointPurpose.Release) ) return false;

		try
		{
			var map = CurrentCustodyMap();
			if ( map is null ) return false;
			var root = map.GameObject;
			var name = map.MapName;
			if ( !CustodyPointCatalog.TryDiscover( Scene, root, out var points ) ) return false;

			var release = purpose == CustodyPointPurpose.Release;
			foreach ( var point in points )
			{
				if ( point.Purpose != purpose || (release && !OutsideCustodyDetention( points, point.Position ))
					|| !TryStandingLocation( Scene, point.Position, point.Rotation, out var candidate )
					|| (release && !OutsideCustodyDetention( points, candidate.Position )) ) continue;

				// A moved or replaced exclusion point can invalidate an otherwise unchanged exit.
				if ( !candidate.IsValid || !candidate.Position.IsFinite || !candidate.Rotation.IsFinite
					|| !CustodyPointCatalog.TryDiscover( Scene, root, out var current )
					|| CurrentCustodyMap() != map || map.GameObject != root || map.MapName != name
					|| !points.SequenceEqual( current ) ) return false;

				location = candidate;
				return true;
			}
		}
		catch ( Exception )
		{
			// Discovery or physics can become unavailable during teardown.
			return false;
		}
		return false;
	}

	private MapInstance CurrentCustodyMap()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Current != this
			|| !Scene.IsValid() || Scene.IsDestroyed || Scene.IsEditor || Scene != Game.ActiveScene ) return null;

		var maps = Scene.GetAllComponents<MapInstance>()
			.Where( map => map.IsValid() && map.Scene == Scene && map.Active && map.UseMapFromLaunch && map.IsLoaded )
			.Take( 2 ).ToArray();
		return maps.Length == 1 ? maps[0] : null;
	}
}
