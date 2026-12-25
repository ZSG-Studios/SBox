#if SANDBOX && !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Roll-up shutters: a slatted curtain that shortens into a fixed header box, a rigid bottom bar and side guides.
/// The finish is the engine's security shutter. The slats have real relief, so they read in any light.
/// Pieces are built upright: X is depth, Y runs across the opening and Z is up from their own bottom edge.
/// </summary>
internal static class DowntownShutter
{
	// The engine's texture draws 48 slats on 128 units.
	internal const float Pitch = 128f / 48f;
	internal const float Header = 12f;
	internal const float Bar = 3f;
	// The curtain loses this many slats at a time. Its cut end always stays inside the header box.
	private const int Step = 4;
	private const float Relief = .42f;
	private const string Root = "models/sbox/shop/security_shutter/security_shutter";
	internal static readonly Color SlatTint = new( .74f, .77f, .80f );
	internal static readonly Color SteelTint = new( .50f, .53f, .56f );

	// Clear distances from the surveyed centre to the map's walls, lintel and floor. Left is towards -X or -Y.
	private static (float Left, float Right, float Up, float Down) Clear( string id ) => id switch
	{
		"downtown.roller001" => (76f, 76f, 62f, 62f),
		"downtown.roller002" or "downtown.roller003" => (62f, 62f, 63f, 63f),
		"downtown.roller008" or "downtown.roller009" => (86f, 86f, 75f, 75f),
		"downtown.roller010" => (157.9f, 157.9f, 59f, 59f),
		"downtown.roller011" => (190f, 190f, 67f, 67f),
		"downtown.roller012" or "downtown.roller013" => (92f, 92f, 62f, 62f),
		_ => default
	};

	/// <summary>The clear opening of a vertical shutter: the middle of its floor line, its width and its height.</summary>
	internal static bool TryOpening( DowntownOpening row, out Transform floor, out float width, out float height )
	{
		var (left, right, up, down) = Clear( row.Id );
		width = left + right;
		height = up + down;
		var across = MathF.Abs( row.Rotation.Forward.x ) > .5f ? new Vector3( 0, 1, 0 ) : new Vector3( 1, 0, 0 );
		floor = new Transform( row.Center + across * ((right - left) * .5f) - Vector3.Up * down, row.Rotation );
		return width > 0;
	}

	/// <summary>Slats still hanging below the header when the bar has risen this far.</summary>
	internal static int Slats( float height, float rise ) =>
		Math.Max( 1, (int)((height - rise - Bar + .01f) / (Pitch * Step)) ) * Step;

	[SkipHotload] private static readonly Dictionary<(string Part, float Width, float Height, int Slats), Model> Built = new();

	private static Model Once( string part, float width, float height, int slats, Func<Model> build )
	{
		var key = (part, width, height, slats);
		if ( Built.TryGetValue( key, out var known ) && known.IsValid() && !known.IsError ) return known;
		var model = build();
		return model is null || model.IsError ? null : Built[key] = model;
	}

	/// <summary>A curtain hanging up from the top of the bar. Its bounds are the opening, so the baked light stays put.</summary>
	internal static Model Curtain( float width, float height, int slats ) => Once( "curtain", width, height, slats, () =>
	{
		var sheet = Sheet.Of( "_painted" );
		if ( sheet is null ) return null;
		AddSlats( sheet, width, 0, slats );
		return Finish( BBox.FromPositionAndSize( new Vector3( 0, 0, slats * Pitch - height * .5f ), new Vector3( 5, width, height ) ),
			$"curtain_{width:0.#}x{height:0.#}_{slats}", sheet );
	} );

	/// <summary>The rigid bottom bar, with a lip along the floor.</summary>
	internal static Model BottomBar( float width, float height ) => Once( "bar", width, height, 0, () =>
	{
		var steel = Sheet.Of( "_frame_painted" );
		if ( steel is null ) return null;
		steel.Box( new( 0, 0, .35f ), new( 3.2f, width, .7f ) );
		steel.Box( new( 0, 0, (Bar + .7f) * .5f ), new( 2.4f, width, Bar - .7f ) );
		return Finish( BBox.FromPositionAndSize( new Vector3( 0, 0, height * .5f ), new Vector3( 5, width, height ) ), $"bar_{width:0.#}", steel );
	} );

