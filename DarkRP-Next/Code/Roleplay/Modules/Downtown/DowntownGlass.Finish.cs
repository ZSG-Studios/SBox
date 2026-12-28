#if !SERVER && SANDBOX
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class DowntownGlass
{
	private GameObject finishVisual;
	private WindowUpgrade finishKind;
	private double nextFinishTry;

	// The material can still be loading when a joining player first sees an upgraded pane.
	private void RetryFinish()
	{
		if ( Upgrade == WindowUpgrade.None || finishVisual.IsValid() || RealTime.NowDouble < nextFinishTry ) return;
		nextFinishTry = RealTime.NowDouble + 1;
		RefreshFinish();
	}

	partial void RefreshFinish()
	{
		// A wire screen survives the pane. The laminate belongs to the glass itself.
		var kind = Upgrade;
		if ( kind == WindowUpgrade.Bulletproof && GameObject.GetComponent<ModelRenderer>() is { } glass )
			glass.Tint = new Color( .62f, .88f, .96f );
		if ( kind == WindowUpgrade.Bulletproof && IsBroken ) kind = WindowUpgrade.None;
		if ( finishVisual.IsValid() )
		{
			if ( kind == finishKind ) return;
			finishVisual.Destroy();
			finishVisual = null;
		}
		if ( kind is not (WindowUpgrade.Mesh or WindowUpgrade.Bulletproof) ) return;

		// DowntownWindows scales a 50-unit cube. Cancel that scale on the local child
		// so wire gauge, pitch and depth are independent of the opening's aspect ratio.
		var scale = WorldScale;
		if ( !scale.IsFinite || scale.x <= 0 || scale.y < .08f || scale.z < .08f ) return;
		var metal = Material.Load( "materials/drn/window/frame.vmat" );
		if ( metal is not { IsError: false } ) return;
		var model = BuildWindowFinish( metal, kind, scale.y * 25f, scale.z * 25f );
		if ( model is not { IsError: false } ) return;

		finishVisual = new GameObject( GameObject, true, kind == WindowUpgrade.Mesh ? "Wire screen" : "Laminated edge" );
		finishVisual.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		finishVisual.LocalTransform = new global::Transform( Vector3.Zero, Rotation.Identity,
			new Vector3( 1f / scale.x, 1f / scale.y, 1f / scale.z ) );
		var renderer = finishVisual.AddComponent<ModelRenderer>();
		renderer.Model = model;
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		finishKind = kind;
	}

	private static Model BuildWindowFinish( Material material, WindowUpgrade kind, float halfWidth, float halfHeight )
	{
		const float pitch = 5.5f, radius = .105f;
		var w = halfWidth - .55f;
		var h = halfHeight - .55f;
		int count = (int)((w + h) / pitch);
		int strips = kind == WindowUpgrade.Mesh ? 4 * (2 * count + 1) + 8 : 48;
		var vertices = new List<Vertex>( strips * 4 );
		var indices = new List<int>( strips * 6 );
		// One outward face per side, between the glass (0.40) and closest backing (0.55).
		// The outer ends tuck under the sash's 0.76-unit gasket.
		void Strip( float x, float y0, float y1, float bottom0, float bottom1, float height, Color32 paint )
		{
			var normal = x > 0 ? Vector3.Forward : Vector3.Backward;
			var tangent = x > 0 ? Vector3.Left : Vector3.Right;
			Vertex V( float y, float z ) => new( new Vector3( x, y, z ), normal, tangent,
				new Vector4( (x > 0 ? y : -y) / 32f, -z / 32f, 0, 0 ) ) { Color = paint };
			var start = vertices.Count;
			vertices.Add( V( y0, bottom0 ) );
			vertices.Add( V( y1, bottom1 ) );
			vertices.Add( V( y1, bottom1 + height ) );
			vertices.Add( V( y0, bottom0 + height ) );
			var b = start + (x > 0 ? 1 : 3);
			var d = start + (x > 0 ? 3 : 1);
			indices.Add( start ); indices.Add( b ); indices.Add( start + 2 );
			indices.Add( start ); indices.Add( start + 2 ); indices.Add( d );
		}

		void Rim( float x, float w, float h, float gauge, Color32 paint )
		{
			Strip( x, -w, w, -h, -h, gauge, paint );
			Strip( x, -w, w, h - gauge, h - gauge, gauge, paint );
			Strip( x, -w, -w + gauge, -h + gauge, -h + gauge, 2 * (h - gauge), paint );
			Strip( x, w - gauge, w, -h + gauge, -h + gauge, 2 * (h - gauge), paint );
		}

		for ( int side = -1; side <= 1; side += 2 )
		{
			if ( kind == WindowUpgrade.Bulletproof )
			{
				// Expose the laminated edge inside the sash, with retaining clips on both faces.
				var inset = MathF.Min( 1.8f, MathF.Min( w, h ) * .18f );
				Rim( side * .47f, w, h, inset, new Color32( 39, 68, 74 ) );
				Rim( side * .48f, w - inset, h - inset, inset * .42f, new Color32( 71, 157, 160 ) );
				Rim( side * .49f, w - inset * 1.42f, h - inset * 1.42f, inset * .13f, new Color32( 191, 224, 218 ) );
				if ( w > 12f && h > 12f )
				{
					foreach ( int edge in new[] { -1, 1 } )
					foreach ( int end in new[] { -1, 1 } )
					{
						var y = edge * (w - 1.75f);
						var z = end * (h - 7f);
						Strip( side * .50f, y - 1.7f, y + 1.7f, z - 3f, z - 3f, 6f, new Color32( 133, 149, 152 ) );
						foreach ( var dz in new[] { -1.85f, 1.85f } )
							Strip( side * .52f, y - .26f, y + .26f, z + dz - .26f, z + dz - .26f, .52f, new Color32( 32, 43, 45 ) );
					}
				}
				continue;
			}

			// Clip both families of 45-degree strands to the reveal. Stagger their
			// depths at crossings and cover the cut ends with a narrow clamping rail.
			for ( int slope = -1; slope <= 1; slope += 2 )
			{
				var depth = side * (slope > 0 ? .45f : .49f);
				var steel = slope > 0 ? new Color32( 109, 122, 131 ) : new Color32( 68, 79, 86 );
				for ( int i = -count; i <= count; ++i )
				{
					var offset = i * pitch;
					var y0 = MathF.Max( -w, -h + radius - slope * offset );
					var y1 = MathF.Min( w, h - radius - slope * offset );
					if ( y1 - y0 < .01f ) continue;
					Strip( depth, y0, y1, slope * y0 + offset - radius, slope * y1 + offset - radius, 2 * radius, steel );
				}
			}
			Rim( side * .52f, w, h, .44f, new Color32( 52, 59, 64 ) );
		}

		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		var bounds = new BBox( new Vector3( -.52f, -w, -h ), new Vector3( .52f, w, h ) );
		mesh.Bounds = bounds;
		return Model.Builder.AddMesh( mesh ).WithViewBounds( bounds )
			.WithName( $"downtown/reinforced_{kind}_{halfWidth}x{halfHeight}" ).Create();
	}
}
#endif
