using DarkRPNext;

/// <summary>The turret's answers for Equipment and the projected building list.</summary>
public sealed partial class GameManager
{
	// A weapon on a turret is still the player's: no second one until it is back.
	static partial void WeaponLent( Connection owner, string prefab, ref bool lent ) => lent = DrnTurrets.Lent( owner, prefab );

	static partial void ListTurret( Connection owner, ref string tools )
	{
		if ( DrnTurretAccess.Allows( owner ) ) tools = tools.Length == 0 ? DrnTurret.TypeName : $"{tools}|{DrnTurret.TypeName}";
	}
}
