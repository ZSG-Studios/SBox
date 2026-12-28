namespace DarkRPNext;

/// <summary>One session per player. Pause at inactivity and reset on session replacement.</summary>
internal sealed class HungerSession
{
	private HungerState state = new();
	private double lastActive;
	private bool active;
	private double? drainPausedUntil;

	internal int Fullness => state.Fullness;
	internal double RemainderSeconds => state.RemainderSeconds;
	internal int PreviewRestore( int points ) => state.PreviewRestore( points );
	internal int Restore( int points ) => state.Restore( points );
	internal void Set( int points ) => state.Set( points );

	internal void PauseDrainUntil( double deadline )
	{
		if ( active && drainPausedUntil is null && double.IsFinite( deadline )
			&& deadline > lastActive && deadline <= lastActive + 300 )
			drainPausedUntil = deadline;
	}

	// The first active sample after a pause only establishes the time origin.
	// factor is how hard this interval was (stamina): it scales the seconds charged, so a change never jumps a point.
	// Fractions of a point stay in the remainder.
	internal bool Advance( double now, int secondsPerPoint, double factor = 1 )
	{
		if ( !double.IsFinite( now ) || now < 0 || secondsPerPoint is < 1 or > 3600 )
		{
			drainPausedUntil = null;
			Pause();
			return false;
		}

		if ( (active || drainPausedUntil.HasValue) && now < lastActive )
		{
			drainPausedUntil = null;
			return false;
		}

		// Keep the real sample time for rollback detection. Only the charged interval is clipped.
		var start = drainPausedUntil ?? lastActive;
		if ( active && now > start ) state.Advance( (now - start) * factor, secondsPerPoint );
		if ( now >= start ) drainPausedUntil = null;
		lastActive = now;
		active = true;
		return true;
	}

	internal void Pause() => active = false;

	internal void Reset()
	{
		Pause();
		lastActive = 0;
		drainPausedUntil = null;
		state = new();
	}
}
