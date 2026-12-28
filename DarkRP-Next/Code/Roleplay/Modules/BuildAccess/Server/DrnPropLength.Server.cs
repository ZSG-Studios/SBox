namespace DarkRPNext;

/// <summary>
/// Host: a building piece longer than <see cref="DrnSpawnPolicy.MaxSide"/> is not spawned, and the player is told why.
/// Q does not list these, so this answers a saved shortcut, the console or a modified client.
/// </summary>
internal sealed class DrnPropLength : GameObjectSystem<DrnPropLength>, Global.ISpawnEvents
{
	public DrnPropLength( Scene scene ) : base( scene ) { }

	void Global.ISpawnEvents.OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( e.Cancelled || !Networking.IsHost || e.Player is null || e.Spawner is not BuilderSpawner block ) return;
		if ( !DrnSpawnPolicy.TooLongPiece( (block.Data ?? "").Split( '|', 2 )[0] ) ) return;
		e.Cancelled = true;
		DrnBuildRefusals.Send( e.Player, DrnBuildRefusal.TooLarge );
	}
}
