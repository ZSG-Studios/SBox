using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>Closed opening preflight and dedicated-host clearance checks for surveyed frames.</summary>
internal static class DowntownFit
{
	internal static bool TryValidate( IReadOnlyList<DowntownOpening> openings, out string error )
	{
		if ( !DowntownOpenings.TryValidate( openings, out error ) ) return false;

		var boxes = new Box[openings.Count];
		for ( var i = 0; i < openings.Count; ++i )
		{
			boxes[i] = new Box( openings[i] );
			for ( var j = 0; j < i; ++j )
			{
				if ( !ParallelOverlap( boxes[j], boxes[i] ) ) continue;
				error = $"Overlapping Downtown openings {openings[j].Id} and {openings[i].Id}.";
				return false;
			}
		}
		return true;
	}

	// Source opt-in only. Never populate from frame corners or infer a partner by proximity.
	internal readonly record struct Pair( string Id, Vector3 FloorMidpoint, float Yaw, DowntownDoorStyle Style = DowntownDoorStyle.Metal,
		float Width = 96f, float Height = 108f, float Clearance = 1f, float Recess = 0f )
	{
		internal DowntownOpening Leaf( bool left )
		{
			var pose = new Transform( FloorMidpoint, Rotation.FromYaw( Yaw ) );
			return new DowntownOpening( Id + (left ? "_left" : "_right"),
				pose.PointToWorld( new Vector3( Recess, (left ? Width : -Width) / 4, Height / 2 ) ), pose.Rotation,
				new Vector3( 2, Width / 2 - 3, Height - Clearance ),
				left ? DowntownHinge.Left : DowntownHinge.Right, DowntownOpeningKind.Door ) { Style = DowntownPairStyles.For( Id ) };
		}
	}
	internal static IReadOnlyList<Pair> ApprovedPairs => DowntownDoubleFrameCandidates.ApprovedPairs;

	// The historical frame at this location predates the secure pair018. Never reuse its keys.
	internal static readonly Pair PublicPair = new( "downtown.pair032", new Vector3( 1820f, -180f, 224f ), 0f );

	// Reconfirm both jambs before accepting secondary survey points. A single
	// hinge sample can otherwise describe either side of a solid partition.
	internal static readonly Pair[] MeasuredPairs =
	{
		new( "downtown.pairsite373", new Vector3( 336, 960, 0 ), 90f, DowntownDoorStyle.Metal, 100, 110, 1, -1 ),
		new( "downtown.pairsite305", new Vector3( -5600.03f, 4967.97f, .89f ), 135f, DowntownDoorStyle.Metal, 104.08f, 111.11f, 1f ),
		new( "downtown.pairsite182", new Vector3( -5432f, 2687.96f, 0.06f ), 0f, DowntownDoorStyle.Metal, 98.34f, 108.94f, 3f ),
		new( "downtown.pairsite215", new Vector3( -6416f, 7160f, 32.06f ), 90f, DowntownDoorStyle.Metal, 94.34f, 106.94f, 3f ),
		new( "downtown.pairsite216", new Vector3( -7960f, 4723.96f, 32.06f ), 0f, DowntownDoorStyle.Metal, 94.34f, 106.94f, 3f ),
		new( "downtown.pairsite217", new Vector3( -7200f, 4511.96f, 176.06f ), 0f, DowntownDoorStyle.Metal, 94.34f, 106.94f, 3f ),
		new( "downtown.pairsite332", new Vector3( -480f, 1026f, 32.00f ), 90f, DowntownDoorStyle.Metal, 96f, 108f, 1f ),
		new( "downtown.pairsite335", new Vector3( -480f, 1216f, 704.00f ), 90f, DowntownDoorStyle.Metal, 98f, 109f, 3f ),
		new( "downtown.pairsite336", new Vector3( -760.5f, 1791f, 704.00f ), 90f, DowntownDoorStyle.Metal, 97f, 108f, 3f ),
		new( "downtown.pairsite410", new Vector3( 1504f, 32f, 0.00f ), 0f, DowntownDoorStyle.Metal, 128f, 116f, 1f ),
		new( "downtown.pairsite443", new Vector3( 448.03f, -1264f, 0.00f ), 90f, DowntownDoorStyle.Metal, 96f, 108f, 1f ),
		new( "downtown.pairsite450", new Vector3( 192.03f, -1264f, 0.00f ), 90f, DowntownDoorStyle.Metal, 96f, 108f, 1f ),
		new( "downtown.pairsite451", new Vector3( -63.97f, -1264f, 0.00f ), 90f, DowntownDoorStyle.Metal, 96f, 108f, 1f ),
		new( "downtown.pairsite452", new Vector3( -1790f, 3144f, 32.00f ), 90f, DowntownDoorStyle.Metal, 100f, 104f, 1f ),
	};

