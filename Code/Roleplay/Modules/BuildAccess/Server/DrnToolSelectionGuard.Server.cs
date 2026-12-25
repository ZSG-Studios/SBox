namespace DarkRPNext;

/// <summary>
/// Host guard for toolgun modes, so the building policy does not depend on an edit inside Sandbox's Toolgun.
/// Sandbox puts every tool it knows on each toolgun. Tools outside <see cref="DrnToolPolicy"/> are taken off in the
/// frame they appear, before a client has heard of them, so there is nothing to call.
/// Every frame, a toolgun whose enabled mode its owner may not use (Building off, inactive session, or a mode
/// outside <see cref="DrnToolPolicy"/>) has that mode switched off and the owner is told why. Tool actions are
/// also refused one by one in <see cref="DrnBuildAccess"/>; this stops a selected mode from staying live at all.
/// </summary>
internal sealed class DrnToolSelectionGuard : GameObjectSystem<DrnToolSelectionGuard>, Global.IPlayerEvents
{
	public DrnToolSelectionGuard( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 0, Check, "DarkRP tool selection guard" );
	}

	// Sandbox hands a toolgun to whoever selects a tool without one. Not to a dead or stale player.
	void Global.IPlayerEvents.OnPlayerPickup( PlayerPickupEvent e )
	{
		if ( e.Cancelled || !Networking.IsHost || e.Weapon is not Toolgun || Rpc.Caller is not { IsHost: false } caller
			|| e.Player?.Network.Owner != caller ) return;
		if ( e.Player.Health <= 0 || !BuildLedger.Active( caller ) ) e.Cancelled = true;
	}

	// The spawner stays: it only carries a prop that ISpawner.Create let through.
	private static bool Keeps( ToolMode mode ) => mode is SpawnerTool || DrnToolPolicy.Allows( mode.GetType().Name );

	private static void Strip( Toolgun gun )
	{
		var removed = false;
		var live = false;
		foreach ( var mode in gun.GetComponents<ToolMode>( true ).ToArray() )
		{
			if ( Keeps( mode ) ) { live |= mode.Enabled; continue; }
			mode.Enabled = false;
			mode.Destroy();
			removed = true;
		}
		if ( !removed ) return;
		if ( !live && gun.GetMode<BuilderTool>() is { } builder ) builder.Enabled = true;
		gun.Network.Refresh( gun.GameObject );
	}

	private void Check()
	{
		if ( !Networking.IsHost || Scene is null || Scene.IsDestroyed ) return;
		foreach ( var gun in Scene.GetAllComponents<Toolgun>() )
		{
			if ( !gun.IsValid() || gun.GameObject.IsDestroyed ) continue;
			Strip( gun );
			var mode = gun.GetCurrentMode();
			if ( mode is null ) continue;
			// A new toolgun may start on the empty spawner: move on quietly.
			if ( mode is SpawnerTool { Spawner: null } )
			{
				mode.Enabled = false;
				if ( gun.GetMode<BuilderTool>() is { } builder ) builder.Enabled = true;
				continue;
			}
			var owner = gun.Network.Owner;
			if ( owner is not null && DrnBuildAccess.AdmitsCurrentMode( gun, mode.GetType(), owner ) ) continue;
			// No owner (host-held or orphaned gun) keeps Sandbox behaviour only for the host itself.
			if ( owner is null && !Application.IsDedicatedServer ) continue;
			mode.Enabled = false;
		}
	}
}
