using DarkRPNext.Api;

namespace DarkRPNext;

/// <summary>One host-owned ledger. Advance before checking authority at the same timestamp.</summary>
internal sealed class CustodyTransitions( Scene scene ) : IDisposable
{
	private readonly CustodyLedger ledger = new();
	private readonly CustodyRecovery recovery = new();
	private double timestamp = double.NaN;
	private bool disposed;
	private bool publishing;

	private bool Available => !disposed && !publishing && Application.IsDedicatedServer && Networking.IsHost
		&& !Game.IsOnMenu && scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor && scene == Game.ActiveScene;

	// Queue the entire batch before observers can invalidate the scene.
	internal bool TryAdvance( double now, out IReadOnlyList<CustodyExpiry> expired )
	{
		expired = Array.Empty<CustodyExpiry>();
		if ( !Available || !ledger.TryAdvance( now, out expired ) ) return false;
		timestamp = now;
		foreach ( var entry in expired )
			QueueRecovery( entry.Account, entry.Token );
		foreach ( var entry in expired )
		{
			if ( !Available ) break;
			Publish( new( entry.Account, CustodyOutcome.Expired, 0 ) );
		}
		return true;
	}

	// A newer timestamp must go through TryAdvance so no implicit ledger sweep can lose an expiry.
	internal bool TryRead( long account, double now, out CustodyTimer? timer )
	{
		timer = null;
		return Available && timestamp == now && ledger.TryRead( account, now, out timer );
	}

	// The lifecycle owner completes recovery only after confirming a safe exit.
	internal bool TryGetPendingRecovery( long account, out Guid token )
	{
		token = default;
		return Available && recovery.TryGetPending( account, out token );
	}

	internal bool TryCompleteRecovery( long account, Guid token ) =>
		Available && recovery.TryComplete( account, token );

	// The caller owns authority and placement. Never expose these calls to addons.
	internal bool TryCommitDetention( long account, int seconds, double now, out CustodyTimer timer )
	{
		timer = default;
		if ( !Available || timestamp != now || !recovery.TryReserve( account, out var slot ) ) return false;
		if ( !ledger.TryDetain( account, seconds, now, out timer ) )
		{
			recovery.TryCancel( slot );
			return false;
		}
		if ( !recovery.TryBind( slot, timer.Token ) )
		{
			ledger.TryRelease( account, timer.Token, now );
			recovery.TryCancel( slot );
			timer = default;
			return false;
		}
		Publish( new( account, CustodyOutcome.Detained, seconds ) );
		return true;
	}

	internal bool TryCommitRelease( long account, Guid token, double now )
	{
		if ( !Available || timestamp != now || !ledger.TryRelease( account, token, now ) ) return false;
		QueueRecovery( account, token );
		Publish( new( account, CustodyOutcome.Released, 0 ) );
		return true;
	}

	private void QueueRecovery( long account, Guid token )
	{
		// The timer is already ended. Never extend it to compensate for a bookkeeping fault.
		if ( !recovery.TryQueue( account, token ) )
			Log.Warning( "Custody ended without a matching exit reservation. Check scene recovery." );
	}

	private void Publish( CustodyChanged change )
	{
		publishing = true;
		try { CustodyEvents.Publish( scene, change ); }
		finally { publishing = false; }
	}

	public void Dispose()
	{
		disposed = true;
		ledger.Dispose();
		recovery.Dispose();
	}
}

