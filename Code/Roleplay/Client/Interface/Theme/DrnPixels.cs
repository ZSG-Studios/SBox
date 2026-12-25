using System;

namespace DarkRPNext.Client;

/// <summary>
/// Whole screen pixels for shapes that must share a centre. The engine multiplies every px length by the panel's scale
/// and rounds it up on its own, so parts sized in layout units drift apart by up to a pixel. Work in screen pixels and
/// hand the engine lengths that round up to exactly those: parts of one parity then have one centre at every scale.
/// </summary>
internal static class DrnPixels
{
	/// <summary>Layout units as whole screen pixels at a panel's <c>ScaleToScreen</c>.</summary>
	internal static int Px( float units, float scale ) => (int)MathF.Round( units * scale );

	/// <summary>The size, a pixel smaller when needed, that leaves the same room on both sides of <paramref name="of"/>.</summary>
	internal static int Match( int size, int of ) => ((of - size) & 1) == 0 ? size : size - 1;

	/// <summary>A CSS length the engine's round-up turns into exactly <paramref name="pixels"/> screen pixels.</summary>
	internal static string Css( int pixels, float scale ) => FormattableString.Invariant( $"{(pixels - 0.25f) / scale:0.####}px" );

	/// <summary>
	/// Inline style for an IconPanel that is a direct child of a positioned box of <paramref name="width"/> by
	/// <paramref name="height"/> screen pixels: its drawn shape, <paramref name="side"/> pixels on the longer side, lies
	/// within half a pixel of the box's middle. The label keeps its own size and is placed by left and top, so no
	/// alignment or transform rounds it again. Font size and line height are the two lengths the engine does not round.
	/// </summary>
	internal static string Icon( string icon, int width, int height, float side, float scale )
	{
		var shape = DrnIconCentre.Of( icon );
		var font = side / MathF.Max( shape.Width, shape.Height );
		var left = (int)MathF.Round( width / 2f - (0.5f + shape.X) * font );
		var top = (int)MathF.Round( height / 2f - (0.6f + shape.Y) * font ); // the icon font's line is 1.2 times its size
		return FormattableString.Invariant(
			$"position: absolute; left: {Css( left, scale )}; top: {Css( top, scale )}; align-items: flex-start; text-align: left; font-size: {font / scale:0.####}px; line-height: 100%;" );
	}
}
