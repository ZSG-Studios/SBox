#nullable enable
namespace DarkRPNext;

internal sealed partial class PropertyRecoveryLocks
{
	// Offline only, after the acquisition authority has durably retired the ID.
	// An ambiguous append keeps both gates closed. Recover before trying again.
	internal bool TryCancelHeld( PropertyContinuitySet continuity,
		PropertyContinuitySet.CancellationApproval approval, Guid lease,
		Func<PropertyContinuitySet.CancellationApproval, PropertyContinuitySet.CancellationVerification?> verify )
	{
		if ( restoring || continuity is null || approval is null || verify is null
			|| installation is not { } current || !current( continuity, approval.ProfileBefore ) ) return false;
		var terms = approval.Terms;
		var id = terms.TransactionId;
		if ( !blocked.TryGetValue( terms.Buyer, out var block ) || block.TransactionId != id
			|| !profiles.HoldsPropertyBlock( block ) ) return false;
		restoring = true;
		cleared = null;
		try
		{
			if ( !lookup.BindAccessGate( Allows ) || lookup.RecoveryJournal is not { } titles
				|| !StillCurrent( continuity, titles ) ) return false;
			var boundary = new PropertyRecoveryBoundary( intents, titles, funding );
			var plan = boundary.Assess();
			if ( plan.BlocksAll || !plan.Entries.Any( entry => entry.TransactionId == id
				&& entry.Decision == PropertyPaymentDecision.PendingTitle ) ) return false;

			var before = approval.FundsBefore;
			if ( before?.Valid != true || before.Sequence >= int.MaxValue - 1 ) return false;
			var after = new AccountPosition( terms.Buyer, before.Sequence + 1, before.Balance, approval.Posting );
			var phase = new PropertyPosting.Phase( before, after, terms,
				PropertyEvidence<PropertyIntent>.Found( id, terms ), PropertyEvidence<PropertyTitleReceipt>.Missing( id ),
				PropertyFundsState.Cancelled, approval.Posting, CancellationFinal: true );
			var titleVersion = titles.CurrentGeneration;
			var intentVersion = intents.CurrentGeneration;
			if ( !continuity.VerifyCancellation( intents, titles, funding, approval, lease, verify )
				|| !boundary.IsCurrent || !lookup.UsesAccessGate( Allows ) || !profiles.HoldsPropertyBlock( block )
				|| !ReferenceEquals( lookup.RecoveryJournal, titles ) ) return false;
			if ( !current( continuity, approval.ProfileBefore ) ) return false;
			var request = new PropertyAcquisition( id, new( terms.MapId, terms.GroupId ),
				terms.VacantRevision, terms.Buyer );
			installation = null;
			return titles.WithCancellationGuard( request, () => funding.Transition( phase ) == PropertyFundsResult.Applied )
				&& current( continuity, approval.ProfileBefore )
				&& titles.IsCurrent( titleVersion ) && intents.IsCurrent( intentVersion )
				&& profiles.HoldsPropertyBlock( block ) && lookup.UsesAccessGate( Allows )
				&& ReferenceEquals( lookup.RecoveryJournal, titles );
		}
		catch ( Exception ) { return false; }
		finally { EndSettlement(); }
	}

