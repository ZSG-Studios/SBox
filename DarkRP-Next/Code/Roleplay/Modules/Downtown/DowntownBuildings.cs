using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

/// <summary>
/// One ownable downtown building: a property group on <see cref="DowntownOpenings.MapId"/>. <paramref name="GroupId"/>
/// names the building, never its current trade, so saved ownership survives a change of use. <paramref name="Doors"/> are
/// opening ids (pair leaves end in <c>_left</c>/<c>_right</c>); <paramref name="Entrance"/> is the main customer door.
/// </summary>
internal sealed record DowntownBuilding( string GroupId, string Title, string Entrance, IReadOnlyList<string> Doors );

/// <summary>
/// The seven authored building titles plus one title per fitted unit (<see cref="DowntownUnits"/>). Pair leaves share a title.
/// The door factory puts a PropertyDoorMarker on each member and the overlay asks Property to rebind after install.
/// Building resources live in Assets/darkrp/property/downtown; individual fitted-door definitions are generated
/// from the same authored rows used by the factory. Custody doors, city entrances and ladder hatches are excluded from sale.
/// </summary>
internal static class DowntownBuildings
{
	// Filled while TradeGroups is built, so it is declared first: static fields start in text order.
	private static readonly List<RetiredUnit> retired = new();

	private static readonly DowntownBuilding[] Existing =
	{
		Building( "downtown.bldg_013", "Spawn Corner Building", "downtown.door013", "downtown.door013", "downtown.door014" ),
		Building( "downtown.bldg_021", "Market Row Building", "downtown.door021",
			"downtown.door019", "downtown.door021", "downtown.door022", "downtown.door023", "downtown.door024" ),
		Building( "downtown.bldg_001", "West Avenue Building", "downtown.door001", "downtown.door001" ),
		Building( "downtown.bldg_054", "North Row Building", "downtown.door054", "downtown.door052", "downtown.door053", "downtown.door054" ),
		Building( "downtown.bldg_p410", "Eastside Warehouse", "downtown.pairsite410_left",
			"downtown.pairsite410_left", "downtown.pairsite410_right" ),
		Building( "downtown.bldg_033", "Plaza Lobby Building", "downtown.door033", "downtown.door033", "downtown.door034", "downtown.door035" ),
		Building( "downtown.bldg_p373", "Central Garage Building", "downtown.pairsite373_left",
			"downtown.pairsite373_left", "downtown.pairsite373_right" ),
	};

#if SANDBOX
	[field: Sandbox.SkipHotload]
#endif
	internal static IReadOnlyList<DowntownBuilding> TradeGroups { get; } = BuildTradeGroups();
#if SANDBOX
	[field: Sandbox.SkipHotload]
#endif
	internal static IReadOnlyList<DowntownBuilding> All { get; } = Array.AsReadOnly( Existing.Concat( TradeGroups ).ToArray() );

#if SANDBOX
	[Sandbox.SkipHotload]
#endif
	private static readonly Dictionary<string, DowntownBuilding> byDoor = Index();

	/// <summary>The property door key for an opening id: <c>downtown.door013</c> → <c>downtown-door013</c>.</summary>
	internal static string DoorKey( string openingId ) => openingId?.Replace( '.', '-' );

	/// <summary>The building an opening belongs to. Doors in no building stay public.</summary>
	internal static bool TryFind( string openingId, out DowntownBuilding building )
	{
		// A hotloaded host may still have the previous index until the map is rebound.
		building = null;
		return openingId is not (null or "downtown.manhole001" or "downtown.manhole002")
			&& byDoor.TryGetValue( openingId, out building );
	}

	internal static bool TryGet( string groupId, out DowntownBuilding building )
	{
		foreach ( var candidate in All )
		{
			if ( !string.Equals( candidate.GroupId, groupId, StringComparison.Ordinal ) ) continue;
			building = candidate;
			return true;
		}
		building = null;
		return false;
	}

	private static DowntownBuilding Building( string groupId, string title, string entrance, params string[] doors ) =>
		new( groupId, title, entrance, Array.AsReadOnly( doors ) );

	private static string RootId( string leaf ) => leaf.EndsWith( "_left", StringComparison.Ordinal ) ||
		leaf.EndsWith( "_right", StringComparison.Ordinal ) ? leaf[..leaf.LastIndexOf( '_' )] : leaf;

