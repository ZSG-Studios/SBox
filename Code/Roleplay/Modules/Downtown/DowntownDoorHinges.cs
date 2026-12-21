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
	private static readonly Dictionary<(Vector3 Size, bool Pair, float Pin), Model> Mounts = new();
	private GameObject mount;
	private GameObject alignedLeaf;
	private Transform lastPose;
	private Transform lastClosed;
	private (Vector3, bool, float, float) lastMount;

	private void AlignHinge()
	{
		if ( Sliding || ClosedPose is not { } closed || PinDistance <= 0 || !visual.IsValid() ) return;
		var pose = WorldTransform;
		var shape = (LeafSize, RightHinged, PinDistance, PairClearance);
		var changed = lastMount != shape || !lastClosed.Equals( closed );
		if ( !changed && alignedLeaf == visual && lastPose.Equals( pose ) ) return;
		lastPose = pose;
		alignedLeaf = visual;
		lastClosed = closed;
		lastMount = shape;

		// Interpolating position along the chord while yaw changes pulls a leaf off its pin.
		// Reproject the display only. Its collider always follows the host's traced quarter arc.
		var side = RightHinged ? -1f : 1f;
		var inset = PinDistance < LeafSize.y * .5f - .01f;
		var swing = Vector3.Dot( pose.Rotation.Forward, closed.Rotation.Left );
		var localPin = new Vector3( inset ? 0 : MathF.Sign( swing ) * side * LeafSize.x * .5f,
			side * PinDistance, 0 );
		var correction = pose.PointToLocal( closed.PointToWorld( localPin ) ) - localPin;
		var trim = TrimTransform();
		visual.LocalTransform = new Transform( trim.Position + correction, trim.Rotation, trim.Scale );

		if ( changed )
		{
			if ( mount.IsValid() ) mount.Destroy();
			var key = (LeafSize, PairClearance > 0, PinDistance);
			if ( !Mounts.TryGetValue( key, out var model ) )
				Mounts[key] = model = MakeMount( LeafSize, PairClearance > 0, PinDistance );
			if ( model is null ) return;
			mount = new GameObject( GameObject, true, "Door jamb and hinge pins" );
			mount.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			var renderer = mount.AddComponent<ModelRenderer>();
			renderer.Model = model;
			if ( renderer.SceneObject is { } obj ) obj.Batchable = false;
		}
		// Parent for lifetime only. The frame and both knuckles stay fixed through either swing.
		if ( mount.IsValid() ) mount.WorldTransform = RightHinged
			? new Transform( closed.Position, closed.Rotation * Rotation.FromYaw( 180 ) ) : closed;
	}

	private static Model MakeMount( Vector3 size, bool pair, float pin )
	{
		var material = Material.Load( "materials/drn/door/cell_bars.vmat" );
		if ( material is null || material.IsError ) return null;
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		var edge = size.y * .5f + 1.5f;
		var half = size.z * .5f;
		var face = size.x * .5f;
		var sill = size.z < 106.5f ? 1.65f : .6f;
		void Block( Vector3 center, Vector3 dimensions ) => AddBox( vertices, indices, center, dimensions );
		// Narrow recessed seals stay inside the existing masonry. No centre post on a pair.
		Block( new( 0, edge, 0 ), new( 1.75f, .56f, size.z + .8f ) );
		if ( !pair ) Block( new( 0, -edge, 0 ), new( 1.75f, .56f, size.z + .8f ) );
		Block( new( 0, 0, half + 1.45f ), new( 1.7f, edge * 2, 2.4f ) );
		Block( new( 0, 0, -half - (sill + .24f) * .5f ), new( 1.6f, edge * 2, sill - .24f ) );

		void Barrel( float x, float z, float radius, float height )
		{
			const int segments = 12;
			var center = new Vector3( x, pin, z );
			var up = Vector3.Up * (height * .5f);
			Vector3 Radial( int i ) => Rotation.FromYaw( i * (360f / segments) ).Forward;
			for ( var i = 0; i < segments; i++ )
			{
				var a = Radial( i );
				var b = Radial( i + 1 );
				var normal = (a + b).Normal;
				a *= radius;
				b *= radius;
				AddFace( vertices, indices, center, a - up, b - up, b + up, a + up, normal, Vector3.Up );
				if ( i % 2 != 0 ) continue;
				var c = Radial( i + 2 ) * radius;
				AddFace( vertices, indices, center, up, a + up, b + up, c + up, Vector3.Up, Vector3.Forward );
				AddFace( vertices, indices, center, -up, c - up, b - up, a - up, Vector3.Down, Vector3.Forward );
			}
		}

		if ( pin < size.y * .5f - .01f )
		{
			// The surveyed storefront swings around a floor/header spindle inside the leaf.
			foreach ( var end in new[] { -1, 1 } )
			{
				Barrel( 0, end * half, .85f, 2 );
				Block( new( 0, pin, end * (half + .48f) ), new( 2.45f, 4, .4f ) );
			}
		}
		else
		{
			foreach ( var z in new[] { -half * .76f, 0f, half * .76f } )
			foreach ( var x in new[] { -face, face } )
			{
				Block( new( x, pin + .85f, z ), new( .28f, 1.7f, 4.6f ) );
				Barrel( x, z, .34f, 5.1f );
				foreach ( var end in new[] { -1, 1 } ) Barrel( x, z + end * 2.48f, .4f, .22f );
			}
		}

		var bounds = BBox.FromPositionAndSize( Vector3.Zero, size + new Vector3( 1, 4, 6 ) );
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		return Model.Builder.AddMesh( mesh ).WithViewBounds( bounds ).WithHullBounds( bounds )
			.WithName( $"downtown/jamb_{size.y:0.###}_{size.z:0.###}_{pair}_{pin:0.###}" ).WithSurface( "metal" ).Create();
	}
#endif
}
#endif
