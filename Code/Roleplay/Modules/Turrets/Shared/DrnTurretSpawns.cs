namespace DarkRPNext;

/// <summary>
/// Asks for each turret about to be spawned whether this player may place one. <c>DrnTurretAccess</c> decides on the
/// host and tells a refused player. Turrets made any other way are caught by <c>DrnTurrets</c> as they appear.
/// </summary>
internal sealed class DrnTurretSpawns : GameObjectSystem<DrnTurretSpawns>, Global.ISpawnEvents
{
	public DrnTurretSpawns( Scene scene ) : base( scene ) { }

	void Global.ISpawnEvents.OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( e.Cancelled || !Networking.IsHost ) return;
		// No until the answer is yes: a failure in it must not let a turret through.
		e.Cancelled = true;
		e.Cancelled = Refuses( e.Player, e.Spawner );
	}

	private static bool Refuses( Connection player, ISpawner spawner )
	{
		if ( spawner is not EntitySpawner || !DrnSpawnPolicy.IsTurret( spawner.Data ) ) return false;
#if SERVER
		return !DrnTurretAccess.MayPlace( player );
#else
		return !DrnTurret.Offered( player );
#endif
	}
}
