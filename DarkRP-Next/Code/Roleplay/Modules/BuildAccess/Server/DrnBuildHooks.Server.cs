namespace DarkRPNext;

/// <summary>
/// BuildAccess's routes into BuildLedger's hooks that the isolated test suites leave unset: the material policy
/// (BuildingTools.DeniesMaterial / MaterialRefused) and the undo notice (BuildLedger.UndoKeptForeign). Installed when
/// DrnBuildAccess starts for a scene, so the module dependency only runs BuildAccess → BuildLedger.
/// </summary>
internal static class DrnBuildHooks
{
	internal static void Install()
	{
		BuildingTools.DeniesMaterial = DrnMaterialGuard.Disallowed;
		BuildingTools.MaterialRefused = actor => DrnBuildRefusals.Send( actor, DrnBuildRefusal.MaterialNotAllowed );
		BuildLedger.UndoKeptForeign = actor => DrnBuildRefusals.Send( actor, DrnBuildRefusal.NotYours );
		BuildLedger.HandlingAccess = ( root, actor ) => DrnPropGrants.HasAccess( root, actor, DrnPartyPermission.Physgun );
		BuildLedger.HandlingRefused = actor => DrnBuildRefusals.Send( actor, DrnBuildRefusal.NotYours );
		BuildingTools.TooLarge = DrnPropSize.TooLarge;
		BuildingTools.SizeRefused = actor => DrnBuildRefusals.Send( actor, DrnBuildRefusal.TooLarge );
		BuildingTools.Charge = DrnPropCost.Charge;
		DrnBuildLifetime.CollisionStarted = DrnSafeguardBridge.CollisionStarted;
		BuildLedger.Tracked = root => { if ( root.IsValid() && !root.IsDestroyed ) root.GetOrAddComponent<DrnBuildLifetime>(); };
	}
}
