using DrnDoorProbe;

// Server v2 ee9a55c: property doors bind per group. PropertyDoorBinder (Core/Shared/DrnPropertyDoors.cs) is compiled
// unchanged into the DrnDoorProbe namespace over small catalog and marker stand-ins (Property.csproj DoorBinder.g.cs).
// Authoring errors still reject the whole map; a group missing a marker (a runtime door that did not install) is
// skipped, so it is neither usable nor for sale, and the rest of the map binds. The host-only API around it
// (RequestRefresh, TryGetDoorRights, TryGetOwner) and the owner read are pinned from source.
static class DoorBindingChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var shop = new PropertyGroupDefinition( "rp_downtown", "drn.shop", ["shop_front", "shop_back"] );
		var flat = new PropertyGroupDefinition( "rp_downtown", "drn.flat", ["flat_door"] );
		var other = new PropertyGroupDefinition( "rp_harbour", "drn.dock", ["dock_gate"] );
		var catalog = new PropertyGroupCatalog( shop, flat, other );
		PropertyDoorMarker Marker( string key ) => new() { DoorKey = key, GameObject = new GameObject() };

		var all = new[] { Marker( "flat_door" ), Marker( "shop_back" ), Marker( "shop_front" ) };
		check( PropertyDoorBinder.TryBind( catalog, "rp_downtown", all, out var bound, out var skipped, out var error )
			&& error is null && skipped.Count == 0 && bound.Count == 3
			&& bound.All( b => b.Marker.DoorKey == b.Door.DoorKey && b.Door.Group.DoorKeys.Contains( b.Door.DoorKey ) ),
			"every key marked: all groups bind, each marker to its own key and group" );
		check( bound.Count( b => b.Door.Group == shop ) == 2 && bound.Count( b => b.Door.Group == flat ) == 1, "a group binds all its doors" );

		var partial = new[] { Marker( "flat_door" ), Marker( "shop_front" ) };
		check( PropertyDoorBinder.TryBind( catalog, "rp_downtown", partial, out bound, out skipped, out error ) && error is null
			&& bound.Count == 1 && bound[0].Door.Group == flat && skipped is [var line] && line.Contains( "drn.shop" ) && line.Contains( "shop_back" ),
			"a group missing a marker is skipped (named with its missing key); the rest of the map still binds" );
		check( PropertyDoorBinder.TryBind( catalog, "rp_downtown", [], out bound, out skipped, out _ ) && bound.Count == 0 && skipped.Count == 2,
			"no markers at all: every group on the map is skipped, nothing is usable or for sale" );
		check( PropertyDoorBinder.TryBind( catalog, "rp_harbour", [Marker( "dock_gate" )], out bound, out skipped, out _ )
			&& bound is [{ Door.Group: var dock }] && dock == other && skipped.Count == 0, "only this map's groups take part" );

		// Server 38ae070 (Release Audit decision via Addons): an unmatched marker is skipped with a warning; the rest still binds.
		check( PropertyDoorBinder.TryBind( catalog, "rp_downtown", [.. all, Marker( "attic" )], out bound, out skipped, out error )
			&& error is null && bound.Count == 3 && skipped is [var attic] && attic == "marker attic (no property group on rp_downtown)",
			"a marker key with no group on the map is skipped and named; every matched group still binds" );
		check( !PropertyDoorBinder.TryBind( catalog, "rp_downtown", [.. all, Marker( "flat_door" )], out bound, out _, out error )
			&& error.Contains( "Duplicate" ) && bound.Count == 0, "the same key on two markers rejects everything" );
		var shared = new GameObject();
		check( !PropertyDoorBinder.TryBind( catalog, "rp_downtown",
				[new PropertyDoorMarker { DoorKey = "shop_front", GameObject = shared }, new PropertyDoorMarker { DoorKey = "shop_back", GameObject = shared }, Marker( "flat_door" )],
				out bound, out _, out error ) && error.Contains( "one object" ) && bound.Count == 0, "two markers on one object reject everything" );
		check( PropertyDoorBinder.TryBind( catalog, "rp_downtown", [.. partial, Marker( "dock_gate" )], out bound, out skipped, out error ) && error is null
			&& bound is [{ Door.Group: var still }] && still == flat && skipped.Count == 2
			&& skipped.Contains( "marker dock_gate (no property group on rp_downtown)" ) && skipped.Any( s => s.Contains( "drn.shop" ) && s.Contains( "shop_back" ) ),
			"another map's key is skipped here like any unmatched marker, alongside a group missing a marker" );
		check( !PropertyDoorBinder.TryBind( null!, "rp_downtown", all, out _, out _, out _ ) && !PropertyDoorBinder.TryBind( catalog, "", all, out _, out _, out _ )
			&& !PropertyDoorBinder.TryBind( catalog, "rp_downtown", null!, out _, out _, out _ ), "no catalog, map or marker list: refused" );

		string Source( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );
		var doors = Source( "DrnPropertyDoors.cs" );
		string Body( string text, string signature )
		{
			var start = text.IndexOf( signature, StringComparison.Ordinal );
			return start < 0 ? "" : text[start..text.IndexOf( "\n\t}", start, StringComparison.Ordinal )];
		}
		const string hostOnly = "!scene.IsValid() || scene.IsEditor || Game.IsOnMenu || !Networking.IsHost";
		var refresh = Body( doors, "internal static void RequestRefresh(" );
		check( refresh.Contains( hostOnly ) && refresh.Contains( "if ( Application.IsDedicatedServer ) PropertyBindings.Get( scene )?.RefreshNow();" )
			&& refresh.Contains( "if ( DrnDevSession.Active ) DevPropertyDoors.Refresh( scene );" ),
			"RequestRefresh: host only; the dedicated host rebinds, the editor dev session uses its stand-in" );
		var rights = Body( doors, "internal static bool TryGetDoorRights(" );
		check( rights.Contains( "canUse = canLock = false;" ) && rights.Contains( hostOnly + " || caller is null" )
			&& rights.Contains( "doorObject.Scene != scene ) return false;" )
			&& System.Text.RegularExpressions.Regex.IsMatch( rights, @"lookup\.Lookup\( doorObject, out (?:_|var title) \) != PropertyLookupStatus\.Found \) return false;" )
			&& rights.Contains( "canUse = DarkRPNext.Api.Rp.Property.CanUse( caller, doorObject );" )
			&& rights.Contains( "canLock = DarkRPNext.Api.Rp.Property.CanLock( caller, doorObject );" )
			// A role at the business on these premises (Business 3db6bc8, Server in progress) may only widen rights after a found title.
			&& (!rights.Contains( "HasPremisesAccess" ) || rights.Contains( "if ( (!canUse || !canLock) && Businesses.HasPremisesAccess( caller, title.Door.Group.GroupId ) ) canUse = canLock = true;" ))
			&& rights.Contains( "return DrnDevSession.Active && DevPropertyDoors.TryGetRights(" ),
			"TryGetDoorRights: no rights by default, host only, a found title, then the property rules or a role on the premises" );
		var owner = Body( doors, "internal static bool TryGetOwner(" );
		check( owner.Contains( "owner = 0;" ) && owner.Contains( hostOnly ) && owner.Contains( "string.IsNullOrEmpty( groupId ) ) return false;" )
			&& owner.Contains( "lookup.TryGetOwner( mapId, groupId, out owner )" ), "TryGetOwner: host only, through the title lookup" );
		var read = Source( "PropertyOwners.Server.cs" );
		check( read.Contains( "if ( !key.Valid || !bindings.IsBound( key ) || journal.Find( key ) is not { } title ) return false;" )
			&& read.Contains( "owner = title.Owner ?? 0;" ), "an owner is read only for a bound group with a title; vacant or city property is 0" );
		var bindings = Source( "PropertyBindings.Server.cs" );
		check( bindings.Contains( "if ( !PropertyDoorBinder.TryBind( catalog, id, markers, out var bindings, out skipped, out var bindError ) )" )
			&& bindings.Contains( "entries = directory.Groups.Where( boundGroups.Contains )" ) && bindings.Contains( "internal void RefreshNow() => Refresh();" ),
			"the host binds through PropertyDoorBinder, lists only bound groups for sale, and rebinds on request" );
		var markerLine = bindings.IndexOf( "if ( line.StartsWith( \"marker \", StringComparison.Ordinal ) )", StringComparison.Ordinal );
		check( markerLine > 0 && bindings.IndexOf( "Log.Warning( $\"Property door skipped on {id}: {line}.", StringComparison.Ordinal ) > markerLine
			&& bindings.Contains( "Log.Info( $\"Property group skipped on {id}: {line}." ),
			"an unmatched marker is logged as a warning naming it; a group missing a marker stays an info line" );
	}
}
