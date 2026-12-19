#nullable enable
namespace DarkRPNext;

internal readonly record struct PropertyBalance( AccountPosition Position, int Reserved, int Holds )
{
	internal int Posted => Position.Balance;
	internal int Spendable => checked(Posted - Reserved);
}

internal enum PropertyFundsResult { Rejected, Unavailable, Conflict, Applied, Repeated }

/// <summary>Immutable offline simulation. No journal, session, gameplay or authorization side effects.</summary>
internal sealed class PropertyIntentFunds
{
	// Replay counts the opening row too. Every hold needs a future terminal position.
	private const int LastSequence = int.MaxValue - 1;
	private sealed record History( PropertyFundsReceipt Latest, Guid HoldPosting, Guid TerminalPosting );
	private readonly Dictionary<long, PropertyBalance> accounts;
	private readonly Dictionary<Guid, History> history;
	private readonly HashSet<Guid> used;

	private PropertyIntentFunds( Dictionary<long, PropertyBalance> balances, HashSet<Guid> identifiers )
	{
		accounts = balances;
		used = identifiers;
		history = new();
	}

	private PropertyIntentFunds( PropertyIntentFunds prior, Guid posting )
	{
		accounts = new( prior.accounts );
		history = new( prior.history );
		used = new( prior.used ) { posting };
	}

	/// <summary>Begin at a trusted position before any property funding. Supply all distinct prior posting IDs.</summary>
	internal static PropertyIntentFunds? Start( IEnumerable<AccountPosition> opening, IEnumerable<Guid> priorPostings )
	{
		if ( opening == null || priorPostings == null ) return null;
		var ids = new HashSet<Guid>();
		foreach ( var id in priorPostings )
			if ( id == Guid.Empty || !ids.Add( id ) ) return null;

		var balances = new Dictionary<long, PropertyBalance>();
		foreach ( var position in opening )
			if ( position?.Valid != true || position.Sequence > LastSequence
				|| (position.Sequence > 0 && !ids.Contains( position.Receipt ))
				|| !balances.TryAdd( position.Account, new( position, 0, 0 ) ) )
				return null;
		return new( balances, ids );
	}

	internal PropertyBalance? Balance( long account ) => accounts.TryGetValue( account, out var value ) ? value : null;

	internal PropertyEvidence<PropertyFundsReceipt> Lookup( Guid id ) =>
		history.TryGetValue( id, out var saved ) ? PropertyEvidence<PropertyFundsReceipt>.Found( id, saved.Latest )
			: PropertyEvidence<PropertyFundsReceipt>.Missing( id );

	private static bool HasRoom( PropertyBalance balance, int holdsAfter ) =>
		holdsAfter >= 0 && (long)balance.Position.Sequence + 1 + holdsAfter <= LastSequence;

	private bool CanPost( AccountPosition position, Guid receipt, out PropertyBalance balance )
	{
		balance = default;
		return position != null && receipt != Guid.Empty && !used.Contains( receipt )
			&& accounts.TryGetValue( position.Account, out balance ) && balance.Position == position
			&& HasRoom( balance, balance.Holds );
	}

	/// <summary>Model only the financial leg of a competing purchase. Null means no successor.</summary>
	internal PropertyIntentFunds? Purchase( AccountPosition expected, int price, Guid receipt ) =>
		price > 0 ? Adjust( expected, -price, receipt ) : null;

	internal PropertyIntentFunds? Credit( AccountPosition expected, int amount, Guid receipt ) =>
		amount > 0 ? Adjust( expected, amount, receipt ) : null;

	private PropertyIntentFunds? Adjust( AccountPosition expected, int delta, Guid receipt )
	{
		if ( !CanPost( expected, receipt, out var balance ) ) return null;
		var posted = (long)balance.Posted + delta;
		if ( posted < balance.Reserved || posted > int.MaxValue ) return null;
		var position = new AccountPosition( expected.Account, checked(expected.Sequence + 1), (int)posted, receipt );
		var result = new PropertyIntentFunds( this, receipt );
		result.accounts[expected.Account] = balance with { Position = position };
		return result;
	}

