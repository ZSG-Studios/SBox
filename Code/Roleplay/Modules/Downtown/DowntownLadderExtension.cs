#if SANDBOX
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

// Installed on the third ladder trigger only, before NetworkSpawn. The stock ladder
// trigger owns all movement. The visual follows its map origin and lifetime.
internal sealed class DowntownLadderExtension : Component
{
#if !SERVER
	private const float Floor = 144f - 396f;
	private const float Join = 448f - 396f;
	private const float HalfSpan = 12f;
	private const float Pitch = 24f;
	private const float Radius = 1.1f;
	private const int Sides = 12;
	private GameObject visual;

	protected override void OnEnabled()
	{
		if ( visual.IsValid() || Scene.IsEditor || Application.IsDedicatedServer ) return;
		var finish = Material.Load( "materials/drn/door/flush_steel.vmat" );
		if ( finish is not { IsError: false } ) return;

		var vertices = new List<Vertex>();
		var indices = new List<int>();
		// The cut ends sit inside the floor, upper rails or side tubes.
		void Tube( Vector3 start, Vector3 axis, float length, float radius )
		{
			var first = vertices.Count;
			var across = Vector3.Cross( axis, Vector3.Forward );
			for ( var i = 0; i <= Sides; ++i )
			{
				var angle = (i % Sides) * (2f * MathF.PI / Sides);
				var normal = Vector3.Forward * MathF.Cos( angle ) + across * MathF.Sin( angle );
				var tangent = Vector3.Cross( axis, normal );
				var p = start + normal * radius;
				var u = (float)i / Sides;
				vertices.Add( new Vertex( p, normal, tangent, new Vector4( u, 0, 0, 0 ) ) );
				vertices.Add( new Vertex( p + axis * length, normal, tangent, new Vector4( u, length / 48f, 0, 0 ) ) );
				if ( i == Sides ) break;
				var a = first + i * 2;
				indices.Add( a ); indices.Add( a + 2 ); indices.Add( a + 3 );
				indices.Add( a ); indices.Add( a + 3 ); indices.Add( a + 1 );
			}
		}

		Tube( new Vector3( 0, -HalfSpan, Floor ), Vector3.Up, Join - Floor, Radius );
		Tube( new Vector3( 0, HalfSpan, Floor ), Vector3.Up, Join - Floor, Radius );
		for ( var z = Join - Pitch / 2; z > Floor; z -= Pitch )
			Tube( new Vector3( 0, -HalfSpan, z ), new Vector3( 0, 1, 0 ), HalfSpan * 2, .9f );

		var bounds = new BBox( new Vector3( -Radius, -HalfSpan - Radius, Floor ),
			new Vector3( Radius, HalfSpan + Radius, Join ) );
		var mesh = new Mesh( finish );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		var model = Model.Builder.AddMesh( mesh ).WithViewBounds( bounds ).WithName( "downtown/ladder_extension" ).Create();
		if ( model is not { IsError: false } ) return;

		visual = Scene.CreateObject( false );
		visual.Name = "Downtown lower ladder";
		visual.NetworkMode = NetworkMode.Never;
		visual.Flags |= GameObjectFlags.NotSaved;
		visual.SetParent( GameObject, false );
		visual.LocalPosition = new Vector3( -6, 0, 0 );
		var renderer = visual.AddComponent<ModelRenderer>();
		renderer.Model = model;
		renderer.Tint = new Color( 1f, .67f, .28f );
		visual.Enabled = true;
	}

	protected override void OnDisabled()
	{
		if ( visual.IsValid() ) visual.Destroy();
		visual = null;
	}
#endif
}
#endif
