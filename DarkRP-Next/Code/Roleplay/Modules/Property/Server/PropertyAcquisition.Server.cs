#nullable enable
namespace DarkRPNext;

internal readonly record struct PropertyAcquisition( Guid TransactionId, PropertyKey Key, long VacantRevision, long Buyer );

internal enum AcquisitionResult { Unavailable, Missing, Conflict, Rejected, Committed, AlreadyCommitted }

internal abstract partial class PropertyJournal
{
	private readonly Dictionary<PropertyKey, AcquisitionReservation> pending = new();

	// Separate from title continuity. A reservation made and released inside a verifier
	// must remain observable without invalidating a normal purchase's journal checkpoint.
	internal readonly record struct ClaimGeneration( Generation Publication, object Identity );
	private object claimIdentity = new();
	internal ClaimGeneration? CurrentClaims => CurrentGeneration is { } publication
		? new ClaimGeneration( publication, claimIdentity ) : null;

	// Historical titles remain in the journal. Only these two public ladder hatches left the market.
	internal static bool IsRetiredHatch( PropertyKey key ) =>
		key.MapId == "thieves.rpdowntown3t" && key.GroupId is ("downtown.trade_manhole001" or "downtown.trade_manhole002");

	/// <summary>Read-only check against the recovered ledger. Only an observed vacant title qualifies.</summary>
	internal bool CanAcquire( PropertySnapshot expected, long account, int maxProperties ) =>
		Current( expected ) && expected is { Owner: null, IsWorld: false }
		&& !IsRetiredHatch( expected.Key ) && !pending.ContainsKey( expected.Key ) && HasCapacity( account, maxProperties );

	private bool HasCapacity( long account, int maxProperties, AcquisitionReservation? held = null )
	{
		if ( account <= 0 || maxProperties <= 0 ) return false;

		// The catalog can omit maps and groups. Count actual owners, then other pending claims.
		var remaining = maxProperties;
		foreach ( var title in titles.Values )
			if ( title.Owner == account && !IsRetiredHatch( title.Key ) && --remaining == 0 ) return false;
		foreach ( var claim in pending.Values )
			if ( claim != held && claim.Account == account && --remaining == 0 ) return false;
		return true;
	}

	/// <summary>Single host writer only. Dispose on all exit paths. No title or balance changes.</summary>
	internal AcquisitionReservation? ReserveAcquisition( PropertySnapshot expected, long account, int maxProperties, Guid session = default )
	{
		if ( !CanAcquire( expected, account, maxProperties ) ) return null;
		if ( session != Guid.Empty )
		{
			busy = true;
			try { if ( resolve( session ).Account != account ) return null; }
			finally { busy = false; }
		}
		var claim = new AcquisitionReservation( this, expected, account, session );
		pending.Add( expected.Key, claim );
		claimIdentity = new();
		return claim;
	}

	private Dictionary<Guid, PropertyAcquisition> acquisitions = new();

	// Count validated v2 transitions, independent of the export index. Every
	// journal publication gets a distinct token even if this count is unchanged.
	internal sealed class Generation
	{
		internal int LogicalCount { get; }

		public Generation( int logicalCount )
		{
			LogicalCount = logicalCount;
		}
	}

	private Generation? generation;
	internal Generation? CurrentGeneration =>
		Ready && !busy ? generation : null;

	internal bool IsCurrent( Generation? expected ) =>
		expected is not null && ReferenceEquals( expected, CurrentGeneration );

	/// <summary>All historical acquisitions across maps. Null means unavailable.
	/// Retain the generation and recheck it after collecting all recovery sources.</summary>
	internal IReadOnlyList<PropertyAcquisition>? CaptureAcquisitions( Generation? expected )
	{
		if ( expected is null || !IsCurrent( expected ) ) return null;
		var rows = acquisitions.Values.ToArray();
		return rows.Length == expected.LogicalCount && IsCurrent( expected ) ? Array.AsReadOnly( rows ) : null;
	}

	private static PropertyAcquisition Receipt( Guid id, PropertySnapshot acquired ) =>
		new( id, acquired.Key, acquired.Revision - 1, acquired.Owner!.Value );

