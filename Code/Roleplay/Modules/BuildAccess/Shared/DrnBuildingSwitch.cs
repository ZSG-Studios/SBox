namespace DarkRPNext;

/// <summary>
/// Editor dev session switch for Building. <c>rp_dev_building 0</c> makes BuildAccess treat Building as off (tool use and
/// every spawn path refused with the BuildingOff notice), so the refusal can be seen in editor play mode;
/// <c>rp_dev_building 1</c> (default) restores the configured value. Inert unless <see cref="DrnDevSession.Active"/>,
/// and absent from the dedicated server build, where <see cref="ForcedOff"/> is always false.
/// </summary>
public static class DrnBuildingSwitch
{
#if !SERVER
	[ConVar( "rp_dev_building", Help = "Editor dev session only: 0 treats Building as off so its refusal can be seen; 1 restores the setting." )]
	public static bool DevBuilding { get; set; } = true;

	/// <summary>True only in the editor dev session after <c>rp_dev_building 0</c>.</summary>
	public static bool ForcedOff => !DevBuilding && DrnDevSession.Active;
#else
	/// <summary>Always false in the dedicated server build.</summary>
	public static bool ForcedOff => false;
#endif
}
