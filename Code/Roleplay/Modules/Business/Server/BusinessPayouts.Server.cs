namespace DarkRPNext;

/// <summary>
/// Builds balanced journal entries for every business money movement. Pure: no ledger, no clock, no scene.
/// Legs for the same party are merged and zero legs dropped, so an entry is always <see cref="BusinessEntry.Valid"/>
/// or null. Amounts are split with <see cref="DrnBusinessRules"/>.
/// </summary>
internal static class BusinessPayouts
{
	/// <summary>A fixed receipt for a repeatable key (a pay tick, an opening grant): the same on every retry and restart.</summary>
	internal static Guid Receipt( string key )
	{
		var hash = System.Security.Cryptography.SHA256.HashData( System.Text.Encoding.UTF8.GetBytes( $"drn.business/{key}" ) );
		return new Guid( hash.AsSpan( 0, 16 ) );
	}

	private static BusinessEntry Build( Guid receipt, BusinessEntryKind kind, string business, long actor, long unix, params BusinessLeg[] legs )
	{
		var merged = legs.GroupBy( l => (l.Kind, l.Account) )
			.Select( g => new BusinessLeg( g.Key.Kind, g.Key.Account, (int)Math.Clamp( g.Sum( l => (long)l.Delta ), int.MinValue, int.MaxValue ) ) )
			.ToArray();
		// One player never has a cash leg and a bank leg of opposite signs (a staffer buying in their own store pays with
		// cash and earns a cut): net them so the player only pays, or only receives, in this entry.
		for ( var i = 0; i < merged.Length; i++ )
		{
			if ( merged[i].Kind != BusinessLegKind.PlayerCash ) continue;
			var j = Array.FindIndex( merged, l => l.Kind == BusinessLegKind.PlayerBank && l.Account == merged[i].Account );
			if ( j < 0 || Math.Sign( merged[i].Delta ) * Math.Sign( merged[j].Delta ) >= 0 ) continue;
			var offset = Math.Min( Math.Abs( merged[i].Delta ), Math.Abs( merged[j].Delta ) ) * Math.Sign( merged[j].Delta );
			merged[i] = merged[i] with { Delta = merged[i].Delta + offset };
			merged[j] = merged[j] with { Delta = merged[j].Delta - offset };
		}
		merged = merged.Where( l => l.Delta != 0 ).ToArray();
		var entry = new BusinessEntry( receipt, kind, merged, business ?? "", actor, unix );
		return entry.Valid ? entry : null;
	}

	private static IEnumerable<BusinessLeg> Payer( long buyer, int amount, int fromCash )
	{
		fromCash = Math.Clamp( fromCash, 0, amount );
		if ( fromCash > 0 ) yield return new( BusinessLegKind.PlayerCash, buyer, -fromCash );
		if ( amount - fromCash > 0 ) yield return new( BusinessLegKind.PlayerBank, buyer, -(amount - fromCash) );
	}

	/// <summary>
	/// A staffed sale or service of <paramref name="amount"/> by <paramref name="seller"/> (0 = nobody earns a cut) to
	/// <paramref name="buyer"/>, paid <paramref name="fromCash"/> from cash and the rest from bank. Tax goes to the treasury,
	/// the seller's cut to their bank, the rest to the business account.
	/// </summary>
	internal static BusinessEntry Sale( BusinessRecord business, BusinessEntryKind kind, long seller, int cutPercent, long buyer,
		int amount, int fromCash, int taxPercent, Guid receipt, long unix )
	{
		if ( business is null || kind is not (BusinessEntryKind.Sale or BusinessEntryKind.Service) || buyer <= 0
			|| !DrnBusinessRules.Split( amount, taxPercent, seller > 0 ? cutPercent : 0, out var tax, out var cut, out var rest ) ) return null;
		var legs = Payer( buyer, amount, fromCash ).ToList();
		legs.Add( new( BusinessLegKind.Business, BusinessAccounts.Treasury, tax ) );
		if ( seller > 0 ) legs.Add( new( BusinessLegKind.PlayerBank, seller, cut ) );
		legs.Add( new( BusinessLegKind.Business, business.Account, rest ) );
		return Build( receipt, kind, business.Id, seller, unix, legs.ToArray() );
	}

