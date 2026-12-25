#if SANDBOX && !SERVER
using System;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class DowntownEnvironment
{
	private DirectionalLight mapSun;
	private Rotation originalSunRotation;
	private Color originalSunColor;
	private Color originalAmbient;
	private GameObject weatherFogRoot;
	private Fog weatherFog;
	private bool ownsWeatherFog;

	// Unit vector toward the disc. Noon preserves the authored light azimuth.
	// Rotate in one inclined plane throughout the day. The moon is antipodal.
	internal static Vector3 SunDirection( DowntownWeather weather )
	{
		var phase = (weather.Hour - 12f) * (MathF.PI / 12f);
		var arc = weather.Hour is 6f or 18f ? 0f : MathF.Cos( phase );
		const float tilt = 52f * (MathF.PI / 180f);
		var orbit = new Vector3( MathF.Cos( tilt ) * arc, MathF.Sin( phase ), MathF.Sin( tilt ) * arc );
		return orbit.Normal * Rotation.FromYaw( 18.65f );
	}

	private static float HorizonFade( float altitude )
	{
		// Leave a dark interval around the horizon before changing shadow direction.
		var t = Math.Clamp( (altitude - .02f) / .18f, 0f, 1f );
		return t * t * (3f - 2f * t);
	}

	private bool BindSun()
	{
		if ( mapSun.IsValid() && mapSun.Active && mapSun.Scene == Scene ) return true;
		RestoreSun();
		DirectionalLight candidate = null;
		foreach ( var light in Scene.GetAllComponents<DirectionalLight>() )
		{
			if ( !light.IsValid() || !light.Active || light.GameObject.Name != "light_environment" ||
				light.GameObject.GetComponentInParent<MapInstance>() is not { UseMapFromLaunch: true, IsLoaded: true } map ||
				!ReferenceEquals( map, climateMap ) ) continue;
			if ( candidate is not null ) return false;
			candidate = light;
		}
		if ( candidate is null ) return false;

		mapSun = candidate;
		originalSunRotation = candidate.WorldRotation;
		originalSunColor = candidate.LightColor;
		originalAmbient = candidate.SkyColor;

		// Master treats unparented Fog as the scene default. Leave any authored
		// fog alone and never attach effects to a replaceable player camera.
		foreach ( var fog in Scene.GetAllComponents<Fog>() )
			if ( fog.IsValid() && fog.Active ) return true;
		ownsWeatherFog = true;
		return true;
	}

	private void CreateWeatherFog()
	{
		weatherFogRoot = Scene.CreateObject( false );
		weatherFogRoot.Name = "Downtown weather fog";
		weatherFogRoot.NetworkMode = NetworkMode.Never;
		// Hidden also keeps a staff map cleanup from removing it as a leftover effect.
		weatherFogRoot.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.Hidden;
		weatherFog = weatherFogRoot.AddComponent<Fog>();
		weatherFog.ColorSource = FogColorSource.Constant;
		// Height fog is independent of distance on master, even at the camera.
		// Keep the ground layer faint and let it clear above the first storey.
		weatherFog.HeightColorSource = FogColorSource.Constant;
		weatherFog.HeightOffset = -48f;
		weatherFog.HeightGradientLength = 224f;
		weatherFog.HeightExponent = 1.5f;
		weatherFog.SunLightingEnabled = false;
		weatherFog.SkyAffect = .2f;
	}

	private void ApplySun( DowntownWeather weather )
	{
		if ( !BindSun() ) return;
		var day = weather.Daylight;
		var overcast = .6f * weather.Cloud + .25f * weather.Rain;
		var sun = SunDirection( weather );
		var altitude = MathF.Abs( sun.z );
		var strength = HorizonFade( altitude ) * MathF.Sqrt( altitude / MathF.Sin( 52f * (MathF.PI / 180f) ) );
		var warmth = Math.Clamp( 1f - altitude / .5f, 0f, 1f ) * (1f - weather.Cloud);
		var direct = sun.z > 0f
			? Color.Lerp( new Color( 1.65f, 1.55f, 1.37f ), new Color( 1.95f, .82f, .34f ), warmth )
			: new Color( .045f, .06f, .09f );
		var fill = Color.Lerp( new Color( .46f, .57f, .72f ), new Color( .39f, .44f, .51f ), overcast );

		// Light rays travel away from whichever disc is above the horizon.
		// Keep ambient twilight independent of the direct light and all baked settings intact.
		mapSun.WorldRotation = Rotation.LookAt( sun.z > 0f ? -sun : sun, Vector3.Up );
		mapSun.LightColor = (direct * (strength * (1f - overcast))).WithAlpha( originalSunColor.a );
		mapSun.SkyColor = Color.Lerp( originalAmbient, fill, day ).WithAlpha( originalAmbient.a );
		DowntownDoorLighting.SetSky( Scene, fill * day );

		if ( !ownsWeatherFog ) return;
		// Anything else that clears the scene can still take the fog. Put it back on the next refresh.
		if ( !weatherFog.IsValid() )
		{
			if ( weatherFogRoot.IsValid() ) weatherFogRoot.Destroy();
			CreateWeatherFog();
		}
		// Add extinction rates so showers and morning mist shorten visibility
		// smoothly. A clear block in front of the player stays readable in rain.
		var rain = weather.Rain;
		var haze = weather.Fog;
		weatherFog.StartDistance = 1200f - 400f * MathF.Max( rain, haze );
		weatherFog.AttenuationDistance = 1f / (1f / 52000f + haze / 10500f + rain / 15000f);
		weatherFog.MaximumOpacity = .095f + .42f * haze + .17f * rain;
		var air = Color.Lerp( new Color( .045f, .065f, .1f ), fill, day );
		weatherFog.Color = air;

		// Fade the low layer in and out around 06:00, independently of night rain.
		var dawn = Math.Clamp( 1f - MathF.Abs( weather.Hour - 6f ) / 2.5f, 0f, 1f );
		var mist = dawn * dawn * (3f - 2f * dawn) * haze;
		weatherFog.HeightColor = Color.Lerp( air, new Color( .36f, .36f, .4f ), .32f ).WithAlpha( .08f * mist );
		weatherFog.HeightEnabled = mist > 0f;
		if ( !weatherFogRoot.Enabled ) weatherFogRoot.Enabled = true;
	}

	private void RestoreSun()
	{
		if ( mapSun.IsValid() )
		{
			mapSun.WorldRotation = originalSunRotation;
			mapSun.LightColor = originalSunColor;
			mapSun.SkyColor = originalAmbient;
		}
		mapSun = null;
		if ( weatherFogRoot.IsValid() )
		{
			weatherFogRoot.Enabled = false;
			weatherFogRoot.Destroy();
		}
		weatherFogRoot = null;
		weatherFog = null;
		ownsWeatherFog = false;
	}
}
#endif
