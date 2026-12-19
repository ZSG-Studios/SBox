namespace DarkRPNext;

/// <summary>One instance per host scene, used synchronously alongside CustodyTransitions.</summary>
internal sealed class CustodyRecovery : IDisposable
{
	internal const int Capacity = CustodyLedger.Capacity;

	// The timer token does not exist until detention commits. Object identity protects rollback.
	internal sealed class Reservation( long account )
	{
		internal long Account { get; } = account;
	}

	private readonly Dictionary<long, Reservation> reserved = new();
	private readonly Dictionary<long, Guid> detained = new();
	private readonly Dictionary<long, Guid> pending = new();
	private bool disposed;

	internal int Count => reserved.Count + detained.Count + pending.Count;
	internal int PendingCount => pending.Count;

	internal bool TryReserve( long account, out Reservation reservation )
	{
		reservation = null;
		if ( disposed || account <= 0 || Count >= Capacity || reserved.ContainsKey( account )
			|| detained.ContainsKey( account ) || pending.ContainsKey( account ) ) return false;

		reservation = new( account );
		reserved.Add( account, reservation );
		return true;
	}

	private bool Owns( Reservation reservation ) => !disposed && reservation is not null
		&& reserved.TryGetValue( reservation.Account, out var current ) && ReferenceEquals( current, reservation );

	internal bool TryCancel( Reservation reservation ) =>
		Owns( reservation ) && reserved.Remove( reservation.Account );

	internal bool TryBind( Reservation reservation, Guid token )
	{
		if ( !Owns( reservation ) || token == Guid.Empty
			|| detained.ContainsValue( token ) || pending.ContainsValue( token ) ) return false;

		detained.Add( reservation.Account, token );
		reserved.Remove( reservation.Account );
		return true;
	}

	// Call only after a committed manual release or with a row returned by TryAdvance.
	// Moving an existing slot never requires spare capacity, even for a full expiry batch.
	internal bool TryQueue( long account, Guid token )
	{
		if ( disposed || account <= 0 || token == Guid.Empty ) return false;
		if ( pending.TryGetValue( account, out var queued ) ) return queued == token;
		if ( !detained.TryGetValue( account, out var bound ) || bound != token ) return false;

		pending.Add( account, token );
		detained.Remove( account );
		return true;
	}

	internal bool TryGetPending( long account, out Guid token ) => pending.TryGetValue( account, out token );

	internal bool TryComplete( long account, Guid token ) =>
		TryGetPending( account, out var queued ) && queued == token && pending.Remove( account );

	public void Dispose()
	{
		disposed = true;
		reserved.Clear();
		detained.Clear();
		pending.Clear();
	}
}
