namespace DarkRPNext;

/// <summary>
/// BuildAccess's routes into PropProtection's hooks that the isolated test suites leave unset: the material policy
/// (BuildingTools.DeniesMaterial / MaterialRefused) and the undo notice (PropProtection.UndoKeptForeign). Installed when
/// DrnBuildAccess starts for a scene, so the module dependency only runs BuildAccess → PropProtection.
/// </summary>
internal static class DrnBuildHooks
{
	internal static void Install()
	{
		BuildingTools.DeniesMaterial = DrnMaterialGuard.Disallowed;
		BuildingTools.MaterialRefused = actor => DrnBuildRefusals.Send( actor, DrnBuildRefusal.MaterialNotAllowed );
		PropProtection.UndoKeptForeign = actor => DrnBuildRefusals.Send( actor, DrnBuildRefusal.NotYours );
		BuildingTools.TooLarge = DrnPropSize.TooLarge;
		BuildingTools.SizeRefused = actor => DrnBuildRefusals.Send( actor, DrnBuildRefusal.TooLarge );
		BuildingTools.Charge = DrnPropCost.Charge;
		PropProtection.IsCity = DrnCityLock.IsCity;
		PropProtection.AdminOverride = DrnPropStaff.NoteOverride;
		PropProtection.ToolRefused = mode => !DrnToolPolicy.Allows( mode );
		PropProtection.Tracked = root => { if ( root.IsValid() && !root.IsDestroyed ) root.GetOrAddComponent<DrnPropGuard>(); };
	}
}
