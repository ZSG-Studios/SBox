namespace DarkRPNext;

// Business's view of the money journal (IBusinessLedger, Modules/Business/Server/BusinessLedger.Server.cs). One entry is
// one version 3 transfer intent: every leg commits together or not at all (ProfileJournal.Business.Server.cs). A
// player's PlayerCash and PlayerBank legs become one position step on that player's ready profile. Same session rules
// as GiveCash: one writer, ready profiles, no property block, and an exception means the entry may be committed, so
// every player session in it is closed and must reload before any retry.
internal sealed partial class Profiles : IBusinessLedger
{
	long? IBusinessLedger.Balance( long businessAccount )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal || !BusinessAccounts.Valid( businessAccount ) ) return null;
		try { return journal.BusinessBalance( businessAccount ); }
		catch ( InvalidOperationException ) { return null; }
	}

	IReadOnlyList<BusinessLedgerRow> IBusinessLedger.Recent( long businessAccount, int count )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal || !BusinessAccounts.Valid( businessAccount ) )
			return Array.Empty<BusinessLedgerRow>();
		IReadOnlyList<BusinessHistoryRow> rows;
		try { rows = journal.BusinessRecent( businessAccount, Math.Clamp( count, 1, 200 ) ); }
		catch ( InvalidOperationException ) { rows = null; }
		return rows?.Select( row => new BusinessLedgerRow( row.Receipt, (BusinessEntryKind)row.Kind, row.Delta, row.Actor, row.Time ) ).ToArray()
			?? Array.Empty<BusinessLedgerRow>();
	}

	BankPostResult IBusinessLedger.Post( BusinessEntry entry )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal ) return BankPostResult.Unavailable;
		if ( entry?.Valid != true || !Enum.IsDefined( entry.Kind ) || entry.Actor < 0
			|| !BusinessTransfer.ValidBusinessId( entry.Business ?? "" ) ) return BankPostResult.Refused;

		// Merge the legs: one bank and cash change per player, one delta per business account.
		var sums = new Dictionary<long, (long Bank, long Cash)>();
		var accounts = new List<(long Account, int Delta)>();
		long outside = 0;
		foreach ( var leg in entry.Legs )
		{
			switch ( leg.Kind )
			{
				case BusinessLegKind.Business when BusinessAccounts.Valid( leg.Account ):
					accounts.Add( (leg.Account, leg.Delta) );
					break;
				case BusinessLegKind.PlayerBank or BusinessLegKind.PlayerCash when leg.Account > 0:
					var current = sums.GetValueOrDefault( leg.Account );
					sums[leg.Account] = leg.Kind == BusinessLegKind.PlayerBank
						? current with { Bank = current.Bank + leg.Delta } : current with { Cash = current.Cash + leg.Delta };
					break;
				case BusinessLegKind.Outside:
					outside += leg.Delta;
					break;
				default:
					return BankPostResult.Refused;
			}
		}
		if ( outside is < int.MinValue or > int.MaxValue ) return BankPostResult.Refused;
		if ( sums.Values.Any( change => change.Bank is < int.MinValue or > int.MaxValue || change.Cash is < int.MinValue or > int.MaxValue ) )
			return BankPostResult.Refused;
		var merged = sums.ToDictionary( p => p.Key, p => (Bank: (int)p.Value.Bank, Cash: (int)p.Value.Cash) );
		// Each player only pays or only receives (Business nets a staffer's cut against their own cash purchase).
		if ( merged.Values.Any( change => (long)change.Bank * change.Cash < 0 ) ) return BankPostResult.Refused;

		// A committed receipt answers by content alone, so a retry after a reconnect is still Repeated.
		BusinessTransfer saved;
		try { saved = journal.FindBusiness( entry.Receipt ); }
		catch ( InvalidOperationException ) { return BankPostResult.Unavailable; }
		if ( saved is not null )
			return saved.SameRequest( (int)entry.Kind, entry.Business ?? "", entry.Actor,
				merged.Select( p => (p.Key, p.Value.Bank, p.Value.Cash) ), accounts, (int)outside )
				? BankPostResult.Repeated : BankPostResult.Refused;

		// Every player leg needs that player's ready profile.
		var players = new List<(Guid Session, ProfileJournal.BusinessPlayer Player)>();
		foreach ( var (account, change) in merged )
		{
			var session = ready.FirstOrDefault( r => r.Value.Account == account );
			var before = session.Value;
			// Rent alone may move an offline player bank: read straight from the journal. Never while they are joining.
			if ( before is null && entry.Kind == BusinessEntryKind.Rent && !owners.ContainsKey( account ) ) before = journal.Load( account );
			if ( before is null || before.Account != account || IsPropertyBlocked( account ) ) return BankPostResult.Refused;
			players.Add( (session.Key, new ProfileJournal.BusinessPlayer( before, change.Bank, change.Cash )) );
		}

		exclusiveWrite = true;
		try
		{
			var posted = journal.TryPostBusiness( entry.Receipt, (int)entry.Kind, entry.Business ?? "", entry.Actor, entry.UnixSeconds,
				players.Select( p => p.Player ).ToArray(), accounts, (int)outside, out var status );
			if ( status == ProfileJournal.BusinessPostStatus.Repeated ) return BankPostResult.Repeated;
			if ( posted is null ) return status == ProfileJournal.BusinessPostStatus.Unavailable ? BankPostResult.Unavailable : BankPostResult.Refused;

			// A disconnect during storage cannot resurrect the old session.
			foreach ( var (session, player) in players )
			{
				if ( session == Guid.Empty ) continue;
				var before = player.Before;
				var leg = posted.Players.First( p => p.Before.Account == before.Account );
				if ( ReferenceEquals( Get( session ), before ) )
					ready[session] = before with
					{
						Balance = leg.After.Balance, Sequence = leg.After.Sequence, Receipt = entry.Receipt, Cash = before.Cash + leg.CashDelta
					};
				NotifyWallet( session, before.Account );
			}
			return BankPostResult.Applied;
		}
		catch
		{
			foreach ( var (session, player) in players ) if ( session != Guid.Empty ) Close( player.Before.Account, session );
			throw;
		}
		finally { exclusiveWrite = false; }
	}
}
