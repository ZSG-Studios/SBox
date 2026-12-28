using DarkRPNext;

public sealed partial class GameManager
{
	private bool TryJobSpawnLocation( Connection owner, out Transform location )
	{
		location = default;
		if ( !Application.IsDedicatedServer || RpConfig.Current?.Enabled( "JobSpawns" ) != true ) return false;

		var points = JobSpawnCandidates( owner, out var map );
		if ( map is null || points.Count == 0 || RpConfig.Current?.Enabled( "JobSpawns" ) != true ) return false;
		if ( !sessions.TryGetValue( owner.Id, out var session ) ) return false;
		var root = map.GameObject;
		var name = map.MapName;
		var last = _lastSpawnPosition;
		foreach ( var point in points.OrderBy( p => last.HasValue && p.Position.Distance( last.Value ) < 16f ) )
		{
			if ( !TryStandingLocation( Scene, point.Position, point.Rotation, out var candidate ) ) continue;

			// A detached pose does not authorize placement after the physics queries.
			// Recheck the exact point, role, map and original session before exposing it.
			if ( !JobSpawnCandidates( owner, out var confirmedMap ).Contains( point )
				|| RpConfig.Current?.Enabled( "JobSpawns" ) != true
				|| !sessions.TryGetValue( owner.Id, out var current ) || !ReferenceEquals( session, current )
				|| !ReferenceEquals( map, confirmedMap ) || !map.IsValid() || map.GameObject != root || map.MapName != name )
				return false;

			location = candidate;
			return true;
		}

		return false;
	}

	// Map markers provide a pose only. Every consumer must validate its own map and permissions.
	private static bool TryStandingLocation( Scene scene, Vector3 position, Rotation rotation, out Transform location )
	{
		location = default;
		if ( !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene
			|| !position.IsFinite || !rotation.IsFinite ) return false;

		var start = position + Vector3.Up * 4f;
		var end = position - Vector3.Up * 32f;
		var floor = scene.Trace.Ray( start, end ).WithoutTags( "trigger" ).Run();
		if ( !floor.Hit || floor.StartedSolid || !(floor.Normal.z >= 0.7f) || !floor.EndPosition.IsFinite ) return false;

		var feet = floor.EndPosition + Vector3.Up;
		var hull = scene.Trace.Box( PlayerHull, feet, feet + Vector3.Up ).WithoutTags( "trigger" ).Run();
		if ( hull.StartedSolid || hull.Hit || !SpawnPlacement.IsPositionClear( feet, PlayerHull ) ) return false;

		location = new Transform( feet, Rotation.FromYaw( rotation.Yaw() ), 1f );
		return true;
	}
}
