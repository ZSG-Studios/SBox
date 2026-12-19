namespace DarkRPNext;

/// <summary>
/// Host guard for toolgun modes, so the building policy does not depend on an edit inside Sandbox's Toolgun.
/// Every frame, a toolgun whose enabled mode its owner may not use (Building off, inactive session, or a mode
/// outside <see cref="DrnToolPolicy"/>) has that mode switched off and the owner is told why. Tool actions are
/// also refused one by one in <see cref="DrnBuildAccess"/>; this stops a selected mode from staying live at all.
/// </summary>
internal sealed class DrnToolSelectionGuard : GameObjectSystem<DrnToolSelectionGuard>
{
	public DrnToolSelectionGuard( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 0, Check, "DarkRP tool selection guard" );
	}

	private void Check()
	{
		if ( !Networking.IsHost || Scene is null || Scene.IsDestroyed ) return;
		foreach ( var gun in Scene.GetAllComponents<Toolgun>() )
		{
			if ( !gun.IsValid() || gun.GameObject.IsDestroyed ) continue;
			var mode = gun.GetCurrentMode();
			if ( mode is null ) continue;
			var owner = gun.Network.Owner;
			if ( owner is not null && DrnBuildAccess.AdmitsCurrentMode( gun, mode.GetType(), owner ) ) continue;
			// No owner (host-held or orphaned gun) keeps Sandbox behaviour only for the host itself.
			if ( owner is null && !Application.IsDedicatedServer ) continue;
			mode.Enabled = false;
		}
	}
}
