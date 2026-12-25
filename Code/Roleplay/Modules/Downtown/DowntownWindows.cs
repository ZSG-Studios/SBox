using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext;

/// <summary>Scene-local window factory. DowntownOverlay owns the exact roots after a successful spawn.</summary>
internal sealed class DowntownWindows : GameObjectSystem<DowntownWindows>
{
	private const string GlassPath = "materials/drn/window/glass.vmat";
	internal const float GlassThickness = .8f;
	private readonly Dictionary<string, (MapInstance Map, DowntownOpening Opening, GameObject Root)> panes = new( StringComparer.Ordinal );
	private bool creating;
	private MapInstance repairMap;
	private TimeSince repairCycle;

#if SANDBOX && !SERVER
	// Glazing beads and interior cards: one model per shape, shared by every pane that fits it. Code cannot free a
	// Model (the engine does, once nothing refers to it), so a shape is forgotten with its last pane.
	private readonly Dictionary<string, (Model Model, int Panes)> shapes = new( StringComparer.Ordinal );

	internal Model Borrow( string key, Func<Model> build )
	{
		var model = shapes.TryGetValue( key, out var shape ) ? shape.Model : build();
		if ( model is not null ) shapes[key] = (model, shape.Panes + 1);
		return model;
	}

	internal void Return( string key )
	{
		if ( !shapes.TryGetValue( key, out var shape ) ) return;
		if ( shape.Panes > 1 ) shapes[key] = (shape.Model, shape.Panes - 1);
		else shapes.Remove( key );
	}

	public override void Dispose()
	{
		shapes.Clear();
		base.Dispose();
	}
#endif

	public DowntownWindows( Scene scene ) : base( scene )
	{
		if ( DowntownHost.MayRun && !scene.IsEditor )
			Listen( Stage.StartUpdate, 0, RepairSweep, "Downtown glass repair" );
	}

	private void RepairSweep()
	{
		var map = LaunchMap( Scene );
		if ( !ReferenceEquals( repairMap, map ) )
		{
			repairMap = map;
			repairCycle = 0;
		}
		if ( map is null || repairCycle < 600f ) return;
		repairCycle = 0;
		foreach ( var glass in Scene.GetAllComponents<DowntownGlass>() )
			glass.RepairOnCycle();
	}

	private static MapInstance LaunchMap( Scene scene )
	{
		if ( !DowntownHost.Active || !Networking.IsHost || Game.IsOnMenu || !scene.IsValid() ||
			scene.IsDestroyed || scene.IsEditor || scene.IsLoading || scene != Game.ActiveScene ) return null;

		MapInstance current = null;
		foreach ( var map in scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || map.Scene != scene || !map.Active || !map.UseMapFromLaunch ) continue;
			if ( current is not null || !map.IsLoaded ||
				!string.Equals( map.MapName, DowntownOpenings.MapId, StringComparison.Ordinal ) ) return null;
			current = map;
		}
		return current;
	}

	internal static bool TryCreate( Scene scene, DowntownOpening opening, out GameObject instance )
	{
		instance = null;
		if ( opening.Kind != DowntownOpeningKind.Window || opening.Hinge != DowntownHinge.None ||
			!DowntownOpenings.TryValidate( DowntownOpenings.All, out _ ) || !DowntownFittingGlass.Rows.Contains( opening ) ) return false;

		var map = LaunchMap( scene );
		if ( map is null || Get( scene ) is not { } factory || factory.creating ) return false;

		// An unload or batch rollback destroys the returned root. Only reuse a surviving exact instance.
		if ( factory.panes.TryGetValue( opening.Id, out var prior ) )
		{
			if ( prior.Root.IsValid() && !prior.Root.IsDestroyed )
			{
				if ( !ReferenceEquals( prior.Map, map ) || prior.Opening != opening || prior.Root.Scene != scene ) return false;
				instance = prior.Root;
				return true;
			}
			factory.panes.Remove( opening.Id );
		}

		bool CurrentMap() => ReferenceEquals( LaunchMap( scene ), map ) && ReferenceEquals( Get( scene ), factory );
		factory.creating = true;
		GameObject root = null;
		try
		{
			if ( !FileSystem.Mounted.FileExists( GlassPath + "_c" ) && !FileSystem.Mounted.FileExists( GlassPath ) ) return false;
			var glass = Material.Load( GlassPath );
			var cube = Model.Cube;
			if ( glass is not { IsError: false } || cube is not { IsError: false } || !CurrentMap() ) return false;

			root = scene.CreateObject( false );
			root.Name = $"Downtown window {opening.Id}";
			root.Flags |= GameObjectFlags.NotSaved;
			root.WorldPosition = opening.Center;
			root.WorldRotation = opening.Rotation;

			// Core models/dev/box.vmdl is centered and 50 units per side. Scale both components once.
			// The fitting places this pane within the map frame.
			const float side = 50f;
			root.WorldScale = new Vector3( GlassThickness, opening.Size.y, opening.Size.z ) / side;
			var renderer = root.AddComponent<ModelRenderer>();
			renderer.Model = cube;
			renderer.MaterialOverride = glass;
#if SANDBOX
			var sash = root.AddComponent<DowntownWindowSash>();
			sash.PaneSize = opening.Size;
#endif
			renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
			var collider = root.AddComponent<BoxCollider>();
			collider.Center = Vector3.Zero;
			collider.Scale = new Vector3( side, side, side );
			root.AddComponent<DowntownGlass>();

			if ( !CurrentMap() || !root.NetworkSpawn( true, null ) || !CurrentMap() ||
				!root.IsValid() || root.IsDestroyed || root.Scene != scene || !renderer.Active || !collider.Active ) return false;

			factory.panes.Add( opening.Id, (map, opening, root) );
			instance = root;
			return true;
		}
		finally
		{
			factory.creating = false;
			if ( instance is null && root.IsValid() && !root.IsDestroyed ) root.Destroy();
		}
	}
}

