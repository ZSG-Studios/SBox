using Sandbox;

namespace DarkRPNext;

/// <summary>Original sliding panels fitted to the eleven measured roller and manhole apertures.</summary>
internal static class DowntownSlides
{
	private static DowntownOpening Panel( string id, Vector3 center, Rotation rotation, Vector3 size, Vector3 travel ) =>
		new( id, center, rotation, size, DowntownHinge.Left, DowntownOpeningKind.Door )
		{ Style = DowntownDoorStyle.Metal, SlideOffset = travel };

	internal static readonly DowntownOpening[] Rows =
	{
		Panel( "downtown.roller001", new( -2337.109f, 440.985f, 93.099f ), Rotation.FromYaw( 90 ),
			new( 2.676f, 153.688f, 126.284f ), new( 0, 0, 110 ) ),
		Panel( "downtown.roller002", new( -5437.276f, 2944.720f, 63.490f ), Rotation.FromYaw( 180 ),
			new( 2.676f, 137.160f, 126.284f ), new( 0, 0, 110 ) ),
		Panel( "downtown.roller003", new( -5437.276f, 3193.176f, 63.490f ), Rotation.FromYaw( 180 ),
			new( 2.676f, 137.160f, 126.284f ), new( 0, 0, 110 ) ),
		// The fitting's 72.973-unit horizontal span overlaps each adjacent leaf by about one unit.
		// Finish these paired panels at 70.5 units so the closed collision boxes stay separate.
		Panel( "downtown.roller004", new( -5124.873f, 6906.380f, 72.497f ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 110, 4, 70.5f ), new( 65, 0, 0 ) ),
		Panel( "downtown.roller005", new( -5053.110f, 6909.211f, 72.497f ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 110, 4, 70.5f ), new( -64, 0, 0 ) ),
		Panel( "downtown.roller006", new( -4446.754f, 6907.689f, 72.497f ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 110, 4, 70.5f ), new( 65, 0, 0 ) ),
		Panel( "downtown.roller007", new( -4375.352f, 6910.254f, 72.497f ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 110, 4, 70.5f ), new( -64, 0, 0 ) ),
		Panel( "downtown.roller008", new( 1119.344f, -1496.130f, 43.275f ), Rotation.FromYaw( 90 ),
			new( 2.191f, 178.463f, 148.592f ), new( 0, 0, 110 ) ),
		Panel( "downtown.roller009", new( 1375.344f, -1496.130f, 43.275f ), Rotation.FromYaw( 90 ),
			new( 2.191f, 178.463f, 148.592f ), new( 0, 0, 110 ) ),
		Panel( "downtown.manhole001", new( -3408.369f, 2306.301f, -10.313f ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 2.676f, 54.591f, 54.635f ), new( 40, 0, 0 ) ),
		Panel( "downtown.manhole002", new( -2754.113f, 1823.602f, -10.313f ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 2.676f, 54.591f, 54.635f ), new( 40, 0, 0 ) )
	};
}