	/// <summary>Use the existing paired transfer rules after checking both accounts' reserved positions.</summary>
	internal PropertyIntentFunds? TransferTo( AccountPosition sender, AccountPosition recipient, int amount, Guid receipt )
	{
		if ( !CanPost( sender, receipt, out var senderBalance ) || !CanPost( recipient, receipt, out var recipientBalance )
			|| amount > senderBalance.Spendable ) return null;
		var pair = Transfer.Plan( sender, recipient, amount, receipt );
		if ( pair == null ) return null;
		var result = new PropertyIntentFunds( this, receipt );
		result.accounts[sender.Account] = senderBalance with { Position = pair.Debit.After };
		result.accounts[recipient.Account] = recipientBalance with { Position = pair.Credit.After };
		return result;
	}

	/// <summary>Propose one exact phase. The caller supplies verified intent and title evidence,
	/// and must explicitly confirm final cancellation under exclusion before requesting release.</summary>
	internal PropertyFundsResult Transition( AccountPosition expected, PropertyIntent terms,
		PropertyEvidence<PropertyIntent> intent, PropertyEvidence<PropertyTitleReceipt> title,
		PropertyFundsState phase, Guid posting, out PropertyIntentFunds next, bool cancellationFinal = false )
	{
		next = this;
		if ( expected?.Valid != true || expected.Account != terms.Buyer || !accounts.TryGetValue( terms.Buyer, out var balance )
			|| posting == Guid.Empty || phase is not (PropertyFundsState.Held or PropertyFundsState.Settled or PropertyFundsState.Cancelled) )
			return PropertyFundsResult.Rejected;

		var id = terms.TransactionId;
		var decision = PropertyIntentReconciliation.Decide( id, intent, title, Lookup( id ), terms );
		if ( decision == PropertyPaymentDecision.Unavailable ) return PropertyFundsResult.Unavailable;
		if ( decision is PropertyPaymentDecision.Conflict or PropertyPaymentDecision.Orphaned )
			return PropertyFundsResult.Conflict;
		if ( decision == PropertyPaymentDecision.Missing ) return PropertyFundsResult.Rejected;

		history.TryGetValue( id, out var prior );
		if ( prior != null && (phase == PropertyFundsState.Held || prior.Latest.State != PropertyFundsState.Held) )
		{
			if ( phase != PropertyFundsState.Held && phase != prior.Latest.State ) return PropertyFundsResult.Conflict;
			var original = phase == PropertyFundsState.Held ? prior.HoldPosting : prior.TerminalPosting;
			// A cancelled unheld intent has no hold posting to replay. Never reopen it.
			return posting == original ? PropertyFundsResult.Repeated : PropertyFundsResult.Conflict;
		}

		if ( used.Contains( posting ) || posting == id || (prior == null && used.Contains( id )) )
			return PropertyFundsResult.Conflict;
		if ( expected != balance.Position ) return PropertyFundsResult.Rejected;

		var posted = balance.Posted;
		var reserved = balance.Reserved;
		var holds = balance.Holds;
		switch ( phase )
		{
			case PropertyFundsState.Held when decision == PropertyPaymentDecision.PendingHold && terms.Price <= balance.Spendable:
				reserved = checked(reserved + terms.Price);
				holds++;
				break;
			case PropertyFundsState.Settled when decision == PropertyPaymentDecision.PendingSettlement:
				posted = checked(posted - terms.Price);
				reserved -= terms.Price;
				holds--;
				break;
			case PropertyFundsState.Cancelled when cancellationFinal
				&& decision is PropertyPaymentDecision.PendingHold or PropertyPaymentDecision.PendingTitle:
				if ( prior != null )
				{
					reserved -= terms.Price;
					holds--;
				}
				break;
			default:
				return PropertyFundsResult.Rejected;
		}

		if ( !HasRoom( balance, holds ) || reserved < 0 || posted < reserved ) return PropertyFundsResult.Rejected;
		var position = new AccountPosition( terms.Buyer, checked(expected.Sequence + 1), posted, posting );
		var result = new PropertyIntentFunds( this, posting );
		result.used.Add( id );
		result.accounts[terms.Buyer] = new( position, reserved, holds );
		result.history[id] = phase == PropertyFundsState.Held
			? new( new( terms, phase ), posting, Guid.Empty )
			: new( new( terms, phase ), prior?.HoldPosting ?? Guid.Empty, posting );
		next = result;
		return PropertyFundsResult.Applied;
	}
}