#if SANDBOX
/// <summary>
/// Client-only glazing beads, glass material and interior card for fitting panes.
/// </summary>
internal sealed class DowntownWindowSash : Component
{
	[Sync] internal Vector3 PaneSize { get; set; }
#if !SERVER
	private bool built;
	private ModelRenderer glazedRenderer;
	private Material glazing;
	private DowntownWindows windows;
	private readonly List<(ModelRenderer Renderer, string Key)> dressing = new();

	protected override void OnDestroy()
	{
		foreach ( var (renderer, key) in dressing )
		{
			if ( renderer.IsValid() ) renderer.Model = null;
			windows?.Return( key );
		}
		dressing.Clear();
		base.OnDestroy();
	}

	// A network refresh from the host puts the factory material back. The bead and card children survive it.
	protected override void OnRefresh()
	{
		base.OnRefresh();
		if ( glazing is not null && glazedRenderer.IsValid() ) glazedRenderer.MaterialOverride = glazing;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( GetComponent<DowntownGlassBreakFeedback>() is null )
			GameObject.AddComponent<DowntownGlassBreakFeedback>().Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
		var size = PaneSize;
		if ( built || !size.IsFinite || size.y < 4 || size.z < 4 || !Scene.IsValid() || Scene.IsLoading ) return;
		var fit = Measure( size );
		// The project glass is also the root's initial material, so late loading keeps a readable pane.
		var shallow = fit.Depth < ShallowVoid;
		var pane = Load( ClearMaterials, ref clearMaterial );
		var room = shallow ? Load( InteriorMaterials, ref interiorMaterial ) : null;
		var frame = Load( FrameMaterials, ref frameMaterial );
		if ( pane is null || frame is null ) return;
		// The host disables the renderer while broken. Include disabled components so
		// late joiners still receive the selected glass material when it is repaired.
		ModelRenderer renderer = null;
		foreach ( var component in GameObject.Components.GetAll() )
			if ( component is ModelRenderer found ) { renderer = found; break; }
		if ( renderer is null ) return;
		windows = DowntownWindows.Get( Scene );
		if ( windows is null ) return;
		// Panes within a twentieth of a unit of each other share a model.
		var edges = $"{fit.Left:0.#}:{fit.Right:0.#}:{fit.Bottom:0.#}:{fit.Top:0.#}";
		// Clear glass is see-through. Keep the factory opaque glass if the backing is unavailable.
		var cardKey = shallow && room is not null
			? $"card:{room.ResourcePath}:{edges}:{fit.Inside:0}:{Math.Clamp( fit.Depth - .4f, .55f, 10f ):0.#}" : null;
		var card = cardKey is null ? null : windows.Borrow( cardKey, () => Card( room, fit ) );
		if ( !shallow || card is not null )
		{
			renderer.MaterialOverride = glazing = pane;
			glazedRenderer = renderer;
		}
		// A separate child stays in the reveal while the pane is broken.
		var beadKey = $"bead:{frame.ResourcePath}:{size.y:0.#}:{size.z:0.#}:{edges}";
		Attach( "Window glazing bead", windows.Borrow( beadKey, () => Bead( frame, size, fit ) ), beadKey );
		if ( card is not null ) Attach( "Window interior", card, cardKey );
		built = true;
	}