	/// <summary>The parts that never move: a guide on each wall and the box the curtain rolls into.</summary>
	internal static Model Surround( float width, float height ) => Once( "surround", width, height, 0, () =>
	{
		var steel = Sheet.Of( "_frame_painted" );
		if ( steel is null ) return null;
		var length = height - Header;
		foreach ( var side in new[] { -1f, 1f } )
		{
			// A channel open towards the curtain: two flanges and the web on the wall.
			steel.Box( new( 1.7f, side * (width * .5f - 1.6f), length * .5f ), new( 1.6f, 3.2f, length ) );
			steel.Box( new( -1.7f, side * (width * .5f - 1.6f), length * .5f ), new( 1.6f, 3.2f, length ) );
			steel.Box( new( 0, side * (width * .5f - .3f), length * .5f ), new( 1.8f, .6f, length ) );
		}
		// The box, with its lower edges broken so they catch the light.
		Vector2[] rim = { new( -4.5f, height ), new( -4.5f, height - Header + 1.2f ), new( -3.3f, height - Header ),
			new( 3.3f, height - Header ), new( 4.5f, height - Header + 1.2f ), new( 4.5f, height ) };
		var half = width * .5f;
		for ( var i = 1; i < rim.Length; ++i )
		{
			var (from, to) = (rim[i - 1], rim[i]);
			var size = (to - from).Length / 128f;
			steel.Quad( new( from.x, -half, from.y ), new( to.x, -half, to.y ), new( to.x, half, to.y ), new( from.x, half, from.y ),
				new( -half / 128f, .02f ), new( -half / 128f, .02f + size ), new( half / 128f, .02f + size ), new( half / 128f, .02f ) );
		}
		// Closed ends and top: some lintels step back beside the box.
		foreach ( var side in new[] { -1f, 1f } )
			steel.Box( new( 0, side * (half - .1f), height - Header * .5f + .3f ), new( 8.8f, .2f, Header - 1.8f ) );
		steel.Box( new( 0, 0, height - .1f ), new( 8.8f, width, .2f ) );
		return Finish( BBox.FromPositionAndSize( new Vector3( 0, 0, height * .5f ), new Vector3( 9, width, height ) ),
			$"surround_{width:0.#}x{height:0.#}", steel );
	} );

	/// <summary>A sideways-sliding storefront panel: slats held in a steel frame. Local X is up, as in its surveyed row.</summary>
	internal static Model Panel( Vector3 size ) => Once( "panel", size.z, size.x, 0, () =>
	{
		// The two panels pass 2.56 units apart, so neither may be deeper than that.
		const float depth = 2.4f, stile = 3f, head = 3.5f, foot = 5f;
		// The finish laps the box a little on each side.
		var width = size.z + 2f;
		var height = size.x;
		static Vector3 Lie( Vector3 p ) => new( p.z, p.x, p.y );
		var (sheet, steel) = (Sheet.Of( "_painted", Lie ), Sheet.Of( "_frame_painted", Lie ));
		if ( sheet is null || steel is null ) return null;
		var low = -height * .5f;
		AddSlats( sheet, width - stile, low + foot, (int)MathF.Ceiling( (height - head - foot) / Pitch ) );
		foreach ( var side in new[] { -1f, 1f } )
			steel.Box( new( 0, side * (width - stile) * .5f, 0 ), new( depth, stile, height ) );
		steel.Box( new( 0, 0, low + foot * .5f ), new( depth, width - stile * 2, foot ) );
		steel.Box( new( 0, 0, -low - head * .5f ), new( depth, width - stile * 2, head ) );
		return Finish( BBox.FromPositionAndSize( Vector3.Zero, new Vector3( height, depth, width ) ), $"panel_{height:0.#}", sheet, steel );
	} );

