#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;
using Sandbox;

namespace CityExamples;

/// <summary>TryAttach owns temporary markers only. Supply four trusted collider objects in the named order.</summary>
internal sealed partial class ClockLaneDoors : IDisposable
{
	private const string MapId = "drn.old-town";
	private readonly List<PropertyDoorMarker> added = new( 4 );
	private bool disposing;

	private ClockLaneDoors() { }

	internal static bool TryAttach( Scene scene, GameObject loftStair, GameObject loftBalcony,
		GameObject studioFront, GameObject studioYard, out IDisposable registration )
	{
		registration = null;
		var fixture = new ClockLaneDoors();
		try
		{
			var map = CurrentMap( scene );
			if ( map is null ) return false;
			var root = map.GameObject;
			var doors = new[] { loftStair, loftBalcony, studioFront, studioYard };
			var keys = new[] { "loft_stair", "loft_balcony", "studio_front", "studio_yard" };

			bool Current() => CurrentMap( scene ) == map && map.GameObject == root
				&& doors.All( door => door.IsValid() && !door.IsDestroyed && door.Active && door.Scene == scene
					&& door != root && root.IsDescendant( door ) );

			if ( !Current() || doors.Distinct().Count() != doors.Length
				|| doors.Any( door => door.GetComponents<PropertyDoorMarker>( true ).Any() )
				|| scene.GetAllComponents<PropertyDoorMarker>().Any( m => m.IsValid() && m.Active )
				|| !PropertyGroupCatalog.TryDiscover( out var catalog, out _ )
				|| !catalog.TryBindDoors( MapId, keys, out _, out _ ) ) return false;

			for ( int i = 0; i < keys.Length; ++i )
			{
				var expected = i < 2 ? "clocklane.loft" : "clocklane.studio";
				if ( catalog.FindDoor( MapId, keys[i] )?.GroupId != expected ) return false;
			}

			for ( int i = 0; i < doors.Length; ++i )
			{
				if ( !Current() ) return false;
				var marker = doors[i].AddComponent<PropertyDoorMarker>( false );
				if ( !marker.IsValid() ) return false;
				fixture.added.Add( marker );
				marker.DoorKey = keys[i];
				marker.Enabled = true;
			}

			if ( !Current() || scene.GetAllComponents<PropertyDoorMarker>().Count( m => m.IsValid() && m.Active ) != doors.Length )
				return false;
			for ( int i = 0; i < doors.Length; ++i )
			{
				var marker = fixture.added[i];
				if ( !marker.IsValid() || !marker.Active || marker.GameObject != doors[i] || marker.DoorKey != keys[i]
					|| doors[i].GetComponents<PropertyDoorMarker>( true ).Count() != 1 )
					return false;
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
			if ( registration is null ) fixture.Dispose();
		}
	}

	private static MapInstance CurrentMap( Scene scene )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || !scene.IsValid()
			|| scene != Game.ActiveScene || scene.IsEditor || scene.IsDestroyed ) return null;

		var maps = scene.GetAllComponents<MapInstance>().Where( m => m.IsValid() && m.UseMapFromLaunch && m.IsLoaded )
			.Take( 2 ).ToArray();
		if ( maps.Length != 1 ) return null;
		var map = maps[0];
		return map.Active && map.Scene == scene && map.MapName == MapId && map.GameObject.IsValid()
			&& map.GameObject != scene && map.GameObject.Active && !map.GameObject.IsDestroyed ? map : null;
	}

	partial void RemoveInteractions();
	partial void RefreshRemovals();

	private static void RemoveOwned( Component component )
	{
		try
		{
			if ( component.IsValid() ) component.Destroy();
		}
		catch ( Exception )
		{
			// A teardown callback on one target must not strand the others.
			Log.Warning( "ClockLane component removal interrupted. Verify the fixture before reuse." );
		}
	}

	public void Dispose()
	{
		if ( disposing ) return;
		disposing = true;
		try
		{
			RemoveInteractions();
			foreach ( var marker in added ) RemoveOwned( marker );
			RefreshRemovals();
			added.Clear();
		}
		finally
		{
			disposing = false;
		}
	}
}
#endif
