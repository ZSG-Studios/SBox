namespace DarkRPNext;

// No job or connection state belongs in durable money records.
internal sealed record AccountPosition( long Account, int Sequence, int Balance, Guid Receipt )
{
	internal bool Valid => Account > 0 && Sequence >= 0 && Balance >= 0 && (Sequence == 0) == (Receipt == Guid.Empty);
}

internal sealed record TransferLeg( AccountPosition Before, int Delta, AccountPosition After )
{
	/// <summary>
	/// True when Delta moves carried cash, not the bank balance (version 2 intents only). Never written when
	/// false, so every version 1 intent keeps its exact bytes. A cash leg leaves Balance unchanged; the
	/// profile replay checks and applies the cash itself.
	/// </summary>
	[System.Text.Json.Serialization.JsonIgnore( Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault )]
	public bool Cash { get; init; }

	/// <summary>
	/// Business entries only (intent version 3): the carried-cash change that rides on the same sequence step as
	/// <c>Delta</c>, which is then the bank change. Never written when 0, so v1 and v2 intents keep their bytes.
	/// </summary>
	[System.Text.Json.Serialization.JsonIgnore( Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault )]
	public int CashDelta { get; init; }

	/// <summary>The cash this leg moves: Delta on a v2 cash leg, CashDelta on a business leg.</summary>
	internal int CashChange => Cash ? Delta : CashDelta;
}

internal sealed record Transfer( Guid Receipt, TransferLeg Debit, TransferLeg Credit )
{
	internal bool Cash => Debit?.Cash == true;

	/// <summary>
	/// Bank transfer fee (intent version 4 only): the sender's leg debits Amount + Fee, the recipient gets Amount and the
	/// fee leaves the economy. Never written when 0, so v1 and v2 intents keep their exact bytes.
	/// </summary>
	[System.Text.Json.Serialization.JsonIgnore( Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault )]
	public int Fee { get; init; }

	/// <summary>Unix seconds of a version 4 bank transfer, so it counts toward the daily limit. Never written when 0.</summary>
	[System.Text.Json.Serialization.JsonIgnore( Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault )]
	public long Time { get; init; }

	/// <summary>True for a version 4 bank transfer (a fee or a time).</summary>
	internal bool Stamped => Fee != 0 || Time != 0;

	/// <summary>
	/// Give carried cash: both positions advance one sequence with Balance (bank) unchanged. Whether the sender
	/// holds the cash is not visible in a position; the profile journal refuses the pair on append and replay.
	/// </summary>
	internal static Transfer PlanCash( AccountPosition sender, AccountPosition recipient, int amount, Guid receipt )
	{
		if ( sender?.Valid != true || recipient?.Valid != true || sender.Account == recipient.Account || amount <= 0
			|| sender.Sequence == int.MaxValue || recipient.Sequence == int.MaxValue
			|| receipt == Guid.Empty || receipt == sender.Receipt || receipt == recipient.Receipt ) return null;

		TransferLeg Leg( AccountPosition current, int delta ) => new( current, delta, current with
		{
			Sequence = checked(current.Sequence + 1),
			Receipt = receipt
		} ) { Cash = true };

		return new( receipt, Leg( sender, -amount ), Leg( recipient, amount ) );
	}

	internal static Transfer Plan( AccountPosition sender, AccountPosition recipient, int amount, Guid receipt, int fee = 0, long time = 0 )
	{
		if ( sender?.Valid != true || recipient?.Valid != true || sender.Account == recipient.Account || fee < 0 || time < 0
			|| amount <= 0 || (long)amount + fee > sender.Balance || recipient.Balance > int.MaxValue - amount
			|| sender.Sequence == int.MaxValue || recipient.Sequence == int.MaxValue
			|| receipt == Guid.Empty || receipt == sender.Receipt || receipt == recipient.Receipt ) return null;

		TransferLeg Leg( AccountPosition current, int delta ) => new( current, delta, current with
		{
			Balance = checked(current.Balance + delta),
			Sequence = checked(current.Sequence + 1),
			Receipt = receipt
		} );

		return new( receipt, Leg( sender, checked(-(amount + fee)) ), Leg( recipient, amount ) ) { Fee = fee, Time = time };
	}

	// Recompute from the original inputs so a stored pair cannot change only one side.
	internal bool Valid => Debit is not null && Credit is not null
		&& this == (Cash ? PlanCash( Debit.Before, Credit.Before, Credit.Delta, Receipt ) : Plan( Debit.Before, Credit.Before, Credit.Delta, Receipt, Fee, Time ));
}

/// <summary>One business account's balance step inside a business entry. Accounts are business numbers, never profiles.</summary>
internal sealed record BusinessAccountLeg( long Account, long Before, int Delta, long After );

