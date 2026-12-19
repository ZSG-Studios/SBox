namespace DarkRPNext;

// One per host session. The caller supplies current eligibility and stationary state
// on each sample, including the start. An interrupted rest never resumes on its own.
internal sealed class RestSession
{
	private double lastSample;
	private double? deadline;
	private double? completedAt;
	private (double Start, int Seconds)? benefit;
	// Keep the original grant boundary even if the active benefit is retired by a bad clock.
	private (double Start, int Seconds) cooldown;

	internal bool Active => deadline.HasValue;

	// A zero countdown is not a completion signal. Only Advance can complete a rest.
	internal int RemainingSeconds( double now )
	{
		if ( deadline is not double end || !double.IsFinite( now ) || now < lastSample || now >= end ) return 0;
		return (int)System.Math.Ceiling( System.Math.Min( 120, end - now ) );
	}

	internal bool TryStart( double now, bool eligible, bool stationary, int seconds )
	{
		if ( !CanRest( now, eligible, stationary ) || Active || seconds is < 5 or > 120 ) return false;

		var end = now + seconds;
		if ( !double.IsFinite( end ) || end <= now ) return false;
		deadline = end;
		return true;
	}

	// Only the first uninterrupted sample at or after the deadline signals completion.
	internal bool Advance( double now, bool eligible, bool stationary )
	{
		if ( !CanRest( now, eligible, stationary ) || deadline is not double end || now < end ) return false;

		deadline = null;
		completedAt = now;
		return true;
	}

	internal void Cancel()
	{
		deadline = null;
		completedAt = null;
	}

	// Claim once on the same sample as Advance. A rejected claim cannot be banked.
	internal bool BeginBenefit( double now, int seconds, int cooldownSeconds = 0 )
	{
		var fresh = completedAt == now;
		completedAt = null;
		if ( BenefitRemaining( now ) > 0 || !fresh || seconds is < 1 or > 300
			|| cooldownSeconds is < 0 or > 3600 || now < cooldown.Start + cooldown.Seconds ) return false;

		var end = now + seconds;
		if ( !double.IsFinite( end ) || end <= now || now + 1 <= now ) return false;
		var nextGrant = end + cooldownSeconds;
		if ( !double.IsFinite( nextGrant ) || (cooldownSeconds > 0 && (nextGrant <= end || end + 1 <= end)) ) return false;
		benefit = (now, seconds);
		cooldown = (end, cooldownSeconds);
		return true;
	}

	internal int BenefitRemaining( double now )
	{
		if ( completedAt != now ) completedAt = null;
		if ( benefit is not { } interval ) return 0;
		if ( !ObserveTime( now ) || now >= interval.Start + interval.Seconds )
		{
			benefit = null;
			return 0;
		}
		return SecondsLeft( interval, now );
	}

	internal int BenefitCooldownRemaining( double now )
	{
		if ( completedAt != now ) completedAt = null;
		if ( cooldown.Seconds == 0 || !ObserveTime( now ) || now < cooldown.Start
			|| now >= cooldown.Start + cooldown.Seconds ) return 0;
		return SecondsLeft( cooldown, now );
	}

	private static int SecondsLeft( (double Start, int Seconds) interval, double now )
	{
		// Count whole seconds from the start. Subtracting fractional timestamps from
		// the deadline can round up to an extra second, even at the instant of grant.
		var elapsed = (int)(now - interval.Start);
		if ( now < interval.Start + elapsed ) elapsed--;
		else if ( now >= interval.Start + (elapsed + 1) ) elapsed++;
		return interval.Seconds - elapsed;
	}

	private bool ObserveTime( double now )
	{
		if ( !double.IsFinite( now ) || now < lastSample )
		{
			benefit = null;
			return false;
		}
		lastSample = now;
		return true;
	}

	private bool CanRest( double now, bool eligible, bool stationary )
	{
		completedAt = null;
		if ( ObserveTime( now ) && eligible && stationary ) return true;

		Cancel();
		return false;
	}
}
