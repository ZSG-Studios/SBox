using DarkRPNext;

/// <summary>
/// DarkRP Next's join, leave and spawn rules on upstream Sandbox's own events, so Sandbox's
/// GameLoop/GameManager.cs stays unedited. Host only, dedicated server build.
/// </summary>
public sealed partial class GameManager : Global.IConnectionEvents, Global.IPlayerEvents
{
	// Upstream destroys PlayerData after OnPlayerLeft; keep the joined connection so the close
	// never depends on the network owner still being set while the client leaves.
	private readonly Dictionary<PlayerData, Connection> admittedConnections = new();

	private bool AdmissionOpen() => !Application.IsDedicatedServer
		|| MapSettingsStartup.Get( Scene )?.ReadyForAdmission() == true;

	void Global.IConnectionEvents.OnConnecting( ConnectingEvent e )
	{
		if ( !OwnsActiveScene() || e.Cancelled || AdmissionOpen() ) return;
		e.Cancelled = true;
		e.Reason = "The server is still starting. Please reconnect in a moment.";
	}

	void Global.IConnectionEvents.OnPlayerJoined( PlayerData playerData )
	{
		if ( !OwnsActiveScene() || !playerData.IsValid() || playerData.Network.Owner is not { } owner ) return;
		// The map can change between connecting and joining.
		if ( !AdmissionOpen() ) { ProfileUnavailable( owner ); return; }
		if ( !ProfileReady( owner ) && !OpenProfile( owner ) ) return;
		admittedConnections[playerData] = owner;
		// Also reached without a leave, when a world load brings the same players back.
		ResendPrivateState( owner );
	}

	void Global.IConnectionEvents.OnPlayerLeft( PlayerData playerData )
	{
		if ( playerData is null ) return;
		if ( admittedConnections.Remove( playerData, out var owner ) || (owner = playerData.Network.Owner) is not null )
			CloseProfile( owner );
	}

	partial void ResendPrivateState( Connection owner );
	partial void AdvanceResend();

	/// <summary>No spawn without an open profile; a job spawn point replaces the default location.</summary>
	void Global.IPlayerEvents.OnPlayerRespawning( PlayerRespawnEvent e )
	{
		if ( !OwnsActiveScene() || e.Cancelled ) return;
		var owner = e.PlayerData.IsValid() ? e.PlayerData.Network.Owner : null;
		if ( owner is null || !ProfileReady( owner ) ) { e.Cancelled = true; return; }
		FilterRememberedLoadout( owner, e.PlayerData );
		// A detained player goes back to their cell (GameManager.CustodyHold.Server.cs); never a revive or job spawn.
		var held = false;
		var cell = default( Transform );
		CustodySpawnAt( owner, ref held, ref cell );
		if ( held )
		{
			e.SpawnLocation = cell;
			_lastSpawnPosition = cell.Position;
			return;
		}
		// A paid revive brings the player back at their body (Medical sets SpawnLocation); never replace it with the job spawn.
		var revive = false;
		ReviveAtBody( owner, ref revive );
		if ( revive ) return;
		if ( !TryJobSpawnLocation( owner, out var location ) ) return;
		e.SpawnLocation = location;
		_lastSpawnPosition = location.Position;
	}

	/// <summary>
	/// Host: starter weapons come from <see cref="DarkRPNext.DrnStartingLoadout.For"/> (the server owner's StartingLoadout setting) instead of the player prefab's
	/// list (which gives a pistol, crowbar and camera). Null policy leaves Sandbox's list as it is.
	/// </summary>
	void Global.IPlayerEvents.OnPlayerLoadout( PlayerLoadoutEvent e )
	{
		if ( !OwnsActiveScene() || e is null || e.Cancelled || DarkRPNext.DrnStartingLoadout.For( RpConfig.Current ) is not { } list ) return;
		e.Items = list.Select( path => GameObject.GetPrefab( path ) ).Where( prefab => prefab is not null ).ToList();
	}

