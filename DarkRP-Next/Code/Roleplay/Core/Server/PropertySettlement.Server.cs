#nullable enable
namespace DarkRPNext;

/// <summary>Map one settled purchase to its profile posting under the paused installation writer.
/// The profile position comes from the independent account history. Holds advance only the funds journal.</summary>
internal sealed class PropertySettlement( PropertyIntentJournal intents, PropertyJournal titles, PropertyFundsJournal funding )
{
	private PropertyRecoveryBoundary? assessed;
	private HashSet<Guid> settlements = new();

	// A restart may verify many buyers under the same lease. Reconcile once per
	// generation, dropping the entire index on replay or any writer change.
	private bool IsSettled( Guid id )
	{
		if ( assessed?.IsCurrent != true )
		{
			assessed = null;
			var boundary = new PropertyRecoveryBoundary( intents, titles, funding );
			var plan = boundary.Assess();
			if ( plan.BlocksAll || !boundary.IsCurrent ) return false;
			settlements = plan.Entries.Where( entry => entry.Decision == PropertyPaymentDecision.Settled )
				.Select( entry => entry.TransactionId ).ToHashSet();
			assessed = boundary;
		}
		return settlements.Contains( id );
	}

	internal bool TryResolve( PropertyContinuitySet continuity, PropertyIntent terms,
		AccountPosition before, out PropertyDebit debit )
	{
		debit = default;
		if ( before?.Valid != true || before.Account != terms.Buyer || continuity is null
			|| !continuity.IsCurrent( intents, titles, funding ) || funding.CurrentGeneration is not { } version )
			return false;

		var id = terms.TransactionId;
		if ( !IsSettled( id ) ) return false;

		var held = funding.FindPhase( id, PropertyFundsState.Held, version );
		var settled = funding.FindPhase( id, PropertyFundsState.Settled, version );
		if ( held is null || settled is null || held.Terms != terms || settled.Terms != terms
			|| held.Before.Balance != before.Balance || held.After != settled.Before
			|| held.Receipt == before.Receipt || settled.After.Balance != before.Balance - terms.Price )
			return false;

		var candidate = new PropertyDebit( before, id, settled.Receipt, terms.Price );
		if ( !candidate.Valid || assessed?.IsCurrent != true || !continuity.IsCurrent( intents, titles, funding ) )
			return false;
		debit = candidate;
		return true;
	}
}
