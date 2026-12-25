// U2-26: the mouse wheel moves over filled slots only, wraps at both ends and never re-picks the held item.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	BaseCombatWeapon a = new(), b = new(), c = new(), gone = new() { Gone = true }, elsewhere = new();
	var bar = new BaseCombatWeapon[] { a, null, b, gone, null, null, null, null, null, c };

	Check( Wheel.WheelTarget( bar, a, 1 ) == 2, "next skips an empty slot" );
	Check( Wheel.WheelTarget( bar, b, 1 ) == 9, "next skips a destroyed weapon" );
	Check( Wheel.WheelTarget( bar, c, 1 ) == 0, "next wraps to the first" );
	Check( Wheel.WheelTarget( bar, a, -1 ) == 9, "previous wraps to the last" );
	Check( Wheel.WheelTarget( bar, c, -1 ) == 2, "previous skips empties" );
	Check( Wheel.WheelTarget( bar, null, 1 ) == 0, "empty hands: next is the first filled slot" );
	Check( Wheel.WheelTarget( bar, null, -1 ) == 9, "empty hands: previous is the last filled slot" );
	Check( Wheel.WheelTarget( bar, elsewhere, 1 ) == 0, "a held item from another bar starts at the first" );
	Check( Wheel.WheelTarget( new[] { a, null }, a, 1 ) == -1 && Wheel.WheelTarget( new[] { a, null }, a, -1 ) == -1, "the only weapon, already held: nothing" );
	Check( Wheel.WheelTarget( new BaseCombatWeapon[10], null, 1 ) == -1, "an empty bar: nothing" );
	Check( Wheel.WheelTarget( bar, a, 0 ) == -1 && Wheel.WheelTarget( bar, a, 2 ) == -1, "only single notches" );

	Console.WriteLine( $"HotbarWheel: {passed} checks passed" );
} );

public sealed class BaseCombatWeapon { public bool Gone; }
public static class Validity { public static bool IsValid( this BaseCombatWeapon w ) => w is { Gone: false }; }
