namespace DarkRPNext;

internal readonly record struct CustodyTimer( Guid Token, double ExpiresAt );
internal readonly record struct CustodyExpiry( long Account, Guid Token );

/// <summary>One instance per host scene. Only the game thread advances the supplied clock.</summary>
internal sealed class CustodyLedger : IDisposable
{
	internal const int Capacity = 256;
	// Beyond this point a double cannot distinguish consecutive whole seconds.
	private const double ClockLimit = 9_007_199_254_740_992d;
	private readonly Dictionary<long, CustodyTimer> active = new();
	private double lastTime;
	private bool disposed;

	internal int Count => active.Count;

	internal bool TryAdvance( double now ) => Advance( now, false, out _ );

	/// <summary>Call before any other operation at this timestamp. Only this call reports its removals.</summary>
	internal bool TryAdvance( double now, out IReadOnlyList<CustodyExpiry> expired ) =>
		Advance( now, true, out expired );

	private bool Advance( double now, bool report, out IReadOnlyList<CustodyExpiry> expired )
	{
		expired = Array.Empty<CustodyExpiry>();
		if ( disposed || !double.IsFinite( now ) || now < lastTime || now > ClockLimit ) return false;
		if ( now == lastTime ) return true;
		lastTime = now;

		List<CustodyExpiry> batch = null;
		// Dictionary removal during enumeration is supported on the target .NET runtime.
		foreach ( var pair in active )
		{
			if ( now < pair.Value.ExpiresAt ) continue;
			if ( report )
			{
				batch ??= new();
				batch.Add( new( pair.Key, pair.Value.Token ) );
			}
			active.Remove( pair.Key );
		}

		if ( batch is not null ) expired = batch.AsReadOnly();
		return true;
	}

	internal bool TryDetain( long account, int durationSeconds, double now, out CustodyTimer timer )
	{
		timer = default;
		if ( account <= 0 || durationSeconds is < 1 or > 900 || now > ClockLimit - durationSeconds
			|| !TryAdvance( now ) || active.Count >= Capacity || active.ContainsKey( account ) ) return false;

		timer = new( Guid.NewGuid(), now + durationSeconds );
		active.Add( account, timer );
		return true;
	}

	// A valid read with no active timer is distinct from a rejected clock or account.
	// Reconnects and respawns read the original deadline without issuing another token.
	internal bool TryRead( long account, double now, out CustodyTimer? timer )
	{
		timer = null;
		if ( account <= 0 || !TryAdvance( now ) ) return false;
		if ( active.TryGetValue( account, out var current ) ) timer = current;
		return true;
	}

	internal bool TryRelease( long account, Guid token, double now )
	{
		if ( account <= 0 || token == Guid.Empty || !TryAdvance( now ) ) return false;
		return active.TryGetValue( account, out var current ) && current.Token == token
			&& active.Remove( account );
	}

	public void Dispose()
	{
		disposed = true;
		active.Clear();
	}
}
