#nullable enable
using System.Security.Cryptography;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>One exclusive writer for a separate property funding history.
/// Opening positions and prior receipt coverage must be independently verified.</summary>
internal abstract class PropertyFundsJournal
{
	protected const string DirectoryName = "drn_property/funds";
	protected abstract IEnumerable<string> Files();
	protected abstract byte[] Read( string path );
	protected abstract void Create( string path, byte[] bytes );
	protected virtual bool Available => true;

	private sealed record Row( int Version, int Sequence, byte[] Previous, PropertyIntent Terms,
		PropertyFundsState State, Guid Posting, AccountPosition Before, AccountPosition After,
		PropertyTitleReceipt? Title, bool CancellationFinal );
	private sealed record Entry( Row Data, byte[] Digest );
	private static readonly JsonSerializerOptions Options = new()
	{
		AllowDuplicateProperties = false,
		RespectRequiredConstructorParameters = true
	};

	internal sealed class Generation
	{
		internal int LogicalCount { get; }

		public Generation( int logicalCount )
		{
			LogicalCount = logicalCount;
		}
	}

	/// <summary>Opaque match against an independent checkpoint for one idle publication.</summary>
	internal sealed class ContinuityMatch
	{
		private readonly Generation observed;

		private ContinuityMatch( Generation observed ) => this.observed = observed;

		internal static ContinuityMatch? Compare( PropertyFundsJournal journal, long expectedSequence, byte[]? expectedTip,
			bool firstInstallApproved = false )
		{
			if ( journal?.CurrentGeneration is not { } current || expectedTip is null ) return null;

			// Hold and settlement are separate rows even for a single transaction.
			var ledger = journal.ledger!;
			var count = ledger.Rows.Count;
			var tip = ledger.Tail;
			if ( expectedSequence != count ) return null;
			if ( firstInstallApproved )
				return count == 0 && expectedTip.Length == 0 && tip.Length == 0 ? new( current ) : null;

			return count > 0 && expectedTip.Length == 32 && tip.SequenceEqual( expectedTip ) ? new( current ) : null;
		}

		internal bool IsCurrent( PropertyFundsJournal journal ) => journal?.IsCurrent( observed ) == true;
	}

	private sealed class Ledger( PropertyIntentFunds opening )
	{
		internal PropertyIntentFunds Funds { get; private set; } = opening;
		internal readonly List<byte[]> Rows = new();
		internal byte[] Tail { get; private set; } = [];
		internal int LogicalCount { get; private set; }
		internal bool Complete => postings.Count == Rows.Count && phases.Count == Rows.Count
			&& transactions.Count == LogicalCount;
		private readonly HashSet<Guid> transactions = new();
		private readonly Dictionary<Guid, PropertyPosting.Phase> postings = new();
		private readonly Dictionary<(Guid TransactionId, PropertyFundsState State), PropertyPosting.Phase> phases = new();

		internal PropertyPosting.Phase? FindPhase( Guid transactionId, PropertyFundsState state )
		{
			if ( !phases.TryGetValue( (transactionId, state), out var phase )
				|| phase.Terms.TransactionId != transactionId || phase.State != state
				|| !ReferenceEquals( postings.GetValueOrDefault( phase.Receipt ), phase ) ) return null;
			return phase;
		}

		internal IEnumerable<PropertyFundsReceipt> Receipts()
		{
			foreach ( var id in transactions.OrderBy( id => id ) )
			{
				var evidence = Funds.Lookup( id );
				if ( evidence.State != PropertyEvidenceState.Found || evidence.Value.Terms.TransactionId != id )
					yield break; // Capture checks the independently counted number of first phases.
				yield return evidence.Value;
			}
		}

