#if SERVER
#nullable enable
namespace DarkRPNext;

internal sealed partial class PropertyContinuitySet
{
	// Profile and funds sequences differ after a hold. Bind both positions to the same decision.
	internal sealed record CancellationApproval( PropertyIntent Terms, AccountPosition ProfileBefore,
		AccountPosition FundsBefore, Guid Posting, Guid Lease );

	internal sealed record CancellationVerification( CancellationApproval Approval, bool AcquisitionRetired,
		bool PostingExclusive, bool LeaseCurrent );

	private bool checkingCancellation;

	/// <summary>Read-only, synchronous check under the exclusive installation lease.
	/// The independent verifier must authenticate the latest unsuperseded approval, profile
	/// position and absence of a debit, durable acquisition retirement across restart,
	/// global posting reservation and current lease. Return null on any uncertainty.
	/// A true result cannot be cached or used outside this lease.</summary>
	internal bool VerifyCancellation( PropertyIntentJournal intents, PropertyJournal titles, PropertyFundsJournal funds,
		CancellationApproval approval, Guid lease, Func<CancellationApproval, CancellationVerification?> verify )
	{
		if ( checkingCancellation || verify is null || approval is null || lease == Guid.Empty
			|| approval.Lease != lease || !approval.Terms.Valid || approval.ProfileBefore?.Valid != true
			|| approval.FundsBefore?.Valid != true ) return false;

		var terms = approval.Terms;
		var profile = approval.ProfileBefore;
		var position = approval.FundsBefore;
		var posting = approval.Posting;
		if ( profile.Account != terms.Buyer || position.Account != terms.Buyer || position.Balance != profile.Balance
			|| profile.Receipt == terms.TransactionId || position.Receipt == terms.TransactionId
			|| posting == Guid.Empty || posting == terms.TransactionId || posting == profile.Receipt
			|| posting == position.Receipt || position.Sequence >= int.MaxValue - 1 ) return false;

		if ( preHoldApproval is { } first && (first.Buyer != profile || first.HoldPosting == posting) ) return false;

		var request = new PropertyAcquisition( terms.TransactionId, new( terms.MapId, terms.GroupId ),
			terms.VacantRevision, terms.Buyer );
		checkingCancellation = true;
		try
		{
			if ( titles?.CurrentClaims is not { } claims
				|| !IsCurrent( intents, titles, funds ) || !titles.CanCancelAcquisition( request )
				|| intents.Status( terms ) != PropertyIntentResult.AlreadyRecorded
				|| intents.Status( terms with { TransactionId = posting } ) != PropertyIntentResult.Missing
				|| funds.Balance( terms.Buyer ) is not { } balance || balance.Position != position ) return false;

			var payment = funds.Lookup( terms.TransactionId );
			if ( payment.State == PropertyEvidenceState.Missing )
			{
				if ( balance.Holds != 0 || balance.Reserved != 0 ) return false;
			}
			else if ( payment.State != PropertyEvidenceState.Found || payment.Value.Terms != terms
				|| payment.Value.State != PropertyFundsState.Held || balance.Holds != 1 || balance.Reserved != terms.Price
				|| funds.CurrentGeneration is not { } version
				|| profile.Receipt == position.Receipt
				|| funds.FindPhase( terms.TransactionId, PropertyFundsState.Held, version )?.After != position ) return false;

			// A cancellation callback can invalidate the independent first-hold proof
			// without publishing any rows. Keep the lease through both checks.
			return verify( approval ) is { AcquisitionRetired: true, PostingExclusive: true, LeaseCurrent: true } proof
				&& proof.Approval == approval && IsCurrent( intents, titles, funds )
				&& titles.CurrentClaims == claims && titles.CanCancelAcquisition( request );
		}
		catch ( Exception ) { return false; }
		finally { checkingCancellation = false; }
	}
}
#endif