	/// <summary>The head track and floor guide shared by a pair of storefront panels.</summary>
	internal static Model Track( float width, float height ) => Once( "track", width, height, 0, () =>
	{
		var steel = Sheet.Of( "_frame_painted" );
		if ( steel is null ) return null;
		steel.Box( new( 0, 0, height - 2.5f ), new( 7, width, 5 ) );
		steel.Box( new( 0, 0, .25f ), new( 6, width, .5f ) );
		return Finish( BBox.FromPositionAndSize( new Vector3( 0, 0, height * .5f ), new Vector3( 7, width, height ) ), $"track_{width:0.#}", steel );
	} );

	/// <summary>Each storefront pair hangs its track from its first panel.</summary>
	internal static bool TryTrack( string id, out Transform floor, out float width, out float height )
	{
		(width, height) = (132f, 108f);
		var at = id switch
		{
			"downtown.roller004" => new Vector3( -5088f, 6908f, 18f ),
			"downtown.roller006" => new Vector3( -4412f, 6908f, 18f ),
			_ => Vector3.Zero
		};
		floor = new Transform( at, Rotation.FromYaw( 90 ) );
		return at != Vector3.Zero;
	}

	// One slat, bottom to top, as height within the pitch and depth: the seam, the curved face, the flat lap.
	// No face leans past 45 degrees, or the door lighting would light it as the door's top or bottom edge.
	private static readonly (float Up, float Out)[] Profile = { (0, 0), (.1f, 0), (.2f, .5f), (.46f, 1), (.68f, .66f), (.81f, 0), (1, 0) };

	private static void AddSlats( Sheet sheet, float width, float low, int count )
	{
		var half = width * .5f;
		var facing = new Vector2[Profile.Length - 1];
		for ( var i = 0; i < facing.Length; ++i )
		{
			var rise = (Profile[i + 1].Up - Profile[i].Up) * Pitch;
			var step = (Profile[i + 1].Out - Profile[i].Out) * Relief;
			facing[i] = new Vector2( rise, -step ).Normal;
		}
		for ( var slat = 0; slat < count; ++slat )
		foreach ( var side in new[] { 1f, -1f } )
		for ( var i = 0; i < facing.Length; ++i )
		{
			// Round the curved face. Keep the seam and the lap crisp.
			var under = i is > 1 and < 5 ? (facing[i] + facing[i - 1]).Normal : facing[i];
			var over = i is > 0 and < 4 ? (facing[i] + facing[i + 1]).Normal : facing[i];
			float Height( int at ) => (slat + Profile[at].Up) * Pitch;
			// The texture's seam sits two texels below the start of each slat.
			float V( int at ) => (2f - Height( at ) * 8f) / 1024f;
			var (z0, z1) = (low + Height( i ), low + Height( i + 1 ));
			var (x0, x1) = (side * Profile[i].Out * Relief, side * Profile[i + 1].Out * Relief);
			sheet.Quad( new( x0, -half * side, z0 ), new( x0, half * side, z0 ), new( x1, half * side, z1 ), new( x1, -half * side, z1 ),
				new( -half * side / 128f, V( i ) ), new( half * side / 128f, V( i ) ), new( half * side / 128f, V( i + 1 ) ), new( -half * side / 128f, V( i + 1 ) ),
				new Vector3( side * under.x, 0, under.y ), new Vector3( side * over.x, 0, over.y ) );
		}
	}

	private static Model Finish( BBox bounds, string name, params Sheet[] sheets )
	{
		var builder = Model.Builder;
		foreach ( var sheet in sheets ) builder = builder.AddMesh( sheet.Build( bounds ) );
		return builder.WithHullBounds( bounds ).WithViewBounds( bounds ).WithName( "downtown/shutter/" + name ).WithSurface( "metal" ).Create();
	}

	// Two-component texture coordinates on purpose. Reading back a mesh of the engine's own Vertex leaves its
	// coordinates out, and the door lighting reads every leaf back: that is how the slats vanished before.
	private sealed class Sheet
	{
		private readonly Material finish;
		private readonly Func<Vector3, Vector3> turn;
		private readonly List<DowntownDoorLighting.ChartVertex> vertices = new();
		private readonly List<int> indices = new();

