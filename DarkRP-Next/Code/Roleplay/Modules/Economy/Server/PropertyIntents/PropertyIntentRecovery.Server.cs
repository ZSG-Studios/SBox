#nullable enable
namespace DarkRPNext;

/// <summary>Detached rows from a verified recovery boundary. Default means unavailable.
/// The adapter supplies the independently verified count before collection.</summary>
internal readonly struct PropertyRecoverySnapshot<T> where T : struct
{
	internal Guid Boundary { get; }
	internal IReadOnlyList<T>? Rows { get; }

	private PropertyRecoverySnapshot( Guid boundary, List<T> rows )
	{
		Boundary = boundary;
		Rows = rows.AsReadOnly();
	}

	internal static PropertyRecoverySnapshot<T> Capture( Guid boundary, int expectedCount, IEnumerable<T>? source )
	{
		if ( boundary == Guid.Empty || expectedCount < 0 || source == null ) return default;
		var rows = new List<T>();
		foreach ( var row in source )
		{
			if ( rows.Count == expectedCount ) return default;
			rows.Add( row );
		}
		return rows.Count == expectedCount ? new( boundary, rows ) : default;
	}
}

internal abstract partial class PropertyIntentJournal
{
	/// <summary>Export the complete recovered index under the coordinator's boundary.
	/// Retain expected and check IsCurrent again before consuming the combined plan.</summary>
	internal PropertyRecoverySnapshot<PropertyIntent> Capture( Guid boundary, Generation? expected )
	{
		if ( expected == null || !IsCurrent( expected ) ) return default;
		var snapshot = PropertyRecoverySnapshot<PropertyIntent>.Capture( boundary, expected.LogicalCount, intents.Values );
		return IsCurrent( expected ) ? snapshot : default;
	}
}

internal readonly record struct PropertyRecoveryKey( string MapId, string GroupId );
internal readonly record struct PropertyRecoveryEntry( Guid TransactionId, PropertyPaymentDecision Decision );
internal enum PropertyRecoveryStatus { Unavailable, Rejected, Blocked, Clear }

/// <summary>Read-only assessment of one recovery boundary. Never authorizes gameplay or payments.</summary>
internal sealed class PropertyRecoveryPlan
{
	internal PropertyRecoveryStatus Status { get; }
	internal Guid Boundary { get; }
	internal IReadOnlyList<PropertyRecoveryEntry> Entries { get; }
	internal IReadOnlyList<long> BlockedAccounts { get; }
	internal IReadOnlyList<PropertyRecoveryKey> BlockedKeys { get; }
	internal bool BlocksAll => Status is PropertyRecoveryStatus.Unavailable or PropertyRecoveryStatus.Rejected;

	internal bool BlocksAccount( long account ) => BlocksAll || BlockedAccounts.Contains( account );
	internal bool BlocksKey( PropertyRecoveryKey key ) => BlocksAll || BlockedKeys.Contains( key );

	private PropertyRecoveryPlan( PropertyRecoveryStatus status, Guid boundary = default,
		PropertyRecoveryEntry[]? entries = null, long[]? accounts = null, PropertyRecoveryKey[]? keys = null )
	{
		Status = status;
		Boundary = boundary;
		Entries = Array.AsReadOnly( entries ?? [] );
		BlockedAccounts = Array.AsReadOnly( accounts ?? [] );
		BlockedKeys = Array.AsReadOnly( keys ?? [] );
	}

	private static PropertyEvidence<T> Lookup<T>( Dictionary<Guid, T> rows, Guid id ) where T : struct =>
		rows.TryGetValue( id, out var row ) ? PropertyEvidence<T>.Found( id, row ) : PropertyEvidence<T>.Missing( id );

	internal static PropertyRecoveryPlan Build( PropertyRecoverySnapshot<PropertyIntent> intents,
		PropertyRecoverySnapshot<PropertyTitleReceipt> titles, PropertyRecoverySnapshot<PropertyFundsReceipt> funds )
	{
		var boundary = intents.Boundary;
		if ( boundary == Guid.Empty || titles.Boundary != boundary || funds.Boundary != boundary
			|| intents.Rows == null || titles.Rows == null || funds.Rows == null )
			return new( PropertyRecoveryStatus.Unavailable );

		var agreements = new Dictionary<Guid, PropertyIntent>();
		var acquisitions = new Dictionary<Guid, PropertyTitleReceipt>();
		var payments = new Dictionary<Guid, PropertyFundsReceipt>();
		foreach ( var row in intents.Rows )
			if ( !agreements.TryAdd( row.TransactionId, row ) ) return new( PropertyRecoveryStatus.Rejected );

		// Each historical acquisition consumes a vacancy and its following owner revision.
		// Neither revision can also belong to another acquisition of the same map and group.
		var revisions = new HashSet<(PropertyRecoveryKey Key, long Revision)>();
		foreach ( var row in titles.Rows )
		{
			var key = new PropertyRecoveryKey( row.MapId, row.GroupId );
			if ( !row.Valid || !acquisitions.TryAdd( row.TransactionId, row )
				|| !revisions.Add( (key, row.VacantRevision) ) || !revisions.Add( (key, row.VacantRevision + 1) ) )
				return new( PropertyRecoveryStatus.Rejected );
		}

		foreach ( var row in funds.Rows )
			if ( !payments.TryAdd( row.Terms.TransactionId, row ) ) return new( PropertyRecoveryStatus.Rejected );

		var entries = new List<PropertyRecoveryEntry>();
		var accounts = new HashSet<long>();
		var keys = new HashSet<PropertyRecoveryKey>();
		var ids = agreements.Keys.Union( acquisitions.Keys ).Union( payments.Keys );
		foreach ( var id in ids.OrderBy( id => id ) )
		{
			var intent = Lookup( agreements, id );
			var title = Lookup( acquisitions, id );
			var payment = Lookup( payments, id );
			var decision = PropertyIntentReconciliation.Decide( id, intent, title, payment );
			if ( decision is not (PropertyPaymentDecision.PendingHold or PropertyPaymentDecision.PendingTitle
				or PropertyPaymentDecision.PendingSettlement or PropertyPaymentDecision.Orphaned
				or PropertyPaymentDecision.Settled or PropertyPaymentDecision.Cancelled) )
				return new( PropertyRecoveryStatus.Rejected );

			entries.Add( new( id, decision ) );
			if ( decision is PropertyPaymentDecision.Settled or PropertyPaymentDecision.Cancelled ) continue;

			// Exact identity is established above. Preserve title-only and funds-only orphans.
			var identity = title.State == PropertyEvidenceState.Found ? title.Value
				: PropertyTitleReceipt.From( intent.State == PropertyEvidenceState.Found ? intent.Value : payment.Value.Terms );
			accounts.Add( identity.Buyer );
			keys.Add( new( identity.MapId, identity.GroupId ) );
		}

		return new( accounts.Count == 0 ? PropertyRecoveryStatus.Clear : PropertyRecoveryStatus.Blocked,
			boundary, entries.ToArray(), accounts.OrderBy( account => account ).ToArray(),
			keys.OrderBy( key => key.MapId, StringComparer.Ordinal ).ThenBy( key => key.GroupId, StringComparer.Ordinal ).ToArray() );
	}
}
