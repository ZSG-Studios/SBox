#nullable enable
namespace DarkRPNext;

/// <summary>One game-thread recovery attempt. The installation writer must remain paused
/// and storage continuity verified independently. This snapshot never authorizes a write.</summary>
internal sealed class PropertyRecoveryBoundary
{
	private readonly PropertyIntentJournal intents;
	private readonly PropertyJournal titles;
	private readonly PropertyIntentJournal.Generation? intentGeneration;
	private readonly PropertyJournal.Generation? titleGeneration;
	private readonly PropertyFundsJournal? funding;
	private readonly PropertyFundsJournal.Generation? fundingGeneration;

	internal Guid Id { get; } = Guid.NewGuid();

	internal PropertyRecoveryBoundary( PropertyIntentJournal intents, PropertyJournal titles )
	{
		this.intents = intents;
		this.titles = titles;
		intentGeneration = intents.CurrentGeneration;
		titleGeneration = titles.CurrentGeneration;
	}

	internal PropertyRecoveryBoundary( PropertyIntentJournal intents, PropertyJournal titles, PropertyFundsJournal funds )
		: this( intents, titles )
	{
		funding = funds ?? throw new ArgumentNullException( nameof( funds ) );
		fundingGeneration = funds.CurrentGeneration;
	}

	internal bool IsCurrent => intents.IsCurrent( intentGeneration ) && titles.IsCurrent( titleGeneration )
		&& (funding is null || funding.IsCurrent( fundingGeneration ));

	// The title writer is deliberately busy during final authorization.
	internal bool MatchesPayment( PropertyIntentJournal agreements, PropertyJournal journal, PropertyFundsJournal funds ) =>
		ReferenceEquals( intents, agreements ) && ReferenceEquals( titles, journal ) && ReferenceEquals( funding, funds )
		&& intents.IsCurrent( intentGeneration ) && funds.IsCurrent( fundingGeneration );

	private static PropertyRecoveryPlan Unavailable() => PropertyRecoveryPlan.Build( default, default, default );

	/// <summary>Collect all three journals under the same writer lease. A replay or append
	/// on any source invalidates the entire assessment even if the row count is unchanged.</summary>
	internal PropertyRecoveryPlan Assess()
	{
		if ( funding is null || !IsCurrent ) return Unavailable();
		return AssessSnapshot( funding.Capture( Id, fundingGeneration ) );
	}

	// Build a candidate from the three actual journals, never from caller-supplied
	// evidence. The caller still owns exclusive access, consent and storage continuity.
	internal bool TryPrepareFunding( PropertyIntent terms, PropertyFundsState phase, Guid posting,
		out PropertyPosting.Phase? candidate )
	{
		candidate = null;
		if ( funding is null || !IsCurrent || posting == Guid.Empty || posting == terms.TransactionId
			|| intents.Status( terms ) != PropertyIntentResult.AlreadyRecorded ) return false;

		var plan = Assess();
		if ( plan.BlocksAll || plan.Boundary != Id || funding.Balance( terms.Buyer ) is not { } balance
			|| balance.Position.Sequence >= int.MaxValue - 1 ) return false;
		var id = terms.TransactionId;
		var decision = plan.Entries.FirstOrDefault( entry => entry.TransactionId == id ).Decision;
		var key = new PropertyKey( terms.MapId, terms.GroupId );
		var acquisition = titles.AcquisitionStatus( new( id, key, terms.VacantRevision, terms.Buyer ) );
		var after = balance.Posted;
		PropertyEvidence<PropertyTitleReceipt> title;
		if ( phase == PropertyFundsState.Held && decision == PropertyPaymentDecision.PendingHold
			&& acquisition == AcquisitionResult.Missing && balance.Spendable >= terms.Price
			&& titles.Find( key ) is { Owner: null, IsWorld: false } vacant && vacant.Revision == terms.VacantRevision )
		{
			title = PropertyEvidence<PropertyTitleReceipt>.Missing( id );
		}
		else if ( phase == PropertyFundsState.Settled && decision == PropertyPaymentDecision.PendingSettlement
			&& acquisition == AcquisitionResult.AlreadyCommitted && balance.Reserved >= terms.Price )
		{
			title = PropertyEvidence<PropertyTitleReceipt>.Found( id, PropertyTitleReceipt.From( terms ) );
			after -= terms.Price;
		}
		else return false;

		if ( !IsCurrent ) return false;
		var position = new AccountPosition( terms.Buyer, balance.Position.Sequence + 1, after, posting );
		candidate = new( balance.Position, position, terms, PropertyEvidence<PropertyIntent>.Found( id, terms ),
			title, phase, posting );
		return true;
	}

	/// <summary>Supply a complete, independently verified funds snapshot from this same boundary.
	/// Missing funds evidence must stay unavailable, even when both other journals are empty.</summary>
	internal PropertyRecoveryPlan Assess( PropertyRecoverySnapshot<PropertyFundsReceipt> funds ) =>
		funding is null ? AssessSnapshot( funds ) : Unavailable();

	private PropertyRecoveryPlan AssessSnapshot( PropertyRecoverySnapshot<PropertyFundsReceipt> funds )
	{
		if ( funds.Boundary != Id || funds.Rows is null || titleGeneration is null || !IsCurrent )
			return Unavailable();

		var agreements = intents.Capture( Id, intentGeneration );
		var history = titles.CaptureAcquisitions( titleGeneration );
		var receipts = PropertyRecoverySnapshot<PropertyTitleReceipt>.Capture( Id, titleGeneration.LogicalCount,
			history?.Select( row => new PropertyTitleReceipt( row.TransactionId, row.Buyer,
				row.Key.MapId, row.Key.GroupId, row.VacantRevision ) ) );

		return IsCurrent ? PropertyRecoveryPlan.Build( agreements, receipts, funds ) : Unavailable();
	}
}
