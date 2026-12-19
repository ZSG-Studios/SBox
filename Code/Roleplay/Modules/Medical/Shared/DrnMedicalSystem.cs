namespace DarkRPNext;

/// <summary>
/// Routes Sandbox's own death, respawn and spawn events and the frame tick to the medical flow
/// (GameManager.Medical.Flow.cs). Scene events reach GameObjectSystems, so Sandbox needs no hook. The flow itself
/// decides whether it runs (dedicated host, or the editor dev session).
/// </summary>
internal sealed class DrnMedicalSystem : GameObjectSystem<DrnMedicalSystem>, Global.IPlayerEvents, Component.IDamageable.IEvents
{
	public DrnMedicalSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 5, () =>
		{
			if ( !Networking.IsHost ) return;
			try { Manager()?.AdvanceMedical(); }
			catch ( System.Exception e ) { Log.Warning( $"[drn.medical] tick failed: {e.Message}" ); }
		}, "Medical" );
	}

	private GameManager Manager() => Networking.IsHost && GameManager.Current is { } manager && manager.Scene == Scene ? manager : null;

	void Global.IPlayerEvents.OnPlayerRespawning( PlayerRespawnEvent e )
	{
		try { Manager()?.MedicalRespawning( e ); }
		catch ( System.Exception ex ) { Log.Warning( $"[drn.medical] respawn check skipped: {ex.Message}" ); }
	}

	void Global.IPlayerEvents.OnPlayerSpawned( Player player )
	{
		try { Manager()?.MedicalSpawned( player ); }
		catch ( System.Exception e ) { Log.Warning( $"[drn.medical] spawn skipped: {e.Message}" ); }
	}

	void Component.IDamageable.IEvents.OnDied( Component.IDamageable.DeathEvent e )
	{
		try { Manager()?.MedicalDied( e ); }
		catch ( System.Exception ex ) { Log.Warning( $"[drn.medical] death skipped: {ex.Message}" ); }
	}
}
