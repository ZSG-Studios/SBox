using System;

namespace DarkRPNext;

internal readonly record struct DowntownWeather( float Hour, float Daylight, float Cloud, float Rain, float Fog, float Wind );

/// <summary>One repeating day per 30 minutes of elapsed time. No scene state or per-frame accumulation.</summary>
internal static class DowntownClimate
{
	internal static DowntownWeather Sample( double seconds )
	{
		const double day = 1800;
		var elapsed = double.IsFinite( seconds ) ? seconds % day : 0;
		if ( elapsed < 0 ) elapsed += day;
		var hour = 12 + elapsed * 24 / day;
		if ( hour >= 24 ) hour -= 24;

		// Soft twilight around 06:00 and 18:00, with the sun strongest at noon.
		var sun = Math.Cos( (hour - 12) * Math.PI / 12 );
		var daylight = Smooth( (sun + .2) / 1.2 );

		// Cloud banks arrive before each shower and clear more slowly than the rain.
		var afternoon = Bank( hour, 16, 3.75 );
		var night = Bank( hour, 2, 3 );
		var mist = Bank( hour, 6, 2.5 );
		var cloud = .08 + .87 * afternoon + .72 * night + .24 * mist;
		// Close the deck ahead of both showers and retain it through the last drops.
		var deck = Math.Max( Smooth( (afternoon - .22) / .26 ), Smooth( (night - .28) / .30 ) );
		cloud += (1 - cloud) * deck;
		var rain = Smooth( (afternoon - .5) * 2 ) + .55 * Smooth( (night - .6) / .4 );
		var fog = .04 + .6 * mist + .28 * rain + .08 * (1 - daylight);
		var wind = .14 + .12 * Math.Sin( hour * Math.PI / 4 ) + .45 * cloud + .23 * rain;

		// A double just before midnight can round to 24 in the public float.
		return new( (float)hour >= 24f ? 0f : (float)hour, (float)daylight, (float)cloud,
			(float)rain, (float)fog, (float)wind );
	}

	private static double Bank( double hour, double center, double radius )
	{
		var distance = Math.Abs( hour - center );
		return Smooth( 1 - Math.Min( distance, 24 - distance ) / radius );
	}

	private static double Smooth( double value )
	{
		var t = Math.Clamp( value, 0, 1 );
		return t * t * (3 - 2 * t);
	}
}
