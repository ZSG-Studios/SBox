using DarkRPNext;

// Activities' view of profiles and the money journal (Modules/Activities/Server/DrnActivitiesHost.Server.cs). Every
// reward has a fixed receipt, so a retry answers Repeated and it is paid at most once.
// - "city" pay source: Business's Businesses.PayReward (ruling R-03): the city treasury pays, within today's rewards
//   cap (the Mayor's city.rewards budget line, else RewardsDailyCap). Over the cap the reward waits for the next day.
// - "server" pay source: one business ledger entry of kind Reward (12), Outside → the player's bank. Not capped.
public sealed partial class GameManager
{
	/// <summary>BusinessEntryKind.Reward (Business 9e3fa12).</summary>
	private const BusinessEntryKind RewardKind = (BusinessEntryKind)12;

	internal static bool ActivitiesReady( Connection owner ) =>
		owner is not null && Current is { } manager && manager.ProfileReady( owner );

	/// <summary>
	/// AFK: Server's ReturnToCitizen (d914ea4). No reply text: Activities tells the player itself. False when the player
	/// isn't ready, already holds Citizen or the change couldn't be committed.
	/// </summary>
	internal static bool ActivitiesReturnToCitizen( Connection owner ) =>
		owner is not null && Current is { } manager && manager.ReturnToCitizen( owner, "" );

	internal static DrnRewardResult ActivitiesPay( Connection owner, long account, int amount, Guid receipt, bool city )
	{
		if ( Current is not { } manager || owner is null || amount <= 0 || receipt == Guid.Empty
			|| (long)owner.SteamId.Value != account || !manager.ProfileReady( owner ) ) return DrnRewardResult.Unavailable;
		return city ? CityReward( owner, amount, receipt ) : ServerReward( manager, account, amount, receipt );
	}

	private static DrnRewardResult CityReward( Connection owner, int amount, Guid receipt ) =>
		// An exception means it may have committed; the caller keeps the reward and retries with the same receipt.
		Businesses.PayReward( owner, amount, receipt ) switch
		{
			DrnBusinessRefusal.None => DrnRewardResult.Paid,
			DrnBusinessRefusal.OverCap => DrnRewardResult.OverCap,
			DrnBusinessRefusal.Unavailable or DrnBusinessRefusal.NotOnline => DrnRewardResult.Unavailable,
			_ => DrnRewardResult.Refused
		};

	private static DrnRewardResult ServerReward( GameManager manager, long account, int amount, Guid receipt )
	{
		if ( !Enum.IsDefined( RewardKind ) || (object)manager.profiles is not IBusinessLedger ledger ) return DrnRewardResult.Unavailable;
		var entry = new BusinessEntry( receipt, RewardKind,
			[new BusinessLeg( BusinessLegKind.Outside, 0, -amount ), new BusinessLeg( BusinessLegKind.PlayerBank, account, amount )],
			"", 0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() );
		if ( !entry.Valid ) return DrnRewardResult.Refused;
		return ledger.Post( entry ) switch
		{
			BankPostResult.Applied or BankPostResult.Repeated => DrnRewardResult.Paid,
			BankPostResult.Refused => DrnRewardResult.Refused,
			_ => DrnRewardResult.Unavailable
		};
	}
}
