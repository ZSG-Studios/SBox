using System;
using System.Collections.Generic;

namespace DarkRPNext.Client;

public sealed partial class DrnPlayerHud
{
	// One thin bar of the vitals card. Every row shows its number right-aligned in one column
	// (Coordinator, 2026-12-18), and every row is always shown, so the card never changes height.
	private readonly record struct Meter( string Icon, string Name, int Value, int Maximum, bool Low, bool Critical,
		bool Faded = false, bool Slows = false );

	private const int LowPercent = 25, CriticalPercent = 10;

	private static IEnumerable<Meter> Meters( Readout data )
	{
		var health = Math.Max( 0, data.Health );
		var healthMax = Math.Max( 1, data.MaxHealth );
		yield return new Meter( data.Downed ? "favorite_border" : "favorite", "Health", health, healthMax,
			health * 100 <= healthMax * LowPercent, data.Downed || health * 100 <= healthMax * CriticalPercent );

		if ( data.Downed ) yield break;

		if ( data.MaxArmour > 0 && data.Armour > 0 )
			yield return new Meter( "shield", "Armour", data.Armour, data.MaxArmour, false, false );

#if !SERVER
		// Survival's movement cue (DrnSurvival.Slowed): the row that slows the player gets a small walking icon after
		// its number, so the card keeps its height.
		var slowed = DrnSurvival.Slowed;
		if ( DrnSurvival.Enabled( DrnNeed.Food ) )
			yield return Need( "restaurant", "Food", DrnSurvival.Food, DrnSurvival.FoodLow, slowed );
		if ( DrnSurvival.Enabled( DrnNeed.Water ) )
			yield return Need( "water_drop", "Water", DrnSurvival.Water, DrnSurvival.WaterLow, slowed );
		if ( DrnSurvival.Enabled( DrnNeed.Stamina ) )
		{
			var stamina = Math.Clamp( DrnSurvival.Stamina, 0, 100 );
			var low = stamina <= DrnSurvival.LowLevel;
			yield return new Meter( "bolt", "Stamina", stamina, 100, low, DrnSurvival.Exhausted );
		}
#endif
	}

	// Empty is critical (the player is losing health); at or below the host's low level is a warning.
	private static Meter Need( string icon, string name, int value, bool low, bool slowed )
	{
		value = Math.Clamp( value, 0, 100 );
		return new Meter( icon, name, value, 100, low, value <= 0, Slows: slowed && (low || value <= 0) );
	}

	// One status chip: icon, short text ("Hungry · 2:10") and whether it is danger (else warning).
	private readonly record struct Effect( string Id, string Icon, string Text, bool Danger );

	// Every module's effects from the shared list (DrnStatusEffects, Survival 9b3abd9; Medical and others add to it).
	// survival.slowed already shows as the walking icon on its meter row and Info effects (Recovering) are the bars
	// filling, so only warnings and dangers get a chip.
	private static System.Collections.Generic.List<Effect> Effects( Readout data )
	{
		var list = new System.Collections.Generic.List<Effect>( 4 );
#if !SERVER
		if ( data.Downed ) return list;
		foreach ( var e in DrnStatusEffects.Active )
		{
			if ( e.Id == "survival.slowed" || e.Severity == DrnStatusSeverity.Info ) continue;
			var text = float.IsFinite( e.SecondsLeft ) && e.SecondsLeft > 0 ? $"{e.Title} · {Clock( e.SecondsLeft )}" : e.Title;
			list.Add( new Effect( e.Id, e.Icon, text, e.Severity == DrnStatusSeverity.Danger ) );
		}
#endif
		return list;
	}

	private static string Clock( float seconds )
	{
		var whole = (int)MathF.Ceiling( Math.Min( seconds, 5999f ) );
		return whole >= 60 ? $"{whole / 60}:{whole % 60:00}" : $"{whole}s";
	}

	// Countdowns tick on whole seconds; Revision alone would not redraw them.
	private static int EffectsRevision()
	{
#if !SERVER
		return DrnStatusEffects.Hash;
#else
		return 0;
#endif
	}

	private static int SurvivalRevision()
	{
#if !SERVER
		return DrnSurvival.Revision;
#else
		return 0;
#endif
	}
}
