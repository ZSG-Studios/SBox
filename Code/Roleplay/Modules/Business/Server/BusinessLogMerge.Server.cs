namespace DarkRPNext;

/// <summary>
/// The business log across restarts (R-12), pure: rows kept in memory since the host started come first; then ledger
/// rows older than <c>since</c> (the money history from before the restart), newest first, up to
/// <c>count</c>. <c>nameOf</c> names an actor account.
/// </summary>
internal static class BusinessLogMerge
{
	internal static IReadOnlyList<DrnBusinessLogRow> Merge( IReadOnlyList<DrnBusinessLogRow> live, IReadOnlyList<BusinessLedgerRow> history,
		long since, int count, Func<long, string> nameOf )
	{
		live ??= Array.Empty<DrnBusinessLogRow>();
		if ( count <= 0 ) return Array.Empty<DrnBusinessLogRow>();
		if ( live.Count >= count || history is null ) return live.Take( count ).ToArray();
		var older = history
			.Where( r => r.UnixSeconds < since )
			.OrderByDescending( r => r.UnixSeconds )
			.Select( r => new DrnBusinessLogRow( LogKindOf( r.Kind ), Math.Abs( r.Delta ), r.Actor,
				r.Actor > 0 ? nameOf?.Invoke( r.Actor ) ?? "" : r.Kind is BusinessEntryKind.Funding ? "City" : "", "", r.UnixSeconds ) );
		return live.Concat( older ).Take( count ).ToArray();
	}

	/// <summary>
	/// The log row for an entry that was only confirmed on a retry: a sale, service or contract shows what was paid, the
	/// rest what the business account gained or lost. Null when there is nothing to show. Wages and funding log themselves.
	/// </summary>
	internal static (DrnBusinessLogKind Kind, long Amount)? Confirmed( BusinessEntry entry, long account )
	{
		if ( entry is null || entry.Kind is BusinessEntryKind.Wage or BusinessEntryKind.Funding ) return null;
		var amount = entry.Kind is BusinessEntryKind.Sale or BusinessEntryKind.Service or BusinessEntryKind.Contract
			? -entry.Legs.Where( l => l.Delta < 0 ).Sum( l => (long)l.Delta )
			: BusinessPayouts.DeltaFor( entry, account );
		return amount == 0 ? null : (LogKindOf( entry.Kind ), amount);
	}

	internal static DrnBusinessLogKind LogKindOf( BusinessEntryKind kind ) => kind switch
	{
		BusinessEntryKind.Sale => DrnBusinessLogKind.Sale,
		BusinessEntryKind.Service => DrnBusinessLogKind.Service,
		BusinessEntryKind.NpcSale => DrnBusinessLogKind.NpcSale,
		BusinessEntryKind.Wage => DrnBusinessLogKind.Wage,
		BusinessEntryKind.Funding => DrnBusinessLogKind.Funding,
		BusinessEntryKind.Withdraw => DrnBusinessLogKind.Withdraw,
		BusinessEntryKind.Deposit => DrnBusinessLogKind.Deposit,
		BusinessEntryKind.Registration => DrnBusinessLogKind.Registration,
		BusinessEntryKind.Wholesale => DrnBusinessLogKind.Wholesale,
		BusinessEntryKind.Contract => DrnBusinessLogKind.Contract,
		BusinessEntryKind.Donation => DrnBusinessLogKind.Donation,
		_ => DrnBusinessLogKind.Other
	};
}