	/// <summary>
	/// Credit a staffed sale the buyer already paid elsewhere (the shop journal took <paramref name="amount"/> from them):
	/// Outside → tax to the treasury, the seller's cut to their bank, the rest to the business. Same split as <see cref="Sale"/>.
	/// </summary>
	internal static BusinessEntry CreditSale( BusinessRecord business, long seller, int cutPercent, int amount, int taxPercent, Guid receipt, long unix,
		BusinessEntryKind kind = BusinessEntryKind.Sale )
	{
		if ( business is null || !DrnBusinessRules.Split( amount, taxPercent, seller > 0 ? cutPercent : 0, out var tax, out var cut, out var rest ) ) return null;
		var legs = new List<BusinessLeg>
		{
			new( BusinessLegKind.Outside, 0, -amount ),
			new( BusinessLegKind.Business, BusinessAccounts.Treasury, tax ),
			new( BusinessLegKind.Business, business.Account, rest )
		};
		if ( seller > 0 ) legs.Add( new( BusinessLegKind.PlayerBank, seller, cut ) );
		return Build( receipt, kind, business.Id, seller, unix, legs.ToArray() );
	}

	/// <summary>
	/// An NPC sale at <paramref name="price"/> on <paramref name="basePrice"/>. The base leaves the economy; tax goes to the
	/// treasury; the markup to the business, or to the treasury when the city owns the store.
	/// </summary>
	internal static BusinessEntry NpcSale( BusinessRecord business, long buyer, int basePrice, int price, int fromCash, int taxPercent,
		Guid receipt, long unix )
	{
		if ( business is null || buyer <= 0 || !DrnBusinessRules.SplitNpcSale( basePrice, price, taxPercent, out var sink, out var tax, out var markup ) )
			return null;
		var legs = Payer( buyer, price, fromCash ).ToList();
		legs.Add( new( BusinessLegKind.Outside, 0, sink ) );
		legs.Add( new( BusinessLegKind.Business, BusinessAccounts.Treasury, tax ) );
		legs.Add( new( BusinessLegKind.Business, business.CityOwned ? BusinessAccounts.Treasury : business.Account, markup ) );
		return Build( receipt, BusinessEntryKind.NpcSale, business.Id, 0, unix, legs.ToArray() );
	}

	/// <summary>Business pays <paramref name="member"/>'s wage to their bank.</summary>
	internal static BusinessEntry Wage( BusinessRecord business, long member, int amount, Guid receipt, long unix ) =>
		business is null || member <= 0 || amount <= 0 ? null
		: Build( receipt, BusinessEntryKind.Wage, business.Id, member, unix,
			new( BusinessLegKind.Business, business.Account, -amount ), new( BusinessLegKind.PlayerBank, member, amount ) );

	/// <summary>A business pays a contractor's bank for a contract (receipt = contract id); <paramref name="actor"/> marked it done.</summary>
	internal static BusinessEntry Contract( BusinessRecord business, long contractor, int amount, Guid receipt, long actor, long unix ) =>
		business is null || contractor <= 0 || amount is <= 0 or > DrnBusinessRules.MaxAmount ? null
		: Build( receipt, BusinessEntryKind.Contract, business.Id, actor, unix,
			new( BusinessLegKind.Business, business.Account, -amount ), new( BusinessLegKind.PlayerBank, contractor, amount ) );

	/// <summary>A player donates to <paramref name="account"/> (a business account or the treasury) from bank or carried cash.</summary>
	internal static BusinessEntry Donation( long donor, long account, string business, int amount, Guid receipt, long unix, bool fromCash ) =>
		donor <= 0 || !BusinessAccounts.Valid( account ) || amount is <= 0 or > DrnBusinessRules.MaxAmount ? null
		: Build( receipt, BusinessEntryKind.Donation, business ?? "", donor, unix,
			new( fromCash ? BusinessLegKind.PlayerCash : BusinessLegKind.PlayerBank, donor, -amount ), new( BusinessLegKind.Business, account, amount ) );

	/// <summary>The treasury funds a business.</summary>
	internal static BusinessEntry Funding( BusinessRecord business, int amount, Guid receipt, long unix ) =>
		business is null || amount <= 0 ? null
		: Build( receipt, BusinessEntryKind.Funding, business.Id, 0, unix,
			new( BusinessLegKind.Business, BusinessAccounts.Treasury, -amount ), new( BusinessLegKind.Business, business.Account, amount ) );

	/// <summary>A member takes money out of the business into their bank.</summary>
	internal static BusinessEntry Withdraw( BusinessRecord business, long member, int amount, Guid receipt, long unix ) =>
		business is null || member <= 0 || amount is <= 0 or > DrnBusinessRules.MaxAmount ? null
		: Build( receipt, BusinessEntryKind.Withdraw, business.Id, member, unix,
			new( BusinessLegKind.Business, business.Account, -amount ), new( BusinessLegKind.PlayerBank, member, amount ) );