	// The caller supplies a fresh independent checkpoint after funds settlement
	// and reads back through the same profile store under the installation lease.
	// The title remains closed until the complete admission sweep succeeds.
	internal bool TryFinishPurchase( PropertyContinuitySet continuity, PropertyIntent terms,
		Profiles.PropertyBlock block, PropertyDebit approved, Func<PropertyDebit, PropertyDebitResult> readBack )
	{
		if ( restoring || readBack is null || !approved.Valid || !profiles.HoldsPropertyBlock( block )
			|| block.Restored || block.Before != approved.Before || block.Account != terms.Buyer
			|| block.TransactionId != terms.TransactionId ) return false;

		restoring = true;
		cleared = null;
		try
		{
			if ( !lookup.BindAccessGate( Allows ) || lookup.RecoveryJournal is not { } titles ) return false;
			var settlement = new PropertySettlement( intents, titles, funding );
			if ( !settlement.TryResolve( continuity, terms, approved.Before, out var debit )
				|| debit != approved || !StillCurrent( continuity, titles ) ) return false;
			var result = profiles.PostPropertyDebit( block, debit );
			return result is PropertyDebitResult.Applied or PropertyDebitResult.Repeated
				&& StillCurrent( continuity, titles ) && readBack( debit ) == PropertyDebitResult.Repeated
				&& StillCurrent( continuity, titles ) && profiles.TryReleasePostedProperty( block, debit );
		}
		catch ( Exception ) { return false; }
		finally { EndSettlement(); }
	}

	// The installation writer supplies an independently reserved posting and fresh
	// post-acquisition checkpoint. A successful funding row still needs profile posting.
	internal bool TrySettleHeld( PropertyContinuitySet continuity, PropertyIntent terms,
		Profiles.PropertyBlock block, PropertyDebit approved )
	{
		if ( restoring || continuity is null || !approved.Valid || !profiles.HoldsPropertyBlock( block )
			|| block.Account != terms.Buyer || block.TransactionId != terms.TransactionId
			|| approved.TransactionId != terms.TransactionId || approved.Price != terms.Price
			|| approved.Before.Account != terms.Buyer || block.Before != approved.Before ) return false;
		restoring = true;
		cleared = null;
		try
		{
			if ( !lookup.BindAccessGate( Allows ) || lookup.RecoveryJournal is not { } titles
				|| !StillCurrent( continuity, titles ) || funding.CurrentGeneration is not { } version )
				return false;
			var held = funding.FindPhase( terms.TransactionId, PropertyFundsState.Held, version );
			if ( held is null || held.Terms != terms || held.Before.Balance != approved.Before.Balance
				|| held.Receipt == approved.Before.Receipt || held.Receipt == approved.PostingId ) return false;

			var boundary = new PropertyRecoveryBoundary( intents, titles, funding );
			if ( !boundary.TryPrepareFunding( terms, PropertyFundsState.Settled, approved.PostingId, out var next )
				|| next is null || next.Before != held.After || !StillCurrent( continuity, titles )
				|| !profiles.HoldsPropertyBlock( block ) ) return false;

			var intentVersion = intents.CurrentGeneration;
			var titleVersion = titles.CurrentGeneration;
			return funding.Transition( next ) == PropertyFundsResult.Applied
				&& intents.IsCurrent( intentVersion ) && titles.IsCurrent( titleVersion )
				&& ReferenceEquals( lookup.RecoveryJournal, titles ) && lookup.UsesAccessGate( Allows )
				&& profiles.HoldsPropertyBlock( block );
		}
		catch ( Exception ) { return false; }
		finally { EndSettlement(); }
	}

	internal sealed record UnusedHoldEvidence( PropertyContinuitySet.PreHoldApproval Original, Guid Lease,
		Func<PropertyContinuitySet.PreHoldApproval, Guid, PropertyContinuitySet.UnusedHoldVerification?> Verify );