		private Sheet( Material finish, Func<Vector3, Vector3> turn ) => (this.finish, this.turn) = (finish, turn);

		internal static Sheet Of( string name, Func<Vector3, Vector3> turn = null )
		{
			var finish = Material.Load( Root + name + ".vmat" );
			return finish is null || finish.IsError ? null : new Sheet( finish, turn ?? (p => p) );
		}

		// Corners run counter-clockwise seen from outside. The first two and the last two may each have their own normal.
		internal void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td,
			Vector3? low = null, Vector3? high = null )
		{
			var (ab, ad) = (b - a, d - a);
			var (sb, sd) = (tb - ta, td - ta);
			var flat = Vector3.Cross( ab, ad ).Normal;
			var scale = 1f / (sb.x * sd.y - sd.x * sb.y);
			var u = ((ab * sd.y - ad * sb.y) * scale).Normal;
			var v = ((ad * sb.x - ab * sd.x) * scale).Normal;
			var sign = Vector3.Dot( Vector3.Cross( u, v ), flat ) < 0 ? -1f : 1f;
			var first = vertices.Count;
			Add( a, ta, low ?? flat );
			Add( b, tb, low ?? flat );
			Add( c, tc, high ?? flat );
			Add( d, td, high ?? flat );
			indices.AddRange( new[] { first, first + 1, first + 2, first, first + 2, first + 3 } );

			void Add( Vector3 p, Vector2 t, Vector3 n )
			{
				var along = turn( u );
				vertices.Add( new DowntownDoorLighting.ChartVertex
				{
					Position = turn( p ), Normal = turn( n ), Tangent = new Vector4( along.x, along.y, along.z, sign ),
					Uv = t, Uv1 = t, Color = new Color32( 255, 255, 255 )
				} );
			}
		}

		// Steel stock: the texture runs along the longest side, at the same scale on every piece.
		internal void Box( Vector3 center, Vector3 size )
		{
			var h = size * .5f;
			var upright = size.z > size.y;
			Face( new( h.x, 0, 0 ), new( 0, h.y, 0 ), new( 0, 0, h.z ) );
			Face( new( -h.x, 0, 0 ), new( 0, -h.y, 0 ), new( 0, 0, h.z ) );
			Face( new( 0, h.y, 0 ), new( -h.x, 0, 0 ), new( 0, 0, h.z ) );
			Face( new( 0, -h.y, 0 ), new( h.x, 0, 0 ), new( 0, 0, h.z ) );
			Face( new( 0, 0, h.z ), new( h.x, 0, 0 ), new( 0, h.y, 0 ) );
			Face( new( 0, 0, -h.z ), new( -h.x, 0, 0 ), new( 0, h.y, 0 ) );

			void Face( Vector3 to, Vector3 right, Vector3 up )
			{
				Vector2 Map( Vector3 p )
				{
					var along = upright ? p.z : p.y;
					var other = MathF.Abs( to.x ) > 0 ? (upright ? p.y + h.y : p.z + h.z) : p.x + h.x;
					// The two ends have no long side. Lay them flat on the same strip.
					if ( upright && to.z != 0 ) (along, other) = (p.y, p.x + h.x);
					if ( !upright && to.y != 0 ) (along, other) = (p.x, p.z + h.z);
					return new( along / 128f, .02f + other / 128f );
				}
				var (a, b, c, d) = (to - right - up, to + right - up, to + right + up, to - right + up);
				Quad( center + a, center + b, center + c, center + d, Map( a ), Map( b ), Map( c ), Map( d ) );
			}
		}

		internal Mesh Build( BBox bounds )
		{
			var mesh = new Mesh( finish );
			mesh.CreateVertexBuffer<DowntownDoorLighting.ChartVertex>( vertices.Count, vertices.ToArray() );
			mesh.CreateIndexBuffer( indices.Count, indices.ToArray().AsSpan() );
			mesh.Bounds = bounds;
			return mesh;
		}
	}
}

