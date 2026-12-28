using System;

namespace DarkRPNext.Client;

/// <summary>
/// Where notices go over an open menu: the free spot nearest the bottom right corner. The caller marks what the menu shows,
/// in panel units, then asks for a place. No engine types, so the rules are tested on their own (ServerTests/Notify).
/// </summary>
internal sealed class DrnNotifySpot
{
	/// <summary>Text can be covered for a moment, a control in a scrolling list can be scrolled clear, a fixed control neither.</summary>
	internal enum Mark { Text, Scrolling, Fixed }

	/// <summary>Distance from the right and bottom edges, and how many cells of controls and text the card would cover there.</summary>
	internal readonly record struct Place( float Right, float Bottom, int Fixed, int Scrolling, int Text )
	{
		internal bool Clear => Fixed == 0 && Scrolling == 0;

		/// <summary>Clearly better, not just nearer: a small gain never makes a card jump.</summary>
		internal bool Beats( Place other ) => Fixed < other.Fixed || Fixed == other.Fixed && Scrolling * 2 < other.Scrolling;
		/// <summary>As free, and well nearer the corner: a card pushed away by a half laid out page comes back.</summary>
		internal bool Nearer( Place other ) => Fixed <= other.Fixed && Scrolling <= other.Scrolling && Right + Bottom + Return < other.Right + other.Bottom;
	}

	/// <summary>Distance from the window's edges, the same as a menu page's own padding ($drn-space-md).</summary>
	internal const float Edge = 16f;
	private const float Cell = 8f;
	private const float Return = 64f; // a shorter way back is not worth a jump
	private const float Gap = 4f; // kept free round every control

	private int columns, rows;
	private float width, height;
	// One count per kind; summed over the area above and left before the first question.
	private readonly int[][] counts = [[], [], []];
	private bool summed;

	internal void Begin( float areaWidth, float areaHeight )
	{
		width = areaWidth;
		height = areaHeight;
		columns = Math.Max( 1, (int)MathF.Ceiling( width / Cell ) );
		rows = Math.Max( 1, (int)MathF.Ceiling( height / Cell ) );
		var size = (columns + 1) * (rows + 1);
		for ( var kind = 0; kind < counts.Length; kind++ )
		{
			if ( counts[kind].Length < size ) counts[kind] = new int[size];
			else Array.Clear( counts[kind], 0, size );
		}
		summed = false;
	}

	internal void Add( Mark mark, float left, float top, float right, float bottom )
	{
		if ( right <= left || bottom <= top ) return;
		var room = mark == Mark.Text ? 0f : Gap;
		var (x1, y1, x2, y2) = Cells( left - room, top - room, right + room, bottom + room );
		var grid = counts[(int)mark];
		for ( var y = y1; y < y2; y++ )
			for ( var x = x1; x < x2; x++ )
				grid[(y + 1) * (columns + 1) + x + 1] = 1;
	}

	/// <summary>What a card this size would cover at these distances from the right and bottom edges.</summary>
	internal Place At( float right, float bottom, float cardWidth, float cardHeight )
	{
		Sum();
		var left = width - right - cardWidth;
		var top = height - bottom - cardHeight;
		// Off the window (it was resized, or the card grew): worse than anything on it.
		if ( left < 0 || top < 0 || right < 0 || bottom < 0 ) return new Place( right, bottom, int.MaxValue, int.MaxValue, int.MaxValue );
		var box = Cells( left, top, width - right, height - bottom );
		return new Place( right, bottom, Count( Mark.Fixed, box ), Count( Mark.Scrolling, box ), Count( Mark.Text, box ) );
	}

	/// <summary>The best place for a card this size. A card too big for the window goes in the corner.</summary>
	internal Place Find( float cardWidth, float cardHeight )
	{
		var best = At( Edge, Edge, cardWidth, cardHeight );
		var cost = double.MaxValue;
		for ( var up = 0; Edge + up * Cell + cardHeight <= height - Edge; up++ )
			for ( var across = 0; Edge + across * Cell + cardWidth <= width - Edge; across++ )
			{
				var place = At( Edge + across * Cell, Edge + up * Cell, cardWidth, cardHeight );
				var here = place.Fixed * 10000.0 + place.Scrolling * 50.0 + place.Text * 2.0 + up + across;
				if ( here >= cost ) continue;
				cost = here;
				best = place;
			}
		return best;
	}

	private (int X1, int Y1, int X2, int Y2) Cells( float left, float top, float right, float bottom ) =>
		(Math.Clamp( (int)MathF.Floor( left / Cell ), 0, columns ), Math.Clamp( (int)MathF.Floor( top / Cell ), 0, rows ),
		Math.Clamp( (int)MathF.Ceiling( right / Cell ), 0, columns ), Math.Clamp( (int)MathF.Ceiling( bottom / Cell ), 0, rows ));

	private void Sum()
	{
		if ( summed ) return;
		summed = true;
		var line = columns + 1;
		foreach ( var grid in counts )
			for ( var y = 1; y <= rows; y++ )
				for ( var x = 1; x <= columns; x++ )
					grid[y * line + x] += grid[(y - 1) * line + x] + grid[y * line + x - 1] - grid[(y - 1) * line + x - 1];
	}

	private int Count( Mark mark, (int X1, int Y1, int X2, int Y2) box )
	{
		var grid = counts[(int)mark];
		var line = columns + 1;
		return grid[box.Y2 * line + box.X2] - grid[box.Y1 * line + box.X2] - grid[box.Y2 * line + box.X1] + grid[box.Y1 * line + box.X1];
	}
}
