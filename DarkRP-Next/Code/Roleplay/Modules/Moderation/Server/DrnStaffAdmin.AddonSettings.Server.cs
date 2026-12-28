namespace DarkRPNext;

/// <summary>
/// The add-ons' owner limits for staff. <see cref="DrnAddonLimits"/> holds and saves them and does not ask who is
/// changing one: the Settings capability is checked here first, and every change goes to the staff log.
/// </summary>
public sealed partial class DrnStaffAdmin
{
	partial void AddonSettings( Connection caller, Guid request, string op, string first, string second, ref bool handled )
	{
		if ( op != DrnStaffOp.AddonSettings && op != DrnStaffOp.SetAddonSetting ) return;
		handled = true;
		if ( !Require( caller, request, DrnStaffCapability.Settings, op, first ) ) return;
		if ( op == DrnStaffOp.AddonSettings ) Answer( caller, request, true, "", DrnAddonLimits.View() );
		else SetAddonSetting( caller, request, first, second );
	}

	private void SetAddonSetting( Connection actor, Guid request, string id, string value )
	{
		// An id nobody knows is a client's own text, so it stays out of the log.
		if ( !DrnAddonLimits.Offered( id ) )
		{
			Refuse( actor, request, DrnStaffOp.SetAddonSetting, "", "That setting can't be changed." );
			return;
		}
		if ( !DrnAddonLimits.TrySet( id, value, out var before, out var after, out var error ) )
		{
			Refuse( actor, request, DrnStaffOp.SetAddonSetting, id, error );
			return;
		}
		Done( actor, request, DrnStaffOp.SetAddonSetting, id, $"{before ?? "default"} → {after ?? "default"}", "Setting saved.", DrnAddonLimits.View() );
	}
}
