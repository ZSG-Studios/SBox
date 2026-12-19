using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	// Discovery may run before a player entity exists. Only the ready host session supplies the job.
	private IReadOnlyList<JobSpawnPoint> JobSpawnCandidates( Connection owner ) =>
		JobSpawnCandidates( owner, out _ );

	// Only a successful discovery supplies a map. Compare it with a fresh result after clearance.
	private IReadOnlyList<JobSpawnPoint> JobSpawnCandidates( Connection owner, out MapInstance validatedMap )
	{
		validatedMap = null;
		var empty = Array.Empty<JobSpawnPoint>();
		try
		{
			bool CurrentHost() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
				&& Current == this && Scene.IsValid() && Scene == Game.ActiveScene && !Scene.IsDestroyed && !Scene.IsEditor;

			if ( !CurrentHost() || owner is null || !ProfileReady( owner ) || !RpConfig.EnsureLoaded()
				|| !Rp.Jobs.TryGetCurrent( owner, out var jobId ) ) return empty;

			var session = sessions[owner.Id];
			var account = owner.SteamId.Value;
			var map = JobSpawnMap();
			if ( map is null ) return empty;
			var root = map.GameObject;
			var mapName = map.MapName;
			if ( !JobSpawnCatalog.TryDiscover( Scene, root, [jobId], out var points ) || points.Count == 0 )
				return empty;

			// A reconnect can reuse both IDs. Require the original session and map generation.
			if ( !CurrentHost() || JobSpawnMap() != map || map.GameObject != root || map.MapName != mapName
				|| !root.IsValid() || root.IsDestroyed || !root.Active || root.Scene != Scene
				|| !ReferenceEquals( Connection.Find( owner.Id ), owner ) || owner.SteamId.Value != account
				|| !sessions.TryGetValue( owner.Id, out var current ) || current != session
				|| !Rp.Jobs.TryGetCurrent( owner, out var confirmed ) || confirmed != jobId ) return empty;

			// SDK-97 owns the detached, read-only list and ordinal ordering.
			foreach ( var point in points )
				if ( point.JobId != jobId || !point.Position.IsFinite || !point.Rotation.IsFinite ) return empty;
			validatedMap = map;
			return points;
		}
		catch ( Exception )
		{
			// Map or job teardown must leave the normal spawn path available.
			return empty;
		}
	}

	private MapInstance JobSpawnMap()
	{
		var maps = Scene.GetAllComponents<MapInstance>()
			.Where( map => map.IsValid() && map.Scene == Scene && map.Active && map.UseMapFromLaunch && map.IsLoaded )
			.Take( 2 ).ToArray();
		return maps.Length == 1 ? maps[0] : null;
	}
}
