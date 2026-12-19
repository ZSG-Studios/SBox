namespace DarkRPNext;

// Owned by one host session. The caller supplies eligibility and monotonic seconds.
internal sealed class ActivityReminder
{
	private Vector3 anchor;
	private double? idleSince;
	private double lastSample;
	private double? firstReminderAt;
	private int pendingFollowUp;

	internal bool IsFollowUp { get; private set; }

	internal void MarkActive()
	{
		idleSince = null;
		firstReminderAt = null;
		pendingFollowUp = 0;
		IsFollowUp = false;
	}

	// A due reminder stays due until ShouldRemind consumes it.
	internal int? RemainingSeconds( double now, int seconds ) =>
		firstReminderAt.HasValue ? null : Countdown( now, idleSince, seconds );

	internal int? FollowUpRemainingSeconds( double now ) =>
		Countdown( now, firstReminderAt, pendingFollowUp );

	private int? Countdown( double now, double? since, int seconds )
	{
		if ( since is not double start || seconds <= 0 || !double.IsFinite( now ) || now < lastSample ) return null;

		var deadline = start + seconds;
		if ( !double.IsFinite( deadline ) || deadline <= start ) return null;
		if ( now >= deadline ) return 0;

		// Compare against the original clock boundaries to avoid rounding a fractional start up.
		var elapsed = (int)(now - start);
		if ( now < start + elapsed ) elapsed--;
		else if ( now >= start + (elapsed + 1d) ) elapsed++;
		return seconds - elapsed;
	}

	internal bool ShouldRemind( double now, bool eligible, Vector3 position, int seconds,
		int movementTolerance = 8, int followUpSeconds = 0 )
	{
		var validTime = double.IsFinite( now ) && now >= lastSample;
		if ( validTime ) lastSample = now;
		if ( !eligible || seconds <= 0 )
		{
			MarkActive();
			return false;
		}

		// A bad sample breaks continuity but cannot rearm an already sent reminder.
		if ( !validTime || !position.IsFinite || movementTolerance is < 0 or > 64 )
		{
			if ( !firstReminderAt.HasValue ) idleSince = null;
			pendingFollowUp = 0;
			return false;
		}

		if ( !idleSince.HasValue || position.Distance( anchor ) > movementTolerance )
		{
			MarkActive();
			anchor = position;
			idleSince = now;
			return false;
		}

		if ( !firstReminderAt.HasValue )
		{
			if ( RemainingSeconds( now, seconds ) != 0 ) return false;
			// A late sample still leaves the full follow-up interval after the first notice.
			firstReminderAt = now;
			pendingFollowUp = followUpSeconds is >= 60 and <= 3600 ? followUpSeconds : 0;
			return true;
		}

		if ( pendingFollowUp != followUpSeconds ) pendingFollowUp = 0;
		if ( FollowUpRemainingSeconds( now ) != 0 ) return false;
		pendingFollowUp = 0;
		IsFollowUp = true;
		return true;
	}
}
