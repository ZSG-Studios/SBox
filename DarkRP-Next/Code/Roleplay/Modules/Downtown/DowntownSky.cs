#if SANDBOX && !SERVER
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class DowntownEnvironment
{
	private const string ClimateSkyPath = "materials/drn/sky/downtown_sky.vmat";
	private SkyBox2D climateSky;
	private Material originalSkyMaterial;
	private Material climateSkyMaterial;

	private readonly List<Component> suspendedSkyLayers = new();
	private bool skyLayersChecked;

	private void ApplySky( DowntownWeather weather )
	{
		try
		{
			UpdateClimateSky( weather );
		}
		catch
		{
			RestoreSky();
			throw;
		}
	}

	private void UpdateClimateSky( DowntownWeather weather )
	{
		if ( !climateSky.IsValid() || !climateSky.Active || climateSky.Scene != Scene ||
			!ReferenceEquals( climateSky.SkyMaterial, climateSkyMaterial ) ||
			climateSkyMaterial is not { IsValid: true, IsError: false } )
		{
			RestoreSky();
			// A joining client holds two copies of the map's sky objects: the engine sends them in the
			// join snapshot and also rebuilds them from the map file. Drive one and suspend the rest below.
			SkyBox2D target = null;
			foreach ( var sky in Scene.GetAllComponents<SkyBox2D>() )
			{
				if ( !IsMapSky( sky ) ||
					sky.SkyMaterial?.ResourcePath != "maps/downtown/materials/christmas/christmas_night_sky.vmat" ) continue;
				target = sky;
				break;
			}

			if ( target is null || target.SkyMaterial is not { IsValid: true, IsError: false } original ) return;
			var template = Material.Load( ClimateSkyPath );
			if ( template is not { IsValid: true, IsError: false } ) return;
			var copy = template.CreateCopy();
			if ( copy is null ) return;

			// SkyBox2D also reads this key for the map's existing indirect probe.
			if ( target.SkyTexture is { } cube && !copy.Set( "g_tSkyTexture", cube ) )
			{
				copy.ReleaseCopy();
				return;
			}

			climateSky = target;
			originalSkyMaterial = original;
			climateSkyMaterial = copy;
			target.SkyMaterial = copy;
			if ( !ReferenceEquals( target.SkyMaterial, copy ) )
			{
				RestoreSky();
				return;
			}
		}

		var source = SunDirection( weather );
		if ( !climateSkyMaterial.Set( "g_vDrnLight", new Vector4( source.x, source.y, source.z, 0 ) ) ||
			!climateSkyMaterial.Set( "g_vDrnAir", new Vector4( weather.Daylight, weather.Cloud, weather.Rain, weather.Fog ) ) ||
			!climateSkyMaterial.Set( "g_vDrnClock", new Vector4( weather.Hour, weather.Wind, 0, 0 ) ) )
		{
			RestoreSky();
			return;
		}

		// The map's child world draws its own Christmas sky instead of the parent sky.
		// Only suspend it, and any second copy of the sky, after a successful bind. Do not toggle on weather ticks.
		if ( skyLayersChecked || !climateMap.IsValid() ) return;
		skyLayersChecked = true;
		foreach ( var sky in Scene.GetAllComponents<SkyBox2D>() )
			if ( !ReferenceEquals( sky, climateSky ) && IsMapSky( sky ) ) suspendedSkyLayers.Add( sky );
		foreach ( var layer in Scene.GetAllComponents<MapSkybox3D>() )
			if ( layer.IsValid() && layer.Active && layer.GameObject.Name == "skybox_reference" &&
				ReferenceEquals( layer.GameObject.GetComponentInParent<MapInstance>(), climateMap ) ) suspendedSkyLayers.Add( layer );

		// Disabling removes a component from the scene index, so finish both scans first.
		foreach ( var layer in suspendedSkyLayers )
			layer.Enabled = false;
	}

	private bool IsMapSky( SkyBox2D sky )
	{
		if ( !sky.IsValid() || !sky.Active || !climateMap.IsValid() ||
			!ReferenceEquals( sky.GameObject.GetComponentInParent<MapInstance>(), climateMap ) ) return false;
		var name = sky.GameObject.Name;
		return name == "env_sky" || name.StartsWith( "env_sky <", System.StringComparison.Ordinal ) &&
			name.EndsWith( ">", System.StringComparison.Ordinal );
	}

	private void RestoreSky()
	{
		// DetachClimate clears climateMap before this callback. Restore the captured instances only.
		skyLayersChecked = false;
		try
		{
			if ( climateSky.IsValid() && ReferenceEquals( climateSky.SkyMaterial, climateSkyMaterial ) &&
				originalSkyMaterial is { IsValid: true } )
				climateSky.SkyMaterial = originalSkyMaterial;
		}
		finally
		{
			var copy = climateSkyMaterial;
			climateSkyMaterial = null;
			originalSkyMaterial = null;
			climateSky = null;
			try
			{
				foreach ( var layer in suspendedSkyLayers )
					if ( layer.IsValid() && !layer.Enabled && !layer.GameObject.IsDestroyed && layer.Scene == Scene )
						layer.Enabled = true;
			}
			finally
			{
				suspendedSkyLayers.Clear();
				copy?.ReleaseCopy();
			}
		}
	}
}
#endif
