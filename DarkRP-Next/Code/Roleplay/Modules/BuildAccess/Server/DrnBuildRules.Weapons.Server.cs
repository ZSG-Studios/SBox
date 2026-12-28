namespace DarkRPNext;

/// <summary>
/// Weapons are equipment (jobs, shops, the Equipment module), never a building capability. Without this
/// entry the same weapon payload had two outcomes: the Q catalogue RPC (GameManager.Spawn) handed the prefab
/// straight to the caller's inventory, skipping BuildingModels, quotas and the Building module, while the
/// SpawnerTool placed a wired world copy. Refusing the type here makes both paths, entity spawners and pastes
/// (serialized and live) refuse it alike. Kept apart so the isolated ServerTests/BuildAccess suite compiles
/// without a weapon double.
/// </summary>
internal static partial class DrnBuildRules
{
	static partial void DeniesWeapon( Type type, ref bool denied )
	{
		if ( typeof( BaseCombatWeapon ).IsAssignableFrom( type ) ) denied = true;
	}
}
