#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext;

/// <summary>One local hotbar's display order. Never moves inventory items.</summary>
public sealed class DrnSlotOrder
{
	private readonly int[] sources;

	public DrnSlotOrder( int count )
	{
		if ( count < 0 ) throw new ArgumentOutOfRangeException( nameof( count ) );
		sources = new int[count];
		for ( var i = 0; i < count; i++ ) sources[i] = i;
	}

	/// <summary>Zero-based inventory slot, or -1 for an invalid display position.</summary>
	public int SourceAt( int display ) =>
		display >= 0 && display < sources.Length ? sources[display] : -1;

	public bool TrySwap( int a, int b )
	{
		if ( a == b || SourceAt( a ) < 0 || SourceAt( b ) < 0 ) return false;
		(sources[a], sources[b]) = (sources[b], sources[a]);
		return true;
	}

	/// <summary>True when a switch was requested. The inventory retains the final veto.</summary>
	public bool TrySelect( PlayerInventory inventory, int display )
	{
		var source = SourceAt( display );
		var local = Connection.Local;
		if ( source < 0 || local is null || !CurrentOwner( inventory, local, source ) ) return false;

		var weapon = inventory.GetSlot( source );
		bool CurrentWeapon() => weapon.IsValid() && !weapon.GameObject.IsDestroyed &&
			ReferenceEquals( weapon.Inventory, inventory ) && weapon.Slot == source &&
			!ReferenceEquals( weapon, inventory.ActiveWeapon );

		if ( !CurrentWeapon() || !inventory.CanSwitchTo( weapon ) ) return false;

		// Addons can change the inventory or retire the pawn during the cancellable query.
		if ( SourceAt( display ) != source || !CurrentOwner( inventory, local, source ) ||
			!CurrentWeapon() || !ReferenceEquals( inventory.GetSlot( source ), weapon ) ) return false;

		inventory.SwitchWeapon( weapon );
		return true;
	}

	private static bool CurrentOwner( PlayerInventory inventory, Connection local, int source )
	{
		if ( !ReferenceEquals( Connection.Local, local ) || local.Id == Guid.Empty ||
			!Networking.IsActive || Game.IsOnMenu || Game.IsMainMenuVisible ||
			!DarkRPNext.Client.CityOverlay.HasLiveRecipient( GameManager.Current, local.Id ) ||
			SpawnMenuHost.IsOpen || Inventory.IsOpen || !inventory.IsValid() ||
			!inventory.Active || !inventory.Network.IsOwner || source >= inventory.MaxSlots ||
			!ReferenceEquals( inventory.Network.Owner, local ) ) return false;

		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Active && player.IsLocalPlayer && player.Health > 0 &&
			!player.GameObject.IsDestroyed && player.Scene == Game.ActiveScene &&
			ReferenceEquals( player.Network.Owner, local ) && ReferenceEquals( inventory.Player, player ) &&
			ReferenceEquals( player.GetComponent<PlayerInventory>(), inventory );
	}
}
#endif
