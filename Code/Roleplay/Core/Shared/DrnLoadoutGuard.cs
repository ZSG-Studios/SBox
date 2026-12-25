using System.Threading.Tasks;

namespace DarkRPNext;

/// <summary>
/// Starting weapons on every host and every spawn path (design decision 2026-12-18: physics gun and tool gun only; no guns,
/// camera or crowbar). Sandbox restores a remembered hotbar (Re-equip Last) on every spawn, including forced spawns that skip
/// OnPlayerRespawning, and OnPlayerLoadout never sees that list. So after each spawn, once Sandbox and Equipment have given
/// their weapons, this removes any weapon that came from player.prefab's default list or the remembered hotbar unless the
/// rule allows it (the starting list plus weapons the player's owned items give), and gives back missing starting tools.
/// Compiled on both sides: an editor or listen host without the dedicated hooks gets the built-in list.
/// </summary>
internal sealed class DrnLoadoutGuard : GameObjectSystem<DrnLoadoutGuard>, Global.IPlayerEvents
{
	public DrnLoadoutGuard( Scene scene ) : base( scene ) { }

	/// <summary>Built-in starting list, as DrnStartingLoadout.Default and RpSettings' default StartingLoadout.</summary>
	internal static readonly string[] BuiltIn = { "weapons/physgun/physgun.prefab", "weapons/toolgun/toolgun.prefab" };

	/// <summary>The weapons Sandbox's player.prefab gives by default (StartingItems).</summary>
	internal static readonly string[] SandboxDefaults =
	{
		"weapons/crowbar/crowbar.prefab", "weapons/usp/usp.prefab", "weapons/physgun/physgun.prefab",
		"weapons/toolgun/toolgun.prefab", "weapons/camera/camera.prefab",
	};

	/// <summary>Tools other modules give that the guard never removes, even when remembered or in custody (Downtown's Keys).</summary>
	internal static readonly HashSet<string> NeverRemoved = new( StringComparer.Ordinal ) { "darkrp/property/downtown/keys.prefab" };

	/// <summary>The starting list to ensure and every weapon key allowed to stay.</summary>
	/// <remarks>Revoke: weapons of jobs the player does not hold (job loadouts); removed even when not remembered.
	/// StripAll: no weapons at all (custody); every weapon spawned from its own prefab is removed.</remarks>
	internal sealed record Rule( IReadOnlyList<string> Start, HashSet<string> Allowed, HashSet<string> Revoke = null, bool StripAll = false );

	// The rule comes from GameManager.LoadoutRuleFor (dedicated: the owner's StartingLoadout, null when turned off; any other
	// host: the built-in list plus owned dev-session weapons).

	internal static string Key( string path ) => (path ?? "").Trim().TrimStart( '/' ).ToLowerInvariant();

	internal static Rule BuiltInRule() => new( BuiltIn, BuiltIn.Select( Key ).ToHashSet( StringComparer.Ordinal ) );

#if !SERVER
	// The dedicated build replaces the starting items in GameManager.SandboxHooks.Server.cs; any other host does it here.
	void Global.IPlayerEvents.OnPlayerLoadout( PlayerLoadoutEvent e )
	{
		if ( !Networking.IsHost || e is null || e.Cancelled ) return;
		var owner = e.Player.IsValid() ? e.Player.Network.Owner : null;
		var rule = GameManager.LoadoutRuleFor( owner );
		if ( rule is null ) return;
		e.Items = rule.Start.Select( path => GameObject.GetPrefab( path ) ).Where( prefab => prefab is not null ).ToList();
	}
#endif

	/// <summary>Host: set by Turrets. True when this drop puts the weapon on the player's own turret, which only borrows it.</summary>
	internal static Func<Player, BaseCombatWeapon, bool> Lends { get; set; }

	// Job gear, starting tools and owned items' weapons never leave through Sandbox's own drop.
	// An owned item is dropped as a DarkRP Next item instead, which takes it out of the profile first.
	void Global.IPlayerEvents.OnPlayerDrop( PlayerDropEvent e )
	{
		if ( !Networking.IsHost || e is null || !e.Weapon.IsValid() || !e.Player.IsValid() ) return;
		var key = Key( e.Weapon.GameObject.PrefabInstanceSource );
		if ( NeverRemoved.Contains( key ) || (GameManager.LoadoutRuleFor( e.Player.Network.Owner )?.Allowed.Contains( key ) == true
			&& Lends?.Invoke( e.Player, e.Weapon ) != true) )
			e.Cancelled = true;
	}

	void Global.IPlayerEvents.OnPlayerSpawned( Player player )
	{
		if ( !Networking.IsHost || !player.IsValid() ) return;
		var remembered = new HashSet<string>( StringComparer.Ordinal );
		try
		{
			if ( player.PlayerData is { } data && !string.IsNullOrEmpty( data.LastLoadout )
				&& Json.Deserialize<List<PlayerLoadout.LoadoutEntry>>( data.LastLoadout ) is { } entries )
				foreach ( var entry in entries ) remembered.Add( Key( entry.PrefabPath ) );
		}
		catch ( Exception ) { }
		_ = EnforceAfterRestore( player, remembered );
	}

	private async Task EnforceAfterRestore( Player player, HashSet<string> remembered )
	{
		// Sandbox's restore replaces the hotbar after one yield; Equipment grants owned weapons after two.
		for ( var i = 0; i < 4; i++ ) await Task.Yield();
		try { Enforce( player, remembered ); }
		catch ( Exception e ) { Log.Warning( $"Starting loadout check skipped: {e.Message}" ); }
	}

	internal static void Enforce( Player player, HashSet<string> remembered )
	{
		if ( !Networking.IsHost || !player.IsValid() || player.GameObject.IsDestroyed || player.Health <= 0 ) return;
		var bag = player.GetComponent<PlayerInventory>();
		if ( !bag.IsValid() ) return;
		var rule = GameManager.LoadoutRuleFor( player.Network.Owner );
		if ( rule is null ) return;
		var defaults = SandboxDefaults.Select( Key ).ToHashSet( StringComparer.Ordinal );
		foreach ( var weapon in bag.Weapons.ToList() )
		{
			// Only weapons spawned from their own prefab can come from the starting items or a remembered hotbar. Tools other
			// modules attach to the player object (Downtown's Keys report player.prefab as their source) are never touched.
			if ( !weapon.IsValid() || !weapon.GameObject.IsPrefabInstanceRoot ) continue;
			var key = Key( weapon.GameObject.PrefabInstanceSource );
			if ( NeverRemoved.Contains( key ) ) continue;
			if ( rule.StripAll ) { bag.Remove( weapon ); continue; }
			if ( rule.Allowed.Contains( key ) || !(defaults.Contains( key ) || remembered.Contains( key ) || rule.Revoke?.Contains( key ) == true) ) continue;
			bag.Remove( weapon );
		}
		var held = bag.Weapons.Where( w => w.IsValid() ).Select( w => Key( w.GameObject.PrefabInstanceSource ) ).ToHashSet( StringComparer.Ordinal );
		foreach ( var path in rule.Start )
			if ( !held.Contains( Key( path ) ) ) bag.Pickup( path, false );
	}
}
