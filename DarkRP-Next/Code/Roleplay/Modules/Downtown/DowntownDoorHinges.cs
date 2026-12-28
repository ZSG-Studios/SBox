#if SANDBOX
using Sandbox;
using System;
using System.Collections.Generic;

namespace DarkRPNext;

internal sealed partial class DowntownDoorPresentation
{
	// A late joiner can first see a moving or already-open leaf. Never infer its jamb from that pose.
	[Sync] private Transform? ClosedPose { get; set; }
	[Sync] private float PinDistance { get; set; }
	[Sync] private float PairClearance { get; set; }

	internal void SetHinge( DowntownOpening row, Transform closed )
	{
		ClosedPose = closed;
		PinDistance = row.PivotOffset;
		if ( !row.Id.StartsWith( "downtown.pair", StringComparison.Ordinal ) ) return;
		PairClearance = 1f;
		foreach ( var pair in DowntownFit.MeasuredPairs )
			if ( row.Id.StartsWith( pair.Id + "_", StringComparison.Ordinal ) )
			{
				PairClearance = pair.Clearance;
				break;
			}
	}

#if !SERVER
	private enum HingePart { Frame, Leaf, Link }
	private const float HingeReveal = .28f; // Clear the .245 cap and .225 sleeve behind the .04 cover lip.
	[SkipHotload]
	private static readonly Dictionary<(Vector3 Size, bool Pair, float Pin, float FittedHeight, HingePart Part, bool SteelFrame), Model> FittedHingeModels = new();
	private GameObject mount;
	private GameObject plates;
	private GameObject link;
	private GameObject alignedLeaf;
	private TimeSince lastHardwareAttempt;
	private Transform lastPose;
	private Transform lastClosed;
	[SkipHotload]
	private (Vector3, bool, float, float, float, bool) lastFittedHinge;

	private bool SteelJamb => Steel || FlushSteel || LeafSize.z == 95f;

	private void AlignHinge()
	{
		if ( Sliding || ClosedPose is not { } closed || PinDistance <= 0 || !visual.IsValid() ) return;
		var pose = WorldTransform;
		var fittedHeight = lastLeaf is null ? 0f : LeafSize.z + (PairClearance > 0 ? PairClearance - .1f : .9f);
		var shape = (LeafSize, RightHinged, PinDistance, PairClearance, fittedHeight, SteelJamb);
		var changed = lastFittedHinge != shape || !lastClosed.Equals( closed );
		// A material can arrive after the closed leaf stops moving.
		var inset = PinDistance < LeafSize.y * .5f - .01f;
		var missing = !mount.IsValid() || !plates.IsValid() || (!inset && !link.IsValid());
		var rebuild = alignedLeaf != visual || changed || (missing && lastHardwareAttempt >= 2f);
		if ( !rebuild && alignedLeaf == visual && lastPose.Equals( pose ) ) return;
		lastPose = pose;
		alignedLeaf = visual;
		lastClosed = closed;
		lastFittedHinge = shape;

		// Interpolating position along the chord while yaw changes pulls a leaf off its pin.
		// Reproject the display only. Its collider always follows the host's traced quarter arc.
		var side = RightHinged ? -1f : 1f;
		var swing = Vector3.Dot( pose.Rotation.Forward, closed.Rotation.Left );
		var localPin = new Vector3( inset ? 0 : MathF.Sign( swing ) * side * LeafSize.x * .5f,
			side * PinDistance, 0 );
		var correction = pose.PointToLocal( closed.PointToWorld( localPin ) ) - localPin;
		var trim = TrimTransform( swing );
		visual.LocalTransform = new Transform( trim.Position + correction, trim.Rotation, trim.Scale );

		if ( rebuild )
		{
			lastHardwareAttempt = 0;
			if ( mount.IsValid() ) mount.Destroy();
			if ( plates.IsValid() ) plates.Destroy();
			if ( link.IsValid() ) link.Destroy();
			mount = Hardware( HingePart.Frame, fittedHeight, "Door jamb and fixed flanges" );
			plates = Hardware( HingePart.Leaf, fittedHeight, "Door leaf flanges" );
			link = inset ? null : Hardware( HingePart.Link, fittedHeight, "Double action hinge links" );
		}

		// In the handed frame +X is the jamb axis, -X is the door axis. The link
		// folds with the leaf around +X, or stays with the jamb as the leaf turns
		// around -X. At zero the two transforms coincide. No plate changes faces.
		var frame = RightHinged ? new Transform( closed.Position, closed.Rotation * Rotation.FromYaw( 180 ) ) : closed;
		var leaf = new Transform( correction, trim.Rotation );
		if ( mount.IsValid() ) mount.WorldTransform = frame;
		if ( plates.IsValid() ) plates.LocalTransform = leaf;
		if ( link.IsValid() )
		{
			if ( swing > 0f ) link.LocalTransform = leaf;
			else link.WorldTransform = frame;
		}
	}

