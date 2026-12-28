#if SERVER
namespace DarkRPNext;

/// <summary>Routes host spawn, death and frame events to the active GameManager's equipment service.</summary>
internal sealed class DrnEquipmentSystem : GameObjectSystem<DrnEquipmentSystem>, Global.IPlayerEvents, Component.IDamageable.IEvents
{
	// Scene events reach GameObjectSystems (Scene.Query includes systems). Player.OnDamage reads
	// AcceptedDamage after this event, before armor and health are reduced.
	void Component.IDamageable.IEvents.OnDamaging( Component.IDamageable.DamageEvent e )
	{
		try { Manager()?.EquipmentDamaging( e ); }
		catch ( System.Exception ex ) { Log.Warning( $"Equipment protection skipped: {ex.Message}" ); }
	}

	public DrnEquipmentSystem( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 1, () => Advance(), "Equipment" );
	}

	// Kept for Dispose: by then GameManager.Current may already be gone.
	private GameManager served;

	private void Advance()
	{
		if ( Manager() is not { } manager ) return;
		served = manager;
		manager.AdvanceEquipment();
	}

	public override void Dispose()
	{
		try { served?.SaveWearOnShutdown(); }
		catch ( System.Exception e ) { Log.Warning( $"Equipment wear not saved at shutdown: {e.Message}" ); }
		served = null;
		// The wear above is the last save of a scene.
		DrnWriterLock.Release();
		base.Dispose();
	}

	private GameManager Manager() => GameManager.Current is { } manager && manager.Scene == Scene ? manager : null;

	void Global.IPlayerEvents.OnPlayerSpawned( Player player )
	{
		try { Manager()?.EquipmentSpawned( player ); }
		catch ( System.Exception e ) { Log.Warning( $"Equipment unavailable on spawn: {e.Message}" ); }
	}

	void Global.IPlayerEvents.OnPlayerDied( Player player, PlayerDiedParams args )
	{
		try { Manager()?.EquipmentDied( player ); }
		catch ( System.Exception e ) { Log.Warning( $"Equipment death update failed: {e.Message}" ); }
	}
}
#endif
