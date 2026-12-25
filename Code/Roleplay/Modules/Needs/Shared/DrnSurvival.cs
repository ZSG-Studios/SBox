#if !SERVER
using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>Which survival value.</summary>
public enum DrnNeed { Food, Water, Stamina }

/// <summary>An active survival effect on the local player.</summary>
internal enum DrnSurvivalEffectKind { Hungry, Thirsty, Starving, Slowed, Exhausted, Regenerating }

/// <summary>How serious an effect is: Info (good or neutral), Warning (low), Danger (empty, losing health, exhausted).</summary>
internal enum DrnSurvivalSeverity { Info, Warning, Danger }

/// <summary>
/// One active effect, for a HUD status row. <see cref="SecondsLeft"/> is an estimate: for Hungry and Thirsty the
/// time until that need is empty, for Exhausted the time until sprint and jump return, for Regenerating the time
/// until stamina is full; NaN when there is no end in sight (empty, slowed, starving, or drain paused).
/// <see cref="Icon"/> is a Material icon name; <see cref="Title"/> and <see cref="Detail"/> are short English text.
/// </summary>
internal readonly record struct DrnSurvivalEffect( DrnSurvivalEffectKind Kind, DrnSurvivalSeverity Severity,
	float SecondsLeft, string Icon, string Title, string Detail );

/// <summary>
/// Read-only survival state of the local player, for the HUD vitals card and item tiles. Food and Water come
/// from the host. Stamina is predicted locally by <see cref="DrnStaminaMovement"/> and corrected by the host.
/// Include <see cref="Revision"/> in BuildHash, or subscribe to <see cref="Changed"/>.
/// </summary>
public static class DrnSurvival
{
	private const double RestoreTrendSeconds = 3;

	/// <summary>True once the host has sent values for this session. Hide the meters when false.</summary>
	public static bool Available { get; private set; }

	/// <summary>Food, 0–100.</summary>
	public static int Food { get; private set; } = 100;

	/// <summary>Water, 0–100.</summary>
	public static int Water { get; private set; } = 100;

	/// <summary>Stamina, 0–100, rounded from the predicted meter.</summary>
	public static int Stamina => (int)MathF.Round( Meter.Value );

	/// <summary>Stamina as a fraction-precise value for smooth bars, 0–100.</summary>
	public static float StaminaExact => Meter.Value;

	/// <summary>-1 draining, 0 steady or paused, +1 recently restored.</summary>
	public static int FoodTrend => Trend( foodRestoredAt, foodOn );

	/// <summary>-1 draining, 0 steady or paused, +1 recently restored.</summary>
	public static int WaterTrend => Trend( waterRestoredAt, waterOn );

	/// <summary>-1 spending, 0 full or idle, +1 regenerating.</summary>
	public static int StaminaTrend { get; internal set; }

	/// <summary>At or below the host's low level: stamina regenerates more slowly.</summary>
	public static bool FoodLow => Available && foodOn && Food <= LowLevel;

	/// <summary>At or below the host's low level: stamina regenerates more slowly.</summary>
	public static bool WaterLow => Available && waterOn && Water <= LowLevel;

	/// <summary>Food or Water is empty and the player is losing health.</summary>
	public static bool Starving { get; private set; }

	/// <summary>Stamina ran out: no sprint or jump until it recovers.</summary>
	public static bool Exhausted => Available && staminaOn && Meter.Exhausted;

	/// <summary>The host's low level (default 25).</summary>
	public static int LowLevel { get; private set; } = 25;

	/// <summary>False when the server owner turned this need off. Hide that meter.</summary>
	public static bool Enabled( DrnNeed need ) => Available && need switch
	{
		DrnNeed.Food => foodOn,
		DrnNeed.Water => waterOn,
		_ => staminaOn,
	};

	/// <summary>Increases whenever a displayed value or flag changes.</summary>
	public static int Revision { get; private set; }

	/// <summary>Raised on the client after <see cref="Revision"/> changes.</summary>
	public static event Action Changed;

	internal static readonly StaminaMeter Meter = new();
	internal static StaminaRules Rules { get; private set; } = StaminaRules.Default;
	internal static int LowRegenPercent { get; private set; } = 50;