	// Cold installation only. Verify all four writers under exclusive admission.
	// An empty roster or settlement list must be explicitly supplied by the verifier.
	internal bool TryRestoreInstallation( PropertyContinuitySet continuity, ProfileJournal writer,
		AccountPosition[] positions, PropertyDebit[] approved, Guid releaseCancelled = default,
		UnusedHoldEvidence? unusedHold = null )
	{
		var roster = positions?.ToArray();
		Func<bool>? checkpoint = null;
		if ( !VerifySettlements( continuity, approved, (titles, requests) =>
		{
			if ( writer is null || roster is null || !profiles.CanRestoreFrom( writer )
				|| !StillCurrent( continuity, titles )
				|| !TryVerifyRoster( writer, roster, requests, continuity, titles, unusedHold ) ) return false;
			checkpoint = writer.CapturePropertyCheckpoint();
			return profiles.CanRestoreFrom( writer ) && StillCurrent( continuity, titles ) && checkpoint();
		}, releaseCancelled ) || checkpoint is null || !checkpoint() || roster is null ) return false;

		// A read-only debit sweep cannot authorize a cancellation. Bind the exact
		// cold roster and its writer generation through the retirement callback.
		installation = (set, position) => ReferenceEquals( continuity, set ) && roster.Contains( position )
			&& profiles.CanRestoreFrom( writer ) && checkpoint();
		return true;
	}

	// These identities come from the independently matched intent and funds histories.
	// A pending transaction can still become a profile debit. Only cancellation
	// permanently rules out that use of its transaction ID.
	private bool TryVerifyRoster( ProfileJournal writer, AccountPosition[] positions, List<PropertyDebit> requests,
		PropertyContinuitySet continuity, PropertyJournal titles, UnusedHoldEvidence? unusedHold )
	{
		if ( funding.CurrentGeneration is not { } version ) return false;
		var reserved = new List<Guid>();
		var missingHold = false;
		foreach ( var terms in intents.Snapshot() )
		{
			var id = terms.TransactionId;
			var hold = funding.FindPhase( id, PropertyFundsState.Held, version );
			if ( hold is not null ) reserved.Add( hold.Receipt );
			if ( funding.FindPhase( id, PropertyFundsState.Cancelled, version ) is { } cancelled )
			{
				missingHold |= hold is null;
				reserved.Add( id );
				reserved.Add( cancelled.Receipt );
			}
		}
		// A cancellation before the first hold has no funds row for that reserved
		// posting. Its identity must survive restart in the independent manifest.
		if ( missingHold != (unusedHold is not null) ) return false;
		if ( unusedHold is not null )
		{
			if ( !continuity.TryVerifyUnusedHold( intents, titles, funding, [unusedHold.Original],
				unusedHold.Lease, unusedHold.Verify, out var unused ) || unused == Guid.Empty
				|| !profiles.CanRestoreFrom( writer ) || !StillCurrent( continuity, titles ) ) return false;
			reserved.Add( unused );
		}
		return funding.IsCurrent( version )
			&& writer.TryVerifyProfileCheckpoint( positions.ToArray(), requests.ToArray(), reserved.ToArray() );
	}

	private bool VerifySettlements( PropertyContinuitySet continuity, PropertyDebit[] approved,
		Func<PropertyJournal, List<PropertyDebit>, bool> verify, Guid releaseCancelled = default ) =>
		TryRestoreCore( continuity, (titles, settled) =>
		{
			if ( approved is null || approved.Length != settled.Count ) return false;
			var byTransaction = new Dictionary<Guid, PropertyDebit>();
			var positions = new HashSet<(long, int)>();
			var identities = new HashSet<Guid>();
			foreach ( var debit in approved )
			{
				if ( !debit.Valid || !positions.Add( (debit.Before.Account, debit.Before.Sequence) )
					|| !identities.Add( debit.TransactionId ) || !identities.Add( debit.PostingId ) ) return false;
				byTransaction.Add( debit.TransactionId, debit );
			}

			var settlement = new PropertySettlement( intents, titles, funding );
			var requests = new List<PropertyDebit>( settled.Count );
			foreach ( var terms in settled )
			{
				if ( !byTransaction.TryGetValue( terms.TransactionId, out var expected )
					|| !settlement.TryResolve( continuity, terms, expected.Before, out var request )
					|| request != expected ) return false;
				requests.Add( request );
			}
			return verify( titles, requests );
		}, releaseCancelled );