	private GameObject Hardware( HingePart part, float fittedHeight, string name )
	{
		var pair = part == HingePart.Frame && PairClearance > 0;
		var steelFrame = part == HingePart.Frame && SteelJamb;
		var key = (LeafSize, pair, PinDistance, fittedHeight, part, steelFrame);
		if ( !FittedHingeModels.TryGetValue( key, out var model ) || !model.IsValid() || model.IsError )
			FittedHingeModels[key] = model = MakeMount( LeafSize, pair, PinDistance, fittedHeight, part, steelFrame );
		if ( !model.IsValid() || model.IsError ) return null;
		var child = new GameObject( GameObject, true, name );
		child.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		var renderer = child.AddComponent<DowntownDoorRenderer>();
		renderer.Model = DowntownDoorLighting.Chart( model, GameObject.Name, true );
		if ( part == HingePart.Frame )
		{
			// Slot zero is the leaf finish on the mounted and procedural models.
			// Resolve per instance so shared geometry never leaks a shop or entrance tint.
			var leaf = visual.Components.Get<ModelRenderer>();
			if ( leaf.IsValid() && leaf.Materials.Count > 0 && leaf.Model.Name != FallbackModel )
			{
				var slots = leaf.Materials;
				var finish = slots.HasOverride( 0 ) ? slots.GetOverride( 0 ) : slots.GetOriginal( 0 );
				if ( finish is { IsValid: true, IsError: false } )
				{
					renderer.Materials.SetOverride( 0, finish );
					renderer.Tint = leaf.Tint;
				}
			}
		}
		renderer.ApplyDoorLighting();
		return child;
	}