	private static IReadOnlyList<DowntownBuilding> BuildTradeGroups()
	{
		var rows = DowntownOpenings.Surveyed.Concat( DowntownOpenings.InsetSingles )
			.Concat( DowntownFit.MeasuredSingles ).Concat( DowntownFit.Cells ).Concat( DowntownSlides.Rows )
			// The upper-floor pair inside Eastside Court: part of the building, so its owner can lock it.
			.Concat( new[] { DowntownFit.PublicPair.Leaf( true ), DowntownFit.PublicPair.Leaf( false ) } )
			.Concat( DowntownFit.MeasuredPairs.SelectMany( p => new[] { p.Leaf( true ), p.Leaf( false ) } ) )
			.Concat( DowntownDoubleFrameCandidates.InsetPairs.SelectMany( f => new[]
			{
				DowntownDoubleFrameCandidates.Closed( f, f.Left ), DowntownDoubleFrameCandidates.Closed( f, f.Right )
			} ) )
			.Where( row => row.Kind == DowntownOpeningKind.Door ).ToArray();
		var roots = rows.GroupBy( row => RootId( row.Id ), StringComparer.Ordinal ).ToArray();
		if ( rows.Select( row => row.Id ).Distinct( StringComparer.Ordinal ).Count() != 287 || roots.Length != 241 )
			throw new InvalidOperationException( "Downtown trade inventory differs from the fitted door roots." );

		var existing = Existing.SelectMany( b => b.Doors ).ToHashSet( StringComparer.Ordinal );
		var protectedDoors = new HashSet<string>( StringComparer.Ordinal );
		// Public ladder hatches stay in the fitted inventory but never acquire a title.
		protectedDoors.Add( "downtown.manhole001" );
		protectedDoors.Add( "downtown.manhole002" );
		// Public services that aren't government buildings: the bank hall's three entrances and the jobs office.
		// Nobody can buy them, so nobody can lock players out of the teller or the job clerk.
		var publicServices = new HashSet<string>( StringComparer.Ordinal )
			{ "downtown.pairsite443", "downtown.pairsite450", "downtown.pairsite451", "downtown.pair029" };
		var open = roots.Where( root => !publicServices.Contains( root.Key ) && !root.Any( row => existing.Contains( row.Id ) || protectedDoors.Contains( row.Id )
				|| DowntownGovernment.Owns( row.Id ) ) )
			.ToDictionary( root => root.Key, root => root.Select( row => row.Id ).OrderBy( id => id, StringComparer.Ordinal ).ToArray(),
				StringComparer.Ordinal );
		var result = new List<DowntownBuilding>();
		var grouped = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var unit in DowntownUnits.All )
		{
			var members = unit.Roots.Split( ' ' ).Select( id => "downtown." + id ).Where( open.ContainsKey )
				.OrderBy( id => id, StringComparer.Ordinal ).ToArray();
			if ( members.Length == 0 ) continue;
			var leaves = members.SelectMany( id => open[id] ).ToArray();
			result.Add( Building( TradeId( members[0] ), unit.Title, leaves[0], leaves ) );
			grouped.UnionWith( members );
		}
		// A fitted root the unit table misses is still a property of its own.
		foreach ( var root in open.Keys.Where( id => !grouped.Contains( id ) ).OrderBy( id => id, StringComparer.Ordinal ) )
			result.Add( Building( TradeId( root ), "Downtown " + root["downtown.".Length..], open[root][0], open[root] ) );
		return Merge( result );
	}

	/// <summary>A unit group that is now part of a whole building: owners of it are paid back (PropertyConversion).</summary>
	internal sealed record RetiredUnit( string Id, string Building, int Price );

	internal static IReadOnlyList<RetiredUnit> Retired => All.Count > 0 ? retired : Array.Empty<RetiredUnit>();

	/// <summary>The group a saved id belongs to now: a retired unit answers its building.</summary>
	internal static string Current( string groupId ) => Retired.FirstOrDefault( unit => unit.Id == groupId )?.Building ?? groupId;

	// You buy a building, never one unit of it: units with the same name before the comma are one property.
	// The units stay what an owner lets as rooms.
	private static IReadOnlyList<DowntownBuilding> Merge( List<DowntownBuilding> units )
	{
		var result = new List<DowntownBuilding>();
		foreach ( var building in units.GroupBy( u => u.Title.Split( ',' )[0], StringComparer.Ordinal ) )
		{
			var parts = building.ToArray();
			if ( parts.Length == 1 )
			{
				result.Add( parts[0] );
				continue;
			}
			var id = "downtown.block_" + parts[0].GroupId["downtown.trade_".Length..];
			var doors = parts.SelectMany( p => p.Doors ).ToArray();
			result.Add( Building( id, building.Key, parts[0].Entrance, doors ) );
			retired.AddRange( parts.Select( p => new RetiredUnit( p.GroupId, id, UnitPrice( p.GroupId, p.Doors ) ) ) );
		}
		return result.AsReadOnly();
	}

	private static string TradeId( string root ) => "downtown.trade_" + root["downtown.".Length..];

	/// <summary>Priced by the unit: garages by the bay, rooms by the door. The three shop fronts keep their price.</summary>
	internal static int TradePrice( string groupId )
	{
		var parts = Retired.Where( unit => unit.Building == groupId ).Sum( unit => unit.Price );
		if ( parts > 0 ) return parts;
		return TryGet( groupId, out var found ) ? UnitPrice( groupId, found.Doors ) : 0;
	}

	private static int UnitPrice( string groupId, IReadOnlyList<string> doors )
	{
		// The street doors of the built-in shops: owning one makes the buyer the shop's owner, so it costs a front.
		if ( groupId is "downtown.trade_door086" or "downtown.trade_pair008" or "downtown.trade_pair015"
			or "downtown.trade_door020" or "downtown.trade_singlesite161" ) return 6500;
		var roots = doors.Select( RootId ).Distinct( StringComparer.Ordinal ).ToArray();
		return roots.All( id => id.StartsWith( "downtown.roller", StringComparison.Ordinal ) )
			? 1500 * roots.Length : Math.Min( 9000, 1500 + 750 * (roots.Length - 1) );
	}

	// A door belongs to at most one building; the entrance is one of its doors.
	private static Dictionary<string, DowntownBuilding> Index()
	{
		var index = new Dictionary<string, DowntownBuilding>( StringComparer.Ordinal );
		foreach ( var building in All )
		{
			if ( !building.Doors.Contains( building.Entrance ) )
				throw new InvalidOperationException( $"Downtown building {building.GroupId} entrance is not one of its doors." );
			foreach ( var door in building.Doors )
				if ( !index.TryAdd( door, building ) )
					throw new InvalidOperationException( $"Downtown door {door} is in two buildings." );
		}
		return index;
	}
}