		internal PropertyFundsResult Check( PropertyPosting.Phase phase, out PropertyIntentFunds next )
		{
			next = Funds;
			if ( phase is null || phase.After?.Valid != true || phase.Before?.Valid != true
				|| phase.CancellationFinal != (phase.State == PropertyFundsState.Cancelled) )
				return PropertyFundsResult.Rejected;

			var result = Funds.Transition( phase.Before, phase.Terms, phase.Intent, phase.Title,
				phase.State, phase.Receipt, out next, phase.CancellationFinal );
			if ( result == PropertyFundsResult.Repeated )
			{
				// A historical hold can be retried after its title was acquired. The evidence
				// may have advanced, but the original posting and both endpoints must match.
				var saved = FindPhase( phase.Terms.TransactionId, phase.State );
				if ( saved is null || saved.Receipt != phase.Receipt || saved.Terms != phase.Terms
					|| saved.Before != phase.Before || saved.After != phase.After )
					return PropertyFundsResult.Conflict;
			}
			if ( result == PropertyFundsResult.Applied && next.Balance( phase.Terms.Buyer )?.Position != phase.After )
				return PropertyFundsResult.Rejected;
			return result;
		}

		internal void Publish( PropertyPosting.Phase phase, PropertyIntentFunds next, byte[] bytes, byte[] digest )
		{
			postings.Add( phase.Receipt, phase );
			phases.Add( (phase.Terms.TransactionId, phase.State), phase );
			var id = phase.Terms.TransactionId;
			if ( Funds.Lookup( id ).State == PropertyEvidenceState.Missing ) LogicalCount = checked(LogicalCount + 1);
			transactions.Add( id );
			Rows.Add( bytes );
			Tail = digest;
			Funds = next;
		}
	}

	private Ledger? ledger;
	private Generation? generation;
	private byte[]? uncertain;
	private bool busy;

	internal Generation? CurrentGeneration => !busy && Available && ledger is { Complete: true }
		&& generation?.LogicalCount == ledger.LogicalCount ? generation : null;
	internal bool Ready => CurrentGeneration != null;
	internal bool IsCurrent( Generation? expected ) => expected != null && ReferenceEquals( expected, CurrentGeneration );
	internal PropertyBalance? Balance( long account ) => Ready ? ledger!.Funds.Balance( account ) : null;
	internal PropertyEvidence<PropertyFundsReceipt> Lookup( Guid id ) => Ready ? ledger!.Funds.Lookup( id ) : default;

	/// <summary>Read one historical phase from the exact idle publication. A missing result
	/// is never authority to post a debit or release a hold.</summary>
	/// <remarks>For a single debit under continuous account exclusion, verify both phases
	/// against the same terms and generation and require Held.After == Settled.Before.
	/// Held.Receipt identifies the reservation. Only the funds journal advances at that step.
	/// Match the original profile position to Held.Before, then use the transaction ID,
	/// Settled.Receipt as the debit posting ID and the agreed price. Verify title evidence
	/// and profile history separately. A cancellation or hold alone cannot prove payment.</remarks>
	internal PropertyPosting.Phase? FindPhase( Guid transactionId, PropertyFundsState state, Generation expected )
	{
		if ( transactionId == Guid.Empty || state is not (PropertyFundsState.Held or PropertyFundsState.Settled or PropertyFundsState.Cancelled)
			|| !IsCurrent( expected ) ) return null;

		var phase = ledger!.FindPhase( transactionId, state );
		return IsCurrent( expected ) ? phase : null;
	}

	internal PropertyRecoverySnapshot<PropertyFundsReceipt> Capture( Guid boundary, Generation? expected )
	{
		if ( expected == null || !IsCurrent( expected ) ) return default;
		var snapshot = PropertyRecoverySnapshot<PropertyFundsReceipt>.Capture( boundary, expected.LogicalCount, ledger!.Receipts() );
		return IsCurrent( expected ) ? snapshot : default;
	}

	private static string Name( int sequence ) => $"{sequence:D10}.json";
	private static string PathFor( int sequence ) => $"{DirectoryName}/{Name( sequence )}";

	private static byte[] Encode( Ledger current, PropertyPosting.Phase phase, out byte[] digest )
	{
		var row = new Row( 1, checked(current.Rows.Count + 1), current.Tail, phase.Terms, phase.State,
			phase.Receipt, phase.Before, phase.After,
			phase.Title.State == PropertyEvidenceState.Found ? phase.Title.Value : null, phase.CancellationFinal );
		digest = SHA256.HashData( JsonSerializer.SerializeToUtf8Bytes( row, Options ) );
		return JsonSerializer.SerializeToUtf8Bytes( new Entry( row, digest ), Options );
	}

