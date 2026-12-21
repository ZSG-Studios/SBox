using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>Leaf material families resolved from the fitted double-door model references.</summary>
internal static class DowntownPairStyles
{
	private static readonly HashSet<string> Wood = new( StringComparer.Ordinal )
	{
		"downtown.pair005", "downtown.pair006", "downtown.pair007", "downtown.pair015",
		"downtown.pair018",
		"downtown.pair016", "downtown.pair017", "downtown.pair027", "downtown.pair028",
		"downtown.pair029", "downtown.pair030", "downtown.pair031", "downtown.pairsite373",
		"downtown.pairsite215", "downtown.pairsite216", "downtown.pairsite217", "downtown.pairsite332",
		"downtown.pairsite335", "downtown.pairsite336", "downtown.pairsite410", "downtown.pairsite443",
		"downtown.pairsite450", "downtown.pairsite451", "downtown.pairsite452"
	};

	internal static DowntownDoorStyle For( string id ) => Wood.Contains( id ) ? DowntownDoorStyle.Wood : DowntownDoorStyle.Metal;
}
