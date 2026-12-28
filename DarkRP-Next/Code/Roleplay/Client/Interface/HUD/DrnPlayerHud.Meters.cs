using System;
using System.Collections.Generic;

namespace DarkRPNext.Client;

public sealed partial class DrnPlayerHud
{
	// One thin bar of the vitals card. Every row shows its number right-aligned in one column
	// (project rule, 2026-12-18), and every row is always shown, so the card never changes height.
	private readonly record struct Meter( string Icon, string Name, int Value, int Maximum, bool Low, bool Critical,
		bool Faded = false, bool Slows = false );

	// Below these shares of a full bar: warning, then danger with a flash.
	private const int LowPercent = 25, CriticalPercent = 10;

	// The warning takes the whole meter's colour, bar and track, before its own.
	private static (string Fill, string Track) MeterTone( Meter meter, DrnHudColors.CardColors card ) =>
		meter.Critical ? card.Critical : meter.Low ? card.Low : meter.Icon switch
		{
			"shield" => card.Armour,
			"restaurant" => card.Food,
			"water_drop" => card.Water,
			"bolt" => card.Stamina,
			_ => card.Health,
		};

	// Status chips, the walking mark and the duty mark are kept but off the card until the user says where they go.
	private static bool ShowExtras => false;

	// Left: health over armor. Right: water over food. Downed: health alone. The sheet places each by its name.
	// Properties, not fields: a hot reload keeps a static field's old entries, and the water bar went missing with them.
	private static string[] Places => ["favorite", "shield", "water_drop", "restaurant"];
	private static string[] DownedPlaces => ["favorite_border"];

	// The longest job name drawn, in the piece's units. The label is not clipped (clipped, it is not drawn at all), so
	// a longer name is shortened here, by a rough width per character at the label's 13px.
	private const float JobNameWidest = 430;

	private static string JobName( string name )
	{
		if ( string.IsNullOrWhiteSpace( name ) ) return name;
		var width = 0f;
		for ( var i = 0; i < name.Length; i++ )
		{
			var c = name[i];
			width += c is 'i' or 'j' or 'l' or 'I' or ' ' or '.' or ',' or '\'' ? 4 : c is 'm' or 'w' or 'M' or 'W' ? 12 : char.IsUpper( c ) ? 9 : 7.5f;
			// 12 is left for the ellipsis; a surrogate pair is not cut in half.
			if ( width > JobNameWidest - 12 ) return name[..(char.IsLowSurrogate( c ) ? i - 1 : i)].TrimEnd() + "…";
		}
		return name;
	}

	private static Meter? Find( List<Meter> meters, string icon )
	{
		foreach ( var meter in meters )
			if ( meter.Icon == icon ) return meter;
		return null;
	}

	private static IEnumerable<Meter> Meters( Readout data )
	{
		var health = Math.Max( 0, data.Health );
		var healthMax = Math.Max( 1, data.MaxHealth );
		yield return new Meter( data.Downed ? "favorite_border" : "favorite", "Health", health, healthMax,
			health * 100 < healthMax * LowPercent, data.Downed || health * 100 <= healthMax * CriticalPercent );

		if ( data.Downed ) yield break;

		// Always shown, so the top pair stays balanced. Armor warns like the other bars while any is left; none at
		// all is neutral.
		var maximum = Math.Max( 1, data.MaxArmour );
		var armour = Math.Max( 0, data.Armour );
		yield return new Meter( "shield", "Armor", armour, maximum,
			armour > 0 && armour * 100 < maximum * LowPercent, armour > 0 && armour * 100 <= maximum * CriticalPercent );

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
			yield return new Meter( "bolt", "Stamina", stamina, 100, stamina < LowPercent,
				DrnSurvival.Exhausted || stamina <= CriticalPercent );
		}
#endif
	}

	// The walking cue keeps the host's own low level.
	private static Meter Need( string icon, string name, int value, bool low, bool slowed )
	{
		value = Math.Clamp( value, 0, 100 );
		return new Meter( icon, name, value, 100, value < LowPercent, value <= CriticalPercent,
			Slows: slowed && (low || value <= 0) );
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