	private static Model MakeMount( Vector3 size, bool pair, float pin, float fittedHeight, HingePart part, bool steelFrame )
	{
		var inset = pin < size.y * .5f - .01f;
		var frame = part == HingePart.Frame;
		var darkSpindle = frame && inset;
		var stock = Material.Load( darkSpindle
			? "materials/drn/door/hinge_dark.vmat" : "materials/drn/door/hinge_satin.vmat" );
		if ( stock is null || stock.IsError ) return null;
		var hardware = CoatedFinish( stock, darkSpindle ? .42f : .28f );
		var material = hardware;
		var bounds = BBox.FromPositionAndSize( Vector3.Zero, size + new Vector3( 1, 4, 6 ) );
		var builder = Model.Builder;
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		var edge = size.y * .5f + 1.5f;
		var half = size.z * .5f;
		var face = size.x * .5f;
		var sill = size.z < 106.5f ? 1.65f : .6f;
		// The five mounted 108-unit leaves have two existing mortises on the +Y edge,
		// centred at ±30 and six units tall. Keep procedural leaves on three hinges.
		var span = fittedHeight > 0 ? fittedHeight / 36f + .14f : 1.85f;
		var sleeve = span * .5f + .015f;
		var outer = sleeve + .11f;
		var spacing = fittedHeight * (30f / 108f);
		var levels = fittedHeight > 0 ? new[] { -spacing, spacing } : new[] { -half * .76f, 0f, half * .76f };
		const float capExtent = .11f + .06f;
		void Block( Vector3 center, Vector3 dimensions ) => AddBox( vertices, indices, center, dimensions );
		if ( part == HingePart.Frame )
		{
			// Keep the authored jamb finish separate from the coated spindle and flange meshes.
			material = Material.Load( steelFrame
				? "materials/drn/door/jamb_steel.vmat" : "materials/drn/door/jamb_wood.vmat" );
			if ( material is null || material.IsError ) return null;
			// Seat the entire flat jamb against the trimmed leaf. Only the bearing
			// pockets need space behind the pivot. Keep the inset storefront independent.
			var finish = edge + .28f;
			if ( inset )
				Block( new( 0, edge, 0 ), new( 1.75f, .56f, size.z + .8f ) );
			else
			{
				var bottom = -half - .4f;
				void PostTo( float top, float start )
				{
					Block( new( 0, (start + finish) * .5f, (bottom + top) * .5f ),
						new( size.x - .02f, finish - start, top - bottom ) );
					bottom = top;
				}
				// The cap centre sits .11 beyond the plate and has .06 half-height.
				foreach ( var z in levels )
				{
					PostTo( z - span - capExtent, pin - HingeReveal );
					PostTo( z + span + capExtent, pin + .25f );
				}
				PostTo( half + .4f, pin - HingeReveal );
			}
			if ( !pair ) Block( new( 0, -edge, 0 ), new( 1.75f, .56f, size.z + .8f ) );
			var horizontalStart = vertices.Count;
			Block( new( 0, 0, half + 1.45f ), new( 1.7f, edge * 2, 2.4f ) );
			Block( new( 0, 0, -half - (sill + .24f) * .5f ), new( 1.6f, edge * 2, sill - .24f ) );

			// The stock wood and metal sheets run lengthwise along U at 64 units
			// per repeat. Stay inside their painted stile band (V 49/64 to 57/64).
			// Generated leaves use the regular 48-unit tiled projection from AddBox.
			for ( var i = 0; fittedHeight > 0 && i < vertices.Count; ++i )
			{
				var p = vertices[i].Position;
				var n = vertices[i].Normal;
				var grain = i < horizontalStart ? Vector3.Up : Vector3.Left;
				if ( Vector3.Dot( grain, n ) != 0 ) grain = Vector3.Forward;
				var across = Vector3.Cross( n, grain );
				var first = i - i % 4;
				var center = (vertices[first].Position + vertices[first + 2].Position) * .5f;
				vertices[i] = new Vertex( p, n, grain, new Vector4(
					Vector3.Dot( p, grain ) / 64f, (51f + Vector3.Dot( p - center, across )) / 64f, 0, 0 ) );
			}

			builder = builder.AddMesh( Surface() );
			vertices = new List<Vertex>();
			indices = new List<int>();
			material = hardware;
		}

		// Shared radial normals remove the lighting seams. End faces have their own
		// vertices so a flat cap never inherits normals from the cylindrical wall.
		const int segments = 12;
		void Triangle( int a, int b, int c )
		{
			indices.Add( a );
			indices.Add( b );
			indices.Add( c );
		}

		void Disc( int start, int count, bool reverse = false )
		{
			for ( var i = 1; i < count - 1; ++i )
				Triangle( start, start + (reverse ? i + 1 : i), start + (reverse ? i : i + 1) );
		}

		int Ring( Vector3 center, Vector3 u, Vector3 v, float radius, Vector3 normal, int count = segments )
		{
			var start = vertices.Count;
			for ( var i = 0; i < count; ++i )
			{
				var angle = MathF.Tau * i / count;
				var radial = u * MathF.Cos( angle ) + v * MathF.Sin( angle );
				vertices.Add( TiledVertex( center + radial * radius, normal == Vector3.Zero ? radial : normal, normal == Vector3.Zero && u.x == 0 ) );
			}
			return start;
		}

		void Join( int a, int b )
		{
			for ( var i = 0; i < segments; ++i )
			{
				var j = (i + 1) % segments;
				Triangle( a + i, a + j, b + j );
				Triangle( a + i, b + j, b + i );
			}
		}

		void Barrel( float x, float z, float radius, float height, int crown = 0 )
		{
			// Reverse the whole basis for a lower cap. The bevel stays inside the old bounds.
			var sign = crown < 0 ? -1f : 1f;
			var axis = Vector3.Up * sign;
			var u = Vector3.Forward;
			var v = Vector3.Left * sign;
			var center = new Vector3( x, pin, z );
			var bottom = center - axis * (height * .5f);
			var top = center + axis * (height * .5f);
			var bevel = crown == 0 ? 0f : .035f;
			var side = Ring( top - axis * bevel, u, v, radius, Vector3.Zero );
			Join( Ring( bottom, u, v, radius, Vector3.Zero ), side );
			Disc( Ring( bottom, u, v, radius, -axis ), segments, true );
			var cap = Ring( top, u, v, radius - bevel, axis );
			if ( crown != 0 ) Join( side, cap );
			Disc( cap, segments );
		}

		if ( inset )
		{
			// The angled storefront uses one surveyed floor/header spindle.
			foreach ( var end in new[] { -1, 1 } )
			{
				if ( part == HingePart.Leaf )
					Block( new( 0, pin, end * (half - .42f) ), new( size.x + .22f, 4f, 1.36f ) );
				else
				{
					Barrel( 0, end * half, .85f, 2 );
					Block( new( 0, pin, end * (half + .48f) ), new( 2.45f, 4, .4f ) );
				}
			}
			return Finish();
		}

		// Local U follows the flange away from its pin. The mirrored basis keeps
		// both winding and lighting consistent on the opposite face.
		void Flange( float sign, float reach, float z, float height )
		{
			var center = new Vector3( sign * face, pin + sign * (reach + .26f) * .5f, z );
			var normal = new Vector3( sign, 0, 0 );
			var width = (reach - .26f) * .5f;
			const float bevel = .055f;
			Vector3 Point( float depth, float u, float v ) => new( sign * depth, sign * u, v );
			void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n ) =>
				AddFace( vertices, indices, center, a, b, c, d, n, verticalX: false );

			// Clip the four plate corners, then bevel the perimeter into the flat face.
			Vector3 Corner( int i, float depth, float insetAmount )
			{
				var x = width - insetAmount;
				var y = height - insetAmount;
				var clip = .12f - insetAmount * .6f;
				return Point( depth, i switch
				{
					0 or 5 => -x + clip, 1 or 4 => x - clip, 2 or 3 => x, _ => -x
				}, i switch
				{
					0 or 1 => -y, 2 or 7 => -y + clip, 3 or 6 => y - clip, _ => y
				} );
			}
			var back = vertices.Count;
			for ( var i = 0; i < 8; ++i )
				vertices.Add( TiledVertex( center + Corner( i, -.07f, 0 ), -normal, false ) );
			Disc( back, 8, true );
			var front = vertices.Count;
			for ( var i = 0; i < 8; ++i )
				vertices.Add( TiledVertex( center + Corner( i, .085f, bevel ), normal, false ) );
			Disc( front, 8 );
			for ( var i = 0; i < 8; ++i )
			{
				var j = (i + 1) % 8;
				var a = Corner( i, -.07f, 0 );
				var b = Corner( j, -.07f, 0 );
				var c = Corner( j, .03f, 0 );
				var d = Corner( i, .03f, 0 );
				Quad( a, b, c, d, Vector3.Cross( b - a, c - b ).Normal );
				var e = Corner( j, .085f, bevel );
				Quad( d, c, e, Corner( i, .085f, bevel ), Vector3.Cross( c - d, e - c ).Normal );
			}

			// Countersunk fasteners with six flat socket walls. The plate is the socket floor.
			foreach ( var offset in (fittedHeight > 0 ? new[] { -height * .7f, 0f, height * .7f } : new[] { -1.1f, 1.1f }) )
			{
				var seat = center + Point( .08f, 0, offset );
				var top = center + Point( .15f, 0, offset );
				var u = Point( 0, 1, 0 );
				var v = Vector3.Up;
				var rim = Ring( top, u, v, .135f, normal );
				Join( Ring( seat, u, v, .18f, Vector3.Zero ), rim );
				var socket = Ring( top, u, v, .065f, normal, 6 );
				for ( var i = 0; i < 6; ++i )
				{
					var j = (i + 1) % 6;
					var a = rim + i * 2;
					var b = rim + j * 2;
					Triangle( a, a + 1, socket + i );
					Triangle( a + 1, socket + j, socket + i );
					Triangle( a + 1, b, socket + j );
					var p = vertices[socket + i].Position - center;
					var q = vertices[socket + j].Position - center;
					Quad( p, q, q - normal * .07f, p - normal * .07f, Vector3.Cross( normal, q - p ).Normal );
				}
			}
		}