/// <summary>
/// A business entry (transfer intent version 3): one all-or-nothing record for every leg. Player legs are ordinary
/// <see cref="TransferLeg"/>s that advance their profile one sequence (Delta = bank, CashDelta = cash); business legs
/// chain each business account's balance; <paramref name="Outside"/> is money entering (negative) or leaving the economy.
/// </summary>
internal sealed record BusinessTransfer( Guid Receipt, int Kind, string Business, long Actor, long Time,
	TransferLeg[] Players, BusinessAccountLeg[] Accounts, int Outside )
{
	internal const int MaxLegs = 6;
	// Latest accepted time: 9999-12-31T23:59:59Z.
	private const long MaxUnixSeconds = 253402300799;

	internal static bool ValidBusinessId( string id ) => id is not null && id.Length <= 64
		&& id.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-' );

	internal static TransferLeg PlayerLeg( AccountPosition before, int bankDelta, int cashDelta, Guid receipt )
	{
		if ( before?.Valid != true || before.Sequence == int.MaxValue || receipt == Guid.Empty || receipt == before.Receipt
			|| (bankDelta == 0 && cashDelta == 0) ) return null;
		var balance = (long)before.Balance + bankDelta;
		if ( balance is < 0 or > int.MaxValue ) return null;
		return new TransferLeg( before, bankDelta, before with { Balance = (int)balance, Sequence = before.Sequence + 1, Receipt = receipt } )
		{
			CashDelta = cashDelta
		};
	}

	internal bool Valid
	{
		get
		{
			if ( Receipt == Guid.Empty || Kind is < 1 or > 255 || !ValidBusinessId( Business ) || Actor < 0
				|| Time is <= 0 or > MaxUnixSeconds || Players is null || Accounts is null
				|| Players.Length + Accounts.Length + (Outside != 0 ? 1 : 0) is < 2 or > MaxLegs ) return false;
			long sum = Outside;
			var players = new HashSet<long>();
			foreach ( var leg in Players )
			{
				if ( leg is null || leg.Cash || !players.Add( leg.Before?.Account ?? 0 )
					|| leg != PlayerLeg( leg.Before, leg.Delta, leg.CashDelta, Receipt ) ) return false;
				sum += (long)leg.Delta + leg.CashDelta;
			}
			var accounts = new HashSet<long>();
			foreach ( var leg in Accounts )
			{
				if ( leg is null || leg.Account <= 0 || !accounts.Add( leg.Account ) || leg.Delta == 0
					|| leg.Before is < 0 or > int.MaxValue || leg.After != leg.Before + leg.Delta || leg.After is < 0 or > int.MaxValue ) return false;
				sum += leg.Delta;
			}
			return sum == 0;
		}
	}

	// Arrays compare by content, so a read-back intent equals the one written.
	public bool Equals( BusinessTransfer other ) => other is not null && Receipt == other.Receipt && Kind == other.Kind
		&& Business == other.Business && Actor == other.Actor && Time == other.Time && Outside == other.Outside
		&& (Players ?? []).SequenceEqual( other.Players ?? [] ) && (Accounts ?? []).SequenceEqual( other.Accounts ?? [] );

	public override int GetHashCode() => HashCode.Combine( Receipt, Kind, Business, Outside );

	/// <summary>Same request, ignoring positions, balances and time: kind, business, actor, every business leg's delta,
	/// Outside and each player's net (bank + cash) delta. How a player's amount splits between cash and bank is ignored,
	/// because the payer's split depends on their cash when the entry was built (a retry after a commit sees new cash).</summary>
	internal bool SameRequest( int kind, string business, long actor, IEnumerable<(long Account, int Bank, int Cash)> players,
		IEnumerable<(long Account, int Delta)> accounts, int outside ) =>
		Kind == kind && Business == business && Actor == actor && Outside == outside
		&& Players.Select( p => (p.Before.Account, (long)p.Delta + p.CashDelta) ).OrderBy( p => p.Item1 )
			.SequenceEqual( players.Select( p => (p.Account, (long)p.Bank + p.Cash) ).OrderBy( p => p.Item1 ) )
		&& Accounts.Select( a => (a.Account, a.Delta) ).OrderBy( a => a.Account ).SequenceEqual( accounts.OrderBy( a => a.Account ) );
}

/// <summary>One durable intent as the history sees it: its receipt and the profile legs it adds (a pair or a business entry).</summary>
internal sealed record LinkedIntent( Guid Receipt, IReadOnlyList<TransferLeg> Legs, Transfer Pair, BusinessTransfer Business )
{
	internal static LinkedIntent From( Transfer pair ) => new( pair.Receipt, new[] { pair.Debit, pair.Credit }, pair, null );
	internal static LinkedIntent From( BusinessTransfer entry ) => new( entry.Receipt, entry.Players, null, entry );

	internal TransferLeg LegFor( long account ) => Legs.FirstOrDefault( leg => leg.Before.Account == account );
}

