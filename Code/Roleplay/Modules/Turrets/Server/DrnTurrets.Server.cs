namespace DarkRPNext;

/// <summary>
/// Host: makes the Kestrel turret follow this city's rules without touching the add-on.
/// <list type="bullet">
/// <item>Every turret that appears (Q, Circuit, a paste, a copy) is checked once for its owner's right to place one.</item>
/// <item>It is tagged breakable before <see cref="DrnPropDamage"/> looks, which would otherwise set its health to 0: destroyed.</item>
/// <item>While its owner is in custody it is switched off, so it can't be armed, driven or fire.</item>
/// <item>A rocket from a mounted RPG is credited to the turret's owner, as its bullets already are.</item>
/// <item>A gun that comes from an owned item or a job is lent, not given: the item stays in the profile, no second copy is
/// handed out meanwhile, and the gun goes back to its owner or away when it leaves the turret. Nothing of this is saved.</item>
/// </list>
/// </summary>
internal sealed class DrnTurrets : GameObjectSystem<DrnTurrets>
{
	// The turret's reach for Use, and the names of the links that hold a gun on it.
	private const float Reach = 128f;
	private const string Grip = "kestrel-grip";
	private const string Retainer = "kestrel-retainer";

	private sealed record Loan( BaseCombatWeapon Gun, Guid Lender, string Key );

	private readonly HashSet<GameObject> admitted = new();
	private readonly Dictionary<GameObject, long> jailed = new();
	private readonly List<Loan> loans = new();
	private RealTimeSince sinceSweep;
	private Type turretType;

	public DrnTurrets( Scene scene ) : base( scene )
	{
		DrnLoadoutGuard.Lends = Lend;
		// Before DrnPropDamage's sweep in the same frame.
		Listen( Stage.FinishUpdate, 20, Watch, "DarkRP turrets" );
		// After the turret fired, before physics moves the rocket.
		Listen( Stage.PhysicsStep, -100, Credit, "DarkRP turret rockets" );
		Listen( Stage.FinishFixedUpdate, 20, CheckLoans, "DarkRP turret guns" );
	}

	private bool Live => Networking.IsHost && Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsLoading;

	// ---- turrets ----

	private void Watch()
	{
		if ( !Live ) return;
		if ( sinceSweep > 1 )
		{
			sinceSweep = 0;
			// Asked again now and then: a script reload makes a new type.
			turretType = Game.TypeLibrary.GetType( DrnTurret.TypeName )?.TargetType;
			admitted.RemoveWhere( x => !x.IsValid() );
			TakeSpares();
		}
		if ( turretType is null ) return;

		foreach ( var turret in Scene.GetAllComponents( turretType ).ToArray() )
		{
			var root = turret.GameObject.Root;
			if ( !root.Tags.Has( DrnPropDamage.BreakableTag ) ) root.Tags.Add( DrnPropDamage.BreakableTag );
			// Without an owner nobody can use it; it is checked as soon as it has one.
			if ( OwnerOf( root ) is not { } owner ) continue;
			if ( !admitted.Contains( root ) )
			{
				if ( !DrnTurretAccess.MayPlace( owner ) )
				{
					DrnAdminLog.Write( DrnLogCategory.Building, "turret", owner, "refused: may not place turrets", at: root.WorldPosition );
					root.Destroy();
					continue;
				}
				admitted.Add( root );
				DrnAdminLog.Write( DrnLogCategory.Building, "turret", owner, "placed a Kestrel turret", at: root.WorldPosition );
			}
			if ( !InCustody( owner.SteamId.Value ) ) continue;
			// Off, it lets go of its gun and refuses every command, Circuit's included.
			jailed[root] = owner.SteamId.Value;
			turret.Enabled = false;
		}

		foreach ( var (root, account) in jailed.ToArray() )
		{
			if ( root.IsValid() && InCustody( account ) ) continue;
			jailed.Remove( root );
			if ( root.IsValid() && root.Components.Get( turretType, FindMode.EverythingInSelfAndDescendants ) is { } turret ) turret.Enabled = true;
		}
	}

	private bool InCustody( long account ) =>
		Api.Rp.Government.CustodySecondsLeft( Scene, account ) > 0 || GameManager.Current?.InCustodyHold( account ) == true;

	private static Connection OwnerOf( GameObject root ) => root.GetComponent<Ownable>( true )?.Owner;

	// The turret a gun is linked to, or null.
	private static GameObject TurretOf( GameObject gun )
	{
		if ( !gun.IsValid() ) return null;
		foreach ( var child in gun.Children )
			if ( child.Name == Grip && !child.IsDestroyed && child.GetComponent<ManualLink>( true )?.Body is { } seat && seat.IsValid() && !seat.IsDestroyed )
				return seat.Root;
		return null;
	}

