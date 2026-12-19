using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Gives the cells of every <c>.drn-grid.cols-N</c> inside a page an exact pixel width, (inner − gaps) / N,
/// so columns line up on every row, including a short last row. s&amp;box resolves <c>calc(% - px)</c> against
/// the wrong base inside a wrapping row (measured by UI Home), so the widths are measured here instead.
/// The width is taken from the grid's parent (the grid is <c>width: 100%</c> of it), never from the grid itself,
/// so the cells' own widths can't feed back into the measurement. When the result is implausibly small
/// (not laid out yet, or a parent that sizes to its content) the cells go back to the CSS fallback.
/// </summary>
internal static class DrnGridLayout
{
	/// <summary>Must match $drn-section-gap in DrnTokens.scss.</summary>
	private const float Gap = 16f;
	/// <summary>Below this a cell can't hold an icon and a word; treat it as "not measured".</summary>
	private const float MinCell = 120f;
	/// <summary>Units each row leaves free for rounding; the cells of a complete row share it back.</summary>
	private const float Slack = 2f;

	public static void Apply( Panel root )
	{
		if ( root == null || !root.IsValid() ) return;
		foreach ( var grid in root.Descendants )
		{
			if ( !grid.HasClass( "drn-grid" ) ) continue;
			var columns = Columns( grid );
			if ( columns < 2 ) continue;

			var width = CellWidth( grid, columns );
			var index = 0;
			var count = grid.ChildrenCount;
			var full = count - count % columns; // cells in complete rows
			foreach ( var cell in grid.Children )
			{
				// Cells of complete rows share the slack equally, so columns stay equal and rows end flush. A short last
				// row keeps the base width, so its cells stay under the columns above.
				var grow = index++ < full ? 1 : 0;
				if ( width <= 0f )
				{
					if ( cell.Style.Width == null ) continue;
					cell.Style.Width = null;
					cell.Style.FlexBasis = null;
					cell.Style.FlexGrow = null;
					cell.Style.FlexShrink = null;
					continue;
				}
				if ( cell.Style.Width is { } current && current.Unit == LengthUnit.Pixels && MathF.Abs( current.Value - width ) < 0.5f &&
					cell.Style.FlexGrow == grow )
					continue;
				cell.Style.Width = Length.Pixels( width );
				cell.Style.FlexBasis = Length.Pixels( width );
				cell.Style.FlexGrow = grow;
				cell.Style.FlexShrink = 0;
			}
		}
	}

	/// <summary>Exact cell width in panel units, or 0 when the grid can't be measured sensibly.</summary>
	internal static float CellWidth( Panel grid, int columns )
	{
		var host = grid.Parent ?? grid;
		var scale = host.ScaleFromScreen;
		if ( !(scale > 0f) || float.IsInfinity( scale ) ) return 0f;
		var inner = host.Box.RectInner.Width * scale;
		if ( !(inner > 0f) ) return 0f;
		// The host's own border (high-contrast cards have one) and pixel snapping under interface scale or a small
		// window can leave the line one or two units short of the exact sum, which wrapped the last column (UI City,
		// 2026-12-18). So cells are a little under exact (Slack units plus two screen pixels) and the cells of complete rows grow equally.
		var border = (host.ComputedStyle?.BorderLeftWidth?.Value ?? 0f) + (host.ComputedStyle?.BorderRightWidth?.Value ?? 0f);
		var width = MathF.Floor( (inner - border - Gap * (columns - 1) - Slack - 2f * scale) / columns );
		return width >= MinCell ? width : 0f;
	}

	private static int Columns( Panel grid )
	{
		for ( var n = 4; n >= 1; n-- )
			if ( grid.HasClass( "cols-" + n ) ) return n;
		return 0;
	}
}
