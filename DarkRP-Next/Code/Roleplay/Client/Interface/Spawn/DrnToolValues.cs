using System;
using System.Globalization;

namespace DarkRPNext.Client;

/// <summary>The arithmetic behind the tool settings sliders: where a value sits and what it snaps to.</summary>
public static class DrnToolValues
{
	public static float Snap( float value, float min, float max, float step )
	{
		if ( !float.IsFinite( value ) || max <= min ) return min;
		value = Math.Clamp( value, min, max );
		if ( step > 0f ) value = min + MathF.Round( (value - min) / step ) * step;
		return Math.Clamp( value, min, max );
	}

	// A range like 4..2048 would put every usual value in the first pixel; such ranges go along the track by ratio.
	private static bool ByRatio( float min, float max ) => min > 0f && max >= min * 64f;

	/// <summary>The value at a fraction of the track, 0 at the left end.</summary>
	public static float At( float fraction, float min, float max, float step )
	{
		fraction = Math.Clamp( float.IsFinite( fraction ) ? fraction : 0f, 0f, 1f );
		return Snap( ByRatio( min, max ) ? min * MathF.Pow( max / min, fraction ) : min + fraction * (max - min), min, max, step );
	}

	public static float Fraction( float value, float min, float max ) =>
		max <= min || !float.IsFinite( value ) ? 0f
		: Math.Clamp( ByRatio( min, max ) ? MathF.Log( MathF.Max( value, min ) / min ) / MathF.Log( max / min ) : (value - min) / (max - min), 0f, 1f );

	/// <summary>Whole steps show no decimals.</summary>
	public static string Text( float value, float step ) =>
		value.ToString( step >= 1f ? "0" : "0.##", CultureInfo.InvariantCulture );
}
