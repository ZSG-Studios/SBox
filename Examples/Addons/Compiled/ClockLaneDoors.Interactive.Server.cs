#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;
using DarkRPNext.Api;
using Sandbox;
using Door = Sandbox.Mapping.Door;

namespace CityExamples;

internal sealed partial class ClockLaneDoors
{
	private readonly List<PropertyDoorInteraction> interactions = new( 4 );
	private readonly List<(GameObject Root, Component Item)> published = new( 8 );

	/// <summary>
	/// Read each title permission for the current marked door when drawing controls.
	/// Owners may have both. Neither result grants access or guarantees a physical action.
	/// Reacquire the marker after rebinding and leave each request to the host.
	/// </summary>
	internal static (bool Use, bool Lock) ReadRights( Connection actor, PropertyDoorMarker marker )
	{
		if ( !marker.IsValid() || !marker.Active ) return default;
		var target = marker.GameObject;
		if ( !target.IsValid() || !target.Active || target.IsDestroyed
			|| !target.GetComponents<PropertyDoorMarker>( true ).SequenceEqual( new[] { marker } ) )
			return default;

		return (Rp.Property.CanUse( actor, target ), Rp.Property.CanLock( actor, target ));
	}

	partial void RemoveInteractions()
	{
		foreach ( var interaction in interactions ) RemoveOwned( interaction );
		interactions.Clear();
	}

	partial void RefreshRemovals()
	{
		// Refresh a destroyed component through its original network root to send its removal.
		foreach ( var (root, item) in published )
		{
			try
			{
				if ( Networking.IsActive && Networking.IsHost && root.IsValid() && root.IsNetworkRoot
					&& root.Scene == Game.ActiveScene && Connection.Local?.CanRefreshObjects == true )
					root.Network.Refresh( item );
			}
			catch ( Exception )
			{
				Log.Warning( "ClockLane client cleanup interrupted. Verify the networked door." );
			}
		}
		published.Clear();
	}

	private static GameObject ReplicatedRoot( GameObject target )
	{
		if ( !target.IsValid() || !target.Network.Active ) return null;
		for ( var node = target; node.IsValid() && node is not Scene; node = node.Parent )
		{
			if ( node.NetworkMode == NetworkMode.Never || (node.Flags & GameObjectFlags.NotNetworked) != 0 ) return null;
			if ( node.IsNetworkRoot ) return node;
		}
		return null;
	}

	/// <summary>
	/// Optional companion to TryAttach. Author one active, unlocked, unlinked native Door per
	/// target and disable IsUsable before setup. Call explicitly on the dedicated game thread.
	/// Use already spawned network objects or their replicated descendants on the active host.
	/// Dispose before map teardown. Refresh sends changes but does not acknowledge client receipt.
	/// This fixture never presses a door or changes native settings, titles or permissions.
	/// </summary>
	internal static bool TryAttachInteractive( Scene scene, GameObject loftStair, GameObject loftBalcony,
		GameObject studioFront, GameObject studioYard, out IDisposable registration )
		=> TryInstall( scene, loftStair, loftBalcony, studioFront, studioYard, false, out registration );

	/// <summary>
	/// Explicit reinstall after disposal. Also accepts closed locked doors under host control.
	/// Refresh property bindings after success. Unlocking still requires a separate authorized request.
	/// </summary>
	internal static bool TryReattachWithLocks( Scene scene, GameObject loftStair, GameObject loftBalcony,
		GameObject studioFront, GameObject studioYard, out IDisposable registration )
		=> TryInstall( scene, loftStair, loftBalcony, studioFront, studioYard, true, out registration );

	private static bool TryInstall( Scene scene, GameObject loftStair, GameObject loftBalcony,
		GameObject studioFront, GameObject studioYard, bool allowLocked, out IDisposable registration )
	{
		bool Eligible( Door door ) => !door.IsLocked
			|| (allowLocked && !door.IsProxy && door.State == Door.DoorState.Closed);

		registration = null;
		IDisposable markers = null;
		try
		{
			var map = CurrentMap( scene );
			if ( map is null ) return false;
			var root = map.GameObject;
			var targets = new[] { loftStair, loftBalcony, studioFront, studioYard };
			var doors = new Door[targets.Length];
			var roots = targets.Select( ReplicatedRoot ).ToArray();
			bool Current() => Networking.IsActive && Connection.Local?.CanRefreshObjects == true
				&& CurrentMap( scene ) == map && map.GameObject == root
				&& targets.Select( ReplicatedRoot ).SequenceEqual( roots )
				&& targets.All( target => target.Active && target.Scene == scene && root.IsDescendant( target ) );
			if ( roots.Any( r => !r.IsValid() ) || !Current() ) return false;
			for ( int i = 0; i < targets.Length; i++ )
			{
				var target = targets[i];
				if ( !target.IsValid() || target.Scene != scene ) return false;
				var presses = target.GetComponents<Component>( true ).OfType<Component.IPressable>().Take( 2 ).ToArray();
				if ( presses.Length != 1 || presses[0] is not Door door || !door.IsValid()
					|| !door.Active || door.IsUsable || !Eligible( door ) || door.LinkedDoor is not null ) return false;
				doors[i] = door;
			}

			if ( !TryAttach( scene, loftStair, loftBalcony, studioFront, studioYard, out markers ) ) return false;
			var fixture = (ClockLaneDoors)markers;
			var keys = fixture.added.Select( marker => marker.DoorKey ).ToArray();
			foreach ( var target in targets )
			{
				if ( !Current() ) return false;
				var interaction = target.AddComponent<PropertyDoorInteraction>( false );
				if ( !interaction.IsValid() ) return false;
				fixture.interactions.Add( interaction );
				interaction.Enabled = true;
			}

			bool Matched()
			{
				if ( !Current() ) return false;
				for ( int i = 0; i < targets.Length; i++ )
				{
					var interaction = fixture.interactions[i];
					if ( !interaction.IsValid() || !interaction.TryResolveHostLockDoor( out var door, out var marker )
						|| door != doors[i] || !Eligible( door ) || marker != fixture.added[i] || marker.DoorKey != keys[i]
						|| door.GameObject != targets[i] ) return false;
				}
				return true;
			}

			if ( !Matched() ) return false;
			for ( int i = 0; i < targets.Length; i++ )
			{
				foreach ( var item in new Component[] { fixture.added[i], fixture.interactions[i] } )
				{
					fixture.published.Add( (roots[i], item) );
					roots[i].Network.Refresh( item );
					if ( !Matched() ) return false;
				}
			}
			registration = fixture;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
		finally
		{
			if ( registration is null ) markers?.Dispose();
		}
	}
}
#endif
