using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The square job cards (drawing approved 2026-12-24). A card is laid out on a 270 unit square and every size is that
/// drawing's times side / 270, so it stays square and keeps its proportions. A card has one fixed size at every window
/// size and in every state (user, 2026-12-24); it scales only with the screen height and Interface size, like all UI.
/// The sizes and the theme's colours are set as inline styles because both change at run time.
/// </summary>
public partial class DrnJobsPage
{
	// Side: the largest that puts the six city jobs in one row at 16:9 with the scrollbar there, (1488 - 5 x 16) / 6.
	// CardGap is $drn-section-gap.
	private const float Design = 270, Side = 234, CardGap = 16;
	private int columns = 1;
	private float screen = 1; // the grid's ScaleToScreen: shapes are sized in whole screen pixels (DrnPixels)

	private Panel grid;
	private float side = Side;
	private int cardPixels; // 0 until the grid is laid out
	private bool askedPayClock;

	/// <summary>
	/// Cards a full row and their side, in screen pixels. The side is one fixed size; only the number of whole cards in a
	/// row follows from the width, and the space left over stays free on the right. A card gets smaller only where not
	/// even one fits.
	/// </summary>
	internal static (int Count, int Card) Fit( int width, int gap, int card ) =>
		card <= width ? ((width + gap) / (card + gap), card) : (1, width);

	partial void TickCards()
	{
		// A clock the host pushed before this page existed is asked for again, once.
		if ( !askedPayClock && !GameManager.TryGetPayClock( out _, out _ ) )
		{
			askedPayClock = true;
			GameManager.RequestPayClock();
		}
		if ( grid is null || !grid.IsValid() || grid.Parent is not { } host ) return;
		var inner = (int)host.Box.RectInner.Width;
		var scale = grid.ScaleToScreen;
		// By class: HasScrollY is false while everything fits, and a wider window must be measured again then too.
		var body = grid.AncestorsAndSelf.FirstOrDefault( p => p.HasClass( "drn-page-body" ) );
		if ( !(scale > 0) || !(inner >= 200 * scale) || body is null ) return; // not laid out yet
		screen = scale;
		// The menu's scrollbar takes a gutter as wide as the section gap. It is counted whether or not the bar is up, so
		// the number of cards never depends on what the page showed before.
		var gap = (int)MathF.Ceiling( CardGap * scale );
		var gutter = body.HasClass( "drn-menu-gutter" ) ? (int)(body.Box.Rect.Width - body.Box.RectInner.Width) : 0;
		(columns, cardPixels) = Fit( inner + gutter - gap, gap, (int)MathF.Floor( Side * scale ) );
		side = cardPixels / scale;
	}

	partial void HashCards( ref HashCode hash )
	{
		hash.Add( cardPixels );
		hash.Add( screen );
		hash.Add( columns );
		hash.Add( PayEvery );
		hash.Add( (int)(PayShare * 100) ); // the pay ring moves in hundredths
		hash.Add( DrnTheme.Revision );
		hash.Add( DrnThemeSheet.HighContrast );
	}

	private string PayEvery
	{
		get
		{
			if ( GameManager.TryGetPayClock( out _, out var clock ) ) lastInterval = clock;
			else if ( Economy.IntervalSeconds is { } known && known > 0 ) lastInterval = known;
			return lastInterval > 0 ? DrnFormat.Duration( lastInterval ) : "—";
		}
	}

	// How far the wait for the next salary has run, 0 to 1, on the host's pay clock.
	private static float PayShare => GameManager.TryGetPayClock( out var left, out var interval ) ? Math.Clamp( 1 - left / interval, 0, 1 ) : 0;

	// The same two lines in both boxes, centred in the box so a high contrast outline takes the same from top and bottom.
	private string IconSlot => $"height: {Css( CoinSize )};";
	private string TextSlot => $"height: {Units( 20 )}px; margin-top: {Units( 6 )}px;";

	// The pay ring lies on the raised box, so its track is mixed from that colour to read as a whole circle.
	private static string PayTrackColor => DrnTheme.Mix( DrnTheme.Current.Raised, DrnTheme.Current.Text, DrnThemeSheet.HighContrast ? 55 : 32 );

	private int Units( float drawn ) => (int)MathF.Floor( drawn * side / Design );
	private string Font( float drawn ) => $"font-size: {Units( drawn )}px;";