		const float webHalf = .06f;
		var webHeight = sleeve * .36f;

		foreach ( var z in levels )
		{
			if ( fittedHeight > 0 && part == HingePart.Leaf )
			{
				// Cover the original recess with a flush return on the moving edge.
				// Stay proud of both the face and the end grain to prevent depth fighting.
				Block( new( 0, pin - HingeReveal, z ), new( size.x + .016f, .08f, span * 2 ) );
			}
			if ( part == HingePart.Link )
			{
				Block( new( 0, pin, z ), new( size.x - .2f, webHalf * 2, webHeight * 2 ) );
				foreach ( var x in new[] { -face, face } )
				{
					Barrel( x, z, .225f, sleeve * 2 + .08f );
					// A full bearing bush backs both running seams and the end caps.
					Barrel( x, z, .21f, (span + .11f) * 2 );
					foreach ( var end in new[] { -1, 1 } )
						Barrel( x, z + end * (span + .11f), .245f, .12f, end );
				}
				continue;
			}

			// Each flange wraps only its own spindle. Two outer knuckles straddle
			// the connecting leaf's central sleeve, with clearance at both joints.
			var sign = part == HingePart.Frame ? 1f : -1f;
			var axis = sign * face;
			var reach = part == HingePart.Frame ? 1.42f : size.z == 95f ? 1.55f : 2.05f;
			Flange( sign, reach, z, span );
			// Back the entire pocket, including the bevels at both ends of the pin.
			// Keep this lip under the knuckles, clear of the rotating web.
			Block( new( axis - sign * .06f, pin + sign * .30f, z ),
				new( .16f, .28f, (span + capExtent) * 2 ) );
			foreach ( var end in new[] { -1, 1 } )
			{
				var knuckle = z + end * (span + outer) * .5f;
				// Leave .03 to the sleeve and .01 to the cap, backed by the bush.
				Barrel( axis, knuckle, .22f, span - outer + .08f );
			}
		}

		return Finish();

		Mesh Surface()
		{
			var mesh = new Mesh( material );
			mesh.CreateVertexBuffer( vertices.Count, vertices );
			mesh.CreateIndexBuffer( indices.Count, indices );
			mesh.Bounds = bounds;
			return mesh;
		}

		Model Finish()
		{
			return builder.AddMesh( Surface() ).WithViewBounds( bounds ).WithHullBounds( bounds )
				.WithName( $"downtown/fitted_{part}_{steelFrame}_{size.y:0.###}_{size.z:0.###}_{pair}_{pin:0.###}_{fittedHeight:0.###}" ).WithSurface( "metal" ).Create();
		}
	}
#endif
}
#endif
