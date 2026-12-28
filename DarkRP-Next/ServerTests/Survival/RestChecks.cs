using System;
using DarkRPNext;

// P-23 rest: the real RestSession. A rest completes only when uninterrupted, grants once and cools down.
internal static class RestChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var rest = new RestSession();
		check( !rest.TryStart( 100, false, true, 10 ) && !rest.TryStart( 100, true, false, 10 ) && !rest.TryStart( 100, true, true, 4 )
			&& !rest.TryStart( 100, true, true, 121 ), "rest: refused when not eligible, moving, or outside 5 to 120 seconds" );
		check( rest.TryStart( 100, true, true, 10 ) && rest.Active && !rest.TryStart( 101, true, true, 10 ) && rest.RemainingSeconds( 101 ) == 9, "rest: one at a time, counting down" );
		check( !rest.Advance( 105, true, false ) && !rest.Active && !rest.Advance( 111, true, true ), "rest: moving cancels it for good" );
		check( rest.TryStart( 200, true, true, 10 ) && !rest.Advance( 209, true, true ) && rest.Advance( 210, true, true ) && !rest.Active, "rest: completes at its deadline" );
		check( rest.BeginBenefit( 210, 60, 30 ) && !rest.BeginBenefit( 210, 60, 30 ) && rest.BenefitRemaining( 210 ) == 60 && rest.BenefitRemaining( 240 ) == 30,
			"rest: the benefit is granted once and runs out" );
		check( rest.TryStart( 241, true, true, 5 ) && rest.Advance( 246, true, true ) && !rest.BeginBenefit( 246, 60, 30 ), "rest: no second benefit while one is running" );
		check( rest.BenefitRemaining( 270 ) == 0 && rest.BenefitCooldownRemaining( 280 ) == 20, "rest: a cooldown follows the benefit" );
		check( rest.TryStart( 281, true, true, 5 ) && rest.Advance( 286, true, true ) && !rest.BeginBenefit( 286, 60, 30 ), "rest: no benefit during the cooldown" );
		check( rest.TryStart( 301, true, true, 5 ) && rest.Advance( 306, true, true ) && !rest.BeginBenefit( 307, 60 ), "rest: an unclaimed rest cannot be banked" );
		check( !rest.TryStart( 50, true, true, 10 ) && !rest.TryStart( double.NaN, true, true, 10 ), "rest: a clock that goes backwards or is not a number is refused" );
	}
}