	/// <summary>Historical result only. The buyer may no longer own this title.</summary>
	internal AcquisitionResult AcquisitionStatus( PropertyAcquisition request )
	{
		if ( !Ready || busy ) return AcquisitionResult.Unavailable;
		if ( request.TransactionId == Guid.Empty || request.Buyer <= 0 || !request.Key.Valid || request.VacantRevision <= 0 )
			return AcquisitionResult.Rejected;
		if ( !acquisitions.TryGetValue( request.TransactionId, out var saved ) ) return AcquisitionResult.Missing;
		return saved == request ? AcquisitionResult.AlreadyCommitted : AcquisitionResult.Conflict;
	}

	/// <summary>Title-side check only. The caller must verify the exact intent and independently
	/// establish that no later acquisition can commit before cancelling funds.</summary>
	internal bool CanCancelAcquisition( PropertyAcquisition request ) =>
		AcquisitionStatus( request ) == AcquisitionResult.Missing
		&& Find( request.Key ) is { Owner: null, IsWorld: false } vacant
		&& vacant.Revision == request.VacantRevision
		&& !pending.ContainsKey( request.Key )
		&& !pending.Values.Any( claim => claim.Account == request.Buyer );

	/// <summary>Exclude acquisitions through the synchronous funds append and readback.
	/// A failure after entering the callback can still mean a durable write. Recover before retry.</summary>
	internal bool WithCancellationGuard( PropertyAcquisition request, Func<bool> append )
	{
		if ( append is null || CurrentClaims is not { } claims || !CanCancelAcquisition( request ) ) return false;

		busy = true;
		try
		{
			if ( !append() ) return false;
		}
		finally { busy = false; }

		return CurrentClaims == claims && CanCancelAcquisition( request );
	}

	/// <summary>Check the live session and trusted limit immediately before creating the title row.
	/// The caller returns zero for any failed host check. Storage exceptions require recovery.</summary>
	internal AcquisitionResult CommitAcquisition( PropertyAcquisition request, AcquisitionReservation claim,
		Func<int> authorizedLimit, Func<bool>? stillCurrent = null )
	{
		var status = AcquisitionStatus( request );
		if ( status != AcquisitionResult.Missing ) return status;
		if ( claim is null || claim.Session == Guid.Empty || authorizedLimit is null
			|| pending.GetValueOrDefault( request.Key ) != claim || request.Buyer != claim.Account
			|| Find( request.Key ) is not { Owner: null, IsWorld: false } vacant
			|| vacant != claim.Vacancy || vacant.Revision != request.VacantRevision ) return AcquisitionResult.Rejected;

		busy = true;
		try
		{
			var next = new PropertySnapshot( request.Key, checked(vacant.Revision + 1), claim.Account, false, [] );
			bool Authorized()
			{
				var limit = authorizedLimit();
				return resolve( claim.Session ).Account == claim.Account
					// Actor resolution can run host policy. Reject a superseded limit before counting slots.
					&& (stillCurrent is null || stillCurrent())
					&& pending.GetValueOrDefault( request.Key ) == claim && HasCapacity( claim.Account, limit, claim );
			}
			return Append( next, Authorized, request.TransactionId ) ? AcquisitionResult.Committed : AcquisitionResult.Rejected;
		}
		finally
		{
			claim.Dispose();
			busy = false;
		}
	}

	internal sealed class AcquisitionReservation( PropertyJournal journal, PropertySnapshot expected, long account, Guid session ) : IDisposable
	{
		internal PropertySnapshot Vacancy { get; } = expected;
		internal Guid Session { get; } = session;
		internal long Account { get; } = account;

		// Reference identity prevents an old callback from releasing a later claim on the same key.
		private bool Held => journal.pending.GetValueOrDefault( Vacancy.Key ) == this;

		internal bool IsCurrent( PropertySnapshot observed, long buyer, int maxProperties ) =>
			buyer == Account && observed == Vacancy && journal.Current( Vacancy ) && Held
			&& journal.HasCapacity( Account, maxProperties, this );

		public void Dispose()
		{
			if ( !Held ) return;
			journal.pending.Remove( Vacancy.Key );
			journal.claimIdentity = new();
		}
	}
}
