using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>
/// The car lot's layout (R-32), all in the lot's own space: +X faces the street (the lot's Yaw), +Y is to its left, the
/// origin is the lot centre where the sign stands. Display cars park in one row of bays behind the sign, nose to the
/// street; bollards line the street edge in front, with a gap at the sign. Only the lot anchor (Position, Yaw, Bays)
/// comes from the map, so re-surveying a lot moves everything with it. Pure: offline suites compile it as it is.
/// </summary>
public static class DrnStoreLot
{
	/// <summary>Centre-to-centre spacing of bays along the row.</summary>
	public const float BaySpacing = 300f;
	/// <summary>How far behind the sign the row of cars parks.</summary>
	public const float RowDepth = 320f;
	/// <summary>How far in front of the sign the bollard line stands.</summary>
	public const float EdgeDepth = 90f;
	/// <summary>Spacing between bollards along the edge.</summary>
	public const float BollardSpacing = 120f;
	/// <summary>The edge stays open this far either side of the sign, so people can walk onto the lot.</summary>
	public const float EntranceHalfWidth = 120f;
	public const int MaxBays = 12;

	/// <summary>Where bay <paramref name="index"/> (0-based) of <paramref name="bays"/> parks a car, in lot space; the row is centred on the sign.</summary>
	public static (float X, float Y) Bay( int index, int bays )
	{
		bays = Math.Clamp( bays, 1, MaxBays );
		index = Math.Clamp( index, 0, bays - 1 );
		return (-RowDepth, ((bays - 1) * 0.5f - index) * BaySpacing);
	}

	/// <summary>Half the width of the row of bays, plus half a bay either side.</summary>
	public static float HalfWidth( int bays ) => Math.Clamp( bays, 1, MaxBays ) * BaySpacing * 0.5f;

	/// <summary>Bollard spots along the street edge, in lot space, left to right, leaving the entrance open.</summary>
	public static IReadOnlyList<(float X, float Y)> Bollards( int bays )
	{
		var half = HalfWidth( bays );
		var list = new List<(float, float)>();
		var count = (int)MathF.Floor( half * 2f / BollardSpacing );
		for ( var i = 0; i <= count; i++ )
		{
			var y = half - i * BollardSpacing;
			if ( MathF.Abs( y ) < EntranceHalfWidth ) continue;
			list.Add( (EdgeDepth, y) );
		}
		return list;
	}

	/// <summary>
	/// Which cars the lot shows, one per bay in bay order: the first <paramref name="bays"/> of <paramref name="listed"/>
	/// (what the store sells now, already ordered and filtered by the host). Duplicates and empty ids are skipped.
	/// </summary>
	public static IReadOnlyList<string> Display( IEnumerable<string> listed, int bays )
	{
		bays = Math.Clamp( bays, 1, MaxBays );
		var seen = new HashSet<string>( StringComparer.Ordinal );
		var list = new List<string>();
		foreach ( var id in listed ?? Array.Empty<string>() )
		{
			if ( string.IsNullOrEmpty( id ) || !seen.Add( id ) ) continue;
			list.Add( id );
			if ( list.Count == bays ) break;
		}
		return list;
	}
}