	/// <summary>
	/// Sandbox's Re-equip Last gives back the hotbar remembered at death. Keep only weapons the player earned
	/// here: the starting list and the weapon items they still own (jobs and purchases). Anything else, such
	/// as a pistol or camera picked up from the world, is dropped from the remembered list before respawn.
	/// </summary>
	private void FilterRememberedLoadout( Connection owner, PlayerData data )
	{
		if ( !data.IsValid() || string.IsNullOrEmpty( data.LastLoadout ) || DarkRPNext.DrnStartingLoadout.For( RpConfig.Current ) is not { } start ) return;
		var allowed = new HashSet<string>( start.Select( DarkRPNext.DrnStartingLoadout.Key ), StringComparer.Ordinal );
		if ( Accounts.Get( owner.Id ) is { } profile )
			foreach ( var (product, count) in profile.Inventory )
				if ( count > 0 && AddonMetadata.ValidId( product ) && DrnItems.Resolve( product, false ).WeaponPrefab is { Length: > 0 } prefab )
					allowed.Add( DarkRPNext.DrnStartingLoadout.Key( prefab ) );
		List<PlayerLoadout.LoadoutEntry> entries;
		try { entries = Json.Deserialize<List<PlayerLoadout.LoadoutEntry>>( data.LastLoadout ); }
		catch ( Exception ) { entries = null; }
		var kept = entries?.Where( x => allowed.Contains( DarkRPNext.DrnStartingLoadout.Key( x.PrefabPath ) ) ).ToList();
		// Nothing left means the starter items, exactly as for a player with no remembered hotbar.
		data.LastLoadout = kept is { Count: > 0 } ? Json.Serialize( kept ) : null;
	}

	/// <summary>
	/// Forced spawns (<see cref="Respawn"/>, <c>SpawnPlayer( ..., force: true )</c>) skip
	/// OnPlayerRespawning. Remove any player spawned without a ready profile; upstream then
	/// abandons that spawn because its object is gone. Called first from OnPlayerSpawned
	/// (GameManager.JobTitle.Server.cs). True when the spawn was removed.
	/// </summary>
	private bool RemoveUnprofiledSpawn( Player player )
	{
		if ( !OwnsActiveScene() || !player.IsValid() || player.GameObject.IsDestroyed ) return false;
		if ( player.Network.Owner is { } owner && ProfileReady( owner ) ) return false;
		player.GameObject.Destroy();
		return true;
	}

	/// <summary>Roleplay ticks, driven by <see cref="DarkRPNext.DrnServerTicks"/>.</summary>
	internal void AdvanceRoleplay()
	{
		if ( !OwnsActiveScene() ) return;
		AdvanceResend();
		AdvancePoll();
		AdvanceNeeds();
		AdvanceActivity();
		AdvanceInventoryDiscard();
		HookBusinessDuty();
		AdvanceCustodyWeapons();
		AdvanceJobUniforms();
		AdvanceJournalVerifier();
		AdvanceProcessing();
		ReconcileJobs();
		ClearRetiredCourierGuides();
	}

	// True while Medical revives this player at their body (GameManager.ReviveSpawn.Server.cs); compiled away without it.
	partial void ReviveAtBody( Connection owner, ref bool revive );

	// Custody (GameManager.CustodyHold.Server.cs): spawn in the cell, and no weapons while detained; compiled away without it.
	partial void CustodySpawnAt( Connection owner, ref bool placed, ref Transform location );
	partial void AdvanceCustodyWeapons();
	// Required job uniforms (Modules/Characters/Server/GameManager.JobUniform.Server.cs).
	partial void AdvanceJobUniforms();
	// Journal rolling verifier (GameManager.JournalVerifier.Server.cs, D-78).
	partial void AdvanceJournalVerifier();
	// Processing (Modules/Production/Server/GameManager.Processing.Server.cs, P-11).
	partial void AdvanceProcessing();

	// Business duty switches the role's job (GameManager.BusinessDuty.Server.cs); compiled away without it.
	partial void HookBusinessDuty();
}

namespace DarkRPNext
{
	/// <summary>Drives the roleplay ticks on the dedicated host. Our own system, so Sandbox needs no hook.</summary>
	internal sealed class DrnServerTicks : GameObjectSystem
	{
		public DrnServerTicks( Scene scene ) : base( scene )
		{
			if ( !Application.IsDedicatedServer ) return;
			Listen( Stage.StartUpdate, 0, () =>
			{
				if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceRoleplay();
			}, "Roleplay ticks" );
		}
	}
}
