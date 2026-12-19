namespace DarkRPNext;

/// <summary>One player's fullness. Only active play contributes elapsed seconds.</summary>
internal sealed class HungerState
{
	internal int Fullness { get; private set; } = 100;
	internal double RemainderSeconds { get; private set; }

	private int previousInterval;

	internal bool Advance( double activeSeconds, int secondsPerPoint )
	{
		if ( !double.IsFinite( activeSeconds ) || activeSeconds < 0 || secondsPerPoint is < 1 or > 3600 )
			return false;

		// Keep partial seconds even when a long update would saturate the drain.
		// A shorter interval must not turn a partial point into several points of debt.
		var carried = previousInterval == 0 || previousInterval == secondsPerPoint
			? RemainderSeconds : RemainderSeconds / previousInterval * secondsPerPoint;
		previousInterval = secondsPerPoint;
		var partialSeconds = carried + activeSeconds % secondsPerPoint;
		var points = System.Math.Floor( activeSeconds / secondsPerPoint )
			+ System.Math.Floor( partialSeconds / secondsPerPoint );
		RemainderSeconds = partialSeconds % secondsPerPoint;
		Fullness = points >= Fullness ? 0 : Fullness - (int)points;
		return true;
	}

	internal int PreviewRestore( int points ) => System.Math.Clamp( points, 0, 100 - Fullness );

	/// <summary>Set a remembered or respawn value. Keeps the partial-second remainder.</summary>
	internal void Set( int points ) => Fullness = System.Math.Clamp( points, 0, 100 );

	internal int Restore( int points )
	{
		var added = PreviewRestore( points );
		Fullness += added;
		return added;
	}
}