	private static bool foodOn = true, waterOn = true, staminaOn = true, draining;
	private static double foodRestoredAt = double.NegativeInfinity, waterRestoredAt = double.NegativeInfinity;
	private static int lastStamina = 100;

	private static int Trend( double restoredAt, bool on )
	{
		if ( !Available || !on ) return 0;
		if ( RealTime.Now - restoredAt < RestoreTrendSeconds ) return 1;
		return draining ? -1 : 0;
	}

	/// <summary>The local regen percentage: halved (by default) while food or water is low.</summary>
	internal static int RegenPercent => FoodLow || WaterLow ? LowRegenPercent : 100;

	private static int lowMove = NeedsDefaults.LowMoveSpeedPercent, emptyMove = NeedsDefaults.EmptyMoveSpeedPercent;

	/// <summary>
	/// Walk and run speed as a percentage of normal: 100, or the host's low value (default 85) while Food or Water
	/// is low, or its empty value (default 70) while one is 0. Applied by the stamina component.
	/// </summary>
	public static int MoveSpeedPercent
	{
		get
		{
			if ( !Available ) return 100;
			if ( foodOn && Food <= 0 || waterOn && Water <= 0 ) return emptyMove;
			if ( FoodLow || WaterLow ) return lowMove;
			return 100;
		}
	}

	/// <summary>True while low or empty Food or Water slows the player down. For a HUD cue.</summary>
	public static bool Slowed => MoveSpeedPercent < 100;

	private static int foodSecondsPerPoint = NeedsDefaults.FoodSecondsPerPoint, waterSecondsPerPoint = NeedsDefaults.WaterSecondsPerPoint;

	/// <summary>
	/// The active effects, most serious first; empty when nothing applies or survival is unavailable. Computed on
	/// each read, so remaining times are current. Survival's source for <see cref="DrnStatusEffects"/>; read that instead.
	/// </summary>
	internal static System.Collections.Generic.IReadOnlyList<DrnSurvivalEffect> Effects
	{
		get
		{
			var list = new System.Collections.Generic.List<DrnSurvivalEffect>( 4 );
			if ( !Available ) return list;
			var foodEmpty = foodOn && Food <= 0;
			var waterEmpty = waterOn && Water <= 0;
			if ( Starving || foodEmpty || waterEmpty )
				list.Add( new( DrnSurvivalEffectKind.Starving, DrnSurvivalSeverity.Danger, float.NaN, "heart_broken",
					foodEmpty && waterEmpty ? "Starving and dehydrated" : foodEmpty ? "Starving" : "Dehydrated",
					Starving ? "Losing health. Eat or drink now." : "Eat or drink now." ) );
			if ( staminaOn && Meter.Exhausted )
				list.Add( new( DrnSurvivalEffectKind.Exhausted, DrnSurvivalSeverity.Danger,
					Meter.SecondsToReach( Rules.RecoverAt, RegenPercent, Rules ), "bolt", "Exhausted", "No sprint or jump until you recover." ) );
			if ( FoodLow && !foodEmpty )
				list.Add( new( DrnSurvivalEffectKind.Hungry, DrnSurvivalSeverity.Warning, UntilEmpty( Food, foodSecondsPerPoint, Rules.FoodFactor( Meter.Value ) ),
					"restaurant", "Hungry", "Stamina recovers slowly." ) );
			if ( WaterLow && !waterEmpty )
				list.Add( new( DrnSurvivalEffectKind.Thirsty, DrnSurvivalSeverity.Warning, UntilEmpty( Water, waterSecondsPerPoint, Rules.WaterFactor( Meter.Value ) ),
					"water_drop", "Thirsty", "Stamina recovers slowly." ) );
			var move = MoveSpeedPercent;
			if ( move < 100 )
				list.Add( new( DrnSurvivalEffectKind.Slowed, foodEmpty || waterEmpty ? DrnSurvivalSeverity.Danger : DrnSurvivalSeverity.Warning,
					float.NaN, "directions_walk", "Slowed", $"Moving at {move}% speed." ) );
			if ( staminaOn && !Meter.Exhausted && Meter.Value < StaminaMeter.Max && StaminaTrend >= 0 && draining )
				list.Add( new( DrnSurvivalEffectKind.Regenerating, DrnSurvivalSeverity.Info,
					Meter.SecondsToReach( StaminaMeter.Max, RegenPercent, Rules ), "autorenew", "Recovering", "Stamina is coming back." ) );
			return list;
		}
	}

