#if SERVER
#nullable enable
namespace DarkRPNext;

internal sealed partial class PropertyContinuitySet
{
	/// <summary>Independent checkpoint for the first recorded intent before any funds write.
	/// The transaction and reserved hold posting identify the exact approval to retire.</summary>
	internal sealed record PreHoldApproval( PropertyIntent Terms, AccountPosition Buyer, Guid HoldPosting,
		JournalCheckpoint Intents, JournalCheckpoint Titles, JournalCheckpoint Funds );

	/// <summary>Trusted verifier result for the supplied approval under the paused writer lease.
	/// Count all approvals for this first transaction. Verify the exact manifest, installation,
	/// epoch, posting, freshness and unretired state outside the restored journals. Read the
	/// buyer position independently from profile history and rule out a corresponding debit.
	/// Confirm an intact empty funds backup explicitly. Return null on any uncertainty.</summary>
	internal sealed record PreHoldVerification( int ApprovalCount, bool Unretired,
		bool EmptyFundsBackupVerified, AccountPosition Buyer, PropertyIntent Terms, Guid HoldPosting );

	private PreHoldApproval? preHoldApproval;
	private Func<bool>? verifyPreHold;
	private bool checkingApproval;

	/// <summary>Only for recovery of a pending first hold. Never authorizes a funds write.
	/// The external authority must durably retire the approval before attempting that write.</summary>
	internal static PropertyContinuitySet? ComparePreHold( PropertyIntentJournal? intents, PropertyJournal? titles,
		PropertyFundsJournal? funds, PreHoldApproval? approval, Func<PreHoldApproval, PreHoldVerification?>? verify )
	{
		if ( approval is null || verify is null ) return null;
		return CompareFirstIntent( intents, titles, funds, approval, () =>
			verify( approval ) is { ApprovalCount: 1, Unretired: true, EmptyFundsBackupVerified: true } proof
			&& proof.Terms == approval.Terms && proof.HoldPosting == approval.HoldPosting && proof.Buyer == approval.Buyer );
	}

	/// <summary>Trusted external evidence for a cancellation-only retirement. The verifier must
	/// authenticate the exact original manifest and latest retirement under one exclusive lease.
	/// Any attempted hold or cancellation, even with an uncertain outcome, disqualifies this proof.
	/// Independently verify the opening roster, no debit and permanent exclusion of the unused
	/// hold ID across restart. Return null on any uncertainty.</summary>
	internal sealed record RetiredPreHoldVerification( CancellationVerification Cancellation, Guid HoldPosting,
		int ApprovalCount, bool RetiredForCancellation, bool HoldPostingRetired,
		bool NoFundsWriteAttempted, bool EmptyFundsBackupVerified, bool ProfileVerifiedWithoutDebit );

	/// <summary>Single offline observation only. Does not revive a pre-hold approval, return
	/// a continuity set, retire identities or authorize a write. Never cache across callbacks.</summary>
	internal static bool VerifyRetiredPreHold( PropertyIntentJournal? intents, PropertyJournal? titles,
		PropertyFundsJournal? funds, PreHoldApproval? original, CancellationApproval? cancellation, Guid lease,
		Func<PreHoldApproval, CancellationApproval, RetiredPreHoldVerification?>? verify )
	{
		if ( original is null || cancellation is null || verify is null || lease == Guid.Empty
			|| cancellation.Lease != lease || cancellation.Terms != original.Terms
			|| original.Buyer?.Valid != true || original.Buyer.Sequence >= int.MaxValue - 1
			|| cancellation.ProfileBefore != original.Buyer || cancellation.FundsBefore != original.Buyer
			|| cancellation.Posting == Guid.Empty || cancellation.Posting == original.Terms.TransactionId
			|| cancellation.Posting == original.HoldPosting || cancellation.Posting == original.Buyer.Receipt )
			return false;

		return CompareFirstIntent( intents, titles, funds, original, () =>
			verify( original, cancellation ) is
			{
				ApprovalCount: 1, RetiredForCancellation: true, HoldPostingRetired: true,
				NoFundsWriteAttempted: true, EmptyFundsBackupVerified: true, ProfileVerifiedWithoutDebit: true,
				Cancellation: { AcquisitionRetired: true, PostingExclusive: true, LeaseCurrent: true }
			} proof && proof.HoldPosting == original.HoldPosting && proof.Cancellation.Approval == cancellation
		) is not null;
	}

	// Both independent decisions require the same physical checkpoint and unchanged vacancy.
	// Only ComparePreHold may publish a reusable set for an active first approval.
	private static PropertyContinuitySet? CompareFirstIntent( PropertyIntentJournal? intents, PropertyJournal? titles,
		PropertyFundsJournal? funds, PreHoldApproval approval, Func<bool> verify )
	{
		if ( intents is null || titles is null || funds is null
			|| approval.Intents is not { Sequence: 1 } intent || approval.Titles is not { Sequence: > 0 } title
			|| approval.Funds is not { Sequence: 0 } funding || titles.CurrentGeneration?.LogicalCount != 0 )
			return null;

		var terms = approval.Terms;
		var buyer = approval.Buyer;
		var posting = approval.HoldPosting;
		if ( !terms.Valid || buyer?.Valid != true || buyer.Account != terms.Buyer || buyer.Balance < terms.Price
			|| posting == Guid.Empty || posting == terms.TransactionId || posting == buyer.Receipt
			|| buyer.Receipt == terms.TransactionId || intents.Status( terms ) != PropertyIntentResult.AlreadyRecorded
			|| funds.Balance( terms.Buyer ) is not { Holds: 0, Reserved: 0 } balance || balance.Position != buyer )
			return null;

		var set = Create( intents, titles, funds,
			PropertyIntentJournal.ContinuityMatch.Compare( intents, intent.Sequence, intent.ExpectedTip ),
			PropertyJournal.ContinuityMatch.Compare( titles, title.Sequence, title.ExpectedTip ),
			PropertyFundsJournal.ContinuityMatch.Compare( funds, funding.Sequence, funding.ExpectedTip, firstInstallApproved: true ) );
		if ( set is null || titles.CurrentClaims is not { } claims ) return null;

		var request = new PropertyAcquisition( terms.TransactionId, new( terms.MapId, terms.GroupId ),
			terms.VacantRevision, terms.Buyer );
		// Temporary reservations can change without publishing a new journal generation.
		set.preHoldApproval = approval;
		set.verifyPreHold = () => titles.CurrentClaims == claims && titles.CanCancelAcquisition( request )
			&& verify() && titles.CurrentClaims == claims && titles.CanCancelAcquisition( request );
		return set.IsCurrent( intents, titles, funds ) ? set : null;
	}

	// A denied or failed verification invalidates this set permanently. Retry with fresh evidence.
	private bool ApprovalCurrent()
	{
		if ( checkingApproval ) return false;
		checkingApproval = true;
		try
		{
			if ( verifyPreHold!() ) return true;
		}
		catch ( Exception ) { /* An unavailable verifier cannot attest to an unused approval. */ }
		finally { checkingApproval = false; }

		verifyPreHold = () => false;
		return false;
	}
}
#endif
