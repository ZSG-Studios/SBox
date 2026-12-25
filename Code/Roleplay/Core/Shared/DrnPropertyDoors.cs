using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

/// <summary>One active marker and the group door it binds.</summary>
internal readonly record struct PropertyMarkerBinding( PropertyDoorMarker Marker, PropertyDoorBinding Door );

/// <summary>
/// Matches active door markers to one map's property groups. Real conflicts reject everything: the same key on two
/// markers, or two markers on one object. A marker with no group on the map (e.g. a group whose compiled file is missing)
/// is skipped with a warning naming it, and the matched groups still bind (Release Audit decision via Addons). A group binds only when every one of
/// its door keys has a marker; a group missing one (a runtime door that could not install) is skipped, so it is
/// neither usable as property nor for sale, and the rest of the map still binds.
/// </summary>
internal static class PropertyDoorBinder
{
	internal static bool TryBind( PropertyGroupCatalog catalog, string mapId, IReadOnlyList<PropertyDoorMarker> markers,
		out List<PropertyMarkerBinding> bound, out List<string> skipped, out string error )
	{
		bound = new List<PropertyMarkerBinding>();
		skipped = new List<string>();
		error = "Expected a catalog, a map ID and markers.";
		if ( catalog is null || string.IsNullOrEmpty( mapId ) || markers is null ) return false;

		var byKey = new Dictionary<string, PropertyDoorMarker>( StringComparer.Ordinal );
		var objects = new HashSet<GameObject>();
		foreach ( var marker in markers.OrderBy( m => m.DoorKey, StringComparer.Ordinal ) )
		{
			var key = marker.DoorKey ?? string.Empty;
			if ( !byKey.TryAdd( key, marker ) )
			{
				error = $"Duplicate property door marker {key} on {mapId}.";
				return false;
			}
			if ( !objects.Add( marker.GameObject ) )
			{
				error = $"Two property door markers on one object ({key}) on {mapId}.";
				return false;
			}
			if ( catalog.FindDoor( mapId, key ) is null )
				skipped.Add( $"marker {key} (no property group on {mapId})" );
		}

		foreach ( var group in catalog.Groups )
		{
			if ( group.MapId != mapId ) continue;
			var missing = group.DoorKeys.FirstOrDefault( key => !byKey.ContainsKey( key ) );
			if ( missing is not null )
			{
				skipped.Add( $"{group.GroupId} (no marker {missing})" );
				continue;
			}
			foreach ( var key in group.DoorKeys )
				bound.Add( new PropertyMarkerBinding( byKey[key], new PropertyDoorBinding( key, group ) ) );
		}
		error = null;
		return true;
	}
}

/// <summary>
/// Host-only property door API for modules that spawn their own doors (Downtown). Compiles in both builds: on a
/// dedicated host it reads the real bindings and titles; in the editor dev session (<see cref="DrnDevSession.Active"/>)
/// it answers from a dev stand-in (<c>rp_dev_property_own</c>). Everywhere else it does nothing and answers false.
/// </summary>
internal static class DrnPropertyDoors
{
	internal static IReadOnlyList<DrnPropertySummary> Summaries( Scene scene )
	{
		if ( !Live( scene ) ) return Array.Empty<DrnPropertySummary>();
#if !SERVER
		if ( DrnDevSession.Active ) return DevPropertyDoors.Summaries( scene );
#endif
		var rows = new List<DrnPropertySummary>();
		var keys = new HashSet<string>( StringComparer.Ordinal );
		var roots = new HashSet<GameObject>();
		foreach ( var marker in scene.GetAllComponents<PropertyDoorMarker>() )
		{
			if ( !marker.IsValid() || !marker.Active ) continue;
			var target = marker.GameObject;
			if ( !target.IsValid() || target.IsDestroyed || !target.Active || target.Scene != scene ) continue;
			if ( !keys.Add( marker.DoorKey ) || !roots.Add( target ) ) return Array.Empty<DrnPropertySummary>();
			if ( string.IsNullOrWhiteSpace( marker.DoorKey ) ) continue;
			var native = target.Components.GetAll<PropertyDoorInteraction>().Take( 2 ).ToArray();
			var status = target.Components.GetAll<DrnPropertyDoorStatus>().Take( 2 ).ToArray();
			if ( native.Length + status.Length != 1 ) continue;
			if ( native.Length == 1 && native[0].Active )
			{
				var source = native[0];
				rows.Add( new( target, marker.DoorKey, "", source.Ownership, source.OwnerName, source.OwnerSteamId,
					source.PropertyTitle, source.Price, source.Locked ) );
			}
			else if ( status.Length == 1 && status[0].Active )
			{
				var source = status[0];
				rows.Add( new( target, marker.DoorKey, source.GroupId, source.Ownership, source.OwnerName,
					source.OwnerSteamId, source.PropertyTitle, source.Price, source.Locked ) );
			}
		}
		return rows;
	}

