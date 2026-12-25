using DarkRPNext.Client;

// The one-piece HUD sits bottom centre (user approved, hud-slim.html): 1006x178 units, 20 above the screen bottom,
// its ten slots inside it; the chat box and the ammo card share its bottom line. PieceScale, PieceLeft, PieceTop,
// SidesLift and SideBottom are compiled unchanged from DrnHudMount.BarOptions.cs (Client.csproj BarLane.g.cs).
static class BarLaneChecks
{
	internal static void Run( Action<bool, string> check )
	{
		check( DrnBarLaneProbe.CardWidth == 1005 && DrnBarLaneProbe.CardHeight == 158 && DrnBarLaneProbe.PieceBottom == 20,
			"the piece is 1005 by 158, 20 above the screen bottom" );
		check( DrnBarLaneProbe.BarCell == 56 && DrnBarLaneProbe.SlotHeight == 56 && DrnBarLaneProbe.BarGap == 5
			&& MathF.Abs( DrnBarLaneProbe.NaturalBarWidth + 2 * DrnBarLaneProbe.SlotSide - DrnBarLaneProbe.CardWidth ) < 0.01f,
			"ten square 56 slots with 5 gaps sit centred as one group in the piece" );
		check( DrnBarLaneProbe.MarksBottom + DrnBarLaneProbe.SlotStripHeight + 91 == DrnBarLaneProbe.CardHeight,
			"the slot strip ends where the drawing's slots and marks do" );
		check( DrnBarLaneProbe.BarEdge == 24, "the chat box and ammo card sit 24 from their edges" );
		check( DrnBarLaneProbe.PieceScale( 1920, 1 ) == 1 && DrnBarLaneProbe.PieceLeft( 1920, 1 ) == 457.5f,
			"at 16:9 and 100% it is drawn as in the drawing, centred" );
		check( DrnBarLaneProbe.PieceScale( 1440, 1.2f ) == 1.2f && DrnBarLaneProbe.PieceScale( 1280, 1.5f ) == 1240f / 1005f,
			"a narrower screen shrinks it only as far as it must" );
		check( DrnBarLaneProbe.PieceScale( float.NaN, 1 ) == 1 && DrnBarLaneProbe.PieceScale( 1920, float.NaN ) == 1,
			"a bad width or size draws it at its own size" );
		check( !DrnBarLaneProbe.SidesLift( 1920, 1 ) && DrnBarLaneProbe.SideBottom( 1, false ) == 20,
			"at 16:9 chat and ammo stand beside the piece on its bottom line" );
		check( DrnBarLaneProbe.SidesLift( 1440, 1 ) && DrnBarLaneProbe.SideBottom( 1, true ) == 186,
			"at 4:3 both go above it" );
		check( DrnBarLaneProbe.SidesLift( 1920, 1.2f ) && !DrnBarLaneProbe.SidesLift( 2560, 1.2f ),
			"a larger HUD leaves no room at 16:9, and 21:9 keeps it" );
		check( !DrnBarLaneProbe.SidesLift( 1920, 1, 1, 1.3f ) && DrnBarLaneProbe.SideBottom( 1, false, 1.3f ) == 16
			&& DrnBarLaneProbe.SidesLift( 1920, 1, 1.3f, 1 ),
			"a card on a canvas grown by the Interface scale counts at its drawn size" );
		check( DrnBarLaneProbe.SidesLift( 1920, 1, 1.3f, 1.3f ), "at interface 130 chat and ammo both go above the piece at 16:9" );
		check( DrnBarLaneProbe.DownedMeetsChat( 1440, 1.3f, 1.3f ) && !DrnBarLaneProbe.DownedMeetsChat( 1440 )
			&& !DrnBarLaneProbe.DownedMeetsChat( 1920, 1.3f, 1.3f ),
			"the downed card gives way to the chat only where they would meet (4:3 at interface 130)" );
		check( !DrnBarLaneProbe.SidesLift( float.NaN, 1 ) && !DrnBarLaneProbe.SidesLift( 1440, 0 ),
			"a bad width or scale leaves them at rest" );
	}
}
