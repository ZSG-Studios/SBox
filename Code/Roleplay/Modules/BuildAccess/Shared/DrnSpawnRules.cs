namespace DarkRPNext;

/// <summary>
/// Our spawn policy. The host asks it before a weapon is handed over or anything is made.
/// DrnSandboxHooks asks the same lists earlier still, before anything is loaded. Paste contents stay DrnBuildAccess's.
/// Who may place the turret, the one entity on the lists, is answered by Modules/Turrets (DrnTurretSpawns).
/// </summary>
internal sealed class DrnSpawnRules : GameObjectSystem<DrnSpawnRules>, Global.ISpawnEvents
{
	public DrnSpawnRules( Scene scene ) : base( scene ) { }

	/// <summary>True while this player has Blueprint out, the one tool here that may paste.</summary>
	internal static bool HoldsBlueprint( Connection who ) =>
		who is not null && DrnToolPolicy.Allows( "BlueprintTool" )
		&& Player.FindForConnection( who )?.GetComponent<PlayerInventory>()?.ActiveWeapon is Toolgun gun
		&& gun.GetCurrentMode()?.GetType().Name == "BlueprintTool";

	void Global.ISpawnEvents.OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( e.Cancelled || !Networking.IsHost ) return;
		// No until the rule has said yes: a failure in it must not let the spawn through.
		e.Cancelled = true;
		if ( Spawn( e.Player, e.Spawner ) is not { } reason )
		{
			e.Cancelled = false;
			return;
		}
#if SERVER
		if ( e.Player is { } player ) DrnBuildRefusals.Send( player, reason );
#endif
	}

	/// <summary>Null when this may be made; otherwise why not.</summary>
	private static DrnBuildRefusal? Spawn( Connection player, ISpawner spawner )
	{
		// Blueprint pastes as a duplicator spawner; DrnBuildAccess and the paste audit check the rest.
		if ( spawner is DuplicatorSpawner ) return HoldsBlueprint( player ) ? null : DrnBuildRefusal.ToolNotApproved;
		var kind = spawner switch { PropSpawner => "prop", EntitySpawner => "entity", BuilderSpawner => "builder", _ => null };
		// Mounts and any spawner we do not know are refused.
		if ( kind is null || !DrnSpawnPolicy.Allows( kind, spawner.Data ) ) return DrnBuildRefusal.ModelPolicy;
		if ( spawner is PropSpawner prop && (!prop.IsReady || !DrnSpawnPolicy.FitsProp( prop.Data, prop.Bounds.Size )) ) return DrnBuildRefusal.TooLarge;
		// Weapons come from DarkRP loadouts and purchases, never from Q.
		return spawner.Prefab?.GetComponent<BaseCombatWeapon>( true ) is not null ? DrnBuildRefusal.ProhibitedPart : null;
	}
}