	internal static bool TryGetSummary( GameObject target, out DrnPropertySummary summary )
	{
		summary = null;
		if ( !target.IsValid() || target.IsDestroyed || !target.Active ) return false;
		summary = Summaries( target.Scene ).FirstOrDefault( row => row.GameObject == target );
		return summary is not null;
	}

	internal static bool Live( Scene scene ) => scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor &&
		scene == Game.ActiveScene && !Game.IsOnMenu;

	/// <summary>Rebind door markers now. Call after runtime doors install and after they are removed or rolled back.</summary>
	internal static void RequestRefresh( Scene scene )
	{
		if ( !scene.IsValid() || scene.IsEditor || Game.IsOnMenu || !Networking.IsHost ) return;
#if SERVER
		if ( Application.IsDedicatedServer ) PropertyBindings.Get( scene )?.RefreshNow();
#else
		if ( DrnDevSession.Active ) DevPropertyDoors.Refresh( scene );
#endif
	}

	/// <summary>
	/// True when <paramref name="doorObject"/> (the object carrying the <see cref="PropertyDoorMarker"/>) is a bound
	/// property door whose title could be read. The outs are this caller's rights: the owner, or a co-owner with that
	/// grant. False means a public door: both outs false. Ask on every request; never cache the answer.
	/// </summary>
	internal static bool TryGetDoorRights( Scene scene, Connection caller, GameObject doorObject, out bool canUse, out bool canLock )
	{
		canUse = canLock = false;
		if ( !scene.IsValid() || scene.IsEditor || Game.IsOnMenu || !Networking.IsHost || caller is null
			|| !doorObject.IsValid() || doorObject.IsDestroyed || doorObject.Scene != scene ) return false;
#if SERVER
		if ( !Application.IsDedicatedServer || scene != Game.ActiveScene || PropertyTitleLookup.Get( scene ) is not { } lookup
			|| lookup.Lookup( doorObject, out var title ) != PropertyLookupStatus.Found ) return false;
		canUse = DarkRPNext.Api.Rp.Property.CanUse( caller, doorObject );
		canLock = DarkRPNext.Api.Rp.Property.CanLock( caller, doorObject );
		// Anyone holding a role at the business on these premises (owner, head, Mayor for a department, any member) may
		// use and lock its doors (Business 3db6bc8).
		if ( (!canUse || !canLock) && Businesses.HasPremisesAccess( caller, title.Door.Group.GroupId ) ) canUse = canLock = true;
		// The owner's party or a player they gave the Doors permission (Docs/Parties.md) may use and lock the doors like a
		// co-owner; never grant, sell or transfer. One check here serves Property and Downtown doors. City-locked doors
		// (custody cells) are refused before this runs.
		if ( (!canUse || !canLock) && title.Title?.Owner is long owner && owner > 0 && owner != caller.SteamId.Value
			&& DrnParties.Allows( owner, caller.SteamId.Value, DrnPartyPermission.Doors ) ) canUse = canLock = true;
		GameManager.Current?.RoomDoorRights( caller, title.Door.Group.GroupId, title.Door.DoorKey, ref canUse, ref canLock );
		return true;
#else
		return DrnDevSession.Active && DevPropertyDoors.TryGetRights( scene, caller, doorObject, out canUse, out canLock );
#endif
	}

	/// <summary>
	/// The SteamID64 of a group's owner; 0 when no player owns it (vacant, or city property). False when unknown: the
	/// group is not bound on this map, has no title yet, or titles are unavailable.
	/// </summary>
	internal static bool TryGetOwner( Scene scene, string mapId, string groupId, out long owner )
	{
		owner = 0;
		if ( !scene.IsValid() || scene.IsEditor || Game.IsOnMenu || !Networking.IsHost
			|| string.IsNullOrEmpty( mapId ) || string.IsNullOrEmpty( groupId ) ) return false;
#if SERVER
		return Application.IsDedicatedServer && scene == Game.ActiveScene
			&& PropertyTitleLookup.Get( scene ) is { } lookup && lookup.TryGetOwner( mapId, groupId, out owner );
#else
		return DrnDevSession.Active && DevPropertyDoors.TryGetOwner( scene, mapId, groupId, out owner );
#endif
	}

