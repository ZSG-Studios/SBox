namespace DarkRPNext;

/// <summary>
/// The business log across restarts (R-12), pure: rows kept in memory since the host started come first; then ledger
/// rows older than <paramref name="since"/> (the money history from before the restart), newest first, up to
/// <paramref name="count"/>. <paramref name="nameOf"/> names an actor account.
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
