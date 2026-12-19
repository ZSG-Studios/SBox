using DarkRPNext;

public sealed partial class GameManager
{
	// Admission and release recovery. The ordinary respawn path can return occupied positions or the origin.
	private bool TryCustodyFallback( out Transform location )
	{
		location = default;
		try
		{
			var map = CurrentCustodyMap();
			if ( map is null ) return false;
			var root = map.GameObject;
			var name = map.MapName;
			if ( !CustodyPointCatalog.TryDiscover( Scene, root, out var points ) || points.Count == 0 ) return false;

			bool Trusted( SpawnPoint spawn ) => spawn.IsValid() && spawn.Active && spawn.Scene == Scene
				&& spawn.GameObject.IsValid() && !spawn.GameObject.IsDestroyed && spawn.GameObject.Active
				&& spawn.GameObject != root && spawn.GameObject.IsAncestor( root );

			foreach ( var spawn in SpawnPoint.GetAllByPriority( Scene ) )
			{
				if ( !Trusted( spawn ) ) continue;
				var owner = spawn.GameObject;
				var pose = owner.WorldTransform;
				if ( !pose.IsValid || !pose.Position.IsFinite || !pose.Rotation.IsFinite || !OutsideCustodyDetention( points, pose.Position )
					|| !TryStandingLocation( Scene, pose.Position, pose.Rotation, out var candidate )
					|| !candidate.IsValid || !candidate.Position.IsFinite || !candidate.Rotation.IsFinite
					|| !OutsideCustodyDetention( points, candidate.Position ) ) continue;

				// A changed exclusion set or replaced map invalidates the whole selection.
				if ( !CustodyPointCatalog.TryDiscover( Scene, root, out var current )
					|| !points.SequenceEqual( current ) || CurrentCustodyMap() != map
					|| map.GameObject != root || map.MapName != name
					|| !Trusted( spawn ) || spawn.GameObject != owner || !owner.WorldTransform.Equals( pose )
					|| !Scene.GetAllComponents<SpawnPoint>().Contains( spawn ) ) return false;

				location = candidate;
				return true;
			}
		}
		catch ( Exception )
		{
			// Scene teardown or failed physics must never yield an unchecked destination.
			return false;
		}
		return false;
	}
}
