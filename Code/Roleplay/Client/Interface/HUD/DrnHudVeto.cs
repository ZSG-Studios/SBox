using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Scene-wide HUD veto for the times the DarkRP Next HUD isn't mounted (before the first spawn, after a map
/// change, outside a session): the stock notice stack and the weapon, physgun and tool reticles stay hidden
/// then, because they are Sandbox UI (QA audit items 6 and 8). While the HUD is up, DrnNotices draws the
/// notices and DrnPlayerHud applies the crosshair style. Sandbox's owner label is hidden always. Kept alive in every client scene by DrnPhotoModeBlock.
/// </summary>
public sealed class DrnHudVeto : Component, IHudEvents
{
	void IHudEvents.OnHudVisibility( ref HudElement hidden )
	{
#if !SERVER
		if ( !DrnNotices.Presenting ) hidden |= HudElement.Notices;
		if ( Scene.Get<DrnPlayerHud>() is not { Active: true } ) hidden |= HudElement.Crosshair;
		// Sandbox's "Owned by X" label (UI/OwnerLabel in system.scene) is never ours: in C the object card shows the owner,
		// and with a select tool DrnOwnerLabel does (U3-28).
		hidden |= HudElement.OwnerLabel;
#endif
	}
}
