using System.Text.Json;

namespace DarkRPNext;

// U4-07 receipts (Server APIs): a read-only walk of one account's journal, like RecentActivity
// (ProfileJournal.Cash.Server.cs), that also keeps what a receipt needs: the product id of a purchase row and the
// business of a business entry. Only purchase and payment rows are kept; salary credits, ATM cash moves and item
// debits are skipped. Never writes.
internal abstract partial class ProfileJournal
{
	/// <summary>
	/// One receipt-worthy journal position. Version is the row's version (0 transfer leg, 2/6 purchase, 3 property,
	/// 7 business entry); Kind is 1 for a cash transfer leg, or the business entry kind.
	/// </summary>
	internal readonly record struct ReceiptActivity( int Sequence, int Version, int Kind, int CashDelta, int BankDelta,
		long Counterparty, string ProductId, string Business, long UnixSeconds );

	/// <summary>
	/// The newest <paramref name="count"/> receipt rows of one account, newest first, after a full validating replay.
	/// Null when the journal is busy.
	/// </summary>
	internal IReadOnlyList<ReceiptActivity> RecentReceipts( long account, int count )
	{
		if ( inUse || account <= 0 || count <= 0 ) return null;
		AccountIndex found = null;
		TransferHistory seen = null;
		inUse = true;
		try
		{
			ReplayMany( new[] { account }, (id, index, history) =>
			{
				if ( id != account ) return;
				found = index;
				seen = history;
			} );
		}
		finally { inUse = false; }
		var list = new List<ReceiptActivity>();
		if ( found?.Last is null ) return list;
		var legs = seen?.For( account );
		for ( var sequence = found.Last.Sequence; sequence >= 0 && list.Count < count; sequence-- )
		{
			if ( legs is not null && legs.TryGetValue( sequence, out var leg ) )
			{
				var intent = seen.IntentOf( leg );
				if ( intent?.Business is { } business )
				{
					list.Add( new( sequence, 7, business.Kind, leg.CashDelta, leg.Delta, 0, null, business.Business, business.Time ) );
					continue;
				}
				var pair = intent?.Pair;
				var other = pair is null ? 0 : ReferenceEquals( pair.Debit, leg ) ? pair.Credit.Before.Account : pair.Debit.Before.Account;
				list.Add( leg.Cash
					? new( sequence, 0, 1, leg.Delta, 0, other, null, null, pair?.Time ?? 0 )
					: new( sequence, 0, 0, 0, leg.Delta, other, null, null, pair?.Time ?? 0 ) );
				continue;
			}
			if ( !found.Rows.TryGetValue( $"{sequence}.json", out var json ) ) break;
			var entry = JsonSerializer.Deserialize<Entry>( json, Options );
			switch ( entry.Version )
			{
				case 2:
					list.Add( new( sequence, 2, 0, 0, -(entry.Debit ?? 0), 0, entry.ProductId, null, entry.Time ?? 0 ) );
					break;
				case 6:
					list.Add( new( sequence, 6, 0, -(entry.Amount ?? 0), -(entry.Debit ?? 0), 0, entry.ProductId, null, entry.Time ?? 0 ) );
					break;
				case 3:
					list.Add( new( sequence, 3, 0, 0, -(entry.Debit ?? 0), 0, null, null, entry.Time ?? 0 ) );
					break;
			}
		}
		return list;
	}
}

// The ready-session guard around the read, the same as IBankLedger.RecentActivity (BankLedger.Profiles.Server.cs).
internal sealed partial class Profiles
{
	/// <summary>The ready session's newest receipt rows; null when it has no ready profile or the journal is busy.</summary>
	internal IReadOnlyList<ProfileJournal.ReceiptActivity> RecentReceipts( Guid session, int count )
	{
		var profile = Get( session );
		if ( profile is null || exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal ) return null;
		try { return journal.RecentReceipts( profile.Account, Math.Clamp( count, 1, 1000 ) ); }
		catch ( InvalidOperationException ) { return null; }
	}
}
