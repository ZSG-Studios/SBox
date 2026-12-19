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
/// The downtown property groups. Provisional: grouped from the door tables only, to be confirmed in an editor survey
/// (see side notes "downtown-store-buildings"). The door factory puts a PropertyDoorMarker (<see cref="DoorKey"/>) on
/// each member door, the overlay asks Property to rebind after install (DrnPropertyDoors.RequestRefresh), and the
/// matching group resources are <c>Assets/darkrp/property/downtown/*.drnprop</c>: keep both lists identical.
/// </summary>
internal static class DowntownBuildings
{
	internal static IReadOnlyList<DowntownBuilding> All { get; } = Array.AsReadOnly( new[]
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
	} );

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
