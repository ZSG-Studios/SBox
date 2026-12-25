namespace DarkRPNext;

/// <summary>When a job car stays out and when the host takes it back. Pure, so it can be checked without the engine.</summary>
internal static class DrnJobCarRules
{
	/// <summary>A car this close to its bay is parked.</summary>
	internal const float ParkedRange = 200f;

	/// <summary>
	/// True while the car stays where it is. <paramref name="driven"/>: someone who may drive it sits at the wheel.
	/// <paramref name="aboard"/>: any player sits in it. <paramref name="holderGone"/>: whoever drove it out went off duty or
	/// left. <paramref name="awayFor"/>: seconds since it was last driven or parked.
	/// </summary>
	internal static bool Stays( bool driven, bool parked, bool aboard, bool staffAboard, bool holderGone, double awayFor, int returnSeconds )
	{
		if ( driven || parked && !aboard ) return true;
		if ( holderGone && !staffAboard ) return false;
		return parked || awayFor < Math.Max( 10, returnSeconds );
	}
}
