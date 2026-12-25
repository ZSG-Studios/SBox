#if SANDBOX
using DarkRPNext;

[Title( "Keys" ), Icon( "key" )]
public sealed class DowntownKeys : BaseSandboxWeapon
{
	public DowntownKeys()
	{
		UsesAmmo = false;
		AttackDamageTags = [];
	}

	protected override void OnControl()
	{
#if !SERVER
		var primary = Input.Pressed( "attack1" );
		var secondary = Input.Pressed( "attack2" );
		var knock = Input.Pressed( "reload" );
		if ( !primary && !secondary && !knock ) return;
		var player = Player.FindLocalPlayer();
		if ( !player.IsValid() ) return;
		var eye = player.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110 )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || !hit.GameObject.IsValid() ) return;
		if ( knock && hit.GameObject.GetComponent<DowntownDoor>() is { } knockingDoor )
			knockingDoor.Knock();
		else if ( hit.GameObject.GetComponent<PropertyDoorInteraction>() is { } property && !knock )
			property.RequestLockState( primary );
		else if ( hit.GameObject.GetComponent<DowntownDoor>() is { } door && !knock )
			door.UseKeys( primary );
#endif
	}
}
#endif

namespace DarkRPNext
{
	internal sealed partial class DowntownOverlay : Global.IPlayerEvents
	{
		void Global.IPlayerEvents.OnPlayerSpawned( Player player )
		{
			if ( CurrentMap() is { } map ) _ = GiveKeysAfterLoadout( player, map );
		}

		partial void GiveKeysToSpawned( MapInstance map )
		{
			foreach ( var player in Scene.GetAllComponents<Player>().ToList() ) _ = GiveKeysAfterLoadout( player, map );
		}

		private const string KeysPrefab = "darkrp/property/downtown/keys.prefab";

		private async Task GiveKeysAfterLoadout( Player player, MapInstance map )
		{
			// Let the engine restore the saved loadout (one yield), Equipment grant owned weapons (two) and the starting
			// loadout guard run (four) first, so Keys always end up in the hands even if a check removed them.
			for ( var i = 0; i < 6; i++ ) await Task.Yield();
			if ( !player.IsValid() || player.Scene != Scene || CurrentMap() != map ||
				player.Network.Owner is not { IsActive: true } owner ||
				player.GetComponent<PlayerInventory>() is not { } inventory ||
				!inventory.Weapons.Any() || inventory.Weapons.Any( x => x is DowntownKeys ) ||
				inventory.MaxSlots <= 2 || inventory.GetSlot( 2 ).IsValid() ) return;

			// A prefab instance, so Sandbox's Re-equip Last records this prefab's path (not the player's) and can
			// restore Keys on respawn; when it does, the inventory check above skips this.
			var root = GameObject.Clone( KeysPrefab, new CloneConfig { StartEnabled = false } );
			if ( !root.IsValid() ) return;
			root.Flags |= GameObjectFlags.NotSaved;
			if ( root.GetComponent<DowntownKeys>( true ) is not { } keys ) // the clone is still disabled here
			{
				root.Destroy();
				return;
			}
			keys.DisplayName = "Keys";
			keys.PreferredSlot = 2;
			if ( root.NetworkSpawn( true, owner ) )
			{
				inventory.Add( keys, 2 );
				if ( inventory.Weapons.Contains( keys ) ) return;
			}
			if ( root.IsValid() ) root.Destroy();
		}
	}
}