	private const float ShallowVoid = 64f;
	// Assets' window glass (6d66ad4): clear over a room or a card (smoked glass turned the card nearly black, D-67), and the
	// opaque reflective glass as the fallback while drn_glass is unavailable, so a pane never shows the void.
	private static readonly string[] ClearMaterials = { "materials/drn/window/glass_clear.vmat", "materials/drn/window/glass.vmat" };
	private static readonly string[] InteriorMaterials = { "materials/drn/window/interior.vmat" };
	private static readonly string[] FrameMaterials = { "materials/drn/window/frame.vmat", "materials/drn/door/jamb_steel.vmat" };
	private static Material frameMaterial;

	// Fill the fitting inset without placing a second full surround over the map's frame.
	// A thinner black gasket laps the glass on both faces. All eight strips share one mesh.
	private static Model Bead( Material material, Vector3 size, Fit fit )
	{
		var vertices = new List<Vertex>( 192 );
		var indices = new List<int>( 288 );
		void Ring( float left, float right, float bottom, float top, float w, float h, float depth, Color32 paint )
		{
			var first = vertices.Count;
			void Rail( float y0, float y1, float z0, float z1 ) =>
				DowntownDoorPresentation.AddBox( vertices, indices, new Vector3( 0, (y0 + y1) / 2, (z0 + z1) / 2 ),
					new Vector3( depth, y1 - y0, z1 - z0 ) );
			Rail( -left, -w, -bottom, top );
			Rail( w, right, -bottom, top );
			Rail( -w, w, -bottom, -h );
			Rail( -w, w, h, top );
			for ( var i = first; i < vertices.Count; ++i )
			{
				var vertex = vertices[i];
				vertex.Color = paint;
				vertices[i] = vertex;
			}
		}
		var w = size.y / 2 - .48f;
		var h = size.z / 2 - .48f;
		// The angled storefront at dxglass208 has staggered jambs up to 3.27 units
		// apart normal to the glass. Two 1.8-unit returns meet across the offset.
		Ring( fit.Left, fit.Right, fit.Bottom, fit.Top, w, h, 3.6f, new Color32( 65, 70, 74 ) );
		Ring( w, w, h, h, w - .28f, h - .28f, 1.24f, new Color32( 23, 25, 26 ) );
		return Build( material, vertices, indices, $"downtown/window_bead_{size.y:0.##}x{size.z:0.##}" );
	}

	/// <summary>One quad across the reveal, facing the street, a little behind the dressing and never past the
	/// measured free space. UVs run 0..1 across the pane (interior.vmat's glow is centred and does not tile).</summary>
	private static Model Card( Material material, Fit fit )
	{
		var s = fit.Inside;
		var x = s * Math.Clamp( fit.Depth - .4f, .55f, 10f );
		var y0 = -fit.Left; var y1 = fit.Right;
		var z0 = -fit.Bottom; var z1 = fit.Top;
		var normal = new Vector3( -s, 0, 0 );
		var tangent = s > 0 ? Vector3.Left : Vector3.Right;
		Vertex V( float y, float z ) => new( new Vector3( x, y, z ), normal, tangent,
			new Vector4( s > 0 ? (y1 - y) / (y1 - y0) : (y - y0) / (y1 - y0), (z1 - z) / (z1 - z0), 0, 0 ) ) { Color = Color32.White };
		var vertices = new List<Vertex> { V( y0, z0 ), V( y1, z0 ), V( y1, z1 ), V( y0, z1 ) };
		// Wind toward the street side (-s along X).
		var indices = s > 0 ? new List<int> { 0, 2, 1, 0, 3, 2 } : new List<int> { 0, 1, 2, 0, 2, 3 };
		return Build( material, vertices, indices, $"downtown/window_interior_{fit.Left + fit.Right:0.#}x{fit.Top + fit.Bottom:0.#}" );
	}
	private static Material clearMaterial, interiorMaterial;

	private void Attach( string name, Model model, string key )
	{
		if ( model is null ) return;
		var child = new GameObject( GameObject, true, name );
		child.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		// Cancel the parent's pane scale. The frame is in map units.
		var scale = WorldScale;
		child.LocalTransform = new global::Transform( Vector3.Zero, Rotation.Identity,
			new Vector3( 1f / scale.x, 1f / scale.y, 1f / scale.z ) );
		var renderer = child.AddComponent<ModelRenderer>();
		renderer.Model = model;
		dressing.Add( (renderer, key) );
	}

