using Sandbox;

namespace DarkRPNext;

/// <summary>Original sliding panels fitted to the fifteen measured roller and manhole apertures.</summary>
internal static class DowntownSlides
{
	private static DowntownOpening Panel( string id, Vector3 center, Rotation rotation, Vector3 size, Vector3 travel ) =>
		new( id, center, rotation, size, DowntownHinge.Left, DowntownOpeningKind.Door )
		{ Style = DowntownDoorStyle.Metal, SlideOffset = travel };

#if SANDBOX
	[SkipHotload]
#endif
	internal static readonly DowntownOpening[] Rows =
	{
		// Sizes and places are measured from the map's collision: 1.5 units over the clear opening, travel 14 under the lintel.
		Panel( "downtown.roller001", new( -2336, 440, 94 ), Rotation.FromYaw( 90 ),
			new( 2.5f, 153.5f, 125.5f ), new( 0, 0, 110 ) ),
		Panel( "downtown.roller002", new( -5437, 2944, 63 ), Rotation.FromYaw( 180 ),
			new( 2.5f, 125.5f, 127.5f ), new( 0, 0, 112 ) ),
		Panel( "downtown.roller003", new( -5437, 3200, 63 ), Rotation.FromYaw( 180 ),
			new( 2.5f, 125.5f, 127.5f ), new( 0, 0, 112 ) ),
		// Storefront pairs share a 132-unit reveal: they sit 2.8 apart in depth and slide past each other.
		Panel( "downtown.roller004", new( -5121.25f, 6906.6f, 72 ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 109.5f, 2.5f, 66.5f ), new( 62, 0, 0 ) ),
		Panel( "downtown.roller005", new( -5054.75f, 6909.4f, 72 ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 109.5f, 2.5f, 66.5f ), new( -62, 0, 0 ) ),
		Panel( "downtown.roller006", new( -4445.25f, 6906.6f, 72 ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 109.5f, 2.5f, 66.5f ), new( 62, 0, 0 ) ),
		Panel( "downtown.roller007", new( -4378.75f, 6909.4f, 72 ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 109.5f, 2.5f, 66.5f ), new( -62, 0, 0 ) ),
		Panel( "downtown.roller008", new( 1120, -1496, 43 ), Rotation.FromYaw( 90 ),
			new( 2.5f, 173.5f, 151.5f ), new( 0, 0, 136 ) ),
		Panel( "downtown.roller009", new( 1376, -1496, 43 ), Rotation.FromYaw( 90 ),
			new( 2.5f, 173.5f, 151.5f ), new( 0, 0, 136 ) ),
		// Residential bays. Every shutter stops 14 to 16 units below its lintel, under the box it rolls into.
		Panel( "downtown.roller010", new( -4512, 6052, 59 ), Rotation.FromYaw( 90 ),
			new( 2.676f, 316, 118 ), new( 0, 0, 104 ) ),
		Panel( "downtown.roller011", new( -6914, 5110, 67 ), Rotation.FromYaw( 180 ),
			new( 2.676f, 380, 134 ), new( 0, 0, 120 ) ),
		Panel( "downtown.roller012", new( -3552, 5924, 62 ), Rotation.FromYaw( 90 ),
			new( 2.676f, 184, 124 ), new( 0, 0, 110 ) ),
		Panel( "downtown.roller013", new( -3296, 5924, 62 ), Rotation.FromYaw( 90 ),
			new( 2.676f, 184, 124 ), new( 0, 0, 110 ) ),
		// Centred on the map's round shafts, 54 across. Closed, the lid is level with the road at Z -8. Open, it rests on it.
		Panel( "downtown.manhole001", new( -3408.5f, 2306.5f, -9.25f ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 2.5f, 56, 56 ), new( 60, 0, 2.5f ) ),
		Panel( "downtown.manhole002", new( -2754, 1824.5f, -9.25f ), Rotation.FromAxis( new Vector3( 0, 1, 0 ), -90 ),
			new( 2.5f, 56, 56 ), new( 60, 0, 2.5f ) )
	};
}
