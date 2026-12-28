#if SERVER
using DarkRPNext;

// UNUSED (2026-12-18). This is the older multi-journal purchase engine (intent, funds and title journals).
// Nothing calls it live: its funds journal mirrors every account balance from a trusted opening roster, and salary,
// shop and payments never update that mirror, so every hold after a buyer's first balance change is refused. It also
// needs an offline continuity checkpoint the running host cannot produce. Live buying and release use
// GameManager.PropertyMarket.Server.cs instead. Kept because the Inspection contract tests still exercise it.

public sealed partial class GameManager
{
	private enum PropertyStart { Denied, RecoveryRequired, Held }

	private sealed record PropertyPurchase( PropertyIntent Terms, Profile Buyer,
		Profiles.PropertyBlock Block, PropertyTitleLookup.VacancyReservation Vacancy,
		PropertyRecoveryBoundary HeldBoundary ) : IDisposable
	{
		// Dropping the temporary claim must never release the durable account hold.
		public void Dispose() => Vacancy.Dispose();
	}

	private bool startingProperty;

	// The caller must reconcile any failed or uncertain write before retrying.
	// Never convert a committed title into spending or access rights on its own.
	private bool CommitHeldProperty( Connection actor, PropertyPurchase purchase, PropertyRecoveryLocks locks )
	{
		if ( startingProperty || purchase is null || actor is null || locks is null ) return false;
		startingProperty = true;
		using var claim = purchase.Vacancy;
		try
		{
			var terms = purchase.Terms;
			var door = claim.Observation;
			var boundary = purchase.HeldBoundary;
			var key = new PropertyKey( terms.MapId, terms.GroupId );
			if ( !claim.IsCurrent( actor, door.Target ) || !boundary.IsCurrent || door.Price != terms.Price
				|| door.Title.Key != key || door.Title.Revision != terms.VacantRevision
				|| purchase.Block.TransactionId != terms.TransactionId || purchase.Block.Account != terms.Buyer
				|| purchase.Buyer.Account != terms.Buyer ) return false;

			var plan = boundary.Assess();
			if ( plan.BlocksAll || !plan.Entries.Any( entry => entry.TransactionId == terms.TransactionId
				&& entry.Decision == PropertyPaymentDecision.PendingTitle ) ) return false;

			return locks.CommitClosed( profiles, PropertyTitleLookup.Get( Scene ), boundary, guard =>
			{
				bool Authorized() => guard() && profiles.HoldsPropertyBlock( purchase.Block )
					&& StillAimingAtProperty( actor, door.Target, door, purchase.Buyer )
					&& profiles.HoldsPropertyBlock( purchase.Block ) && guard();
				var request = new PropertyAcquisition( terms.TransactionId, key, terms.VacantRevision, terms.Buyer );
				return claim.CommitAcquisition( actor, door.Target, request, Authorized ) == AcquisitionResult.Committed;
			} );
		}
		catch ( Exception ) { return false; }
		finally { startingProperty = false; }
	}

	// Paused installation writer only. The approval callback must independently persist
	// the profile position and reserve both identities before any journal append.
	private PropertyStart BeginPropertyPurchase( Connection actor, Guid code, PropertyIntentJournal intents,
		PropertyFundsJournal funds, PropertyContinuitySet continuity,
		Func<PropertyIntent, AccountPosition, Guid, bool> approve,
		Func<PropertyIntent, Guid, bool> retirePreHold, out PropertyPurchase purchase )
	{
		purchase = null;
		if ( startingProperty || actor is null || approve is null || retirePreHold is null || continuity is null )
			return PropertyStart.Denied;
		startingProperty = true;
		PropertyTitleLookup.VacancyReservation claim = null;
		Profiles.PropertyBlock block = null;
		var attempted = false;
		try
		{
			var lookup = PropertyTitleLookup.Get( Scene );
			if ( lookup?.RecoveryJournal is not { } titles || !continuity.IsCurrent( intents, titles, funds ) )
				return PropertyStart.Denied;

			claim = TakePropertyQuote( actor, code, out var terms );
			if ( claim is null || profiles.Get( actor.Id ) is not { } buyer || buyer.Account != terms.Buyer
				|| funds.Balance( buyer.Account ) is not { Holds: 0 } balance || balance.Posted != buyer.Balance
				|| balance.Spendable < terms.Price || balance.Position.Sequence >= int.MaxValue - 2
				|| intents.Status( terms ) != PropertyIntentResult.Missing ) return PropertyStart.Denied;

			var before = new AccountPosition( buyer.Account, buyer.Sequence, buyer.Balance, buyer.Receipt );
			var posting = Guid.NewGuid();
			var door = claim.Observation;
			bool Current() => claim.IsCurrent( actor, door.Target )
				&& StillAimingAtProperty( actor, door.Target, door, buyer )
				&& claim.IsCurrent( actor, door.Target ) && ReferenceEquals( lookup.RecoveryJournal, titles );
			var plan = new PropertyRecoveryBoundary( intents, titles, funds ).Assess();
			if ( plan.Status != PropertyRecoveryStatus.Clear || !before.Valid || before.Sequence >= int.MaxValue - 1
				|| !Current() || !continuity.IsCurrent( intents, titles, funds )
				|| !profiles.TryBeginProperty( actor.Id, buyer, terms.TransactionId, out block ) )
				return PropertyStart.Denied;

			if ( !approve( terms, before, posting ) || !Current() || !continuity.IsCurrent( intents, titles, funds ) )
				return PropertyStart.Denied;

			var titleVersion = titles.CurrentGeneration;
			var fundsVersion = funds.CurrentGeneration;
			attempted = true;
			if ( intents.Record( terms ) != PropertyIntentResult.Recorded
				|| !titles.IsCurrent( titleVersion ) || !funds.IsCurrent( fundsVersion ) )
				return PropertyStart.RecoveryRequired;

			var intentVersion = intents.CurrentGeneration;
			var boundary = new PropertyRecoveryBoundary( intents, titles, funds );
			if ( !boundary.TryPrepareFunding( terms, PropertyFundsState.Held, posting, out var phase )
				|| !Current() || !boundary.IsCurrent || !retirePreHold( terms, posting )
				|| !Current() || !boundary.IsCurrent || funds.Transition( phase ) != PropertyFundsResult.Applied
				|| !titles.IsCurrent( titleVersion ) || !intents.IsCurrent( intentVersion ) )
				return PropertyStart.RecoveryRequired;

			var held = new PropertyRecoveryBoundary( intents, titles, funds );
			if ( !Current() || !held.IsCurrent ) return PropertyStart.RecoveryRequired;
			purchase = new( terms, buyer, block, claim, held );
			return PropertyStart.Held;
		}
		catch ( Exception ) { return attempted ? PropertyStart.RecoveryRequired : PropertyStart.Denied; }
		finally
		{
			if ( !attempted && block is not null ) profiles.TryReleaseProperty( block );
			if ( purchase is null ) claim?.Dispose();
			startingProperty = false;
		}
	}
}
#endif