	// The first of the paths that exists and loads, cached; null when none does.
	private static Material Load( string[] paths, ref Material cache )
	{
		if ( cache is not null ) return cache;
		// Asset compilation can finish after the first client update. Retry until one loads.
		foreach ( var path in paths )
		{
			try
			{
				if ( !FileSystem.Mounted.FileExists( path + "_c" ) && !FileSystem.Mounted.FileExists( path ) ) continue;
				var candidate = Sandbox.Material.Load( path );
				if ( candidate is { IsError: false } ) return cache = candidate;
			}
			catch ( Exception ) { }
		}
		return null;
	}

	/// <summary>The opening's edges and the wall faces, measured from the map around this pane (local units).</summary>
	/// <summary>Inside is +1 or -1 along local X: the side with less free space (the street side is open).
	/// Depth is the free distance from the glass into that side (1500 when nothing is found).</summary>
	private readonly record struct Fit( float Left, float Right, float Bottom, float Top, float Inside, float Depth );

	private Fit Measure( Vector3 size )
	{
		var pose = new global::Transform( WorldPosition, WorldRotation );
		Vector3 P( float x, float y, float z ) => pose.PointToWorld( new Vector3( x, y, z ) );
		float? Hit( Vector3 from, Vector3 to )
		{
			var tr = Scene.Trace.Ray( from, to ).IgnoreGameObjectHierarchy( GameObject ).IgnoreDynamic().WithoutTags( "trigger" ).Run();
			return tr.Hit && !tr.StartedSolid ? tr.Distance : null;
		}

		// Cap shared edges at the seam, including when a neighbour is shattered or hasn't
		// replicated yet. A nearer map jamb takes precedence over the neighbour.
		float Edge( float half, Vector3 axis, float reach )
		{
			var found = Hit( P( 0, 0, 0 ), pose.PointToWorld( axis * (half + reach) ) );
			var limit = found is float d && d >= half - .5f ? MathF.Max( half, d + .12f ) : float.MaxValue;
			var horizontal = axis.z == 0;
			foreach ( var other in DowntownFittingGlass.Rows )
			{
				var offset = pose.PointToLocal( other.Center );
				if ( MathF.Abs( offset.x ) > .5f || MathF.Abs( Vector3.Dot( WorldRotation.Forward, other.Rotation.Forward ) ) < .99999f ) continue;
				var overlap = horizontal ? (size.z + other.Size.z) / 2 - MathF.Abs( offset.z )
					: (size.y + other.Size.y) / 2 - MathF.Abs( offset.y );
				if ( overlap < 1 ) continue;
				var gap = Vector3.Dot( offset, axis ) - half - (horizontal ? other.Size.y : other.Size.z) / 2;
				if ( gap >= 0 && gap <= 2 * reach ) limit = MathF.Min( limit, half + gap / 2 );
			}
			return limit < float.MaxValue ? limit : half + DowntownFittingGlass.EdgeInset;
		}
		var right = Edge( size.y / 2, Vector3.Left, 6 );
		var left = Edge( size.y / 2, Vector3.Right, 6 );
		var top = Edge( size.z / 2, Vector3.Up, 6 );
		var bottom = Edge( size.z / 2, Vector3.Down, 6 );

		// Free space either side of the glass, averaged over three points across the pane.
		float Free( float dir )
		{
			var sum = 0f;
			foreach ( var y in new[] { 0f, size.y * .3f, -size.y * .3f } )
				sum += Hit( P( 0, y, 0 ), P( dir * 1500, y, 0 ) ) ?? 1500;
			return sum / 3;
		}
		var freeFront = Free( 1 );
		var freeBack = Free( -1 );
		var inside = freeBack <= freeFront ? -1f : 1f;
		return new Fit( left, right, bottom, top, inside, MathF.Min( freeBack, freeFront ) );
	}

	private static Model Build( Material material, List<Vertex> vertices, List<int> indices, string name )
	{
		if ( vertices.Count == 0 ) return null;
		var low = vertices[0].Position;
		var high = low;
		foreach ( var v in vertices )
		{
			low = new Vector3( MathF.Min( low.x, v.Position.x ), MathF.Min( low.y, v.Position.y ), MathF.Min( low.z, v.Position.z ) );
			high = new Vector3( MathF.Max( high.x, v.Position.x ), MathF.Max( high.y, v.Position.y ), MathF.Max( high.z, v.Position.z ) );
		}
		var bounds = new BBox( low, high );
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		return Model.Builder.AddMesh( mesh ).WithViewBounds( bounds ).WithSurface( "metal" )
			.WithName( name ).Create();
	}

#endif
}
#endif