	private IEnumerable<byte[]> ReadRows()
	{
		var index = 0;
		var known = ledger?.Rows.Count ?? 0;
		foreach ( var name in Files().OrderBy( name => name, StringComparer.Ordinal ) )
		{
			index = checked(index + 1);
			if ( name != Name( index ) ) throw new InvalidOperationException( "Invalid property funding sequence." );
			var bytes = Read( PathFor( index ) );
			if ( index <= known && !ledger!.Rows[index - 1].SequenceEqual( bytes ) )
				throw new InvalidOperationException( "Property funding history changed." );
			if ( index > known && uncertain != null && (index != known + 1 || !uncertain.SequenceEqual( bytes )) )
				throw new InvalidOperationException( "Unexpected property funding after uncertain write." );
			yield return bytes;
		}
		if ( index < known || (index == known && uncertain != null) )
			throw new InvalidOperationException( "Incomplete property funding history." );
	}

	/// <summary>Replay historical phase evidence privately. The coordinator must separately
	/// reconcile the current intent and acquisition journals before permitting use.</summary>
	internal void Recover( IEnumerable<AccountPosition> opening, IEnumerable<Guid> priorPostings )
	{
		if ( busy ) throw new InvalidOperationException( "Property funding journal is busy." );
		busy = true;
		generation = null;
		try
		{
			if ( !Available ) throw new InvalidOperationException( "Property funding unavailable." );
			var start = PropertyIntentFunds.Start( opening, priorPostings )
				?? throw new InvalidOperationException( "Invalid property funding baseline." );
			var restored = new Ledger( start );
			foreach ( var bytes in ReadRows() )
			{
				var row = JsonSerializer.Deserialize<Entry>( bytes, Options )?.Data
					?? throw new InvalidOperationException( "Missing property funding row." );
				var id = row.Terms.TransactionId;
				var title = row.Title is { } receipt ? PropertyEvidence<PropertyTitleReceipt>.Found( id, receipt )
					: PropertyEvidence<PropertyTitleReceipt>.Missing( id );
				var phase = new PropertyPosting.Phase( row.Before, row.After, row.Terms,
					PropertyEvidence<PropertyIntent>.Found( id, row.Terms ), title, row.State, row.Posting, row.CancellationFinal );
				if ( restored.Check( phase, out var next ) != PropertyFundsResult.Applied )
					throw new InvalidOperationException( "Invalid property funding transition." );
				var canonical = Encode( restored, phase, out var digest );
				if ( !canonical.SequenceEqual( bytes ) ) throw new InvalidOperationException( "Property funding history mismatch." );
				restored.Publish( phase, next, canonical, digest );
			}
			ledger = restored;
			uncertain = null;
			generation = new( restored.LogicalCount );
		}
		finally { busy = false; }
	}

	/// <summary>Use verified evidence collected under exclusion. Storage failures require recovery.</summary>
	internal PropertyFundsResult Transition( PropertyPosting.Phase request )
	{
		if ( !Ready ) return PropertyFundsResult.Unavailable;
		busy = true;
		try
		{
			var current = ledger!;
			if ( ReadRows().Count() != current.Rows.Count )
				throw new InvalidOperationException( "Unexpected property funding append." );
			var result = current.Check( request, out var next );
			if ( result != PropertyFundsResult.Applied ) return result;

			var path = PathFor( checked(current.Rows.Count + 1) );
			var bytes = Encode( current, request, out var digest );
			uncertain = bytes;
			Create( path, bytes.ToArray() );
			if ( !bytes.SequenceEqual( Read( path ) ) )
				throw new InvalidOperationException( "Property funding readback failed." );

			current.Publish( request, next, bytes, digest );
			uncertain = null;
			generation = new( current.LogicalCount );
			return PropertyFundsResult.Applied;
		}
		catch
		{
			generation = null;
			throw;
		}
		finally { busy = false; }
	}
}
