using DarkRPNext;

// Prize and event rewards the city treasury pays (Activities), under a daily cap: the city.rewards budget line when the
// budget in force has one (the Mayor may set it within RewardsDailyCapMax), else city-budget.json's RewardsDailyCap.
public sealed partial class GameManager
{
	private long rewardsDay = -1;
	private long rewardsSpent;

	/// <summary>Today's cap on treasury-paid rewards.</summary>
	internal int RewardsCap
	{
		get
		{
			var rules = cityBudgetConfig.Current;
			foreach ( var (target, amount) in EffectiveBudget().Lines )
				if ( target == DrnBusinessRules.RewardsLine ) return Math.Clamp( amount, 0, rules.RewardsDailyCapMax );
			return rules.RewardsDailyCap;
		}
	}

	/// <summary>Rewards the treasury paid today (UTC); rebuilt from the ledger the first time each day, so a restart keeps it.</summary>
	private long RewardsSpentToday( IBusinessLedger ledger, long unix )
	{
		var day = unix / 86400;
		if ( day == rewardsDay ) return rewardsSpent;
		var start = day * 86400;
		rewardsSpent = -ledger.Recent( BusinessAccounts.Treasury, 2000 )
			.Where( r => r.Kind == BusinessEntryKind.Reward && r.UnixSeconds >= start && r.Delta < 0 ).Sum( r => r.Delta );
		rewardsDay = day;
		return rewardsSpent;
	}

	/// <summary>
	/// The treasury pays <paramref name="amount"/> to <paramref name="player"/>'s bank as a reward. OverCap when it would pass
	/// today's cap, NotEnoughFunds when the treasury can't cover it; exactly once per receipt.
	/// </summary>
	internal DrnBusinessRefusal BusinessReward( Connection player, int amount, Guid receipt )
	{
		if ( LoadedBusinessBook is null || BusinessLedger is not { } ledger ) return DrnBusinessRefusal.Unavailable;
		if ( RetryUncertain( receipt ) is { } retried ) return retried;
		if ( player is null || !ProfileReady( player ) || receipt == Guid.Empty ) return DrnBusinessRefusal.NotOnline;
		var unix = BusinessNow;
		var entry = BusinessPayouts.Reward( player.SteamId.Value, amount, receipt, unix );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		if ( RewardsSpentToday( ledger, unix ) + amount > RewardsCap ) return DrnBusinessRefusal.OverCap;
		var result = PostBusiness( entry );
		if ( result == BankPostResult.Applied )
		{
			rewardsSpent += amount;
			AfterPay( entry );
		}
		return Refusal( result, DrnBusinessRefusal.NotEnoughFunds );
	}
}

public sealed partial class GameManager
{
	/// <summary>Businesses.CreditFee: a fee Banking already took from the player is credited to the treasury.</summary>
	internal DrnBusinessRefusal BusinessCreditFee( long payer, int amount, Guid receipt )
	{
		if ( LoadedBusinessBook is null ) return DrnBusinessRefusal.Unavailable;
		if ( receipt == Guid.Empty ) return DrnBusinessRefusal.InvalidAmount;
		var entry = BusinessPayouts.FeeCredit( payer, amount, receipt, BusinessNow );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		return Refusal( PostBusiness( entry ), DrnBusinessRefusal.OutOfBounds );
	}
}

public sealed partial class GameManager
{
	/// <summary>Businesses.Donate: a player gives money to a business account or the city treasury.</summary>
	internal DrnBusinessRefusal BusinessDonate( Connection donor, string businessId, int amount, Guid receipt, bool fromCash )
	{
		if ( LoadedBusinessBook is not { } book || BusinessLedger is null ) return DrnBusinessRefusal.Unavailable;
		if ( RetryUncertain( receipt ) is { } retried ) return retried;
		if ( donor is null || !ProfileReady( donor ) || receipt == Guid.Empty ) return DrnBusinessRefusal.NotOnline;
		if ( amount is <= 0 or > DrnBusinessRules.MaxAmount ) return DrnBusinessRefusal.InvalidAmount;
		var account = BusinessAccounts.Treasury;
		BusinessRecord record = null;
		if ( !string.IsNullOrEmpty( businessId ) )
		{
			if ( (record = book.Get( businessId )) is null ) return DrnBusinessRefusal.NoBusiness;
			if ( !record.Open ) return DrnBusinessRefusal.Closed;
			if ( book.IsDepartment( record ) ) return DrnBusinessRefusal.CityOwned;
			account = record.Account;
		}
		var unix = BusinessNow;
		var entry = BusinessPayouts.Donation( donor.SteamId.Value, account, record?.Id, amount, receipt, unix, fromCash );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		var result = PostBusiness( entry );
		if ( result == BankPostResult.Applied )
		{
			if ( record is not null ) book.Log( record.Id, DrnBusinessLogKind.Donation, amount, donor.SteamId.Value, DrnBusinessRules.CleanName( donor.DisplayName ) ?? "Player", "", unix );
			AfterPay( entry );
		}
		return Refusal( result, DrnBusinessRefusal.NotEnoughMoney );
	}
}