	/// <summary>
	/// True when someone still holds keys to a group: a player owns its title, or a business or city department sits on it
	/// as premises (its staff keep their door rights through <see cref="TryGetDoorRights"/>). False for a vacant group and
	/// when unknown, so "not held" never comes from a failed read alone: check <see cref="TryGetOwner"/> first if needed.
	/// </summary>
	internal static bool IsHeld( Scene scene, string mapId, string groupId )
	{
		if ( TryGetOwner( scene, mapId, groupId, out var owner ) && owner != 0 ) return true;
#if SERVER
		return Application.IsDedicatedServer && Businesses.ForPremises( groupId ) is not null;
#else
		return false;
#endif
	}
}

#if !SERVER
/// <summary>Editor dev session stand-in for property doors: same markers and catalog, ownership from a dev set.</summary>
public static class DevPropertyDoors
{
	private static Scene boundScene;
	private static string boundMap;
	private static MapInstance boundInstance;
	private static Dictionary<GameObject, PropertyMarkerBinding> doors = new();
	private static readonly HashSet<string> owned = new( StringComparer.Ordinal );

	// Mirror the shipped Downtown defaults only in the editor. Dedicated prices and titles are host publications.
	internal static int Price( string groupId ) => groupId switch
	{
		"downtown.bldg_001" => 4000,
		"downtown.bldg_013" or "downtown.bldg_033" or "downtown.bldg_054" => 6500,
		"downtown.bldg_021" => 9000,
		"downtown.bldg_p410" or "downtown.bldg_p373" => 12000,
		_ => (groupId?.StartsWith( "downtown.trade_", StringComparison.Ordinal ) == true
			|| groupId?.StartsWith( "downtown.block_", StringComparison.Ordinal ) == true) &&
			DowntownBuildings.TryGet( groupId, out _ ) ? DowntownBuildings.TradePrice( groupId ) : 0
	};

	internal static IReadOnlyList<DrnPropertySummary> Summaries( Scene scene )
	{
		if ( !DrnDevSession.Active || !DrnPropertyDoors.Live( scene ) || Connection.Local is not { } local )
			return Array.Empty<DrnPropertySummary>();
		if ( !Current( scene ) ) Refresh( scene );
		if ( !Current( scene ) ) return Array.Empty<DrnPropertySummary>();
		var maps = scene.GetAllComponents<MapInstance>().Where( m => m.IsValid() && m.Active && m.IsLoaded ).Take( 2 ).ToArray();
		if ( maps.Length != 1 || maps[0] != boundInstance || maps[0].MapName?.Trim().ToLowerInvariant() != boundMap )
			return Array.Empty<DrnPropertySummary>();
		var keys = new HashSet<string>( StringComparer.Ordinal );
		var roots = new HashSet<GameObject>();
		var rows = new List<DrnPropertySummary>();
		foreach ( var marker in scene.GetAllComponents<PropertyDoorMarker>() )
		{
			if ( !marker.IsValid() || !marker.Active ) continue;
			var target = marker.GameObject;
			if ( !target.IsValid() || target.IsDestroyed || !target.Active || target.Scene != scene ) continue;
			if ( !keys.Add( marker.DoorKey ) || !roots.Add( target ) ) return Array.Empty<DrnPropertySummary>();
			if ( !doors.TryGetValue( target, out var entry ) || entry.Marker != marker ||
				entry.Door.DoorKey != marker.DoorKey ) continue;
			var group = entry.Door.Group;
			var mine = owned.Contains( group.GroupId );
			var price = boundMap == DowntownOpenings.MapId ? Price( group.GroupId ) : 0;
			var leaves = target.Components.GetAll<DowntownDoor>().Take( 2 ).ToArray();
			var native = target.Components.GetAll<PropertyDoorInteraction>().Take( 2 ).ToArray();
			if ( leaves.Length + native.Length != 1 ) continue;
			var locked = leaves.Length == 1 ? leaves[0].IsLocked : native[0].Locked;
			rows.Add( new( target, marker.DoorKey, group.GroupId, mine ? PropertyDoorOwnership.Owned :
				price > 0 ? PropertyDoorOwnership.ForSale : PropertyDoorOwnership.Unknown,
				mine ? local.DisplayName : "", mine ? (long)local.SteamId : 0, group.Title, mine ? 0 : price, locked ) );
		}
		return rows.GroupBy( row => row.GroupId ).Where( group =>
			group.Count() == doors[group.First().GameObject].Door.Group.DoorKeys.Count ).SelectMany( group => group ).ToArray();
	}

