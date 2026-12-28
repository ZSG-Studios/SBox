#if SANDBOX && !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

// These models are introduced after the map bake. Give them their own lightmap
// coordinates without changing the scene bake, materials, colliders or probes.
internal static partial class DowntownDoorLighting
{
	// Six charts, each surrounded by one duplicated luxel. Front/back occupy
	// 10x18 each, left/right 4x18 each, and top/bottom 10x4 each below them.
	private const int Width = 28, Height = 22;
	private enum Surface { Front, Back, Left, Right, Top, Bottom }

	private static Surface PickSurface( Vector3 normal, Vector3 centre, bool roller )
	{
		float facing = roller ? normal.y : normal.x;
		float across = roller ? -normal.x : normal.y;
		if ( MathF.Abs( facing ) >= MathF.Max( MathF.Abs( across ), MathF.Abs( normal.z ) ) )
			return facing < 0 ? Surface.Back : Surface.Front;
		if ( MathF.Abs( normal.z ) > MathF.Abs( across ) )
			return centre.z > 0 ? Surface.Top : Surface.Bottom;
		return (roller ? -centre.x : centre.y) < 0 ? Surface.Left : Surface.Right;
	}

	private static Vector2 Project( Surface surface, Vector3 p, Vector3 size, bool roller )
	{
		float u = Math.Clamp( roller ? 1 - p.x / size.x : p.y / size.y, 0f, 1f );
		float t = Math.Clamp( 1 - p.z / size.z, 0f, 1f );
		float depth = Math.Clamp( 1 - (roller ? p.y / size.y : p.x / size.x), 0f, 1f );
		return surface switch
		{
			Surface.Front => new( 1.5f + 7 * u, 1.5f + 15 * t ),
			Surface.Back => new( 11.5f + 7 * u, 1.5f + 15 * t ),
			Surface.Left => new( 21.5f + depth, 1.5f + 15 * t ),
			Surface.Right => new( 25.5f + depth, 1.5f + 15 * t ),
			Surface.Top => new( 1.5f + 7 * u, 19.5f + depth ),
			_ => new( 11.5f + 7 * u, 19.5f + depth )
		};
	}

	internal struct ChartVertex
	{
		[VertexLayout.Position] public Vector3 Position;
		[VertexLayout.Normal] public Vector3 Normal;
		[VertexLayout.Tangent] public Vector4 Tangent;
		[VertexLayout.TexCoord] public Vector2 Uv;
		[VertexLayout.TexCoord( 1 )] public Vector2 Uv1;
		[VertexLayout.TexCoord( 3 )] public Vector2 Lightmap;
		[VertexLayout.Color] public Color32 Color;
	}

	[SkipHotload] private static readonly Dictionary<Model, Model> EdgeCharts = new();
	[SkipHotload] private static readonly Dictionary<string, (Texture Map, Color Sky)> DoorMaps = new();
	[SkipHotload] private static readonly Dictionary<string, (float Front, float Back)> OpenSky = new();
	[SkipHotload] private static readonly Dictionary<string, (Texture Lights, Texture Strengths)> LampSlots = new();
	private static List<DowntownOpening> unlisted;
	private static Color daySky = Color.Black;
	private static bool unmeasured;
	[SkipHotload] private static Texture empty, ambient;
	// Not readonly: the engine clears static textures at shutdown and warns about readonly ones.
	private static Texture Empty => empty ??= Solid( 0, 0, 0, 0 );
	private static Texture Ambient => ambient ??= Solid( 128, 128, 255, 255 );

	private static Texture Solid( byte r, byte g, byte b, byte a )
	{
		var data = new byte[32];
		for ( int i = 0; i < data.Length; i += 4 )
		{
			data[i] = r;
			data[i + 1] = g;
			data[i + 2] = b;
			data[i + 3] = a;
		}
		return Texture.CreateArray( 2, 2, 2, ImageFormat.RGBA8888 ).WithMips( 1 ).WithData( data ).Finish();
	}