	/// <summary>
	/// Survival's provider for the shared <see cref="DrnStatusEffects"/> list. Ids are <c>survival.</c> plus the kind in
	/// lower case: survival.starving, survival.exhausted, survival.hungry, survival.thirsty, survival.slowed,
	/// survival.regenerating.
	/// </summary>
	internal static IEnumerable<DrnStatusEffect> StatusEffects()
	{
		var order = 0;
		foreach ( var e in Effects )
			yield return new DrnStatusEffect( "survival." + e.Kind.ToString().ToLowerInvariant(), (DrnStatusSeverity)(int)e.Severity,
				e.SecondsLeft, e.Icon, e.Title, e.Detail, order++ );
	}


	// Food and Water are whole points and the host counts down within a point; the rate is the one at the present stamina.
	private static float UntilEmpty( int value, int secondsPerPoint, double factor ) =>
		draining && value > 0 && secondsPerPoint > 0 ? (float)(value * secondsPerPoint / factor) : float.NaN;

	internal static void Receive( int food, int water, int stamina, int flags )
	{
		var now = RealTime.Now;
		if ( Available && food > Food ) foodRestoredAt = now;
		if ( Available && water > Water ) waterRestoredAt = now;
		Food = food;
		Water = water;
		foodOn = (flags & DrnSurvivalFlags.FoodOn) != 0;
		waterOn = (flags & DrnSurvivalFlags.WaterOn) != 0;
		staminaOn = (flags & DrnSurvivalFlags.StaminaOn) != 0;
		Starving = (flags & DrnSurvivalFlags.Starving) != 0;
		draining = (flags & DrnSurvivalFlags.Draining) != 0;
		var exhausted = (flags & DrnSurvivalFlags.Exhausted) != 0;

		// The local prediction is usually ahead of the host. Take the host value when they disagree clearly,
		// when the host says exhausted, or when a drink or respawn raised it.
		if ( !Available || exhausted != Meter.Exhausted || MathF.Abs( stamina - Meter.Value ) > 10 || stamina > Meter.Value + 5 )
			Meter.Set( stamina, exhausted );
		Available = true;
		Bump();
	}

	internal static void ReceiveRules( int lowLevel, int lowRegenPercent, StaminaRules rules, int lowMovePercent, int emptyMovePercent,
		int foodSeconds, int waterSeconds )
	{
		LowLevel = lowLevel;
		LowRegenPercent = lowRegenPercent;
		Rules = rules;
		lowMove = lowMovePercent;
		emptyMove = emptyMovePercent;
		foodSecondsPerPoint = foodSeconds;
		waterSecondsPerPoint = waterSeconds;
		Bump();
	}

	/// <summary>Called by the stamina component after it changes the predicted meter.</summary>
	internal static void StaminaMoved()
	{
		if ( Stamina == lastStamina ) return;
		lastStamina = Stamina;
		Bump();
	}

	/// <summary>Forget the previous session's values (disconnect, new scene).</summary>
	internal static void Reset()
	{
		if ( !Available ) return;
		Available = false;
		Food = Water = 100;
		Starving = draining = false;
		foodOn = waterOn = staminaOn = true;
		Rules = StaminaRules.Default;
		LowLevel = NeedsDefaults.LowLevel;
		LowRegenPercent = NeedsDefaults.LowRegenPercent;
		lowMove = NeedsDefaults.LowMoveSpeedPercent;
		emptyMove = NeedsDefaults.EmptyMoveSpeedPercent;
		foodSecondsPerPoint = NeedsDefaults.FoodSecondsPerPoint;
		waterSecondsPerPoint = NeedsDefaults.WaterSecondsPerPoint;
		Meter.Fill();
		StaminaTrend = 0;
		Bump();
	}

	private static void Bump()
	{
		Revision++;
		Changed?.Invoke();
	}
}
#endif