	internal static bool SetOwned( Scene scene, string groupId, bool value )
	{
		if ( string.IsNullOrEmpty( groupId ) || !Summaries( scene ).Any( row => row.GroupId == groupId &&
			(value ? row.Ownership == PropertyDoorOwnership.ForSale && row.Price > 0 :
				row.Ownership == PropertyDoorOwnership.Owned) ) ) return false;
		return value ? owned.Add( groupId ) : owned.Remove( groupId );
	}

	internal static void Refresh( Scene scene )
	{
		doors = new();
		boundScene = null;
		boundMap = null;
		boundInstance = null;
		var maps = scene.GetAllComponents<MapInstance>().Where( m => m.IsValid() && m.Active && m.IsLoaded ).Take( 2 ).ToArray();
		var map = maps.Length == 1 ? maps[0].MapName?.Trim().ToLowerInvariant() : null;
		if ( string.IsNullOrEmpty( map ) )
		{
			Log.Info( "Dev property refresh: no single loaded map; no doors bound." );
			return;
		}
		if ( !PropertyGroupCatalog.TryDiscover( out var catalog, out var discoverError ) )
		{
			Log.Warning( $"Dev property refresh: property groups rejected. {discoverError}" );
			return;
		}
		var markers = scene.GetAllComponents<PropertyDoorMarker>().Where( m => m.IsValid() && m.Active ).ToArray();
		if ( !PropertyDoorBinder.TryBind( catalog, map, markers, out var bound, out var skipped, out var error ) )
		{
			Log.Warning( $"Dev property refresh rejected on {map}. {error}" );
			return;
		}
		boundScene = scene;
		boundMap = map;
		boundInstance = maps[0];
		doors = bound.ToDictionary( b => b.Marker.GameObject );
		foreach ( var line in skipped ) Log.Info( $"Dev property refresh: skipped {line}." );
		Log.Info( $"Dev property refresh: bound {doors.Count} doors on {map}." );
	}

	private static bool Current( Scene scene ) => DrnDevSession.Active && scene == boundScene && boundMap is not null &&
		boundInstance.IsValid() && boundInstance.Active && boundInstance.IsLoaded && boundInstance.Scene == scene;

	internal static bool TryGetRights( Scene scene, Connection caller, GameObject door, out bool canUse, out bool canLock )
	{
		canUse = canLock = false;
		if ( !Current( scene ) || !doors.TryGetValue( door, out var entry ) || !entry.Marker.IsValid() || !entry.Marker.Active
			|| entry.Marker.GameObject != door || entry.Marker.DoorKey != entry.Door.DoorKey ) return false;
		canUse = canLock = caller == Connection.Local && owned.Contains( entry.Door.Group.GroupId );
		return true;
	}

	internal static bool TryGetOwner( Scene scene, string mapId, string groupId, out long owner )
	{
		owner = 0;
		if ( !Current( scene ) || mapId.Trim().ToLowerInvariant() != boundMap
			|| !doors.Values.Any( d => d.Door.Group.GroupId == groupId ) ) return false;
		if ( owned.Contains( groupId ) ) owner = Connection.Local is { } local ? (long)local.SteamId : 0;
		return true;
	}

	[ConCmd( "rp_dev_property_own", Help = "Editor dev session: rp_dev_property_own <groupId> <0|1> makes the editor pawn own a bound property group, or no arguments to list." )]
	public static void DevOwn( string groupId = "", string value = "1" )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_property_own needs the editor dev session (rp_dev_session 1)." ); return; }
		if ( string.IsNullOrEmpty( groupId ) )
		{
			var groups = doors.Values.Select( d => d.Door.Group.GroupId ).Distinct().OrderBy( x => x, StringComparer.Ordinal );
			Log.Info( $"Dev property groups on {boundMap ?? "(none)"}: " + string.Join( ", ", groups.Select( g => owned.Contains( g ) ? g + " (owned)" : g ) ) );
			return;
		}
		if ( value is "1" or "on" or "true" ) owned.Add( groupId ); else owned.Remove( groupId );
		Log.Info( $"Dev property {groupId}: {(owned.Contains( groupId ) ? "owned by the editor pawn" : "vacant")}." );
	}

	/// <summary>Drops a removed scene's bindings, so these statics never keep it in memory.</summary>
	internal static void Forget( Scene scene )
	{
		if ( !ReferenceEquals( boundScene, scene ) ) return;
		doors = new();
		boundScene = null;
		boundMap = null;
		boundInstance = null;
	}
}

internal sealed class DevPropertyDoorsCleanup : GameObjectSystem
{
	public DevPropertyDoorsCleanup( Scene scene ) : base( scene ) { }

	public override void Dispose()
	{
		DevPropertyDoors.Forget( Scene );
		base.Dispose();
	}
}
#endif