	internal static Model Chart( Model source, string name, bool hardware = false )
	{
		if ( !Bakes.ContainsKey( name ) || source.Name == "models/dev/box.vmdl" ) return source;
		if ( EdgeCharts.TryGetValue( source, out var cached ) && cached.IsValid() ) return cached;

		var vertices = source.GetVertices();
		var indices = source.GetIndices();
		if ( vertices is not { Length: > 0 } || indices is not { Length: > 0 } ) return source;
		var bounds = source.Bounds;
		var size = bounds.Size;
		if ( !size.IsFinite || size.x <= 0 || size.y <= 0 || size.z <= 0 ) return source;
		bool roller = !hardware && size.y < Math.Min( size.x, size.z );
		var builder = Model.Builder;
		int first = 0;
		foreach ( var mesh in source.MeshInfo.Meshes )
		{
			foreach ( var draw in mesh.DrawCalls )
			{
				if ( draw.Indices % 3 != 0 || first + draw.Indices > indices.Length ) return source;
				var chart = new List<ChartVertex>();
				var remap = new Dictionary<int, int>();
				var triangles = new int[draw.Indices];
				for ( int i = 0; i < draw.Indices; i += 3 )
				{
					// Duplicate seam vertices. No triangle can interpolate into the opposite chart.
					var a = vertices[indices[first+i]];
					var b = vertices[indices[first+i+1]];
					var c = vertices[indices[first+i+2]];
					// Smoothed vertex normals can disagree across a single flat edge.
					var normal = Vector3.Cross( b.Position - a.Position, c.Position - a.Position );
					if ( Vector3.Dot( normal, a.Normal + b.Normal + c.Normal ) < 0 ) normal = -normal;
					var centre = (a.Position + b.Position + c.Position) / 3 - bounds.Center;
					var surface = PickSurface( normal, centre, roller );
					for ( int corner = 0; corner < 3; ++corner )
					{
						int index = (int)indices[first+i+corner];
						int key = index * 6 + (int)surface;
						if ( !remap.TryGetValue( key, out int local ) )
						{
							var v = vertices[index];
							var p = v.Position - bounds.Mins;
							local = chart.Count;
							remap.Add( key, local );
							chart.Add( new ChartVertex
							{
								Position = v.Position, Normal = v.Normal, Tangent = v.Tangent, Color = v.Color,
								Uv = new( v.TexCoord0.x, v.TexCoord0.y ), Uv1 = new( v.TexCoord1.x, v.TexCoord1.y ),
								Lightmap = Project( surface, p, size, roller )
							} );
						}
						triangles[i+corner] = local;
					}
				}
				var part = new Mesh( draw.Material );
				part.CreateVertexBuffer<ChartVertex>( chart.Count, chart.ToArray() );
				part.CreateIndexBuffer( triangles.Length, triangles.AsSpan() );
				part.Bounds = bounds;
				builder = builder.AddMesh( part );
				first += draw.Indices;
			}
		}
		if ( first != indices.Length ) return source;
		var result = builder.WithViewBounds( bounds ).WithName( "downtown/chart/" + source.Name ).Create();
		if ( !result.IsValid() || result.IsError ) return source;
		return EdgeCharts[source] = result;
	}

	// The bake holds bounced light from the night map only. By day a dark steel door out of doors drew flat black next to
	// a wall the sky lights, so each face of a flush steel door also gets the sky it can see, in the sun code's sky colour.
	internal static void SetSky( Scene scene, Color sky )
	{
		var stepped = new Color( MathF.Round( sky.r * 32 ) / 32, MathF.Round( sky.g * 32 ) / 32, MathF.Round( sky.b * 32 ) / 32 );
		if ( stepped == daySky && !unmeasured ) return;
		daySky = stepped;
		unmeasured = false;
		foreach ( var door in scene.GetAllComponents<DowntownDoorRenderer>() ) door.ApplyDoorLighting();
	}

