#if SANDBOX && !SERVER
using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Props spawned after Downtown's light bake get bounced light only from the map's probe volumes, and where a volume holds no
/// light they draw solid black (the station ambulance, the City Hall mailbox). Vehicles, lot display cars, mailboxes and notice boards
/// skip the probes and take the sun, the ambient colour and the map's cube maps instead.
/// </summary>
internal sealed class DowntownPropLighting : GameObjectSystem<DowntownPropLighting>
{
	private RealTimeSince sinceLook;

	public DowntownPropLighting( Scene scene ) : base( scene )
	{
		if ( !scene.IsEditor && !Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 8, Relight, "Downtown prop lighting" );
	}

	private void Relight()
	{
		if ( sinceLook < 1f ) return;
		sinceLook = 0;
		if ( !Scene.GetAllComponents<MapInstance>().Any( x => string.Equals( x.MapName, DowntownOpenings.MapId, StringComparison.Ordinal ) ) ) return;
		foreach ( var renderer in Scene.GetAllComponents<ModelRenderer>() )
		{
			if ( renderer.Tags.Has( GameManager.StoreLotCarTag ) ) { SkipProbes( renderer ); continue; }
			var model = renderer.Model?.Name;
			if ( model is null || !model.StartsWith( "models/drn/", StringComparison.Ordinal ) ) continue;
			if ( model.StartsWith( "models/drn/comms/", StringComparison.Ordinal ) ) SkipProbes( renderer );
		}
		// Every part of every car, whichever package its model comes from.
		foreach ( var vehicle in Scene.GetAllComponents<FourWheelVehicle>() )
			foreach ( var renderer in vehicle.GameObject.GetComponentsInChildren<ModelRenderer>() ) SkipProbes( renderer );
	}

	// Set every time: the engine works the flag out again when a model or material changes, and until code has set it
	// once, a standard-shader material is probe lit even while the flag reads false.
	private static void SkipProbes( ModelRenderer renderer )
	{
		if ( renderer.SceneObject is { } drawn ) drawn.Flags.NeedsLightProbe = false;
	}
}
#endif
