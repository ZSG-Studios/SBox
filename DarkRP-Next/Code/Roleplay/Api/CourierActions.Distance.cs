#if !SERVER
using System;

namespace DarkRPNext.Api;

public static partial class CourierActions
{
	/// <summary>Read the local three-dimensional distance to the current drop, rounded up in world units.
	/// A valid distance can be zero. Only the host decides whether a delivery qualifies.</summary>
	public static bool TryGetDistance( out int units )
	{
		units = 0;
		if ( !TryGetRoutePositions( out var origin, out var destination ) ) return false;

		var remaining = origin.Distance( destination );
		if ( !float.IsFinite( remaining ) || remaining >= int.MaxValue ) return false;
		units = (int)MathF.Ceiling( remaining );
		return true;
	}
}
#endif
