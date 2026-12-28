namespace DarkRPNext;

// Business entries (IBusinessLedger, Modules/Business/Server/BusinessLedger.Server.cs) are transfer intents of
// version 3 in drn_transfers: one create-only file is the commit record for every leg. Each player leg advances that
// profile one sequence (bank and cash together), exactly like a transfer leg; business accounts are never profiles and
// their balances replay from the intents alone. Same single-writer rules as TryAppend.
internal abstract partial class ProfileJournal
{
	internal enum BusinessPostStatus { Unavailable, Refused, Applied, Repeated }

	/// <summary>One player's merged legs: the ready profile it was checked against, and its bank and cash change.</summary>
	internal readonly record struct BusinessPlayer( Profile Before, int Bank, int Cash );

	// Replay every intent and the requested profiles with every profile linked to them; read the history.
	// <paramref name="found"/> receives every replayed profile, linked peers included.
	private TransferHistory ReadHistory( IReadOnlyCollection<long> players, Dictionary<long, AccountIndex> found = null )
	{
		if ( inUse ) return null;
		inUse = true;
		try
		{
			ReplayMany( players, (account, index, _) =>
			{
				if ( found is not null ) found[account] = index;
			} );
			return indexedHistory;
		}
		finally { inUse = false; }
	}

	/// <summary>A business account's balance after a full intent replay; null when the journal is busy.</summary>
	internal long? BusinessBalance( long account ) => ReadHistory( Array.Empty<long>() )?.BusinessBalance( account );

	/// <summary>Newest first, at most <paramref name="count"/> rows of one business account; null when busy.</summary>
	internal IReadOnlyList<BusinessHistoryRow> BusinessRecent( long account, int count ) =>
		ReadHistory( Array.Empty<long>() )?.BusinessRows( account ).Reverse().Take( Math.Max( 0, count ) ).ToArray();

	/// <summary>The committed business entry with this receipt, if any; null when busy or absent.</summary>
	internal BusinessTransfer FindBusiness( Guid receipt ) => ReadHistory( Array.Empty<long>() )?.FindBusiness( receipt );

	/// <summary>
	/// Commit one business entry: every leg or none. Each player's <see cref="BusinessPlayer.Before"/> must be its
	/// current position and cash. Repeated: the receipt already holds a business entry with the same kind, business,
	/// actor and legs (nothing is written). An exception means the intent may be committed: reload before any retry.
	/// </summary>
	internal BusinessTransfer TryPostBusiness( Guid receipt, int kind, string business, long actor, long unixSeconds,
		IReadOnlyList<BusinessPlayer> players, IReadOnlyList<(long Account, int Delta)> accounts, int outside,
		out BusinessPostStatus status )
	{
		status = BusinessPostStatus.Unavailable;
		if ( inUse || RosterBlocked || players is null || accounts is null ) return null;
		var ids = players.Select( p => p.Before?.Account ?? 0 ).ToArray();
		if ( ids.Any( id => id <= 0 ) || ids.Distinct().Count() != ids.Length )
		{
			status = BusinessPostStatus.Refused;
			return null;
		}
		var indexes = new Dictionary<long, AccountIndex>();
		var history = ReadHistory( ids, indexes );
		if ( history is null ) return null;

		status = BusinessPostStatus.Refused;
		if ( history.FindBusiness( receipt ) is { } saved )
		{
			if ( saved.SameRequest( kind, business, actor, players.Select( p => (p.Before.Account, p.Bank, p.Cash) ), accounts, outside ) )
				status = BusinessPostStatus.Repeated;
			return null;
		}
		// Every linked profile was replayed: a receipt one of them already holds would only fail later, as an exception.
		if ( receipt == Guid.Empty || history.Contains( receipt ) || IsPropertyIdentity( receipt )
			|| indexes.Values.Any( index => index.Receipts.Contains( receipt ) || index.PropertyDebits.ContainsKey( receipt ) ) ) return null;

		var legs = new List<TransferLeg>();
		foreach ( var player in players.OrderBy( p => p.Before?.Account ?? 0 ) )
		{
			var before = player.Before;
			if ( before is null || !before.ValidFor( before.Account ) || !indexes.TryGetValue( before.Account, out var index )
				|| index.Last != new AccountPosition( before.Account, before.Sequence, before.Balance, before.Receipt )
				|| index.Cash != before.Cash || index.Receipts.Contains( receipt ) || index.PropertyDebits.ContainsKey( receipt )
				|| (long)index.Cash + player.Cash is < 0 or > int.MaxValue ) return null;
			var position = new AccountPosition( before.Account, before.Sequence, before.Balance, before.Receipt );
			if ( BusinessTransfer.PlayerLeg( position, player.Bank, player.Cash, receipt ) is not { } leg ) return null;
			legs.Add( leg );
		}
		var steps = new List<BusinessAccountLeg>();
		foreach ( var (account, delta) in accounts.OrderBy( a => a.Account ) )
		{
			var balance = history.BusinessBalance( account );
			steps.Add( new BusinessAccountLeg( account, balance, delta, balance + delta ) );
		}

		var entry = new BusinessTransfer( receipt, kind, business ?? "", actor, unixSeconds, legs.ToArray(), steps.ToArray(), outside );
		if ( !entry.Valid || !TryAppendLinked( LinkedIntent.From( entry ) ) ) return null;
		status = BusinessPostStatus.Applied;
		return entry;
	}
}
