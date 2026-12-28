namespace DarkRPNext;

// Banking's view of the profile journal (IBankLedger, Modules/Banking/Server/BankLedger.Server.cs). Bank money is
// Profile.Balance; cash is Profile.Cash, changed only by version 5 journal rows. Same session rules as
// TryPurchase: one writer, the caller's own ready profile instance, no property block, and an exception means
// the row may be committed, so the session is closed and must reload before any retry.
internal sealed partial class Profiles : IBankLedger
{
	int? IBankLedger.Cash( Guid session ) => Get( session )?.Cash;

	BankPostResult IBankLedger.PostCash( Guid session, Profile before, CashMove move )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal ) return BankPostResult.Unavailable;
		if ( session == Guid.Empty || before is null || !ReferenceEquals( Get( session ), before )
			|| IsPropertyBlocked( before.Account ) || !move.Valid ) return BankPostResult.Refused;

		exclusiveWrite = true;
		try
		{
			var after = journal.TryPostCash( before, (int)move.Kind, move.Amount, move.Fee, move.Receipt, move.Reference,
				DateTimeOffset.UtcNow.ToUnixTimeSeconds(), out var status );
			if ( status == ProfileJournal.CashPostStatus.Repeated ) return BankPostResult.Repeated;
			if ( after is null ) return status == ProfileJournal.CashPostStatus.Unavailable ? BankPostResult.Unavailable : BankPostResult.Refused;
			// A disconnect during storage cannot resurrect the old session.
			if ( ReferenceEquals( Get( session ), before ) )
			{
				ready[session] = after;
				NotifyWallet( session, before.Account );
			}
			return BankPostResult.Applied;
		}
		catch
		{
			Close( before.Account, session );
			throw;
		}
		finally { exclusiveWrite = false; }
	}

	// One version 2 transfer intent: both cash legs commit together or not at all. Same session rules as
	// TryTransfer; both profiles must be the ready instances the caller checked.
	BankPostResult IBankLedger.GiveCash( Guid sender, Profile senderBefore, Guid recipient, Profile recipientBefore, int amount, Guid receipt )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal ) return BankPostResult.Unavailable;
		if ( sender == Guid.Empty || recipient == Guid.Empty || sender == recipient || senderBefore is null || recipientBefore is null
			|| !ReferenceEquals( Get( sender ), senderBefore ) || !ReferenceEquals( Get( recipient ), recipientBefore )
			|| senderBefore.Account == recipientBefore.Account
			|| IsPropertyBlocked( senderBefore.Account ) || IsPropertyBlocked( recipientBefore.Account ) ) return BankPostResult.Refused;

		exclusiveWrite = true;
		try
		{
			var pair = journal.TryGiveCash( senderBefore, recipientBefore, amount, receipt );
			if ( pair is null ) return BankPostResult.Refused;
			// A disconnect during storage cannot resurrect the old session.
			void Publish( Guid id, Profile before, TransferLeg leg )
			{
				if ( ReferenceEquals( Get( id ), before ) )
					ready[id] = before with { Sequence = leg.After.Sequence, Receipt = receipt, Cash = before.Cash + leg.Delta };
			}
			Publish( sender, senderBefore, pair.Debit );
			Publish( recipient, recipientBefore, pair.Credit );
			NotifyWallet( sender, senderBefore.Account );
			NotifyWallet( recipient, recipientBefore.Account );
			return BankPostResult.Applied;
		}
		catch
		{
			Close( senderBefore.Account, sender );
			Close( recipientBefore.Account, recipient );
			throw;
		}
		finally { exclusiveWrite = false; }
	}

	IReadOnlyList<MoneyActivity> IBankLedger.RecentActivity( Guid session, int count )
	{
		var profile = Get( session );
		if ( profile is null || exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal ) return Array.Empty<MoneyActivity>();
		IReadOnlyList<ProfileJournal.JournalActivity> rows;
		try { rows = journal.RecentActivity( profile.Account, Math.Clamp( count, 1, 50 ) ); }
		catch ( InvalidOperationException ) { rows = null; }
		if ( rows is null ) return Array.Empty<MoneyActivity>();
		return rows.Select( row => new MoneyActivity( row.Sequence, ActivityKind( row ), row.CashDelta, row.BankDelta,
			row.Counterparty, row.UnixSeconds ) ).ToArray();
	}

	private static MoneyActivityKind ActivityKind( ProfileJournal.JournalActivity row ) => row.Version switch
	{
		0 when row.Kind == 1 => row.CashDelta < 0 ? MoneyActivityKind.CashGiven : MoneyActivityKind.CashReceived,
		0 => row.BankDelta < 0 ? MoneyActivityKind.PaymentSent : MoneyActivityKind.PaymentReceived,
		1 => row.Sequence == 0 ? MoneyActivityKind.Opening : MoneyActivityKind.Credit,
		2 or 6 => MoneyActivityKind.Purchase,
		3 => MoneyActivityKind.Property,
		7 => BankRules.BusinessKind( row.Kind, row.CashDelta, row.BankDelta ),
		5 => (ProfileJournal.CashKinds)row.Kind switch
		{
			ProfileJournal.CashKinds.Opening => MoneyActivityKind.Opening,
			ProfileJournal.CashKinds.Deposit => MoneyActivityKind.Deposit,
			ProfileJournal.CashKinds.Withdraw => MoneyActivityKind.Withdraw,
			ProfileJournal.CashKinds.DeathDrop => MoneyActivityKind.DeathDrop,
			ProfileJournal.CashKinds.Pickup => MoneyActivityKind.Pickup,
			_ => MoneyActivityKind.Other
		},
		_ => MoneyActivityKind.Other
	};
}
