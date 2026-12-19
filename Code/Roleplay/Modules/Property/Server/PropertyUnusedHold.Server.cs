#if SERVER
#nullable enable
namespace DarkRPNext;

internal sealed partial class PropertyContinuitySet
{
	/// <summary>The independent authority authenticates the original first-intent manifest,
	/// cancellation-only retirement, exact final posting and absence of a debit. Confirm that
	/// the unused hold ID is permanently excluded across restart under the current lease.
	/// Verify historical journal prefixes externally when later rows exist.</summary>
	internal sealed record UnusedHoldVerification( PreHoldApproval Original, Guid CancellationPosting,
		Guid Lease, int ApprovalCount, bool PermanentlyRetired, bool LeaseCurrent );

	private bool checkingUnusedHold;

	/// <summary>After reconciliation, before verifying the complete profile roster. Add a
	/// nonempty result to the non-postable IDs alongside the transaction and cancellation.
	/// An explicit empty list is valid only when no cancellation lacks a hold.</summary>
	internal bool TryVerifyUnusedHold( PropertyIntentJournal intents, PropertyJournal titles, PropertyFundsJournal funds,
		PreHoldApproval[] originals, Guid lease, Func<PreHoldApproval, Guid, UnusedHoldVerification?>? verify,
		out Guid unusedPosting )
	{
		unusedPosting = Guid.Empty;
		if ( checkingUnusedHold || originals is null || originals.Length > 1 || lease == Guid.Empty ) return false;
		checkingUnusedHold = true;
		try
		{
			var original = originals.Length == 1 ? originals[0] : null;
			if ( originals.Length == 1 && original is null ) return false;
			if ( titles?.CurrentClaims is not { } claims || !IsCurrent( intents, titles, funds )
				|| funds.CurrentGeneration is not { } version || funds.Capture( lease, version ).Rows is not { } rows )
				return false;

			PropertyPosting.Phase? terminal = null;
			foreach ( var row in rows )
			{
				var id = row.Terms.TransactionId;
				var held = funds.FindPhase( id, PropertyFundsState.Held, version );
				var latest = funds.FindPhase( id, row.State, version );
				if ( latest is null || latest.Terms != row.Terms || intents.Status( row.Terms ) != PropertyIntentResult.AlreadyRecorded )
					return false;
				if ( original is not null && (original.HoldPosting == id || original.HoldPosting == held?.Receipt
					|| original.HoldPosting == latest.Receipt) ) return false;
				if ( row.State != PropertyFundsState.Cancelled || held is not null ) continue;
				if ( terminal is not null ) return false;
				terminal = latest;
			}

			if ( terminal is null ) return original is null && IsCurrent( intents, titles, funds ) && titles.CurrentClaims == claims;
			if ( original is null || verify is null || !MatchesUnusedHold( original, terminal )
				|| intents.Status( original.Terms with { TransactionId = original.HoldPosting } ) != PropertyIntentResult.Missing )
				return false;

			if ( intents.CurrentGeneration?.LogicalCount == 1
				&& PropertyIntentJournal.ContinuityMatch.Compare( intents, 1, original.Intents.ExpectedTip ) is null ) return false;

			var terms = original.Terms;
			var request = new PropertyAcquisition( terms.TransactionId, new( terms.MapId, terms.GroupId ),
				terms.VacantRevision, terms.Buyer );
			if ( titles.AcquisitionStatus( request ) != AcquisitionResult.Missing
				|| verify( original, terminal.Receipt ) is not { ApprovalCount: 1, PermanentlyRetired: true, LeaseCurrent: true } proof
				|| proof.Lease != lease || proof.CancellationPosting != terminal.Receipt
				|| !SameOriginal( original, proof.Original ) || originals[0] != original
				|| !IsCurrent( intents, titles, funds ) || titles.CurrentClaims != claims ) return false;

			unusedPosting = original.HoldPosting;
			return true;
		}
		catch ( Exception ) { return false; }
		finally { checkingUnusedHold = false; }
	}

	// A separately decoded manifest has different checkpoint objects even for identical bytes.
	private static bool SameOriginal( PreHoldApproval expected, PreHoldApproval? actual )
	{
		static bool Same( JournalCheckpoint left, JournalCheckpoint? right ) =>
			right is not null && left.Sequence == right.Sequence && right.ExpectedTip is { } tip
			&& left.ExpectedTip!.SequenceEqual( tip );

		return actual is not null && expected.Terms == actual.Terms && expected.Buyer == actual.Buyer
			&& expected.HoldPosting == actual.HoldPosting && Same( expected.Intents, actual.Intents )
			&& Same( expected.Titles, actual.Titles ) && Same( expected.Funds, actual.Funds );
	}

	private static bool MatchesUnusedHold( PreHoldApproval original, PropertyPosting.Phase terminal )
	{
		var before = original.Buyer;
		var terms = original.Terms;
		return original.Intents is { Sequence: 1, ExpectedTip.Length: 32 }
			&& original.Titles is { Sequence: > 0, ExpectedTip.Length: 32 }
			&& original.Funds is { Sequence: 0, ExpectedTip.Length: 0 }
			&& before?.Valid == true && before.Account == terms.Buyer && before.Balance >= terms.Price
			&& original.HoldPosting != Guid.Empty && original.HoldPosting != before.Receipt
			&& terminal.CancellationFinal && terminal.Terms == terms && terminal.Before == before
			&& terminal.Title.State == PropertyEvidenceState.Missing
			&& terminal.After == new AccountPosition( terms.Buyer, checked(before.Sequence + 1), before.Balance, terminal.Receipt );
	}
}
#endif
