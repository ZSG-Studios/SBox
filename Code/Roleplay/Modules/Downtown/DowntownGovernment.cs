using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>
/// Every door of City Hall and the courthouse on the downtown map, by opening root id. None of them is ever for
/// sale (DowntownBuildings), whether or not a lockdown locks it (DowntownCity) or custody holds it (DowntownCustody).
/// The footprints are the ground plan of the two buildings: any door standing inside one must be listed here
/// (ServerTests/Places). Pure data, so the rule runs without the engine.
/// </summary>
internal static class DowntownGovernment
{
	private static readonly HashSet<string> roots = new( StringComparer.Ordinal )
	{
		// City Hall: both entrances, the lobby's inner doors and the garage behind it.
		"downtown.pair016", "downtown.pair031", "downtown.pair017", "downtown.door010", "downtown.door011",
		"downtown.roller008", "downtown.roller009",
		// Courthouse: entrances, halls, basement, upper floors, court room. door041 is surveyed but not fitted yet.
		"downtown.pair027", "downtown.pair028", "downtown.pair018", "downtown.pair013", "downtown.pair014",
		"downtown.pair010", "downtown.door038", "downtown.door041", "downtown.door042", "downtown.single194",
		"downtown.singlecell001", "downtown.singlecell002", "downtown.singlecell003", "downtown.singlecell004",
		"downtown.singlecell005", "downtown.singlecell006", "downtown.singlecell007", "downtown.singlecell008",
		"downtown.singlecell009"
	};

	/// <summary>Minimum X, maximum X, minimum Y, maximum Y.</summary>
	internal static readonly (float MinX, float MaxX, float MinY, float MaxY)[] Footprints =
	{
		(660f, 1750f, -2800f, -1430f), // City Hall
		(-2100f, -600f, -2900f, -1210f) // Courthouse
	};

	/// <summary>True for an opening, or one leaf of a double door, that belongs to a government building.</summary>
	internal static bool Owns( string openingId )
	{
		if ( openingId is null ) return false;
		if ( openingId.EndsWith( "_left", StringComparison.Ordinal ) || openingId.EndsWith( "_right", StringComparison.Ordinal ) )
			openingId = openingId[..openingId.LastIndexOf( '_' )];
		return roots.Contains( openingId );
	}
}
