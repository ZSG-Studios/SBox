namespace DarkRPNext;

/// <summary>One player's food (fullness), water and stamina under one policy. The host supplies every sample.</summary>
internal sealed class NeedsController
{
	private NeedsConfig standalone;
	private NeedsPolicy policy = NeedsPolicy.Defaults;
	private readonly HungerSession session = new();
	private readonly HungerSession water = new();

	/// <summary>Stamina, advanced by the host from the owner's reports.</summary>
	internal StaminaMeter Stamina { get; } = new();

	/// <summary>Steam account set by the host on first sight, so a reconnect can restore values.</summary>
	internal long Account { get; set; }

	/// <summary>Set by the host while this player is dead and has not respawned, so a disconnect then keeps the respawn floor.</summary>
	internal bool AwaitingRespawn { get; set; }

	internal NeedsPolicy Policy => policy;
	internal int Water => water.Fullness;

	private bool activeSample;
	private bool remindedWhileLow;

	internal bool ReminderEnabled { get; private set; }
	internal bool ReminderPending => ReminderEnabled && !remindedWhileLow && ShouldHintLowFullness;
	private bool CanRemind => Enabled && policy.AllowLowFullnessReminder && policy.LowFullnessHint.HasValue;

	internal bool TrySetReminder( bool enabled )
	{
		if ( enabled && !CanRemind ) return false;
		ReminderEnabled = enabled;
		return true;
	}

	internal bool TakeLowFullnessReminder()
	{
		if ( !ReminderPending ) return false;
		remindedWhileLow = true;
		return true;
	}

	private void ResetReminder()
	{
		ReminderEnabled = false;
		remindedWhileLow = false;
	}

	internal bool Enabled => policy.Enabled;
	internal int Fullness => session.Fullness;
	internal bool ShouldHintLowFullness => Enabled && activeSample
		&& policy.LowFullnessHint is int threshold && Fullness <= threshold;

	internal bool TryReload( out string error )
	{
		standalone ??= new NeedsConfig();
		if ( !standalone.TryReload( out error ) ) return false;

		// A first standalone read can see a missing file after a shared policy was applied.
		if ( standalone.Current == NeedsPolicy.Defaults && policy != NeedsPolicy.Defaults )
		{
			error = $"Missing {NeedsConfig.Path}. Use {{}} to restore defaults.";
			return false;
		}
		return ApplyPolicy( standalone.Current );
	}

	/// <summary>Pass the same NeedsConfig.Current snapshot to each player after one successful reload.</summary>
	internal bool ApplyPolicy( NeedsPolicy snapshot )
	{
		if ( snapshot is null ) return false;
		var previous = policy;
		policy = snapshot;
		if ( !CanRemind ) ResetReminder();

		// Never charge an unsampled gap at a different rate or across a disabled interval.
		if ( !Enabled || policy.SecondsPerPoint != previous.SecondsPerPoint
			|| policy.WaterSecondsPerPoint != previous.WaterSecondsPerPoint
			|| policy.FoodEnabled != previous.FoodEnabled || policy.WaterEnabled != previous.WaterEnabled )
			Pause();
		return true;
	}

	internal bool Advance( double now, bool active )
	{
		if ( !Enabled || !active )
		{
			Pause();
			return false;
		}
		// The stamina held over this interval: it is spent or regained only after the sample.
		var rules = policy.Stamina;
		var food = !policy.FoodEnabled || session.Advance( now, policy.SecondsPerPoint, rules.FoodFactor( Stamina.Value ) );
		var drink = !policy.WaterEnabled || water.Advance( now, policy.WaterSecondsPerPoint, rules.WaterFactor( Stamina.Value ) );
		activeSample = food && drink && double.IsFinite( now ) && now >= 0;
		return activeSample;
	}

	internal void PauseDrainUntil( double deadline )
	{
		if ( Enabled && activeSample ) session.PauseDrainUntil( deadline );
	}

	// No food effect until this session has supplied a valid active sample.
	private bool CanRestore => Enabled && activeSample;
	internal int PreviewRestore( int points ) => CanRestore ? session.PreviewRestore( points ) : 0;
	internal int Restore( int points )
	{
		var restored = CanRestore ? session.Restore( points ) : 0;
		// Pausing, toggling the preference or reloading the threshold is not recovery.
		if ( restored > 0 && policy.LowFullnessHint is int threshold && Fullness > threshold )
			remindedWhileLow = false;
		return restored;
	}

	// Account sequence is monotonic for the life of this handle. Never retain an unbounded receipt list.
	private int lastFoodSequence;
	internal System.Guid LastFoodReceipt { get; private set; }

	internal bool TryApplyFoodDebit( int sequence, System.Guid receipt, int gain, out int gained )
	{
		gained = 0;
		if ( sequence <= lastFoodSequence || receipt == System.Guid.Empty || receipt == LastFoodReceipt ) return false;

		// Retire even an unusable commitment so a later resume cannot collect it.
		lastFoodSequence = sequence;
		LastFoodReceipt = receipt;
		gained = Restore( gain );
		return true;
	}

	/// <summary>Food, water and stamina a unit would add now, after the 100 cap. All zero while paused or off.</summary>
	internal (int Food, int Water, int Stamina) PreviewConsume( DrnConsumable item )
	{
		if ( !CanRestore ) return default;
		return (policy.FoodEnabled ? session.PreviewRestore( item.Food ) : 0,
			policy.WaterEnabled ? water.PreviewRestore( item.Water ) : 0,
			policy.StaminaOn ? System.Math.Clamp( item.Stamina, 0, (int)(StaminaMeter.Max - Stamina.Value) ) : 0);
	}

	/// <summary>Apply one committed debit, with the same sequence rules as food. False for a replay.</summary>
	internal bool TryApplyConsumeDebit( int sequence, System.Guid receipt, DrnConsumable item,
		out (int Food, int Water, int Stamina) gained )
	{
		gained = default;
		if ( sequence <= lastFoodSequence || receipt == System.Guid.Empty || receipt == LastFoodReceipt ) return false;
		lastFoodSequence = sequence;
		LastFoodReceipt = receipt;
		if ( !CanRestore ) return true;
		gained = (policy.FoodEnabled ? Restore( item.Food ) : 0,
			policy.WaterEnabled ? water.Restore( item.Water ) : 0,
			policy.StaminaOn ? (int)System.MathF.Round( Stamina.Restore( item.Stamina ) ) : 0);
		return true;
	}

	/// <summary>After a respawn: raise food and water to at least the level and fill stamina.</summary>
	internal void ApplyRespawn( int level )
	{
		if ( session.Fullness < level ) session.Set( level );
		if ( water.Fullness < level ) water.Set( level );
		Stamina.Fill();
	}

	/// <summary>Restore remembered values after a reconnect.</summary>
	internal void Recall( int food, int drink )
	{
		session.Set( food );
		water.Set( drink );
	}

	private void Pause()
	{
		activeSample = false;
		session.Pause();
		water.Pause();
	}

	internal void Reset()
	{
		activeSample = false;
		ResetReminder();
		session.Reset();
		water.Reset();
		Stamina.Fill();
	}
}
