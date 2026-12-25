using DarkRPNext;

// Survival requests and owner-only pushes. The dedicated host answers in GameManager.Survival.Server.cs;
// the editor dev session answers in GameManager.Survival.Dev.cs. See Docs/Architecture.md, "Survival".
public sealed partial class GameManager
{
	/// <summary>Bits of the <c>flags</c> argument of the survival push.</summary>
	internal const int SurvivalFoodOn = DrnSurvivalFlags.FoodOn, SurvivalWaterOn = DrnSurvivalFlags.WaterOn,
		SurvivalStaminaOn = DrnSurvivalFlags.StaminaOn, SurvivalExhausted = DrnSurvivalFlags.Exhausted,
		SurvivalStarving = DrnSurvivalFlags.Starving, SurvivalDraining = DrnSurvivalFlags.Draining;

#if !SERVER
	/// <summary>Request ID, product ID and status for an eat or drink request. Raised on the requesting client.</summary>
	public static event Action<Guid, string, string> ConsumeReply;
#endif

	/// <summary>Eat or drink one held unit. True means the request was sent. The host checks everything again.</summary>
	public static bool RequestConsume( Guid request, string productId )
	{
		if ( request == Guid.Empty || !AddonMetadata.ValidId( productId ) || Current is not { } manager ) return false;
		manager.ConsumeRequest( request, productId );
		return true;
	}

	[Rpc.Host]
	private void ConsumeRequest( Guid request, string productId )
	{
#if SERVER
		SurvivalConsume( Rpc.Caller, request, productId );
#else
		DevSurvivalConsume( Rpc.Caller, request, productId );
#endif
	}

	/// <summary>Owner report of sprint time and jumps since the previous report. Only the host's meter counts.</summary>
	internal static void ReportStamina( int sprintMilliseconds, int jumps )
	{
		if ( sprintMilliseconds is < 0 or > 5000 || jumps is < 0 or > 20 || sprintMilliseconds + jumps == 0 ) return;
		Current?.StaminaReport( sprintMilliseconds, jumps );
	}

	[Rpc.Host]
	private void StaminaReport( int sprintMilliseconds, int jumps )
	{
#if SERVER
		SurvivalStaminaReport( Rpc.Caller, sprintMilliseconds, jumps );
#else
		DevSurvivalStaminaReport( Rpc.Caller, sprintMilliseconds, jumps );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveSurvival( Guid recipient, int food, int water, int stamina, int flags )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || food is < 0 or > 100 || water is < 0 or > 100 || stamina is < 0 or > 100 ) return;
		DrnStaminaSystem.Serve( recipient );
		DrnSurvival.Receive( food, water, stamina, flags );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveSurvivalRules( Guid recipient, int lowLevel, int lowRegenPercent, bool staminaOn,
		float sprintDrain, float jumpCost, float regen, float regenDelay, float recoverAt, int lowMovePercent, int emptyMovePercent,
		int foodSecondsPerPoint, int waterSecondsPerPoint,
		int exertionFoodPercent, int exertionWaterPercent )
	{
#if !SERVER
		var rules = new StaminaRules( staminaOn, sprintDrain, jumpCost, regen, regenDelay, recoverAt ) { ExertionFoodPercent = exertionFoodPercent, ExertionWaterPercent = exertionWaterPercent };
		if ( !HasLocalRecipient( recipient ) || lowLevel is < 0 or > 99 || lowRegenPercent is < 0 or > 100 || !rules.Valid
			|| lowMovePercent is < 25 or > 100 || emptyMovePercent is < 25 or > 100
			|| foodSecondsPerPoint is < 1 or > 3600 || waterSecondsPerPoint is < 1 or > 3600 ) return;
		DrnStaminaSystem.Serve( recipient );
		DrnSurvival.ReceiveRules( lowLevel, lowRegenPercent, rules, lowMovePercent, emptyMovePercent, foodSecondsPerPoint, waterSecondsPerPoint );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveConsumeResult( Guid recipient, Guid request, string productId, string status )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || request == Guid.Empty || status is null || status.Length > 80 ) return;
		ConsumeReply?.Invoke( request, productId ?? "", status );
#endif
	}

	/// <summary>Send one player's values. Host only.</summary>
	private void PushSurvival( Connection owner, int food, int water, int stamina, int flags )
	{
		using ( Rpc.FilterInclude( owner ) )
			ReceiveSurvival( owner.Id, food, water, stamina, flags );
	}

	private void PushSurvivalRules( Connection owner, int lowLevel, int lowRegenPercent, StaminaRules rules,
		int lowMovePercent, int emptyMovePercent, int foodSecondsPerPoint, int waterSecondsPerPoint )
	{
		using ( Rpc.FilterInclude( owner ) )
			ReceiveSurvivalRules( owner.Id, lowLevel, lowRegenPercent, rules.Enabled, rules.SprintDrainPerSecond,
				rules.JumpCost, rules.RegenPerSecond, rules.RegenDelay, rules.RecoverAt, lowMovePercent, emptyMovePercent,
				foodSecondsPerPoint, waterSecondsPerPoint, rules.ExertionFoodPercent, rules.ExertionWaterPercent );
	}

	private void ReplyConsume( Connection owner, Guid request, string productId, string status )
	{
		using ( Rpc.FilterInclude( owner ) )
			ReceiveConsumeResult( owner.Id, request, productId, status );
	}
}
