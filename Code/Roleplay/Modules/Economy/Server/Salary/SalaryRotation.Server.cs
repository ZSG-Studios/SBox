#if SERVER
namespace DarkRPNext;

// The lifecycle owns one settlement per exact session. Missing eligibility must
// either supply that tracker with Eligible=false or discard it immediately.
internal readonly record struct SalaryCandidate( SalarySettlement Settlement, long Account, Profile Before,
	string JobId, SalaryPolicy Salaries, SalaryTaxPolicy Tax, IReadOnlySet<string> ActiveJobs, bool Eligible );

internal readonly record struct SalaryAttempt<T>( Guid Id, T Session, Profile Before, string JobId );

/// <summary>One host game-thread rotation per manager. Observe all session clocks,
/// attempt at most one due settlement and retain no pending profile or session.</summary>
internal sealed class SalaryRotation<T> where T : class
{
	private Guid cursor;
	private double lastUpdate = -1;
	private bool running;

	// On a storage exception the selected ID and owner identify the session to evict.
	// A true result still requires the lifecycle's receipt and audience checks.
	internal bool TryAdvance( double now, IReadOnlyDictionary<Guid, T> sessions,
		Func<Guid, T, SalaryCandidate> resolve, out SalaryAttempt<T> attempt, out SalaryBreakdown credited )
	{
		attempt = default;
		var id = Guid.Empty;
		T owner = null;
		credited = default;
		if ( running || (now == lastUpdate && now >= 0) ) return false;

		running = true;
		try
		{
			var validTime = double.IsFinite( now ) && now >= 0 && now <= SalarySchedule.ClockLimit && now > lastUpdate;
			if ( validTime ) lastUpdate = now;
			var selected = default( SalaryCandidate );
			foreach ( var (key, session) in sessions.ToArray() )
			{
				if ( session is null || !Current( key, session ) ) continue;
				var item = resolve( key, session );
				if ( item.Settlement is null || !Current( key, session ) ) continue;
				if ( !item.Settlement.Due( item.Account, key, item.Before, item.JobId, item.Salaries,
					item.Tax, item.ActiveJobs, validTime && item.Eligible, now ) ) continue;
				if ( owner is not null && !Earlier( key, id ) ) continue;
				id = key;
				owner = session;
				selected = item;
			}

			if ( owner is null ) return false;
			// Rotate even when the selected session disappears, rejects or throws.
			cursor = id;
			if ( !Current( id, owner ) ) return false;
			var fresh = resolve( id, owner );
			if ( !Current( id, owner ) || !ReferenceEquals( selected.Settlement, fresh.Settlement )
				|| !ReferenceEquals( selected.Before, fresh.Before ) || selected.Account != fresh.Account
				|| selected.JobId != fresh.JobId || !ReferenceEquals( selected.Salaries, fresh.Salaries )
				|| !ReferenceEquals( selected.Tax, fresh.Tax ) )
			{
				selected.Settlement.Due( selected.Account, id, selected.Before, selected.JobId,
					selected.Salaries, selected.Tax, selected.ActiveJobs, false, now );
				return false;
			}

			attempt = new( id, owner, fresh.Before, fresh.JobId );
			if ( !fresh.Settlement.TrySettle( fresh.Account, id, fresh.Before, fresh.JobId,
				fresh.Salaries, fresh.Tax, fresh.ActiveJobs, fresh.Eligible, now, out var pay )
				|| !Current( id, owner ) ) return false;
			credited = pay;
			return true;
		}
		finally { running = false; }

		bool Current( Guid key, T session ) =>
			sessions.TryGetValue( key, out var current ) && ReferenceEquals( current, session );
	}

	// Stable circular GUID order even if the host dictionary changes insertion order.
	private bool Earlier( Guid key, Guid selected )
	{
		var wraps = key.CompareTo( cursor ) <= 0;
		return wraps == (selected.CompareTo( cursor ) <= 0) ? key.CompareTo( selected ) < 0 : !wraps;
	}
}
#endif
