#if !SERVER
using DarkRPNext;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Editor or listen host (no SERVER code): the starting weapons rule for <see cref="DrnLoadoutGuard"/> (design decision
/// 2026-12-18): physics gun and tool gun only, plus weapons the dev-session profile owns while the dev session runs. The
/// guard replaces Sandbox's player.prefab items (pistol, crowbar, camera) and cleans every spawn, forced or not.
/// </summary>
public sealed partial class GameManager : Global.IPlayerEvents
{
	internal static DrnLoadoutGuard.Rule LoadoutRuleFor( Connection owner )
	{
		var rule = DrnLoadoutGuard.BuiltInRule();
		if ( DrnDevSession.Active && Current is { devProfile: { } dev } manager )
			foreach ( var item in devItems )
				if ( item.WeaponPrefab.Length > 0 && manager.DevOwned( dev, item.Id ) > 0 ) rule.Allowed.Add( DrnLoadoutGuard.Key( item.WeaponPrefab ) );
		return rule;
	}

	void Global.IPlayerEvents.OnPlayerRespawning( PlayerRespawnEvent e )
	{
		if ( !Networking.IsHost || e is null || e.Cancelled || Current != this || !e.PlayerData.IsValid()
			|| string.IsNullOrEmpty( e.PlayerData.LastLoadout ) ) return;
		// Trim Re-equip Last before Sandbox reads it; DrnLoadoutGuard also cleans after every spawn (forced spawns skip this).
		List<PlayerLoadout.LoadoutEntry> entries;
		try { entries = Json.Deserialize<List<PlayerLoadout.LoadoutEntry>>( e.PlayerData.LastLoadout ); }
		catch ( Exception ) { entries = null; }
		var allowed = LoadoutRuleFor( e.PlayerData.Network.Owner ).Allowed;
		var kept = entries?.Where( x => allowed.Contains( DrnLoadoutGuard.Key( x.PrefabPath ) ) ).ToList();
		e.PlayerData.LastLoadout = kept is { Count: > 0 } ? Json.Serialize( kept ) : null;
	}
}
#endif