	// ---- rockets ----

	private void Credit()
	{
		if ( !Live ) return;
		foreach ( var rocket in Scene.GetAll<RpgProjectile>().ToArray() )
		{
			if ( rocket.Instigator.IsValid() || rocket.GetComponent<PhysicsFilter>()?.Body is not { } launcher ) continue;
			if ( TurretOf( launcher ) is not { } turret || OwnerOf( turret ) is not { } owner ) continue;
			if ( Player.FindForConnection( owner ) is { } pawn && pawn.IsValid() ) rocket.Instigator = pawn;
		}
	}

	// ---- lent guns ----

	/// <summary>True while this player's weapon from that prefab sits on a turret.</summary>
	internal static bool Lent( Connection owner, string prefab ) =>
		owner is not null && Current is { } system && system.LentKey( owner.Id, DrnLoadoutGuard.Key( prefab ) );

	private bool LentKey( Guid lender, string key ) => loans.Any( x => x.Lender == lender && x.Key == key && x.Gun.IsValid() );

	private static string KeyOf( BaseCombatWeapon weapon ) => DrnLoadoutGuard.Key( weapon.GameObject.PrefabInstanceSource );

	// Asked by DrnLoadoutGuard for a weapon it would keep from being dropped. Only for mounting: the player's own turret,
	// looked at from arm's length, without a gun. If the drop was another one after all, CheckLoans hands the gun back.
	private static bool Lend( Player player, BaseCombatWeapon weapon )
	{
		if ( Current is not { } system || !system.Live || player.Scene != system.Scene || player.Health <= 0 ) return false;
		if ( weapon is not (BaseBulletWeapon or RpgWeapon) || player.Network.Owner is not { } owner ) return false;
		if ( system.turretType is null || system.InCustody( owner.SteamId.Value ) ) return false;
		var key = KeyOf( weapon );
		if ( key.Length == 0 || system.LentKey( owner.Id, key ) ) return false;

		var eye = player.EyeTransform;
		var sight = system.Scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * Reach )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( sight.StartedSolid || !sight.Hit || sight.GameObject?.Root is not { } root || !root.IsValid() ) return false;
		if ( root.Components.Get( system.turretType, FindMode.EnabledInSelf ) is null || OwnerOf( root ) != owner ) return false;
		foreach ( var child in root.Children )
			if ( child.Name == Retainer && child.GetComponent<ManualLink>( true )?.Body.IsValid() == true ) return false;

		system.loans.Add( new( weapon, owner.Id, key ) );
		return true;
	}

	private void CheckLoans()
	{
		if ( loans.Count == 0 || !Live ) return;
		foreach ( var loan in loans.ToArray() )
		{
			var gun = loan.Gun;
			if ( !gun.IsValid() || gun.GameObject.IsDestroyed ) { loans.Remove( loan ); continue; }
			var lender = Connection.Find( loan.Lender );
			var pawn = lender is null ? null : Player.FindForConnection( lender );
			var bag = pawn.IsValid() ? pawn.GetComponent<PlayerInventory>() : null;

			if ( gun.Inventory.IsValid() )
			{
				loans.Remove( loan );
				// Back with its owner, or picked up by someone it was never given to.
				if ( gun.Inventory != bag && gun.Inventory is PlayerInventory other ) other.Remove( gun );
				continue;
			}
			var entitled = lender is not null && GameManager.LoadoutRuleFor( lender )?.Allowed.Contains( loan.Key ) == true;
			if ( entitled && TurretOf( gun.GameObject ).IsValid() ) continue;

			// Off the turret, or the item was sold or the job left. The item itself never left the profile, so a gun that
			// can't go back is simply handed out again by Equipment or the job.
			loans.Remove( loan );
			var back = entitled && bag.IsValid() && pawn.Health > 0 && !bag.Weapons.Any( x => x.IsValid() && KeyOf( x ) == loan.Key )
				&& bag.Take( gun, false );
			if ( !back && gun.IsValid() && !gun.Inventory.IsValid() ) gun.GameObject.Destroy();
		}
	}

	// A respawn or job loadout can hand out the weapon that is still on the turret.
	private void TakeSpares()
	{
		foreach ( var loan in loans )
		{
			if ( !loan.Gun.IsValid() || Connection.Find( loan.Lender ) is not { } lender ) continue;
			if ( Player.FindForConnection( lender )?.GetComponent<PlayerInventory>() is not { } bag || !bag.IsValid() ) continue;
			foreach ( var spare in bag.Weapons.Where( x => x.IsValid() && x != loan.Gun && KeyOf( x ) == loan.Key ).ToArray() ) bag.Remove( spare );
		}
	}
}
