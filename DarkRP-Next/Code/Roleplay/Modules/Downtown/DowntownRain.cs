#if SANDBOX && !SERVER
using System;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class DowntownEnvironment
{
	private const int RainSide = 12, RainCount = RainSide * RainSide, RainBudget = 6;
	private const float RainSpacing = 36f;
	private static readonly string[] RainIgnore = { "trigger", "player" };
	private struct RainColumn
	{
		public int X, Y;
		public float Height, Lamp;
		public Vector3 Bottom;
		public bool Splash;
		public bool Clear;
	}

	private RainColumn[] rainColumns;
	private SceneLineObject rainObject;
	private readonly System.Collections.Generic.List<Vector3> rainLamps = new();
	private int rainCursor;
	private bool rainActive, sampledLamps;

	private void ApplyRain( DowntownWeather weather )
	{
		var camera = Scene.Camera;
		if ( weather.Rain <= .01f || !camera.IsValid() )
		{
			HideRain();
			return;
		}

		var eye = camera.WorldPosition;
		// Recheck the viewer every update, including teleports and moving shelters.
		if ( !RainExposed( eye ) )
		{
			HideRain();
			return;
		}

		if ( !rainObject.IsValid() )
		{
			var material = Material.Load( "materials/default/default_line.vmat" );
			if ( material is null || material.IsError ) return;
			CreateRain( material );
		}

		rainActive = true;
		var left = (int)MathF.Floor( eye.x / RainSpacing ) - RainSide / 2;
		var bottom = (int)MathF.Floor( eye.y / RainSpacing ) - RainSide / 2;
		var now = Time.NowDouble;
		rainObject.Position = eye;
		rainObject.StartLine();
		if ( !streetDay && !sampledLamps )
		{
			sampledLamps = true;
			foreach ( var lamp in Scene.GetAllComponents<PointLight>() )
				if ( IsStreetLight( lamp ) ) rainLamps.Add( lamp.WorldPosition );
		}
		var color = Color.Lerp( new Color( .43f, .52f, .69f ), new Color( .81f, .87f, .94f ), weather.Daylight );
		float gust = (float)Math.Sin( now * .83 ) * .014f;
		var drift = new Vector3( .118f, .036f, 0f ) * weather.Wind;
		var slope = drift + new Vector3( gust, -gust, 0f ) * (.35f * weather.Wind);
		int used = 0;
		for ( int i = 0; i < RainCount; ++i )
		{
			// Stable world cells wrap independently. Never borrow a neighbouring roof result.
			int x = left + (i % RainSide - left % RainSide + RainSide) % RainSide;
			int y = bottom + (i / RainSide - bottom % RainSide + RainSide) % RainSide;
			uint seed = unchecked( (uint)x * 73856093u ^ (uint)y * 19349663u );
			seed = unchecked( (seed ^ (seed >> 16)) * 2654435761u );
			var point = new Vector3( (x + .1f + (seed & 255) / 320f) * RainSpacing,
				(y + .1f + ((seed >> 8) & 255) / 320f) * RainSpacing, eye.z );
			ref var cell = ref rainColumns[i];
			if ( cell.X != x || cell.Y != y || MathF.Abs( cell.Height - eye.z ) > 24f )
				cell.Clear = false;

			// Refresh six paths per frame. The swept volume contains the whole tilted
			// trajectory, including the small offset between drops in one path.
			if ( (i * 37 + RainCount - rainCursor) % RainCount < RainBudget )
			{
				var top = point + Vector3.Up * 144f;
				cell = new RainColumn { X = x, Y = y, Height = eye.z, Clear = RainExposed( top ) };
				if ( cell.Clear )
				{
					var end = point - Vector3.Up * 144f + drift * 288f;
					var floor = Scene.Trace.Sphere( 10f, top, end ).WithoutTags( RainIgnore ).Run();
					cell.Clear = !floor.StartedSolid && floor.EndPosition.z < eye.z + 110f;
					cell.Splash = floor.Hit && floor.Normal.z > .995f;
					cell.Bottom = cell.Splash ? floor.HitPosition : floor.EndPosition;
					cell.Lamp = LampFalloff( point );
				}
			}
			if ( !cell.Clear ) continue;

			float radius = (point - eye).Length;
			if ( radius > 215f || radius < 16f ) continue;
			float fade = Math.Clamp( (215f - radius) / 48f, 0f, 1f ) * MathF.Min( 1f, (radius - 16f) / 26f );
			float width = .042f + radius * .00135f;
			float span = cell.Height + 144f - cell.Bottom.z;
			var tint = Color.Lerp( color, new Color( 1f, .84f, .58f ), cell.Lamp );
			float alpha = fade * (.26f + .33f * weather.Rain) * (1f + .8f * cell.Lamp);
			for ( int drop = 0; drop < 9; ++drop )
			{
				float density = Math.Clamp( weather.Rain * 9f - drop, 0f, 1f );
				if ( density <= 0 ) break;
				seed = unchecked( seed * 1664525u + 1013904223u );
				float speed = 355f + (seed >> 24) * .76f;
				// Anchor time to the impact. Leave a short gap before recycling.
				double distance = now * speed + (seed & 65535) * .006f;
				float travel = (float)(distance % 366.0);
				float height = travel <= 66f ? -travel : 366f - travel;
				if ( height > span ) continue;
				// Change the landing point only between drops, retaining the same seed through impact.
				uint scatter = unchecked( seed + (uint)((distance + 300.0) / 366.0) * 2654435761u );
				var hit = cell.Bottom + new Vector3( ((scatter >> 8) & 255) / 25f - 5.1f, (scatter & 255) / 25f - 5.1f, 0 );
				float opacity = alpha * density * (.60f + ((seed >> 16) & 255) / 650f);
				if ( height <= 0 )
				{
					if ( !cell.Splash || radius > 164f ) continue;
					float t = travel / 66f;
					var center = hit + Vector3.Up * (.10f + 4.8f * t * (1f - t));
					var spread = new Vector3( 1f, (seed & 2) - 1f, 0 ) * (.09f + 1.4f * t);
					var flash = tint.WithAlpha( MathF.Min( 1f, opacity * 1.6f ) * (1f - t) );
					if ( t < .62f )
					{
						var radial = new Vector3( .38f + 2.7f * t, 0, 0 );
						Streak( hit + Vector3.Up * .14f - radial, radial * 2, flash, width * 2.2f );
					}
					Streak( center + spread, new Vector3( .45f, 0, -.55f ), flash, width * 1.7f );
					Streak( center - spread, new Vector3( -.45f, 0, -.55f ), flash, width * 1.5f );
				}
				else
				{
					var head = hit + (Vector3.Up - slope) * height;
					float length = speed * (.012f + .001f * (seed & 7));
					opacity *= MathF.Min( 1f, (span - height) / 18f );
					Streak( head, (Vector3.Up - slope) * length, tint.WithAlpha( opacity ), width );
				}
				++used;
			}
		}
		rainCursor = (rainCursor + RainBudget) % RainCount;
		rainObject.RenderingEnabled = used > 0;
		rainObject.EndLine();
	}

	private void Streak( Vector3 head, Vector3 tail, Color tint, float width )
	{
		// Zero-width ends isolate every streak and splash in one draw.
		rainObject.AddLinePoint( head, Color.Transparent, 0f );
		rainObject.AddLinePoint( head + tail * .08f, tint, width );
		rainObject.AddLinePoint( head + tail * .8f, tint.WithAlpha( tint.a * .35f ), width * .5f );
		rainObject.AddLinePoint( head + tail, Color.Transparent, 0f );
	}

	private float LampFalloff( Vector3 point )
	{
		if ( streetDay ) return 0;
		float nearest = 158f * 158f;
		foreach ( var lamp in rainLamps )
			nearest = MathF.Min( nearest, (point - lamp).LengthSquared );
		return 1f - nearest / (158f * 158f);
	}


	private bool RainExposed( Vector3 point )
	{
		// The Downtown world ceiling at z3328 has the same collision surface as real roofs.
		const float sky = 3324f;
		if ( point.z >= sky ) return false;
		var roof = Scene.Trace.Sphere( 2f, point, point.WithZ( sky ) ).WithoutTags( RainIgnore ).Run();
		return !roof.StartedSolid && (!roof.Hit || roof.HasTag( "sky" ));
	}

	private void CreateRain( Material material )
	{
		rainColumns = new RainColumn[RainCount];
		// Runtime model geometry is cached on first draw. The engine line path
		// uploads the current world points and updates bounds on every EndLine.
		rainObject = new SceneLineObject( Scene.SceneWorld )
		{
			Material = material,
			Face = SceneLineObject.FaceMode.Camera,
			Lighting = false,
			Opaque = false,
			SamplerState = new() { Filter = Sandbox.Rendering.FilterMode.Bilinear }
		};
		rainObject.Flags.CastShadows = false;
		rainObject.Flags.WantsPrePass = false;
		rainObject.Attributes.SetCombo( "D_BLEND", 0 );
		rainObject.Attributes.Set( "g_DepthFeather", 0f );
	}

	private void HideRain()
	{
		if ( !rainActive ) return;
		rainActive = false;
		rainLamps.Clear();
		sampledLamps = false;
		if ( rainObject.IsValid() ) rainObject.RenderingEnabled = false;
		Array.Clear( rainColumns, 0, RainCount );
	}

	private void RestoreRain()
	{
		if ( rainObject.IsValid() )
		{
			rainObject.Clear();
			rainObject.Delete();
		}
		rainObject = null;
		rainColumns = null;
		rainCursor = 0;
		rainActive = false;
		rainLamps.Clear();
		sampledLamps = false;
	}
}
#endif
