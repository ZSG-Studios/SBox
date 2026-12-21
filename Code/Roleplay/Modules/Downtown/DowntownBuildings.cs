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
/// The seven authored building titles plus one title per eligible fitted door root. Pair leaves share a title.
/// The door factory puts a PropertyDoorMarker on each member and the overlay asks Property to rebind after install.
/// Building resources live in Assets/darkrp/property/downtown; individual fitted-door definitions are generated
/// from the same authored rows used by the factory. Custody and city access doors are excluded from sale.
/// </summary>
internal static class DowntownBuildings
{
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

	internal static IReadOnlyList<DowntownBuilding> TradeGroups { get; } = BuildTradeGroups();
	internal static IReadOnlyList<DowntownBuilding> All { get; } = Array.AsReadOnly( Existing.Concat( TradeGroups ).ToArray() );

	private static readonly Dictionary<string, DowntownBuilding> byDoor = Index();

	/// <summary>The property door key for an opening id: <c>downtown.door013</c> → <c>downtown-door013</c>.</summary>
	internal static string DoorKey( string openingId ) => openingId?.Replace( '.', '-' );

	/// <summary>The building an opening belongs to. Doors in no building stay public.</summary>
	internal static bool TryFind( string openingId, out DowntownBuilding building ) =>
		byDoor.TryGetValue( openingId ?? string.Empty, out building );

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
			.Concat( DowntownFit.MeasuredPairs.SelectMany( p => new[] { p.Leaf( true ), p.Leaf( false ) } ) )
			.Concat( DowntownDoubleFrameCandidates.InsetPairs.SelectMany( f => new[]
			{
				DowntownDoubleFrameCandidates.Closed( f, f.Left ), DowntownDoubleFrameCandidates.Closed( f, f.Right )
			} ) )
			.Where( row => row.Kind == DowntownOpeningKind.Door ).ToArray();
		var roots = rows.GroupBy( row => RootId( row.Id ), StringComparer.Ordinal ).ToArray();
		if ( rows.Select( row => row.Id ).Distinct( StringComparer.Ordinal ).Count() != 281 || roots.Length != 236 )
			throw new InvalidOperationException( "Downtown trade inventory differs from the fitted door roots." );

		var existing = Existing.SelectMany( b => b.Doors ).ToHashSet( StringComparer.Ordinal );
		var protectedDoors = DowntownCustody.CellDoors.Concat( DowntownCity.Doors ).ToHashSet( StringComparer.Ordinal );
		protectedDoors.Add( "downtown.pair018_left" );
		protectedDoors.Add( "downtown.pair018_right" );
		var result = new List<DowntownBuilding>();
		foreach ( var root in roots.OrderBy( g => g.Key, StringComparer.Ordinal ) )
		{
			var leaves = root.Select( row => row.Id ).OrderBy( id => id, StringComparer.Ordinal ).ToArray();
			if ( leaves.Any( id => existing.Contains( id ) || protectedDoors.Contains( id ) ) ) continue;
			var groupId = "downtown.trade_" + root.Key["downtown.".Length..];
			result.Add( Building( groupId, "Downtown " + root.Key["downtown.".Length..], leaves[0], leaves ) );
		}
		return result.AsReadOnly();
	}

	internal static int TradePrice( string groupId ) => groupId.StartsWith( "downtown.trade_pair", StringComparison.Ordinal ) ? 20
		: groupId.StartsWith( "downtown.trade_roller", StringComparison.Ordinal ) ||
		  groupId.StartsWith( "downtown.trade_manhole", StringComparison.Ordinal ) ? 50 : 10;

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
