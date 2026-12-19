using DarkRPNext;

// Police equipment (R-49). Both are Sandbox melee weapons used from our side (no Sandbox file edited). Their prefabs
// (models/drn/police/handcuffs.vmdl, baton.vmdl from Assets) are made by Assets; the host decides every effect.

/// <summary>
/// Handcuffs: aim at a player within reach and press attack to arrest them. Sends the ordinary Arrest action, so the
/// host checks police on duty, range, cooldown and a free jail cell exactly as for <c>rp_arrest</c>. Deals no damage.
/// </summary>
[Title( "Handcuffs" )]
public sealed class DrnHandcuffsWeapon : MeleeWeapon
{
	public DrnHandcuffsWeapon()
	{
		Damage = 0f;
		SwingForce = 0f;
		Range = 96f;
	}

	public override void PrimaryAttack()
	{
		SetNextPrimaryFire( 1f );
		if ( DrnPoliceAim.Target( Scene, AimRay, AimIgnoreRoot, Range, SwingRadius ) is { } target )
			GameManager.PoliceWeaponRequest( DrnGovernmentAction.Arrest, target, "Handcuffed by police" );
	}
}

/// <summary>
/// Police baton: non-lethal. A strike on a player does no damage; it asks the host to stun them for a few seconds
/// (<c>BatonStunSeconds</c> in darkrp/government.json, police on duty only). On anything else it is a plain light swing.
/// </summary>
[Title( "Police baton" )]
public sealed class DrnBatonWeapon : MeleeWeapon
{
	public DrnBatonWeapon()
	{
		Damage = 0f;
		SwingForce = 300f;
		Range = 96f;
	}

	public override void PrimaryAttack()
	{
		if ( DrnPoliceAim.Target( Scene, AimRay, AimIgnoreRoot, Range, SwingRadius ) is { } target )
		{
			SetNextPrimaryFire( SwingDelay );
			GameManager.PoliceWeaponRequest( DrnGovernmentAction.Stun, target, "" );
			return;
		}
		Damage = 0f; // non-lethal whatever the prefab says
		base.PrimaryAttack();
	}
}

internal static class DrnPoliceAim
{
	/// <summary>The connection id of the player the weapon's holder aims at within its reach, if any.</summary>
	public static Guid? Target( Scene scene, Ray aim, GameObject ignore, float range, float radius )
	{
		var tr = scene.Trace.Ray( aim, range ).IgnoreGameObjectHierarchy( ignore ).WithoutTags( "playercontroller" ).UseHitboxes().Run();
		if ( !tr.Hit || !tr.GameObject.IsValid() ) tr = scene.Trace.Ray( aim, range ).IgnoreGameObjectHierarchy( ignore ).Radius( radius ).UseHitboxes().Run();
		if ( !tr.GameObject.IsValid() || tr.GameObject.Root.GetComponent<Player>() is not { } player || !player.IsValid() ) return null;
		var owner = player.Network.Owner;
		return owner is null || owner == Connection.Local ? null : owner.Id;
	}
}