	/// <summary>The share of the sky in front of each face that nothing covers: 0 indoors, 1 in the open. Measured from
	/// the closed leaf's surveyed place, so an open door reads the same. False while the scene is still loading.</summary>
	private static bool SkySeen( string name, out (float Front, float Back) seen )
	{
		if ( OpenSky.TryGetValue( name, out seen ) ) return true;
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || scene.IsLoading )
		{
			unmeasured = true;
			return false;
		}
		if ( !DowntownDoors.TryRow( name["Downtown door ".Length..], out var row ) ) return true;
		var centre = row.Center;
		float Open( Vector3 normal )
		{
			var side = Vector3.Cross( normal, Vector3.Up );
			var start = centre + normal * 8;
			var open = 0;
			for ( var up = 20; up <= 70; up += 25 )
			for ( var turn = -45; turn <= 45; turn += 45 )
			{
				var flat = normal * MathF.Cos( MathX.DegreeToRadian( turn ) ) + side * MathF.Sin( MathX.DegreeToRadian( turn ) );
				var ray = flat * MathF.Cos( MathX.DegreeToRadian( up ) ) + Vector3.Up * MathF.Sin( MathX.DegreeToRadian( up ) );
				var hit = scene.Trace.Ray( start, start + ray * 6000 ).WithoutTags( "player", "trigger" ).Run();
				if ( !hit.StartedSolid && (!hit.Hit || hit.HasTag( "sky" )) ) open++;
			}
			return open / 9f;
		}
		var forward = row.Rotation.Forward.WithZ( 0 ).Normal;
		var ahead = Open( forward );
		var behind = Open( -forward );
		// A right-hung leaf is drawn turned round, so its front chart faces behind the opening.
		seen = OpenSky[name] = row.Hinge == DowntownHinge.Right ? (behind, ahead) : (ahead, behind);
		return true;
	}

	// Toward the sun the map was baked with (light_environment, pitch 32, yaw 198.65).
	private static readonly Vector3 BakedSun = -Rotation.From( 32f, 198.65f, 0f ).Forward;

	/// <summary>The surveyed row of any door in the overlay, with the cells, inset, public and sliding ones TryRow leaves out.</summary>
	private static bool Placed( string id, out DowntownOpening row )
	{
		if ( DowntownDoors.TryRow( id, out row ) ) return true;
		if ( unlisted is null )
		{
			var rows = new List<DowntownOpening>( DowntownSlides.Rows );
			rows.AddRange( DowntownFit.Cells );
			rows.AddRange( DowntownOpenings.InsetSingles );
			rows.AddRange( DowntownOpenings.PublicSingles );
			foreach ( var frame in DowntownDoubleFrameCandidates.InsetPairs ) DowntownDoubleFrameCandidates.AppendFrame( rows, frame );
			rows.Add( DowntownFit.PublicPair.Leaf( true ) );
			rows.Add( DowntownFit.PublicPair.Leaf( false ) );
			unlisted = rows;
		}
		foreach ( var other in unlisted )
			if ( other.Id == id ) { row = other; return true; }
		return false;
	}

	/// <summary>The baked lights on a closed door: which ones, and how much of each reaches every part of it.
	/// A lightmapped surface only gets the map's sun (a baked light with index 0) and its indexed lamps by these strengths,
	/// and empty ones left every door unlit beside lit walls. The sun is measured toward the baked sun, so it meets the
	/// pattern on the wall around the door. The lamps come from that wall's own lightmap (Lamps).</summary>
	private static (Texture Lights, Texture Strengths) Slots( string name )
	{
		if ( LampSlots.TryGetValue( name, out var cached ) && cached.Lights.IsValid() && cached.Strengths.IsValid() ) return cached;
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || scene.IsLoading )
		{
			unmeasured = true;
			return (Empty, Empty);
		}
		var lights = new byte[Width * Height * 4 * 2];
		var strengths = new byte[Width * Height * 4 * 2];
		var any = false;
		if ( Placed( name["Downtown door ".Length..], out var row ) )
		{
			var lit = SunSeen( scene, row, out var sunny );
			foreach ( var part in lit ) any |= part;
			Charts( ( x, y, face, sx, sy ) =>
			{
				if ( face == sunny && lit[sx / 2, sy / 2] ) strengths[(y * Width + x) * 4] = 255;
			} );
		}
		if ( Lamps.TryGetValue( name, out var encoded ) )
		{
			// Eight bytes a lamp: the face, the light index, then its strength at the top, middle and bottom, left and right.
			var data = Convert.FromBase64String( encoded );
			var used = new int[2];
			for ( var at = 0; at + 8 <= data.Length; at += 8 )
			{
				var lamp = at;
				var channel = ++used[data[lamp]];
				any = true;
				Charts( ( x, y, face, sx, sy ) =>
				{
					if ( face != data[lamp] ) return;
					var half = sy < 8 ? 0 : 1;
					var (across, down) = (sx / 7f, sy / 7.5f - half);
					float Row( int line ) => data[lamp + 2 + line * 2] * (1f - across) + data[lamp + 3 + line * 2] * across;
					var pixel = (y * Width + x) * 4 + channel;
					lights[pixel] = data[lamp + 1];
					strengths[pixel] = (byte)MathF.Round( Row( half ) * (1f - down) + Row( half + 1 ) * down );
				} );
			}
		}
		return LampSlots[name] = any ? (Pack( lights ), Pack( strengths )) : (Empty, Empty);
	}

	private static Texture Pack( byte[] pixels ) =>
		Texture.CreateArray( Width, Height, 2, ImageFormat.RGBA8888 ).WithMips( 1 ).WithData( pixels ).Finish();

	/// <summary>Which parts of the closed door's sunward face the baked sun reaches, in the chart's columns and rows.</summary>
	private static bool[,] SunSeen( Scene scene, DowntownOpening row, out int face )
	{
		// A right-hung leaf is drawn turned round.
		var turn = row.Hinge == DowntownHinge.Right ? row.Rotation * Rotation.FromYaw( 180f ) : row.Rotation;
		var (centre, width, height) = (row.Center, row.Size.y, row.Size.z);
		// Roll-up shutters fill their clear opening. Storefront panels lie on their side: X is up, Z across, and they face along Y.
		var panel = false;
		if ( row.SlideOffset != Vector3.Zero )
		{
			if ( DowntownShutter.TryOpening( row, out var floor, out var clearWidth, out var clearHeight ) )
				(centre, width, height) = (floor.Position + Vector3.Up * (clearHeight * .5f), clearWidth, clearHeight);
			else panel = row.Size.y < MathF.Min( row.Size.x, row.Size.z );
		}
		var facing = panel ? turn * new Vector3( 0, 1, 0 ) : turn.Forward;
		var side = Vector3.Dot( facing, BakedSun ) > 0 ? 1 : -1;
		face = side > 0 ? 0 : 1;
		var lit = new bool[4, 8];
		for ( var x = 0; x < 4; x++ )
		for ( var y = 0; y < 8; y++ )
		{
			var (u, t) = ((x * 2 + .5f) / 7f, (y * 2 + .5f) / 15f);
			var local = panel ? new Vector3( (.5f - u) * row.Size.x, side * 3f, (.5f - t) * row.Size.z )
				: new Vector3( side * 3f, (u - .5f) * width, (.5f - t) * height );
			var start = centre + turn * local;
			// Only the map shades it here. Doors, props and players cast live shadows.
			var sight = scene.Trace.Ray( start, start + BakedSun * 20000 ).IgnoreDynamic().IgnoreKeyframed().WithoutTags( "player", "trigger" );
			var hit = sight.Run();
			// Doors were not there for the map's bake: look past this one, standing open in the way, and its neighbours.
			for ( var past = 0; past < 4 && hit.Hit && hit.GameObject.IsValid() &&
				hit.GameObject.Name.StartsWith( "Downtown door ", StringComparison.Ordinal ); past++ )
			{
				sight = sight.IgnoreGameObjectHierarchy( hit.GameObject );
				hit = sight.Run();
			}
			lit[x, y] = !hit.StartedSolid && (!hit.Hit || hit.HasTag( "sky" ));
		}
		return lit;
	}

	private static Texture Decode( string encoded, Color front, Color back )
	{
		var rgb = Convert.FromBase64String( encoded );
		var pixels = new byte[Width * Height * 8 * 2];
		Charts( ( x, y, face, sx, sy ) =>
		{
			int dst = (y * Width + x) * 8;
			int src = ((face * 16 + sy) * 8 + sx) * 3;
			var sky = face == 0 ? front : back;
			for ( int channel = 0; channel < 4; ++channel )
			{
				float v = channel == 3 ? 1 : rgb[src+channel] / 255f;
				float linear = v <= .04045f ? v / 12.92f : MathF.Pow( (v + .055f) / 1.055f, 2.4f );
				var add = channel == 0 ? sky.r : channel == 1 ? sky.g : sky.b;
				ushort bits = BitConverter.HalfToUInt16Bits( (Half)(channel == 3 ? 1 : linear * 4 + add) );
				pixels[dst++] = (byte)(bits & 255);
				pixels[dst++] = (byte)(bits >> 8);
			}
		} );
		return Texture.CreateArray( Width, Height, 2, ImageFormat.RGBA16161616F ).WithMips( 1 ).WithData( pixels ).Finish();
	}

	/// <summary>Every luxel of the six charts, with the face and the 8x16 sample it takes.</summary>
	private static void Charts( Action<int, int, int, int, int> write )
	{
		// The two ends of each edge use the exact boundary samples of the
		// adjoining faces. The GPU interpolates through the thickness in linear HDR.
		for ( int face = 0; face < 2; ++face )
		for ( int y = -1; y <= 16; ++y )
		for ( int x = -1; x <= 8; ++x )
		{
			int sx = Math.Clamp( x, 0, 7 );
			int sy = Math.Clamp( y, 0, 15 );
			write( face * 10 + x + 1, y + 1, face, sx, sy );
			int depth = 1 + face;
			if ( x == 0 || x == 7 )
			{
				int side = x == 0 ? 20 : 24;
				write( side + depth, y + 1, face, sx, sy );
				write( side + face * 3, y + 1, face, sx, sy );
			}
			if ( y == 0 || y == 15 )
			{
				int column = (y == 0 ? 0 : 10) + x + 1;
				write( column, 18 + depth, face, sx, sy );
				write( column, 18 + face * 3, face, sx, sy );
			}
		}
	}

	private static float Index( Texture texture ) => BitConverter.Int32BitsToSingle( texture.Index );

	internal static bool Bind( SceneObject obj, string name, Model model )
	{
		if ( name is null || model is null || !model.Name.StartsWith( "downtown/chart/", StringComparison.Ordinal ) ||
			!Bakes.TryGetValue( name, out string encoded ) ) return false;
		var sky = DowntownDoors.FittedFlushSteel( name["Downtown door ".Length..] ) ? daySky : Color.Black;
		if ( !DoorMaps.TryGetValue( name, out var cached ) || !cached.Map.IsValid() || cached.Sky != sky )
		{
			(float Front, float Back) seen = default;
			var measured = sky == Color.Black || SkySeen( name, out seen );
			// An upright face takes half of an open sky.
			DoorMaps[name] = cached = (Decode( encoded, sky * (.5f * seen.Front), sky * (.5f * seen.Back) ), measured ? sky : Color.Black);
		}
		var light = cached.Map;
		var slots = Slots( name );
		if ( !light.IsValid() || light.IsError || slots.Lights.IsError || slots.Strengths.IsError || Empty.IsError || Ambient.IsError ) return false;

		// Borealis baked lighting layout: light indices, their strengths, irradiance, direction. Lights that are not
		// baked stay live.
		Vector4[] values =
		{
			new( 1f / Width, 1f / Height, 0, 0 ),
			new( Index( slots.Lights ), Index( slots.Strengths ), Index( light ), Index( Ambient ) ),
			new( 0, 0, 0, 0 )
		};
		var attributes = obj.Attributes;
		attributes.Set( "UsesBakedLightmaps", true );
		attributes.Set( "UsesBakedLightingFromProbe", false );
		attributes.SetCombo( "D_BAKED_LIGHTING_FROM_PROBE", 0 );
		attributes.SetCombo( "D_BAKED_LIGHTING_FROM_LIGHTMAP", 1 );
		attributes.SetData<Vector4>( "BakedLightingConstantBuffer_t", values );
		return true;
	}
}
#endif