	// Read-only batch verification for an already authenticated roster. It cannot
	// establish profile checkpoint coverage for a cold installation by itself.
	internal bool TryRestoreVerified( PropertyContinuitySet continuity, PropertyDebit[] approved,
		Func<PropertyDebit[], IReadOnlyList<PropertyDebitResult>> check ) =>
		VerifySettlements( continuity, approved, (titles, requests) =>
		{
			if ( check is null ) return false;
			for ( var start = 0; start < requests.Count; start += 256 )
			{
				var count = Math.Min( 256, requests.Count - start );
				var batch = requests.GetRange( start, count );
				var input = batch.ToArray();
				var results = check( input );
				if ( results is null || results.Count != count || !batch.SequenceEqual( input ) ) return false;
				for ( var i = 0; i < count; i++ )
					if ( results[i] != PropertyDebitResult.Repeated ) return false;
				if ( !StillCurrent( continuity, titles ) ) return false;
			}
			return true;
		} );

	// Offline only. The caller must hold the installation writer, verify the complete
	// profile roster and supply the exact authorized pre-debit position and posting.
	// A crash after funds settlement can leave the profile debit missing.
	internal PropertyDebitResult RecoverSettlement( PropertyContinuitySet continuity,
		PropertyIntent terms, PropertyDebit approved )
	{
		if ( restoring ) return PropertyDebitResult.Unavailable;
		restoring = true;
		cleared = null;
		try
		{
			if ( !lookup.BindAccessGate( Allows ) || lookup.RecoveryJournal is not { } titles )
				return PropertyDebitResult.Unavailable;
			var settlement = new PropertySettlement( intents, titles, funding );
			if ( !approved.Valid || !settlement.TryResolve( continuity, terms, approved.Before, out var debit )
				|| debit != approved ) return PropertyDebitResult.Rejected;

			if ( !profiles.TryRestoreProperty( terms.Buyer, terms.TransactionId, out var block ) )
				return PropertyDebitResult.Unavailable;
			blocked[terms.Buyer] = block;
			if ( !StillCurrent( continuity, titles ) ) return PropertyDebitResult.Unavailable;
			var result = profiles.PostPropertyDebit( block, debit );
			return StillCurrent( continuity, titles ) ? result : PropertyDebitResult.Unavailable;
		}
		catch ( Exception ) { return PropertyDebitResult.Unavailable; }
		finally { EndSettlement(); }
	}

	// Read back independently after posting. A successful release still leaves title
	// access closed until TryRestore verifies the full installation before admission.
	internal bool TryReleaseSettlement( PropertyContinuitySet continuity, PropertyIntent terms,
		PropertyDebit approved, Func<PropertyDebit, PropertyDebitResult> check )
	{
		if ( restoring || check is null || !blocked.TryGetValue( terms.Buyer, out var block )
			|| block.TransactionId != terms.TransactionId ) return false;
		restoring = true;
		cleared = null;
		try
		{
			if ( !lookup.BindAccessGate( Allows ) || lookup.RecoveryJournal is not { } titles ) return false;
			var settlement = new PropertySettlement( intents, titles, funding );
			if ( !approved.Valid || !settlement.TryResolve( continuity, terms, approved.Before, out var debit )
				|| debit != approved || check( debit ) != PropertyDebitResult.Repeated
				|| !StillCurrent( continuity, titles ) || !profiles.TryReleaseProperty( block ) ) return false;
			return blocked.Remove( terms.Buyer );
		}
		catch ( Exception ) { return false; }
		finally { EndSettlement(); }
	}

	private bool StillCurrent( PropertyContinuitySet continuity, PropertyJournal titles ) =>
		continuity.IsCurrent( intents, titles, funding ) && ReferenceEquals( lookup.RecoveryJournal, titles )
		&& lookup.UsesAccessGate( Allows );

	private void EndSettlement()
	{
		if ( !lookup.UsesAccessGate( Allows ) ) lookup.BindAccessGate( Allows );
		restoring = false;
	}
}
