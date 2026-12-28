#if SERVER
namespace DarkRPNext;

// Offline evidence only. The host authenticates the original order, retained
// attempt and verified cold checkpoint independently of the damaged writer.
internal static class SalaryReconciliation
{
	internal static bool TryReview( AccountPosition[] before, SalaryPosting[] original,
		SalaryPosting[] attempted, SalaryBatchResult result, AccountPosition[] verifiedCold,
		out SalaryPosting[] suffix )
	{
		suffix = Array.Empty<SalaryPosting>();
		return result.Status == SalaryBatchStatus.Reconcile
			&& TryMatch( before, original, attempted, result.ConfirmedPrefix, result.UncertainReceipt, verifiedCold, out suffix );
	}

	// Requires independent confirmation that no create was in flight at this boundary.
	internal static bool TryReviewCleanStop( AccountPosition[] before, SalaryPosting[] original,
		SalaryPosting[] attempted, int confirmedCount, AccountPosition[] verifiedCold,
		out SalaryPosting[] suffix ) =>
		TryMatch( before, original, attempted, confirmedCount, null, verifiedCold, out suffix );

	private static bool TryMatch( AccountPosition[] before, SalaryPosting[] original,
		SalaryPosting[] attempted, int prefix, Guid? uncertainReceipt, AccountPosition[] verifiedCold,
		out SalaryPosting[] suffix )
	{
		suffix = Array.Empty<SalaryPosting>();
		if ( original is not { Length: > 0 and <= 64 }
			|| prefix < 0 || prefix > original.Length || attempted?.Length != original.Length
			|| before is null || before.Length < original.Length || verifiedCold?.Length != before.Length )
			return false;

		var plan = original.ToArray();
		if ( !plan.SequenceEqual( attempted ) ) return false;
		if ( uncertainReceipt is { } receipt && (prefix == plan.Length || receipt != plan[prefix].Receipt) )
			return false;

		// Check every position, including accounts that received no salary.
		// Transfer peers can share a previous receipt, but no new posting may reuse it.
		var roster = new Dictionary<long, int>();
		var receipts = new HashSet<Guid>();
		for ( var i = 0; i < before.Length; i++ )
		{
			var position = before[i];
			if ( position?.Valid != true || !roster.TryAdd( position.Account, i ) ) return false;
			receipts.Add( position.Receipt );
		}

		var paid = prefix;
		for ( var i = 0; i < plan.Length; i++ )
		{
			var posting = plan[i];
			var prior = posting.Before;
			if ( !posting.Valid || !receipts.Add( posting.Receipt )
				|| !roster.Remove( prior.Account, out var slot ) || before[slot] != prior ) return false;

			var cold = verifiedCold[slot];
			if ( uncertainReceipt.HasValue && i == prefix && cold != prior ) paid++;
			var expected = i < paid ? prior with
			{
				Sequence = prior.Sequence + 1,
				Balance = prior.Balance + posting.Net,
				Receipt = posting.Receipt
			} : prior;
			if ( cold != expected ) return false;
		}

		foreach ( var slot in roster.Values )
			if ( verifiedCold[slot] != before[slot] ) return false;

		suffix = plan.Skip( paid ).ToArray();
		return true;
	}
}
#endif
