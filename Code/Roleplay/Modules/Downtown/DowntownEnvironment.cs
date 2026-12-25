#if SANDBOX && !SERVER
using System;
using Sandbox;

namespace DarkRPNext;

/// <summary>One client presentation per active Downtown launch map, including joined clients.</summary>
internal sealed partial class DowntownEnvironment : GameObjectSystem<DowntownEnvironment>
{
	private MapInstance climateMap;
	private Action climateUnload;
	private double lastLightingTime;
	private bool climateDisposed;

	public DowntownEnvironment( Scene scene ) : base( scene )
	{
		if ( !scene.IsEditor && !Application.IsDedicatedServer )
			Listen( Stage.FinishUpdate, 0, UpdateClimate, "Downtown environment" );
	}

	private MapInstance ClimateLaunchMap()
	{
		if ( Game.IsOnMenu || !Scene.IsValid() || Scene.IsDestroyed || Scene.IsEditor || Scene.IsLoading ||
			Scene != Game.ActiveScene || !ReferenceEquals( Current, this ) ) return null;

		MapInstance result = null;
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || !map.Active || map.Scene != Scene || !map.UseMapFromLaunch ) continue;
			if ( result is not null || !map.IsLoaded ||
				!string.Equals( map.MapName, DowntownOpenings.MapId, StringComparison.Ordinal ) ) return null;
			result = map;
		}
		return result;
	}

	partial void ApplyStreetLights( DowntownWeather weather );
	partial void RestoreStreetLights();

	private void UpdateClimate()
	{
		if ( climateDisposed ) return;
		var map = ClimateLaunchMap();
		if ( !ReferenceEquals( climateMap, map ) )
		{
			DetachClimate();
			if ( climateDisposed || map is null || !ReferenceEquals( ClimateLaunchMap(), map ) ) return;

			climateMap = map;
			Action unload = null;
			unload = () =>
			{
				if ( ReferenceEquals( climateUnload, unload ) ) DetachClimate();
			};
			climateUnload = unload;
			map.OnMapUnloaded += unload;
			lastLightingTime = double.NegativeInfinity;
		}
		if ( map is null ) return;

		// Time.NowDouble follows the server-adjusted scene clock. Refresh immediately on rewind.
		var now = Time.NowDouble;
		var weather = DowntownClimate.Sample( now );
		if ( now < lastLightingTime || now >= lastLightingTime + 0.1 )
		{
			lastLightingTime = now;
			ApplySun( weather );
			if ( !ReferenceEquals( climateMap, map ) ) return;
			ApplySky( weather );
			if ( ReferenceEquals( climateMap, map ) ) ApplyStreetLights( weather );
		}
		if ( ReferenceEquals( climateMap, map ) ) ApplyRain( weather );
	}

	private void DetachClimate()
	{
		var map = climateMap;
		if ( map is null ) return;
		var unload = climateUnload;
		climateMap = null;
		climateUnload = null;
		try
		{
			if ( map.IsValid() ) map.OnMapUnloaded -= unload;
		}
		finally
		{
			try { RestoreRain(); }
			finally
			{
				try { RestoreSky(); }
				finally
				{
					try { RestoreStreetLights(); }
					finally { RestoreSun(); }
				}
			}
		}
	}

	public override void Dispose()
	{
		if ( climateDisposed ) return;
		climateDisposed = true;
		try { DetachClimate(); }
		finally { base.Dispose(); }
	}
}
#endif