internal sealed partial class DowntownDoorPresentation
{
	private GameObject shutterFrame, shutterCurtain, shutterBar;
	private string shutterDoor;
	private Transform shutterFloor;
	private float shutterWidth, shutterHeight;
	private int shutterSlats;
	private bool shutterRolls, shutterTrack;

	/// <summary>Draws a roll-up shutter where the host has it. False when this opening needs its own leaf.</summary>
	private bool UpdateShutter()
	{
		if ( shutterDoor != GameObject.Name )
		{
			RemoveShutter();
			shutterDoor = GameObject.Name;
			(shutterRolls, shutterTrack) = (false, false);
			foreach ( var row in DowntownSlides.Rows )
			{
				if ( shutterDoor != "Downtown door " + row.Id ) continue;
				shutterRolls = DowntownShutter.TryOpening( row, out shutterFloor, out shutterWidth, out shutterHeight );
				shutterTrack = !shutterRolls && DowntownShutter.TryTrack( row.Id, out shutterFloor, out shutterWidth, out shutterHeight );
			}
		}
		if ( !shutterRolls && !shutterTrack ) return false;
		if ( !shutterFrame.IsValid() )
		{
			var frame = shutterRolls ? DowntownShutter.Surround( shutterWidth, shutterHeight ) : DowntownShutter.Track( shutterWidth, shutterHeight );
			if ( frame is null ) return false;
			shutterFrame = ShutterPart( "Shutter frame", frame, DowntownShutter.SteelTint );
		}
		if ( !shutterRolls ) return false;

		// The host shortens the door's box from below, so its height says how far the bar has risen.
		var rise = Math.Clamp( LeafSize.z * (1f - GameObject.WorldScale.z), 0f, shutterHeight - DowntownShutter.Bar );
		var slats = DowntownShutter.Slats( shutterHeight, rise );
		if ( !shutterCurtain.IsValid() || slats != shutterSlats )
		{
			var curtain = DowntownShutter.Curtain( shutterWidth - 1.4f, shutterHeight, slats );
			if ( curtain is null ) return false;
			if ( !shutterCurtain.IsValid() ) shutterCurtain = ShutterPart( "Shutter curtain", curtain, DowntownShutter.SlatTint );
			else
			{
				var renderer = shutterCurtain.GetComponent<DowntownDoorRenderer>();
				renderer.Model = DowntownDoorLighting.Chart( curtain, shutterDoor );
				renderer.ApplyDoorLighting();
			}
			shutterSlats = slats;
		}
		if ( !shutterBar.IsValid() )
		{
			var bar = DowntownShutter.BottomBar( shutterWidth - 6.8f, shutterHeight );
			if ( bar is null ) return false;
			shutterBar = ShutterPart( "Shutter bar", bar, DowntownShutter.SteelTint );
		}
		shutterBar.WorldPosition = shutterFloor.Position + Vector3.Up * rise;
		shutterCurtain.WorldPosition = shutterFloor.Position + Vector3.Up * (rise + DowntownShutter.Bar);
		return true;
	}

	// Fixed to the opening instead of the door, whose own box is squeezed as it opens.
	private GameObject ShutterPart( string name, Model model, Color tint )
	{
		var part = Scene.CreateObject( false );
		part.Name = name;
		part.NetworkMode = NetworkMode.Never;
		part.Flags |= GameObjectFlags.NotSaved;
		part.WorldTransform = shutterFloor;
		var renderer = part.AddComponent<DowntownDoorRenderer>();
		renderer.Door = shutterDoor;
		renderer.Model = DowntownDoorLighting.Chart( model, shutterDoor );
		renderer.Tint = tint;
		part.Enabled = true;
		renderer.ApplyDoorLighting();
		return part;
	}

	private void RemoveShutter()
	{
		foreach ( var part in new[] { shutterFrame, shutterCurtain, shutterBar } )
			if ( part.IsValid() ) part.Destroy();
		shutterFrame = shutterCurtain = shutterBar = null;
		shutterDoor = null;
	}
}
#endif
