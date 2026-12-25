using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>The dividers of a HUD bar: one at every 5% of it, in the card's colour, over fill and empty track alike.
/// Each is placed and sized in whole screen pixels, so none comes out thicker than the rest and the gaps differ by
/// at most the one pixel a 5% step that is not a whole number needs.</summary>
public sealed class DrnBarSteps : Panel
{
	private const int Count = 20;
	private const float Line = 1.2f; // the approved drawing's width, in logical px
	// The engine rounds every pixel length UP once scaled. A position that comes back from layout units a hair over its
	// whole pixel gains a pixel and the gaps turn 14 and 17 for 16; asking a quarter pixel short lands on it exactly.
	private const float Short = .25f;

	public string Color { get; set; }

	private float drawnWidth, drawnUnit;
	private string drawnColor;

	public DrnBarSteps()
	{
		for ( var i = 1; i < Count; i++ ) Add.Panel( "step" );
	}

	public override void Tick()
	{
		base.Tick();
		var unit = ScaleFromScreen; // logical px per screen pixel
		var width = Box.Rect.Width;
		if ( !(unit > 0) || width <= 0 || (width == drawnWidth && unit == drawnUnit && Color == drawnColor) ) return;
		(drawnWidth, drawnUnit, drawnColor) = (width, unit, Color);
		var line = MathF.Max( 1, MathF.Round( Line / unit ) );
		var index = 0;
		foreach ( var step in Children )
		{
			var left = MathF.Round( width * ++index / Count - line / 2 );
			step.Style.Set( FormattableString.Invariant( $"left:{(left - Short) * unit}px;width:{(line - Short) * unit}px;background-color:{Color};" ) );
		}
	}
}
