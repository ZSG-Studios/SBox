#nullable enable
namespace DarkRPNext;

/// <summary>Independent account endpoints for a full offline history beginning at sequence zero.</summary>
internal readonly record struct PropertyReplayAccount( AccountPosition Opening, AccountPosition Closing );
internal readonly record struct PropertyReplayStep( int Order, PropertyPosting Posting );

/// <summary>In-memory inputs only. Each paired transfer occupies one step in the supplied total order.</summary>
internal abstract record PropertyPosting
{
	internal sealed record Credit( AccountPosition Before, AccountPosition After, int Amount, Guid Receipt ) : PropertyPosting;
	internal sealed record Purchase( AccountPosition Before, AccountPosition After, int Price, Guid Receipt ) : PropertyPosting;
	internal sealed record Pair( Transfer Transfer ) : PropertyPosting;
	internal sealed record Phase( AccountPosition Before, AccountPosition After, PropertyIntent Terms,
		PropertyEvidence<PropertyIntent> Intent, PropertyEvidence<PropertyTitleReceipt> Title,
		PropertyFundsState State, Guid Receipt, bool CancellationFinal = false ) : PropertyPosting;
}

/// <summary>Verify the supplied history in order without calling storage or exposing intermediate balances.</summary>
internal sealed class PropertyFundsReplay
{
	private readonly PropertyIntentFunds final;

	private readonly PropertyRecoverySnapshot<PropertyFundsReceipt> evidence;

	private PropertyFundsReplay( PropertyIntentFunds final, PropertyRecoverySnapshot<PropertyFundsReceipt> evidence )
	{
		this.final = final;
		this.evidence = evidence;
	}

	/// <summary>Only the original collection boundary can consume this detached offline result.</summary>
	internal PropertyRecoverySnapshot<PropertyFundsReceipt> Capture( Guid boundary ) =>
		boundary == evidence.Boundary ? evidence : default;

	internal PropertyBalance? Balance( long account ) => final.Balance( account );

	internal static PropertyFundsReplay? Verify( PropertyRecoverySnapshot<PropertyReplayAccount> accounts,
		PropertyRecoverySnapshot<PropertyReplayStep> steps, PropertyRecoverySnapshot<Guid> postingOrder,
		int expectedTransactions )
	{
		if ( accounts.Rows == null || steps.Rows == null || postingOrder.Rows == null
			|| accounts.Boundary != steps.Boundary || steps.Boundary != postingOrder.Boundary
			|| postingOrder.Rows.Count != steps.Rows.Count || expectedTransactions < 0
			|| expectedTransactions > steps.Rows.Count ) return null;
		foreach ( var account in accounts.Rows )
			if ( account.Opening is not { Sequence: 0, Valid: true } || account.Closing?.Valid != true
				|| account.Opening.Account != account.Closing.Account ) return null;

		var current = PropertyIntentFunds.Start( accounts.Rows.Select( row => row.Opening ), [] );
		if ( current == null ) return null;
		var transactions = new HashSet<Guid>();
		var order = 0;
		foreach ( var step in steps.Rows )
		{
			if ( step.Order != ++order ) return null;
			current = Apply( current, step.Posting, postingOrder.Rows[order - 1] );
			if ( current == null ) return null;
			if ( step.Posting is PropertyPosting.Phase phase ) transactions.Add( phase.Terms.TransactionId );
		}

		foreach ( var account in accounts.Rows )
			if ( current.Balance( account.Opening.Account )?.Position != account.Closing ) return null;
		if ( transactions.Count != expectedTransactions ) return null;

		// Derive coverage from the input phases, then obtain each final state from the model.
		var receipts = new List<PropertyFundsReceipt>();
		foreach ( var id in transactions.OrderBy( id => id ) )
		{
			var lookup = current.Lookup( id );
			if ( lookup.State != PropertyEvidenceState.Found || lookup.Value.Terms.TransactionId != id ) return null;
			receipts.Add( lookup.Value );
		}
		var snapshot = PropertyRecoverySnapshot<PropertyFundsReceipt>.Capture( accounts.Boundary, expectedTransactions, receipts );
		return snapshot.Rows == null ? null : new( current, snapshot );
	}

	private static bool Matches( PropertyIntentFunds? state, AccountPosition before, AccountPosition after ) =>
		state != null && before != null && after != null && state.Balance( before.Account )?.Position == after;

	private static PropertyIntentFunds? Apply( PropertyIntentFunds current, PropertyPosting posting, Guid receipt )
	{
		switch ( posting )
		{
			case PropertyPosting.Credit credit when credit.Receipt == receipt:
				var credited = current.Credit( credit.Before, credit.Amount, credit.Receipt );
				return Matches( credited, credit.Before, credit.After ) ? credited : null;
			case PropertyPosting.Purchase purchase when purchase.Receipt == receipt:
				var bought = current.Purchase( purchase.Before, purchase.Price, purchase.Receipt );
				return Matches( bought, purchase.Before, purchase.After ) ? bought : null;
			case PropertyPosting.Pair { Transfer: { Valid: true, Cash: false } pair } when pair.Receipt == receipt:
				var moved = current.TransferTo( pair.Debit.Before, pair.Credit.Before, pair.Credit.Delta, pair.Receipt );
				return Matches( moved, pair.Debit.Before, pair.Debit.After )
					&& Matches( moved, pair.Credit.Before, pair.Credit.After ) ? moved : null;
			case PropertyPosting.Phase phase when phase.Receipt == receipt:
				if ( phase.CancellationFinal != (phase.State == PropertyFundsState.Cancelled) ) return null;
				var result = current.Transition( phase.Before, phase.Terms, phase.Intent, phase.Title,
					phase.State, phase.Receipt, out var next, phase.CancellationFinal );
				// Idempotence applies to requests. A second persisted occurrence is invalid.
				return result == PropertyFundsResult.Applied && Matches( next, phase.Before, phase.After ) ? next : null;
			default:
				return null;
		}
	}
}
