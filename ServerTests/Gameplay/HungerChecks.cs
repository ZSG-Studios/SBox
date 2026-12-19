using DarkRPNext;

internal static class HungerChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var state = new HungerState();
		check( state.Fullness == 100 && state.Restore( 1 ) == 0 && state.Advance( 59.75, 60 )
			&& state.Fullness == 100 && state.RemainderSeconds == 59.75, "full until first complete interval" );
		foreach ( var (elapsed, interval) in new[] {
			(-1d, 60), (double.NaN, 60), (double.PositiveInfinity, 60), (60d, 0), (60d, 3601) } )
			check( !state.Advance( elapsed, interval ) && state.Fullness == 100 && state.RemainderSeconds == 59.75,
				$"invalid hunger input preserves progress {elapsed}/{interval}" );
		var combined = new HungerState();
		check( state.Advance( .25, 60 ) && state.Fullness == 99 && state.Advance( 125, 60 )
			&& combined.Advance( 185, 60 ) && combined.Fullness == 97 && combined.RemainderSeconds == 5
			&& state.Fullness == combined.Fullness && state.RemainderSeconds == combined.RemainderSeconds,
			"hunger independent of update partition" );
		check( state.Restore( int.MinValue ) == 0 && state.Restore( 0 ) == 0 && state.Restore( 2 ) == 2
			&& state.Fullness == 99 && state.Advance( 55, 60 ) && state.Fullness == 98,
			"food preserves partial interval" );
		check( state.Advance( double.MaxValue, 3600 ) && state.Fullness == 0
			&& state.RemainderSeconds == double.MaxValue % 3600 && state.Restore( int.MaxValue ) == 100
			&& state.Fullness == 100 && combined.Fullness == 97, "bounded drain and restore per player" );

		var session = new HungerSession();
		check( session.Advance( 500, 60 ) && session.Advance( 619.75, 60 )
			&& session.Fullness == 99 && session.RemainderSeconds == 59.75, "active seconds only" );
		session.Pause();
		check( session.Advance( 9000, 60 ) && session.Fullness == 99 && session.Advance( 9000.25, 60 )
			&& session.Fullness == 98 && session.RemainderSeconds == 0, "pause excludes gap but keeps fraction" );
		check( !session.Advance( 8000, 60 ) && session.Advance( 9000.25, 60 ) && session.Fullness == 98
			&& session.Restore( 1 ) == 1 && session.Fullness == 99, "rollback and duplicate sample cannot drain twice" );
		check( !session.Advance( double.NaN, 60 ) && session.Advance( 12000, 60 )
			&& !session.Advance( 12001, 0 ) && session.Advance( 20000, 60 ) && session.Fullness == 99
			&& session.Advance( 20001, 60 ) && session.RemainderSeconds == 1, "invalid samples break continuity" );
		session.Reset();
		check( session.Advance( 40000, 1 ) && session.Fullness == 100 && session.RemainderSeconds == 0
			&& session.Advance( 40001, 1 ) && session.Fullness == 99, "replacement starts fresh" );
	}
}
