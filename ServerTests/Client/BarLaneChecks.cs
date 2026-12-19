using DarkRPNext.Client;

// The active hotbar sits bottom centre, clear of the vitals card (user decision 2026-12-18). DrnHudMount.BarLane,
// FitLane and AmmoBottom are compiled unchanged from DrnHudMount.BarOptions.cs (Client.csproj BarLane.g.cs).
// HUD 0b81aab made the bar bigger (86-unit cells, 1010 natural): at 1440 (4:3) it no longer fits centred beside the
// card, so it moves into the lane right of the card at 100% instead of shrinking or overlapping.
static class BarLaneChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var natural = DrnBarLaneProbe.NaturalBarWidth;
		check( DrnBarLaneProbe.BarEdge == 24, "the bar and the vitals card keep Theme's $drn-hud-edge (24) from the screen edge" );
		check( DrnBarLaneProbe.BarLane( 1920, 1 ) == (0, 0) && DrnBarLaneProbe.BarLane( 2560, 1 ) == (0, 0),
			"at 16:9 and 21:9 the natural bar stays bottom centre" );
		check( DrnBarLaneProbe.BarLane( 1920, 1.3f ) == (0, 0) && DrnBarLaneProbe.BarLane( 2560, 1.3f ) == (0, 0),
			"at 16:9 and 21:9 a 130% vitals card still leaves the natural bar centred" );
		// 1440 (4:3): centred, the bar would start at (1440 - 1010) / 2 = 215, inside the card's 308. It takes the lane instead.
		check( DrnBarLaneProbe.BarLane( 1440, 1 ) == (308, 24),
			"a natural bar on a 1440-wide (4:3) layout sits in the lane right of the vitals card: insets (308, 24)" );
		check( 1440 - 308 - 24 == 1108 && DrnBarLaneProbe.FitLane( 1f, 1108f ) == 1f,
			"that 1108-wide lane holds the natural bar at 100%" );
		check( DrnBarLaneProbe.BarLane( 1440, 1.3f ) is var (l13, r13) && l13 == 2 * 24 + 260 * 1.3f && MathF.Round( l13 ) == 386 && r13 == 24,
			"at HUD scale 130% the card pushes the 1440 lane to insets (386, 24)" );
		check( 1440 - 386 - 24 == 1030 && DrnBarLaneProbe.FitLane( 1f, 1440 - l13 - r13 ) == 1f,
			"the 1030-wide lane at HUD scale 130% still holds the natural bar at 100%" );
		check( DrnBarLaneProbe.BarLane( 1440, 1, natural * 1.5f ) == (308, 24),
			"a 150% bar on a 1440-wide layout moves to the lane right of the card: (308, 24)" );
		check( DrnBarLaneProbe.BarLane( 1440, 1.3f, natural * 1.5f ) is var (left, right) && left == 2 * 24 + 260 * 1.3f && right == 24,
			"a larger card (HUD scale 130%) pushes the lane further right" );
		check( DrnBarLaneProbe.BarLane( 1440, 1.2f ) == (360, 24),
			"at 4:3 a 120% vitals card (360 with its edges) keeps the natural bar in the lane right of it" );
		check( DrnBarLaneProbe.BarLane( 700, 1 ) == (0, 0), "too narrow for a lane beside the card: centred on the screen" );
		// The bar never overlaps the card: wherever a lane is used, the bar as drawn starts at or right of the card's edge.
		var overlaps = new List<string>();
		foreach ( var width in new[] { 1280f, 1366f, 1440f, 1600f, 1920f, 2560f } )
			foreach ( var cardScale in new[] { 1f, 1.2f, 1.3f } )
				foreach ( var size in new[] { .8f, 1f, 1.5f } )
				{
					var (lane, inset) = DrnBarLaneProbe.BarLane( width, cardScale, natural * size );
					var space = width - lane - inset;
					var scale = lane > 0 ? DrnBarLaneProbe.FitLane( size, space ) : size;
					var barLeft = lane + (space - natural * scale) * .5f;
					var card = 2 * 24 + 260 * cardScale;
					if ( barLeft < card - .01f ) overlaps.Add( $"{width}@{cardScale}x{size}" );
				}
		check( overlaps.Count == 0, $"the drawn bar never starts inside the vitals card ({string.Join( ", ", overlaps )})" );
		// HUD 0b81aab: 11 cells of 86 + 4 gap plus 20 for the dots = 1010 (790 at 9eceb32, 746 at e8d7feb, 565 before).
		check( natural == 1010 && DrnBarLaneProbe.BarCell == 86 && DrnBarLaneProbe.BarGap == 4 && DrnBarLaneProbe.BarDots == 20,
			"the natural hotbar is 1010 wide (86-unit cells, 4 gaps, 20 for the dots)" );
		// HUD f60e509: while pickups show, the bar's height is capped at PickupBarCap; 20 of it is the keycap and dots row,
		// so a natural cell (86) still fits and the bar never shrinks for pickups.
		check( DrnBarLaneProbe.PickupBarCap == 106 && (DrnBarLaneProbe.PickupBarCap - 20) / DrnBarLaneProbe.BarCell >= 1,
			"the pickup height cap (106) leaves a natural 86-unit cell, so pickups never shrink the bar" );
		// BarPresentation caps the scale with FitLane (HUD 175a2ef): never wider than a real lane, no cap without one.
		check( DrnBarLaneProbe.FitLane( 1.5f, 308f ) == 308f / natural && DrnBarLaneProbe.FitLane( 1f, 1440f ) == 1f,
			"a bar scale is capped to lane / natural width, and a wide lane leaves it alone" );
		check( DrnBarLaneProbe.FitLane( 1.2f, float.PositiveInfinity ) == 1.2f && DrnBarLaneProbe.FitLane( 1.2f, 0 ) == 1.2f
			&& DrnBarLaneProbe.FitLane( 1.2f, float.NaN ) == 1.2f && DrnBarLaneProbe.FitLane( 1.2f, -5 ) == 1.2f,
			"no lane (infinite, zero, NaN or negative) means no cap" );
		// The ammo card (bottom right) lifts to just above the bar when the drawn bar reaches under its column.
		check( DrnBarLaneProbe.AmmoBottom( 1920, 0, 0, 1 ) == 75 && DrnBarLaneProbe.AmmoBottom( 2560, 0, 0, 1 ) == 75,
			"a centred bar at 16:9 and 21:9 leaves the ammo card at rest (75)" );
		check( DrnBarLaneProbe.AmmoBottom( 1440, 308, 24, 1 ) == 118,
			"the 4:3 lane bar reaches under the ammo card, which lifts above it (24 + 86 + 8 = 118)" );
		check( DrnBarLaneProbe.AmmoBottom( 1440, 386, 24, 1 ) == 118 && DrnBarLaneProbe.AmmoBottom( 1440, 308, 24, .9f ) == MathF.Ceiling( 24 + 86 * .9f + 8 ),
			"the lift follows the bar's drawn height" );
		var buried = new List<string>();
		foreach ( var width in new[] { 1280f, 1440f, 1920f, 2560f } )
			foreach ( var cardScale in new[] { 1f, 1.3f } )
				foreach ( var size in new[] { 1f, 1.5f } )
				{
					var (lane, inset) = DrnBarLaneProbe.BarLane( width, cardScale, natural * size );
					var scale = lane > 0 ? DrnBarLaneProbe.FitLane( size, width - lane - inset ) : size;
					var barRight = (lane + width - inset) * .5f + natural * scale * .5f;
					var lift = DrnBarLaneProbe.AmmoBottom( width, lane, inset, scale );
					if ( barRight > width - 24 - DrnBarLaneProbe.AmmoColumn && lift < 24 + 86 * scale ) buried.Add( $"{width}@{cardScale}x{size}" );
				}
		check( buried.Count == 0, $"whenever the bar reaches under the ammo column the card sits above the bar ({string.Join( ", ", buried )})" );
		check( DrnBarLaneProbe.AmmoBottom( float.NaN, 0, 0, 1 ) == 75 && DrnBarLaneProbe.AmmoBottom( 1440, 308, 24, 0 ) == 75,
			"a bad width or scale leaves the ammo card at rest" );
	}
}