	// The card and everything centred on it, in whole screen pixels of one parity: one middle line at every size and scale.
	private int CardPixels => cardPixels > 0 ? cardPixels : (int)MathF.Floor( side * screen );
	// High contrast outlines the card and the boxes, which takes the same from both sides.
	private int Outline => DrnThemeSheet.HighContrast ? (int)MathF.Ceiling( screen ) : 0;
	private int Inside => CardPixels - 2 * Outline;

	private int Pixels( float drawn ) => DrnPixels.Px( drawn * side / Design, screen );
	private string Css( int pixels ) => DrnPixels.Css( pixels, screen );

	private string CardStyle() =>
		$"width: {Css( CardPixels )}; height: {Css( CardPixels )}; min-width: {Css( CardPixels )}; max-width: {Css( CardPixels )}; background-color: {DrnTheme.Current.Panel};";

	private int RingSize => DrnPixels.Match( Pixels( 86 ), Inside );
	private int BoxWidth => Pixels( 118 );
	private int BoxInside => BoxWidth - 2 * Outline;
	private int CoinSize => DrnPixels.Match( Pixels( 28 ), BoxInside );

	private string Centred( float width, float height ) => $"width: {Css( DrnPixels.Match( Pixels( width ), Inside ) )}; height: {Units( height )}px;";

	// A round layer of a ring, the same whole number of pixels in from every edge, so it shares the ring's centre.
	private string Disc( int ring, float inset, string color )
	{
		var step = Pixels( inset );
		var size = ring - step * 2;
		return $"left: {Css( step )}; top: {Css( step )}; width: {Css( size )}; height: {Css( size )}; border-radius: {Css( size )}; background-color: {color};";
	}

	// Icons are placed by their drawn shape and are a fixed share of their ring.
	private string JobIcon( DrnJobIcons.Look look ) =>
		DrnPixels.Icon( look.Icon, RingSize, RingSize, RingSize * 30f / 86f, screen ) + $" color: {look.Ink};";

	private string PayIcon => DrnPixels.Icon( "attach_money", CoinSize, CoinSize, CoinSize * 14f / 28f, screen ) + $" color: {PayColor};";

	private string SeatIcon( Job job ) =>
		DrnPixels.Icon( "groups", BoxInside, CoinSize, Pixels( 28 ), screen ) + $" color: {SeatColor( job )};";

	// A share over a ring's track, clockwise from 12 o'clock; the hole above it leaves a ring.
	private string Arc( float share, int ring, string color )
	{
		var percent = FormattableString.Invariant( $"{share * 100:0.#}%" );
		return $"left: 0px; top: 0px; width: {Css( ring )}; height: {Css( ring )}; border-radius: {Css( ring )}; background-image: conic-gradient( {color} 0%, {color} {percent}, transparent {percent}, transparent 100% );";
	}

	private static bool Taken( Job job ) => job.Seats > 0 && job.Occupied >= job.Seats;

	private static string Track( Job job )
	{
		var palette = DrnTheme.Current;
		if ( job.Seats <= 0 ) return palette.Success;
		return Taken( job ) ? palette.Danger : TrackColor;
	}

	private static string TrackColor => DrnTheme.Mix( DrnTheme.Current.Panel, DrnTheme.Current.Text, DrnThemeSheet.HighContrast ? 35 : 18 );

	private static float? Share( Job job ) => job.Seats > 0 && job.Occupied > 0 && !Taken( job ) ? (float)job.Occupied / job.Seats : null;

	private static string Positions( Job job ) => job.Seats > 0 ? $"{job.Occupied}/{job.Seats}" : "Open";

	private static string PayColor => DrnTheme.Current.Success;
	private static string SeatColor( Job job ) => Taken( job ) ? DrnTheme.Current.Danger : DrnTheme.Current.Accent;

	// Open details mark the button with the accent: nothing changes size.
	private string InfoStyle( Job job ) => $"top: {Units( 8 )}px; right: {Units( 8 )}px;"
		+ (detailId == job.Id ? $" color: {DrnTheme.Current.Accent};" : "");

	private static string CurrentStyle => $"background-color: {DrnTheme.Mix( DrnTheme.Current.Panel, DrnTheme.Current.Success, 18 )}; color: {DrnTheme.Current.Success};";
}
