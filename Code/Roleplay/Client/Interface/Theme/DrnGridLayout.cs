using System;
using System.Collections.Generic;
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
	/// <summary>Narrowest cell of a <c>.drn-grid.fit</c>: below it a section card is squeezed.</summary>
	private const float FitCell = 440f;

	/// <summary>A column narrower than this is not worth having; the cards stack.</summary>
	private const float MinColumn = 520f;
	
	public static void Apply( Panel root )
	{
		if ( root == null || !root.IsValid() ) return;
		foreach ( var host in root.Descendants )
			if ( host.HasClass( "drn-columns" ) ) Pair( host );
		foreach ( var grid in root.Descendants )
		{
			if ( !grid.HasClass( "drn-grid" ) ) continue;
			var columns = Columns( grid );
			var fit = grid.HasClass( "fit" );
			if ( columns < 2 && !fit ) continue;

			// "fit": cols-N is the most; never more columns than cells, nor cells narrower than FitCell.
			if ( fit ) columns = FitColumns( InnerWidth( grid ), columns, grid.ChildrenCount );
			var width = CellWidth( grid, columns );
			var index = 0;
			var count = grid.ChildrenCount;
			var full = count - count % columns; // cells in complete rows
			// A short last row can't wrap, so its cells take the width the complete rows grow to.
			var lone = width > 0f && full > 0 && full < count ? Grown( grid, columns, width ) : width;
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
				var target = grow == 1 ? width : lone;
				if ( cell.Style.Width is { } current && current.Unit == LengthUnit.Pixels && MathF.Abs( current.Value - target ) < 0.5f &&
					cell.Style.FlexGrow == grow )
					continue;
				cell.Style.Width = Length.Pixels( target );
				cell.Style.FlexBasis = Length.Pixels( target );
				cell.Style.FlexGrow = grow;
				cell.Style.FlexShrink = 0;
			}
		}
	}

	/// <summary>Columns for a fit grid: at most <paramref name="most"/> and the cell count, at least one.</summary>
	internal static int FitColumns( float inner, int most, int cells ) =>
		Math.Max( 1, Math.Min( Math.Min( most, cells ), (int)((inner + Gap) / (FitCell + Gap)) ) );

	private static float InnerWidth( Panel grid )
	{
		var host = grid.Parent ?? grid;
		return host.Box.RectInner.Width * host.ScaleFromScreen;
	}

	/// <summary>Which children take half a row: cards in runs of two or more. A lone or odd-one-out card keeps the full width,
	/// so there is never a hole beside it. null = not a card (headings, stat rows, notes), which always spans the row.</summary>
	internal static bool[] Halves( IReadOnlyList<bool> card )
	{
		var half = new bool[card.Count];
		for ( var i = 0; i + 1 < card.Count; i++ )
		{
			if ( !card[i] || !card[i + 1] ) continue;
			half[i] = half[i + 1] = true;
			i++;
		}
		return half;
	}

	private static void Pair( Panel host )
	{
		var cells = new List<Panel>();
		foreach ( var child in host.Children )
			if ( child.IsVisibleSelf ) cells.Add( child );
		var half = Halves( cells.ConvertAll( c => !c.HasClass( "drn-wide" ) && (c.HasClass( "drn-card" )) ) );

		// The host is as wide as its column whatever its children are, so it can be measured directly.
		var scale = host.ScaleFromScreen;
		var width = scale > 0f && !float.IsInfinity( scale )
			? MathF.Floor( (host.Box.RectInner.Width * scale - Gap - Slack - 2f * scale) / 2f ) : 0f;
		for ( var i = 0; i < cells.Count; i++ )
		{
			if ( !half[i] || width < MinColumn ) { if ( cells[i].Style.Width != null ) cells[i].Style.Width = null; continue; }
			if ( cells[i].Style.Width is { } current && current.Unit == LengthUnit.Pixels && MathF.Abs( current.Value - width ) < 0.5f ) continue;
			cells[i].Style.Width = Length.Pixels( width );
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

	// The width a complete row's cells grow to: the grid's own laid-out width shared out. The parent's width, which
	// CellWidth starts from, can be a few units under it.
	private static float Grown( Panel grid, int columns, float width )
	{
		var own = (grid.Box.RectInner.Width * grid.ScaleFromScreen - Gap * (columns - 1)) / columns;
		// Not laid out yet, or nonsense: keep the measured width.
		return own > width && own - width < Gap ? own : width;
	}

	private static int Columns( Panel grid )
	{
		for ( var n = 4; n >= 1; n-- )
			if ( grid.HasClass( "cols-" + n ) ) return n;
		return 0;
	}
}