	internal static readonly DowntownOpening[] MeasuredSingles =
	{
		// The angled storefront needs an inset pivot to clear its return wall.
		new( "downtown.singlesite304", new Vector3( -5528.14f, 4992.52f, 222 ), Rotation.FromYaw( 15 ), new Vector3( 2, 57.97f, 106 ), DowntownHinge.Right, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Metal, PivotOffset = 15.985f },
		new( "downtown.singlesite2", new Vector3( -2432, 1024, 54.34f ), Rotation.FromYaw( 45 ), new Vector3( 2, 45, 106.33f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite46", new Vector3( -3016, 2632, 54 ), Rotation.FromYaw( 135 ), new Vector3( 2, 45, 107 ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite47", new Vector3( -3040f, 2952f, 54f ), Rotation.FromYaw( 90f ), new Vector3( 2, 45.00f, 107.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite161", new Vector3( 1512f, 1504f, 52.07f ), Rotation.FromYaw( 0f ), new Vector3( 2, 45.00f, 103.14f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite218", new Vector3( -7456f, 5119.96f, 85.53f ), Rotation.FromYaw( 0f ), new Vector3( 2, 43.00f, 103.94f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite219", new Vector3( -7552f, 5048f, 85.5f ), Rotation.FromYaw( 90f ), new Vector3( 2, 43.00f, 104.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite220", new Vector3( -7208f, 4747.94f, 86.53f ), Rotation.FromYaw( 0f ), new Vector3( 2, 47.00f, 105.95f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite221", new Vector3( -7384f, 4672f, 229.5f ), Rotation.FromYaw( 90f ), new Vector3( 2, 43.00f, 104.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite222", new Vector3( -7592f, 4559.96f, 229.53f ), Rotation.FromYaw( 0f ), new Vector3( 2, 43.00f, 103.94f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite223", new Vector3( -7816f, 5023.96f, 229.5f ), Rotation.FromYaw( 0f ), new Vector3( 2, 43.00f, 104.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite224", new Vector3( -7464f, 5087.96f, 229.53f ), Rotation.FromYaw( 0f ), new Vector3( 2, 43.00f, 103.94f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite225", new Vector3( -7696f, 4864f, 229.5f ), Rotation.FromYaw( 90f ), new Vector3( 2, 43.00f, 104.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Wood },
		new( "downtown.singlesite258", new Vector3( -5648f, 4136f, 54f ), Rotation.FromYaw( 0f ), new Vector3( 2, 45.00f, 107.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Metal },
		new( "downtown.singlesite259", new Vector3( -5256f, 3949f, 53.52f ), Rotation.FromYaw( 0f ), new Vector3( 2, 45.00f, 103.95f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Metal },
		new( "downtown.singlesite260", new Vector3( -5609f, 3992f, 197.5f ), Rotation.FromYaw( 90f ), new Vector3( 2, 45.00f, 104.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Metal },
		new( "downtown.singlesite261", new Vector3( -5609f, 3784f, 197.5f ), Rotation.FromYaw( 90f ), new Vector3( 2, 45.00f, 104.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Metal },
		new( "downtown.singlesite262", new Vector3( -5648f, 3584f, 54f ), Rotation.FromYaw( 0f ), new Vector3( 2, 45.00f, 107.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Metal },
		new( "downtown.singlesite263", new Vector3( -5264f, 3837f, 53.5f ), Rotation.FromYaw( 0f ), new Vector3( 2, 45.00f, 104.00f ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Metal },
	};

	internal static readonly DowntownOpening[] Cells =
	{
		Cell( "downtown.singlecell001", -1480, -2404, -160, 90 ),
		Cell( "downtown.singlecell002", -1784, -2404, -160, 90 ),
		Cell( "downtown.singlecell003", -1784, -2404, 16, 90 ),
		Cell( "downtown.singlecell004", -1480, -2404, 16, 90 ),
		Cell( "downtown.singlecell005", -1331, -2176, 16, 0 ),
		Cell( "downtown.singlecell006", -1331, -1872, 16, 0 ),
		Cell( "downtown.singlecell007", -1331, -2176, -160, 0 ),
		Cell( "downtown.singlecell008", -1331, -1872, -160, 0 ),
		Cell( "downtown.singlecell009", -1331, -1568, -160, 0 ),
	};

	private static DowntownOpening Cell( string id, float x, float y, float floor, float yaw ) =>
		new( id, new Vector3( x, y, floor + 48 ), Rotation.FromYaw( yaw ),
			new Vector3( 2, 93, 95 ), DowntownHinge.Left, DowntownOpeningKind.Door ) { Style = DowntownDoorStyle.Metal };

	internal static List<DowntownOpening> SceneRows( Scene scene, out List<Pair> pairs )
	{
		var rows = new List<DowntownOpening>( DowntownOpenings.Surveyed );
		pairs = new List<Pair>( ApprovedPairs );
		bool Framed( Vector3 center, Rotation rotation, float radius )
		{
			var pose = new Transform( center, rotation );
			foreach ( var sign in new[] { -1f, 1f } )
			{
				var edge = pose.PointToWorld( new Vector3( 0, sign * radius, 0 ) );
				var end = pose.PointToWorld( new Vector3( 0, sign * (radius + 3), 0 ) );
				var hit = scene.Trace.Ray( center, end ).IgnoreDynamic().WithoutTags( "trigger" ).Run();
				if ( !hit.Hit || hit.StartedSolid || !(hit.HitPosition.Distance( edge ) <= .6f) ) return false;
			}
			return true;
		}

		foreach ( var row in Cells )
			if ( Framed( row.Center, row.Rotation, 48 ) ) rows.Add( row );
		foreach ( var row in DowntownOpenings.InsetSingles )
			if ( Framed( row.Center, row.Rotation, 24 ) ) rows.Add( row );
		foreach ( var frame in DowntownDoubleFrameCandidates.InsetPairs )
		{
			if ( !Framed( frame.FloorMidpoint + new Vector3( 0, 0, 54 ), Rotation.FromYaw( frame.NormalYaw ), 48 ) ) continue;
			DowntownDoubleFrameCandidates.AppendFrame( rows, frame );
			pairs.Add( new Pair( frame.Id, frame.FloorMidpoint, frame.NormalYaw, frame.Style ) );
		}
		foreach ( var row in MeasuredSingles )
			if ( Framed( row.Center, row.Rotation, (row.Size.y + 3) / 2 ) ) rows.Add( row );
		foreach ( var pair in MeasuredPairs )
		{
			if ( !Framed( pair.FloorMidpoint + new Vector3( 0, 0, pair.Height / 2 ), Rotation.FromYaw( pair.Yaw ), pair.Width / 2 ) ) continue;
			rows.Add( pair.Leaf( true ) );
			rows.Add( pair.Leaf( false ) );
			pairs.Add( pair );
		}
		rows.AddRange( DowntownSlides.Rows );

		// The overlay checks passage, closed clearance and swing before spawning these rows.
		foreach ( var row in DowntownOpenings.PublicSingles )
			if ( Framed( row.Center, row.Rotation, (row.Size.y + 3) / 2 ) ) rows.Add( row );
		if ( Framed( PublicPair.FloorMidpoint + Vector3.Up * (PublicPair.Height / 2),
			Rotation.FromYaw( PublicPair.Yaw ), PublicPair.Width / 2 ) )
		{
			rows.Add( PublicPair.Leaf( true ) );
			rows.Add( PublicPair.Leaf( false ) );
			pairs.Add( PublicPair );
		}
		return rows;
	}

	internal static bool TryIndexPairs( IReadOnlyList<DowntownOpening> rows, out Dictionary<int, Pair> starts,
		IReadOnlyList<Pair> frames = null )
	{
		starts = new();
		var members = new HashSet<int>();
		foreach ( var pair in frames ?? ApprovedPairs )
		{
			if ( pair.Id is null || !pair.Id.StartsWith( "downtown.pair", StringComparison.Ordinal ) ||
				!pair.FloorMidpoint.IsFinite || pair.Yaw is not (0f or 90f or 135f or 180f) ) return false;
			var i = 0;
			while ( i < rows.Count && rows[i].Id != pair.Id + "_left" ) ++i;
			if ( i + 1 >= rows.Count || rows[i + 1].Id != pair.Id + "_right" ||
				!members.Add( i ) || !members.Add( i + 1 ) ) return false;

			if ( rows[i] != pair.Leaf( true ) || rows[i + 1] != pair.Leaf( false ) ) return false;
			starts.Add( i, pair );
		}
		for ( var i = 0; i < rows.Count; ++i )
			if ( rows[i].Id.StartsWith( "downtown.pair", StringComparison.Ordinal ) && !members.Contains( i ) )
				return false;
		return true;
	}

	// Two perpendicular corridors have close neighbours. Reserve just the
	// outward quarter turn here. Never fall back toward the neighbouring door.
	private static float Outward( DowntownOpening row ) => row.Id switch
	{
		"downtown.single137" => 1f,
		"downtown.single148" => -1f,
		_ => 0f
	};

	internal static IEnumerable<float> AllowedTurns( DowntownOpening row )
	{
		var preferred = row.Hinge == DowntownHinge.Right ? -90f : 90f;
		var direction = Outward( row );
		if ( direction >= 0f ) yield return preferred;
		if ( direction <= 0f ) yield return -preferred;
	}

	// Reserve both possible quarter turns elsewhere. The far corner bounds the radius at every
	// angle. Behind the pin the leaf can project only its half thickness plus overhang.
	private readonly record struct Swing( Vector3 Pin, Vector3 Behind, Vector3 Forbidden, float Radius, float Back, float Height )
	{
		internal static Swing Of( DowntownOpening row )
		{
			var sign = row.Hinge == DowntownHinge.Left ? 1f : -1f;
			var behind = new Transform( Vector3.Zero, row.Rotation ).PointToWorld( new Vector3( 0, sign, 0 ) );
			var reach = row.PivotOffset + row.Size.y * 0.5f;
			var thickness = row.Size.x * 0.5f;
			var forbidden = new Transform( Vector3.Zero, row.Rotation ).PointToWorld( new Vector3( -Outward( row ), 0, 0 ) );
			return new Swing( row.Center + behind * row.PivotOffset, behind, forbidden,
				MathF.Sqrt( reach * reach + thickness * thickness ),
				thickness + MathF.Max( 0f, row.Size.y * 0.5f - row.PivotOffset ), row.Size.z );
		}

		private bool Beyond( Swing other )
		{
			var origin = Pin;
			var back = Back;
			bool Apart( Vector3 axis )
			{
				var separation = (other.Pin.x - origin.x) * axis.x + (other.Pin.y - origin.y) * axis.y;
				// An opposing hinge back plane tightens the second bound for perpendicular leaves.
				var opposite = other.Behind.x * axis.x + other.Behind.y * axis.y < -.999999f;
				return separation > back + (opposite ? other.Back : other.Radius) + .01f;
			}
			return Apart( Behind ) || Apart( Forbidden );
		}

		internal bool Conflicts( Swing other )
		{
			if ( MathF.Abs( Pin.z - other.Pin.z ) >= (Height + other.Height) * 0.5f ) return false;
			var dx = Pin.x - other.Pin.x;
			var dy = Pin.y - other.Pin.y;
			var reach = Radius + other.Radius + 0.01f;
			return dx * dx + dy * dy <= reach * reach && !Beyond( other ) && !other.Beyond( this );
		}
	}

	// Original doors take precedence, then earlier admitted candidates in survey order.
	internal static bool SwingClear( IReadOnlyList<DowntownOpening> rows, int index, HashSet<int> skipped )
	{
		if ( rows[index].SlideOffset != Vector3.Zero ) return true;
		var swing = Swing.Of( rows[index] );
		for ( var i = 0; i < rows.Count; ++i )
		{
			var other = rows[i];
			if ( i == index || other.Kind != DowntownOpeningKind.Door || other.SlideOffset != Vector3.Zero || skipped.Contains( i ) ) continue;
			if ( i > index && (DowntownOpenings.IsExtraSingle( other ) ||
				other.Id.StartsWith( "downtown.pair", StringComparison.Ordinal )) ) continue;
			if ( swing.Conflicts( Swing.Of( other ) ) ) return false;
		}
		return true;
	}

	internal static bool SingleClear( Scene scene, DowntownOpening row )
	{
		var clearance = row.Id switch
		{
			"downtown.singlesite304" => 2,
			"downtown.singlesite46" => 1,
			"downtown.singlesite2" or "downtown.singlesite47" or "downtown.singlesite161" or
				"downtown.singlesite258" or "downtown.singlesite262" => 1,
			_ => row.Id.StartsWith( "downtown.singlesite", StringComparison.Ordinal ) ? 3 : 1
		};
		var frame = new Transform( row.Center + new Vector3( 0, 0, -(row.Size.z + clearance) * .5f ), row.Rotation );
		return PassageClear( scene, frame, false, row.Id ) &&
			LeafClear( scene, row, row.Hinge == DowntownHinge.Left ? 1f : -1f );
	}

	internal static bool PairClear( Scene scene, Pair pair, DowntownOpening left, DowntownOpening right )
	{
		var frame = new Transform( pair.FloorMidpoint, Rotation.FromYaw( pair.Yaw ) );
		// The fitted pair018 is a locked, job-owned upper-level door. Its authored frame is a door,
		// but the generic walk-through floor probes do not describe this secure threshold.
		return (pair.Id == "downtown.pair018" || PassageClear( scene, frame, true, pair.Id )) &&
			LeafClear( scene, left, 1f ) && LeafClear( scene, right, -1f );
	}

	private static bool PassageClear( Scene scene, Transform frame, bool pair, string id )
	{
		var body = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( 28, 28, 66 ) );
		// Probe both lanes and the seam. Require support on each approach and at the threshold.
		foreach ( var y in pair ? new[] { 24f, 0f, -24f } : new[] { 0f } )
		{
			foreach ( var x in new[] { -22f, 0f, 22f } )
			{
				var foot = frame.PointToWorld( new Vector3( x, y, 0 ) );
				// Only the measured outer approaches have a step. The sill must stay level.
				var drop = (id, x) switch
				{
					("downtown.singlesite2", -22f or 22f) => .675f,
					("downtown.pairsite305", -22f or 22f) => .89f,
					("downtown.singlesite218", 22f) => 3f,
					("downtown.pairsite332", 22f) => 2f,
					("downtown.single132", 22f) => 1f,
					("downtown.single148" or "downtown.single154", -22f) => 8f,
					("downtown.pair011" or "downtown.pair028", 22f) => 8f,
					_ => 0f
				};
				var landing = foot + new Vector3( 0, 0, -drop );
				var ground = scene.Trace.Ray( foot + new Vector3( 0, 0, 4 ), foot + new Vector3( 0, 0, -4 ) )
					.IgnoreDynamic().WithoutTags( "trigger" ).Run();
				if ( !ground.Hit && !ground.StartedSolid && drop > 4f )
					ground = scene.Trace.Ray( foot + new Vector3( 0, 0, -4 ), landing + new Vector3( 0, 0, -4 ) )
						.IgnoreDynamic().WithoutTags( "trigger" ).Run();
				if ( !ground.Hit || ground.StartedSolid ) return false;
				if ( !(ground.HitPosition.Distance( foot ) <= 0.5f || ground.HitPosition.Distance( landing ) <= 0.5f) )
					return false;
			}

			foreach ( var sign in new[] { 1f, -1f } )
			{
				Vector3 Point( float x, float z ) => frame.PointToWorld( new Vector3( x * sign, y, z ) );
				var backing = scene.Trace.Ray( Point( 32, 54 ), Point( -32, 54 ) ).WithoutTags( "trigger" ).Run();
				if ( backing.Hit || backing.StartedSolid ) return false;
				// A one-unit raised saddle crosses the diagonal shop entrance.
				var z = id is "downtown.singlesite46" or "downtown.pair015" ? 35 : 34;
				var walk = scene.Trace.Box( body, Point( 22, z ), Point( -22, z ) ).WithoutTags( "trigger" ).Run();
				if ( walk.Hit || walk.StartedSolid ) return false;
			}
		}
		return true;
	}

	/// <summary>
	/// The hinge pin for one swing direction: at the authored pivot offset along the leaf, on the face the leaf
	/// swings toward. Every point of the leaf then stays on the opening side of the pin's jamb line while it
	/// turns, so the drawn leaf can reach the jamb (no frame-side gap) without its corner cutting into the frame.
	/// A measured inset pivot (singlesite304's angled storefront) keeps its surveyed pin on the centre line:
	/// that leaf already swings past its pin, and a face pin pushes it into the return wall.
	/// <paramref name="side"/> is +1 for a left hinge, -1 for a right hinge.
	/// </summary>
	internal static Vector3 Pivot( Transform closed, DowntownOpening row, float side, float angle ) =>
		closed.PointToWorld( new Vector3( InsetPivot( row ) ? 0f : MathF.Sign( angle ) * side * row.Size.x * 0.5f,
			side * row.PivotOffset, 0 ) );

	internal static bool InsetPivot( DowntownOpening row ) => row.PivotOffset < row.Size.y * 0.5f - .01f;

	// Local piles of snow at these three sills intersect the sweep. Keep the finished
	// leaf full height and trim just the bottom of its collision and clearance volume.
	internal static Vector3 SillAllowance( DowntownOpening row ) => Vector3.Up * (row.Id switch
	{
		"downtown.door055" => 3f,
		"downtown.pair015_right" => 1f,
		"downtown.pairsite443_right" => .5f,
		_ => 0f
	});

	internal static BBox SweepBox( DowntownOpening row )
	{
		var sill = SillAllowance( row );
		return BBox.FromPositionAndSize( sill * .5f, row.Size - sill );
	}

	private static bool LeafClear( Scene scene, DowntownOpening row, float side )
	{
		var closed = new Transform( row.Center, row.Rotation );
		var box = SweepBox( row );
		var shut = scene.Trace.Box( box, row.Center, row.Center ).Rotated( row.Rotation ).WithoutTags( "trigger" ).Run();
		if ( shut.Hit || shut.StartedSolid ) return false;

		// Match the factory's first static-clear arc. A player blocking that arc must veto
		// installation, since the factory would still choose it over the opposite direction.
		foreach ( var angle in AllowedTurns( row ) )
		{
			var clear = true;
			var occupied = false;
			// Use the same hinge pin as the factory.
			var pivot = Pivot( closed, row, side, angle );
			for ( var step = 1; step <= 18; ++step )
			{
				var sample = closed.RotateAround( pivot, Rotation.FromAxis( closed.Rotation.Up, angle * step / 18f ) );
				var fixedHit = scene.Trace.Box( box, sample.Position, sample.Position ).Rotated( sample.Rotation )
					.IgnoreDynamic().WithoutTags( "trigger" ).Run();
				if ( fixedHit.Hit || fixedHit.StartedSolid )
				{
					clear = false;
					break;
				}
				var hit = scene.Trace.Box( box, sample.Position, sample.Position ).Rotated( sample.Rotation )
					.WithoutTags( "trigger" ).Run();
				occupied |= hit.Hit || hit.StartedSolid;
			}
			if ( clear ) return !occupied;
		}
		return false;
	}

	private readonly record struct Axis( double X, double Y, double Z )
	{
		internal double Dot( Axis b ) => X * b.X + Y * b.Y + Z * b.Z;

		internal bool Parallel( Axis b )
		{
			// Compare unit normals at the precision of the SDK float rotation, in either direction.
			const double unitSpacing = 1.0 / (1 << 23);
			var cross = new Axis( Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X );
			return cross.Dot( cross ) <= unitSpacing * unitSpacing;
		}
	}

	private readonly struct Box
	{
		internal readonly Vector3 Center;
		internal readonly Axis Normal, Width, Height;
		private readonly Vector3 size;

		internal Box( DowntownOpening row )
		{
			Center = row.Center;
			size = row.Size;
			// Columns of the normalized quaternion rotation, evaluated in double precision.
			double x = row.Rotation.x, y = row.Rotation.y, z = row.Rotation.z, w = row.Rotation.w;
			var s = 1.0 / (x * x + y * y + z * z + w * w);
			Normal = new Axis( (w * w + x * x - y * y - z * z) * s, 2 * (x * y + w * z) * s, 2 * (x * z - w * y) * s );
			Width = new Axis( 2 * (x * y - w * z) * s, (w * w - x * x + y * y - z * z) * s, 2 * (y * z + w * x) * s );
			Height = new Axis( 2 * (x * z + w * y) * s, 2 * (y * z - w * x) * s, (w * w - x * x - y * y + z * z) * s );
		}

		internal double Radius( Axis axis ) => 0.5 * (size.x * Math.Abs( Normal.Dot( axis ) )
			+ size.y * Math.Abs( Width.Dot( axis ) ) + size.z * Math.Abs( Height.Dot( axis ) ));
	}

	private static bool ParallelOverlap( Box a, Box b )
	{
		if ( !a.Normal.Parallel( b.Normal ) ) return false;
		var offset = new Axis( (double)b.Center.x - a.Center.x, (double)b.Center.y - a.Center.y,
			(double)b.Center.z - a.Center.z );

		// A shared face or edge separates the interiors. Round only the final spans to row precision.
		bool Intersects( Axis axis )
		{
			var distance = Math.Abs( offset.Dot( axis ) );
			var span = a.Radius( axis ) + b.Radius( axis );
			if ( span > float.MaxValue || span < float.Epsilon ) return distance < span;
			return (float)distance < (float)span;
		}

		// Parallel boxes share the thickness axis. Either rectangle can supply a separating edge.
		return Intersects( a.Normal ) && Intersects( b.Normal )
			&& Intersects( a.Width ) && Intersects( a.Height )
			&& Intersects( b.Width ) && Intersects( b.Height );
	}
}
