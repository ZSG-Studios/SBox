#if SANDBOX && !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class DowntownEnvironment
{
	private readonly List<PointLight> suspendedStreetLights = new();
	private readonly List<SceneObject> streetSleeves = new();
	private bool streetDay;

	private bool IsStreetLight( PointLight light )
	{
		if ( !light.IsValid() || !light.Active || light.Scene != Scene || light.GameObject.Name != "light_omni" ||
			!ReferenceEquals( light.GameObject.Parent, climateMap.GameObject ) || light.Radius != 356f ) return false;
		// Five red-roof house lamps share the street light's color and radius.
		var z = light.WorldPosition.z;
		if ( z is not (>= 142.3f and <= 142.7f or >= 174.3f and <= 174.5f) ) return false;
		var color = light.LightColor;
		return color.r == 12500f && MathF.Abs( color.g - 9852.94f ) < .01f &&
			color.b == 5000f && color.a == 12500f;
	}

	partial void ApplyStreetLights( DowntownWeather weather )
	{
		// Sample the same local solar hour as DowntownClimate, independent of cloud and rain.
		var day = weather.Hour is >= 6f and < 18f;
		if ( day == streetDay ) return;
		if ( !day )
		{
			RestoreStreetLights();
			return;
		}

		// GetAllComponents only returns active components. Snapshot before disabling any,
		// since disabling a PointLight removes it from the scene index.
		streetDay = true;
		foreach ( var light in Scene.GetAllComponents<PointLight>() )
			if ( IsStreetLight( light ) ) suspendedStreetLights.Add( light );

		foreach ( var light in suspendedStreetLights )
			light.Enabled = false;

		if ( suspendedStreetLights.Count == 0 ) return;
		var model = StreetSleeveModel();
		if ( model is null || model.IsError ) return;
		foreach ( var light in suspendedStreetLights )
		{
			var cover = new SceneObject( Scene.SceneWorld, model, new Transform( light.WorldPosition, Rotation.Identity ) );
			streetSleeves.Add( cover );
			cover.Flags.CastShadows = false;
			cover.ColorTint = new Color( .78f, .8f, .81f );
		}
	}

	// Surveyed in world Z around each bulb. Opaque, non-emissive local geometry
	// hides the static mesh's glow without replacing the map's shared material.
	private static Model StreetSleeveModel()
	{
		var material = Material.Load( "materials/dev/primary_white.vmat" );
		if ( material is null || material.IsError ) return null;
		const int sides = 24;
		(float Z, float Radius)[] profile = { (-2.8f, 3.12f), (.1f, 4.55f), (4.1f, 5.8f), (8f, 6.25f) };
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		for ( int i = 0; i < sides; ++i )
		{
			var angle = MathF.Tau * i / sides;
			var radial = new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0 );
			var tangent = Vector3.Cross( Vector3.Up, radial );
			for ( int j = 0; j < profile.Length; ++j )
			{
				var p = profile[j];
				var lo = profile[Math.Max( 0, j - 1 )];
				var hi = profile[Math.Min( profile.Length - 1, j + 1 )];
				var normal = (radial * (hi.Z - lo.Z) - Vector3.Up * (hi.Radius - lo.Radius)).Normal;
				vertices.Add( new Vertex( radial * p.Radius + Vector3.Up * p.Z, normal, tangent, default ) );
				if ( j == 0 ) continue;
				var a = i * profile.Length + j - 1;
				var b = (i + 1) % sides * profile.Length + j - 1;
				indices.AddRange( new[] { a, b, b + 1, a, b + 1, a + 1 } );
			}
		}
		var bounds = new BBox( new Vector3( -6.25f, -6.25f, -2.8f ), new Vector3( 6.25f, 6.25f, 8f ) );
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		return Model.Builder.AddMesh( mesh ).WithViewBounds( bounds ).WithName( "downtown/street_sleeve" ).Create();
	}

	partial void RestoreStreetLights()
	{
		streetDay = false;
		foreach ( var light in suspendedStreetLights )
			if ( light.IsValid() && !light.Enabled ) light.Enabled = true;
		suspendedStreetLights.Clear();
		foreach ( var cover in streetSleeves )
			if ( cover.IsValid() ) cover.Delete();
		streetSleeves.Clear();
	}
}
#endif