/// <summary>One business account row for its history, newest last.</summary>
internal readonly record struct BusinessHistoryRow( Guid Receipt, int Kind, int Delta, long Actor, long Time );

// Session index reconstructed from durable intents. Only the journal writes it.
internal sealed class TransferHistory
{
	private readonly HashSet<Guid> receipts = new();
	private readonly List<LinkedIntent> ordered = new();
	private readonly Dictionary<long, Dictionary<int, TransferLeg>> accounts = new();
	private readonly Dictionary<TransferLeg, LinkedIntent> owners = new( ReferenceEqualityComparer.Instance );
	private readonly Dictionary<Guid, BusinessTransfer> business = new();
	private readonly Dictionary<long, long> businessBalances = new();
	private readonly Dictionary<long, List<BusinessHistoryRow>> businessRows = new();

	private readonly Dictionary<long, HashSet<long>> neighbors = new();
	internal int Count => ordered.Count;
	internal LinkedIntent IntentAt( int index ) => ordered[index];
	/// <summary>The pair at this position; null for a business entry.</summary>
	internal Transfer At( int index ) => ordered[index].Pair;

	internal bool Contains( Guid receipt ) => receipts.Contains( receipt );
	internal IReadOnlyDictionary<int, TransferLeg> For( long account ) => accounts.GetValueOrDefault( account );
	/// <summary>Profile accounts only. Business accounts never appear here.</summary>
	internal IEnumerable<long> Accounts => accounts.Keys;
	internal LinkedIntent IntentOf( TransferLeg leg ) => leg is not null ? owners.GetValueOrDefault( leg ) : null;

	internal BusinessTransfer FindBusiness( Guid receipt ) => business.GetValueOrDefault( receipt );
	/// <summary>A business account's balance: 0 for an account with no entries.</summary>
	internal long BusinessBalance( long account ) => businessBalances.GetValueOrDefault( account );
	internal IReadOnlyList<BusinessHistoryRow> BusinessRows( long account ) =>
		businessRows.TryGetValue( account, out var rows ) ? rows : Array.Empty<BusinessHistoryRow>();

	// Only linked profiles can affect this balance. The global receipt index
	// still covers every transfer, including disconnected groups of accounts.
	internal IEnumerable<long> LinkedAccounts( long account )
	{
		var seen = new HashSet<long> { account };
		var pending = new Queue<long>();
		pending.Enqueue( account );
		while ( pending.Count > 0 )
		{
			var current = pending.Dequeue();
			yield return current;
			if ( !neighbors.TryGetValue( current, out var peers ) ) continue;
			foreach ( var other in peers )
				if ( seen.Add( other ) ) pending.Enqueue( other );
		}
	}

	internal bool Add( Transfer pair ) => pair?.Valid == true && AddLinked( LinkedIntent.From( pair ) );

	internal bool Add( BusinessTransfer entry )
	{
		if ( entry?.Valid != true ) return false;
		// Each business account's balance is the chain of its legs.
		foreach ( var leg in entry.Accounts )
			if ( BusinessBalance( leg.Account ) != leg.Before ) return false;
		if ( !AddLinked( LinkedIntent.From( entry ) ) ) return false;
		business.Add( entry.Receipt, entry );
		foreach ( var leg in entry.Accounts )
		{
			businessBalances[leg.Account] = leg.After;
			if ( !businessRows.TryGetValue( leg.Account, out var rows ) ) businessRows.Add( leg.Account, rows = new() );
			rows.Add( new BusinessHistoryRow( entry.Receipt, entry.Kind, leg.Delta, entry.Actor, entry.Time ) );
		}
		return true;
	}

	/// <summary>Add a decoded or copied intent of either kind, with the same checks as its own Add.</summary>
	internal bool Add( LinkedIntent intent ) => intent?.Pair is { } pair ? Add( pair ) : intent?.Business is { } entry && Add( entry );

	private bool AddLinked( LinkedIntent intent )
	{
		if ( intent is null || intent.Receipt == Guid.Empty || Contains( intent.Receipt ) ) return false;
		if ( (intent.Pair is null) == (intent.Business is null) ) return false;
		foreach ( var leg in intent.Legs )
			if ( For( leg.After.Account )?.ContainsKey( leg.After.Sequence ) == true ) return false;

		receipts.Add( intent.Receipt );
		ordered.Add( intent );
		foreach ( var leg in intent.Legs )
		{
			owners.Add( leg, intent );
			if ( !accounts.TryGetValue( leg.After.Account, out var legs ) )
				accounts.Add( leg.After.Account, legs = new() );
			legs.Add( leg.After.Sequence, leg );
			if ( !neighbors.TryGetValue( leg.After.Account, out var peers ) )
				neighbors.Add( leg.After.Account, peers = new() );
			foreach ( var other in intent.Legs )
				if ( other.After.Account != leg.After.Account ) peers.Add( other.After.Account );
		}
		return true;
	}
}
