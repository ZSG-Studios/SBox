using System;

namespace DarkRPNext;

/// <summary>Stamina settings the host sends to the owner so both sides run the same meter.</summary>
public readonly record struct StaminaRules( bool Enabled, float SprintDrainPerSecond, float JumpCost,
	float RegenPerSecond, float RegenDelay, float RecoverAt )
{
	/// <summary>Food drain at empty stamina, in percent of the full-stamina rate; 100 means stamina has no effect.</summary>
	public int ExertionFoodPercent { get; init; } = NeedsDefaults.ExertionFoodPercent;

	/// <summary>Water drain at empty stamina, in percent of the full-stamina rate.</summary>
	public int ExertionWaterPercent { get; init; } = NeedsDefaults.ExertionWaterPercent;

	/// <summary>How much faster Food drains at this stamina: 1 when full, rising in a straight line to the maximum at 0.
	/// Always 1 when stamina is off.</summary>
	public double FoodFactor( float stamina ) => Factor( ExertionFoodPercent, stamina );

	/// <summary>The same for Water.</summary>
	public double WaterFactor( float stamina ) => Factor( ExertionWaterPercent, stamina );

	private double Factor( int percent, float stamina ) => Enabled && float.IsFinite( stamina )
		? 1 + (percent - 100) / 100.0 * (1 - Math.Clamp( stamina, 0, 100 ) / 100.0) : 1;

	/// <summary>The built-in defaults, also used by the editor dev session.</summary>
	public static StaminaRules Default { get; } = new( true, 6, 5, 15, 1, 25 );

	/// <summary>True when every value is finite and in its documented range.</summary>
	public bool Valid => float.IsFinite( SprintDrainPerSecond ) && SprintDrainPerSecond is >= 0 and <= 100
		&& float.IsFinite( JumpCost ) && JumpCost is >= 0 and <= 100
		&& float.IsFinite( RegenPerSecond ) && RegenPerSecond is >= 0 and <= 100
		&& float.IsFinite( RegenDelay ) && RegenDelay is >= 0 and <= 30
		&& float.IsFinite( RecoverAt ) && RecoverAt is >= 0 and <= 100
		&& ExertionFoodPercent is >= 100 and <= 500 && ExertionWaterPercent is >= 100 and <= 500;
}

/// <summary>
/// One player's stamina, 0–100. Pure arithmetic with no clock, networking or engine reads, so the host,
/// the owning client's prediction and the editor dev session all run exactly the same rules.
/// </summary>
public sealed class StaminaMeter
{
	public const float Max = 100;

	/// <summary>Current stamina, 0–100.</summary>
	public float Value { get; private set; } = Max;

	/// <summary>True from reaching 0 until stamina is back to <see cref="StaminaRules.RecoverAt"/>.</summary>
	public bool Exhausted { get; private set; }

	// Seconds since stamina was last spent. Regeneration waits for RegenDelay.
	private float sinceUse = 1000;

	/// <summary>Sprinting is allowed unless the meter is exhausted. Always allowed when stamina is off.</summary>
	public bool CanSprint( StaminaRules rules ) => !rules.Enabled || !Exhausted && Value > 0;

	/// <summary>A jump needs its full cost and a meter that is not exhausted. Always allowed when stamina is off.</summary>
	public bool CanJump( StaminaRules rules ) => !rules.Enabled || !Exhausted && Value >= rules.JumpCost;

	/// <summary>Spend stamina for sprint seconds and jumps. Negative or non-finite input is ignored.</summary>
	public void Spend( float sprintSeconds, int jumps, StaminaRules rules )
	{
		if ( !rules.Enabled )
		{
			Fill();
			return;
		}
		if ( !float.IsFinite( sprintSeconds ) || sprintSeconds < 0 ) sprintSeconds = 0;
		if ( jumps < 0 ) jumps = 0;
		var cost = sprintSeconds * rules.SprintDrainPerSecond + jumps * rules.JumpCost;
		if ( !(cost > 0) ) return;
		Value = MathF.Max( 0, Value - cost );
		sinceUse = 0;
		if ( Value <= 0 ) Exhausted = true;
	}

	/// <summary>Regenerate for seconds without spending, scaled by a percentage (low food or water).</summary>
	public void Rest( float seconds, int regenPercent, StaminaRules rules )
	{
		if ( !rules.Enabled )
		{
			Fill();
			return;
		}
		if ( !float.IsFinite( seconds ) || seconds <= 0 ) return;
		sinceUse = MathF.Min( 1000, sinceUse + seconds );
		// Only the part of this interval after the regen delay counts.
		var regenSeconds = Math.Clamp( sinceUse - rules.RegenDelay, 0, seconds );
		var gain = regenSeconds * rules.RegenPerSecond * Math.Clamp( regenPercent, 0, 100 ) / 100f;
		if ( gain > 0 ) Value = MathF.Min( Max, Value + gain );
		if ( Exhausted && Value >= rules.RecoverAt ) Exhausted = false;
	}

	/// <summary>
	/// Seconds of rest until the meter reaches <paramref name="target"/>, counting what is left of the regen delay.
	/// 0 when already there; +∞ when regen is off or scaled to 0.
	/// </summary>
	public float SecondsToReach( float target, int regenPercent, StaminaRules rules )
	{
		if ( !rules.Enabled || !float.IsFinite( target ) || Value >= target ) return 0;
		var rate = rules.RegenPerSecond * Math.Clamp( regenPercent, 0, 100 ) / 100f;
		if ( !(rate > 0) ) return float.PositiveInfinity;
		return MathF.Max( 0, rules.RegenDelay - sinceUse ) + (MathF.Min( target, Max ) - Value) / rate;
	}

	/// <summary>Add stamina from a drink. Returns the amount added.</summary>
	public float Restore( float amount )
	{
		if ( !float.IsFinite( amount ) || amount <= 0 ) return 0;
		var before = Value;
		Value = MathF.Min( Max, Value + amount );
		return Value - before;
	}

	/// <summary>Full and rested, as after a respawn.</summary>
	public void Fill()
	{
		Value = Max;
		Exhausted = false;
		sinceUse = 1000;
	}

	/// <summary>Take the host's value (client reconciliation). Keeps the local regen delay.</summary>
	public void Set( float value, bool exhausted )
	{
		if ( !float.IsFinite( value ) ) return;
		Value = Math.Clamp( value, 0, Max );
		Exhausted = exhausted;
	}
}

/// <summary>
/// Built-in survival defaults shared by the host policy (NeedsPolicy, darkrp/needs.json) and the editor dev
/// session, so both run the same numbers. Operators change them in needs.json, never here. By default nothing drains
/// (0 seconds per point means never); an owner who wants drain sets the values there.
/// </summary>
internal static class NeedsDefaults
{
	internal const int FoodSecondsPerPoint = 120, WaterSecondsPerPoint = 90, LowLevel = 25, LowRegenPercent = 50,
		LowMoveSpeedPercent = 85, EmptyMoveSpeedPercent = 70, RespawnLevel = 50, ExertionFoodPercent = 150, ExertionWaterPercent = 200;
}

/// <summary>Bits of the <c>flags</c> argument of the survival push.</summary>
internal static class DrnSurvivalFlags
{
	internal const int FoodOn = 1, WaterOn = 2, StaminaOn = 4, Exhausted = 8, Starving = 16, Draining = 32;
}
