namespace DarkRPNext;

// What Businesses need from the money journal. A business account is a journaled balance like a profile's bank,
// kept by the journal Banking and Server own; this module never holds money itself. Until an implementation is
// attached (GameManager.BusinessLedger), every money action answers Unavailable. Same pattern as IBankLedger.

/// <summary>Who one leg of an entry moves money for.</summary>
internal enum BusinessLegKind : byte
{
	/// <summary>A business account, by its account number (<see cref="BusinessAccounts"/>).</summary>
	Business = 1,
	/// <summary>A player's bank balance, by SteamID64. The player must have a ready profile.</summary>
	PlayerBank = 2,
	/// <summary>A player's carried cash, by SteamID64. The player must have a ready profile.</summary>
	PlayerCash = 3,
	/// <summary>Outside the economy: the wholesale sink (positive) or a grant source (negative). Account is 0.</summary>
	Outside = 4
}

/// <summary>What an entry is, for the journal row and the activity lists.</summary>
internal enum BusinessEntryKind : byte
{
	/// <summary>A staffed sale: buyer pays; tax to the treasury, the seller's cut to their bank, the rest to the business.</summary>
	Sale = 1,
	/// <summary>A service (treatment, repair, fare): like a sale.</summary>
	Service = 2,
	/// <summary>An NPC sale: buyer pays; the base leaves (Outside), markup to the business or the treasury.</summary>
	NpcSale = 3,
	/// <summary>Business pays an on-duty member's wage to their bank.</summary>
	Wage = 4,
	/// <summary>Treasury pays a budget line to a business.</summary>
	Funding = 5,
	/// <summary>Business pays a member (owner or Withdraw role) to their bank.</summary>
	Withdraw = 6,
	/// <summary>A member pays from their bank into the business.</summary>
	Deposit = 7,
	/// <summary>A founder pays the registration fee from their bank to the treasury.</summary>
	Registration = 8,
	/// <summary>Business buys stock: money leaves the economy (Outside).</summary>
	Wholesale = 9,
	/// <summary>The treasury's one-time opening balance (Outside → treasury).</summary>
	Opening = 10,
	/// <summary>A fine or other payment from a player to the treasury.</summary>
	Fine = 11,
	/// <summary>A prize, event or challenge reward (Activities): Outside or the treasury pays a player's bank.</summary>
	Reward = 12,
	/// <summary>A city fee (ATM, transfer, permit): a player's bank or cash pays the treasury (Banking, Government).</summary>
	Fee = 13,
	/// <summary>A business pays a player for a contract it marked done; the receipt is the contract id.</summary>
	Contract = 14,
	/// <summary>A player donates from their bank or cash to a business account or the city treasury (Banking).</summary>
	Donation = 15,
	/// <summary>Room rent: the tenant bank pays the building owner bank; either may be offline.</summary>
	Rent = 16
}

/// <summary>One leg. Deltas of all legs sum to zero; an Outside leg balances what enters or leaves the economy.</summary>
internal readonly record struct BusinessLeg( BusinessLegKind Kind, long Account, int Delta );

/// <summary>
/// One all-or-nothing journal entry. <paramref name="Receipt"/> makes it exactly-once: posting the same receipt
/// again with the same content answers Repeated; with other content, Refused. <paramref name="Business"/> is the
/// business id the entry is about (empty for treasury-only entries) and <paramref name="Actor"/> the SteamID64 who
/// caused it (0 for the server, an NPC or a pay tick); both are kept for the business log only.
/// </summary>
internal sealed record BusinessEntry( Guid Receipt, BusinessEntryKind Kind, BusinessLeg[] Legs, string Business, long Actor, long UnixSeconds )
{
	internal bool Valid
	{
		get
		{
			if ( Receipt == Guid.Empty || Legs is not { Length: >= 2 and <= 6 } || UnixSeconds <= 0 ) return false;
			long sum = 0;
			var seen = new HashSet<(BusinessLegKind, long)>();
			foreach ( var leg in Legs )
			{
				if ( leg.Delta == 0 || !seen.Add( (leg.Kind, leg.Account) ) ) return false;
				if ( leg.Kind == BusinessLegKind.Outside ? leg.Account != 0 : leg.Account <= 0 ) return false;
				if ( leg.Kind is not (BusinessLegKind.Business or BusinessLegKind.PlayerBank or BusinessLegKind.PlayerCash or BusinessLegKind.Outside) ) return false;
				sum += leg.Delta;
			}
			return sum == 0;
		}
	}
}

/// <summary>One row of a business account's history, newest first.</summary>
internal readonly record struct BusinessLedgerRow( Guid Receipt, BusinessEntryKind Kind, long Delta, long Actor, long UnixSeconds );

internal interface IBusinessLedger
{
	/// <summary>The business account's balance, 0 for an account with no rows yet, or null when the ledger can't answer.</summary>
	long? Balance( long businessAccount );

	/// <summary>
	/// Commit one entry atomically: every leg or none. Refused when the entry is invalid, any balance would go below
	/// zero or above int.MaxValue, a player leg has no ready profile, or the receipt was used with other content.
	/// An exception means the entry may have been committed: re-read before any retry with the same receipt.
	/// </summary>
	BankPostResult Post( BusinessEntry entry );

	/// <summary>Newest first, at most <paramref name="count"/> rows touching the business account.</summary>
	IReadOnlyList<BusinessLedgerRow> Recent( long businessAccount, int count );
}

/// <summary>Business account numbers. They live apart from SteamID64s (which start at 76561197960265728).</summary>
internal static class BusinessAccounts
{
	/// <summary>The city treasury.</summary>
	internal const long Treasury = 1;
	/// <summary>First number given to a business. Numbers are never reused.</summary>
	internal const long First = 1000;
	internal const long Last = 1L << 40;

	internal static bool Valid( long account ) => account == Treasury || account is >= First and <= Last;
}
