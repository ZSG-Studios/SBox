using DarkRPNext.Api;

namespace DarkRPNext;

internal sealed class Delivery<T>
{
	internal Guid Ticket { get; private set; } = Guid.NewGuid();
	internal bool Active { get; private set; }
	internal T Destination { get; private set; }
	// The session owns this route object across pickups and cancellations.
	internal long CompletedCount { get; private set; }
	internal long EarnedTotal { get; private set; }
	// A delivery paid outside this route (an NPC parcel) counts toward the same session totals.
	internal void Count( int pay )
	{
		CompletedCount++;
		EarnedTotal += pay;
	}

	private double earliest;

	internal void Cancel()
	{
		Active = false;
		Destination = default;
		Ticket = Guid.NewGuid();
	}

	internal bool Start( Guid ticket, Profile actor, T target, float distance, double now, int deliverySeconds = 3 )
	{
		if ( Active || ticket != Ticket || actor?.Job != JobId.Courier || distance is not (>= 300 and <= 900) ) return false;
		if ( deliverySeconds is < 3 or > 120 || !double.IsFinite( now ) || now < 0 ) return false;
		var readyAt = now + deliverySeconds;
		if ( !double.IsFinite( readyAt ) || readyAt <= now ) return false;

		Destination = target;
		earliest = readyAt;
		Active = true;
		Ticket = Guid.NewGuid();
		return true;
	}

	internal int RemainingSeconds( double now )
	{
		if ( !Active || !double.IsFinite( now ) || now >= earliest ) return 0;
		return (int)System.Math.Ceiling( System.Math.Min( 120, earliest - now ) );
	}

	internal bool Finish( Guid ticket, IProfileSession profiles, Guid owner, float reach, float error, double now, int pay )
	{
		var actor = profiles.Get( owner );
		if ( !Active || ticket != Ticket || actor?.Job != JobId.Courier || !double.IsFinite( now ) || now < earliest
			|| reach is not (>= 0 and <= 110) || error is not (>= 0 and <= 40) ) return false;
		var paid = Rewards.Credit( actor, pay, ticket );
		if ( paid is null ) return false;
		Cancel();
		if ( !profiles.Commit( owner, actor, paid ) ) return false;

		CompletedCount++;
		EarnedTotal += pay;
		return true;
	}
}