	/// <summary>A member pays from their bank into the business (to cover wages or stock).</summary>
	internal static BusinessEntry Deposit( BusinessRecord business, long member, int amount, Guid receipt, long unix ) =>
		business is null || member <= 0 || amount is <= 0 or > DrnBusinessRules.MaxAmount ? null
		: Build( receipt, BusinessEntryKind.Deposit, business.Id, member, unix,
			new( BusinessLegKind.PlayerBank, member, -amount ), new( BusinessLegKind.Business, business.Account, amount ) );

	/// <summary>The founder pays the registration fee to the treasury. The business id is the one about to be founded.</summary>
	internal static BusinessEntry Registration( string businessId, long founder, int fee, Guid receipt, long unix ) =>
		founder <= 0 || fee <= 0 ? null
		: Build( receipt, BusinessEntryKind.Registration, businessId, founder, unix,
			new( BusinessLegKind.PlayerBank, founder, -fee ), new( BusinessLegKind.Business, BusinessAccounts.Treasury, fee ) );

	/// <summary>The business buys stock wholesale: the money leaves the economy.</summary>
	internal static BusinessEntry Wholesale( BusinessRecord business, long actor, int amount, Guid receipt, long unix ) =>
		business is null || amount is <= 0 or > DrnBusinessRules.MaxAmount ? null
		: Build( receipt, BusinessEntryKind.Wholesale, business.Id, actor, unix,
			new( BusinessLegKind.Business, business.Account, -amount ), new( BusinessLegKind.Outside, 0, amount ) );

	/// <summary>The treasury's one-time opening balance.</summary>
	internal static BusinessEntry Opening( int amount, long unix ) =>
		amount <= 0 ? null
		: Build( Receipt( "treasury/opening" ), BusinessEntryKind.Opening, "", 0, unix,
			new( BusinessLegKind.Outside, 0, -amount ), new( BusinessLegKind.Business, BusinessAccounts.Treasury, amount ) );

	/// <summary>A player pays a fine (or other city charge) from bank to the treasury.</summary>
	internal static BusinessEntry Fine( long payer, int amount, long actor, Guid receipt, long unix,
		BusinessEntryKind kind = BusinessEntryKind.Fine, bool fromCash = false ) =>
		payer <= 0 || amount is <= 0 or > DrnBusinessRules.MaxAmount || kind is not (BusinessEntryKind.Fine or BusinessEntryKind.Fee) ? null
		: Build( receipt, kind, "", actor, unix,
			new( fromCash ? BusinessLegKind.PlayerCash : BusinessLegKind.PlayerBank, payer, -amount ),
			new( BusinessLegKind.Business, BusinessAccounts.Treasury, amount ) );

	/// <summary>A fee the player already paid elsewhere (Banking took it to Outside) is credited to the treasury.</summary>
	internal static BusinessEntry FeeCredit( long payer, int amount, Guid receipt, long unix ) =>
		payer <= 0 || amount is <= 0 or > DrnBusinessRules.MaxAmount ? null
		: Build( receipt, BusinessEntryKind.Fee, "", payer, unix,
			new( BusinessLegKind.Outside, 0, -amount ), new( BusinessLegKind.Business, BusinessAccounts.Treasury, amount ) );

	/// <summary>The treasury pays a reward (prize, event, challenge) to a player's bank.</summary>
	internal static BusinessEntry Reward( long player, int amount, Guid receipt, long unix ) =>
		player <= 0 || amount is <= 0 or > DrnBusinessRules.MaxAmount ? null
		: Build( receipt, BusinessEntryKind.Reward, "", 0, unix,
			new( BusinessLegKind.Business, BusinessAccounts.Treasury, -amount ), new( BusinessLegKind.PlayerBank, player, amount ) );

	/// <summary>The delta an entry makes to one business account (for the log).</summary>
	internal static long DeltaFor( BusinessEntry entry, long account ) =>
		entry?.Legs.Where( l => l.Kind == BusinessLegKind.Business && l.Account == account ).Sum( l => (long)l.Delta ) ?? 0;

	/// <summary>The delta an entry makes to a player's bank (a cut, a wage, a withdrawal).</summary>
	internal static long PlayerBankDelta( BusinessEntry entry, long player ) =>
		entry?.Legs.Where( l => l.Kind == BusinessLegKind.PlayerBank && l.Account == player ).Sum( l => (long)l.Delta ) ?? 0;
}
