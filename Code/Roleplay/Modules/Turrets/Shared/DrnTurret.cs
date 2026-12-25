namespace DarkRPNext;

/// <summary>
/// The Kestrel turret's names on our side. The turret itself is a Buildkit add-on made of scripts, which compiled code can
/// only find by name. Who may place one is <c>DrnTurretAccess</c> on the host.
/// </summary>
internal static class DrnTurret
{
	/// <summary>The turret's component, and its entry in the building list the host sends to a player who may place one.</summary>
	internal const string TypeName = "KestrelTurret";
	internal const string Entity = DrnSpawnPolicy.Turret;

#if SERVER
	/// <summary>Whether this player may place one, as the host decides.</summary>
	internal static bool Offered( Connection who ) => DrnTurretAccess.Allows( who );
#else
	/// <summary>Whether this player's Q menu shows it: staff, or the host listed it for them. The host still checks each spawn.</summary>
	internal static bool Offered( Connection who )
	{
		var local = who is null || who == Connection.Local;
		return Permissions.Has( local ? Connection.Local : who, Permissions.Admin ) || (local && DarkRPNext.Client.DrnLoadout.Lists( TypeName ));
	}
#endif
}
