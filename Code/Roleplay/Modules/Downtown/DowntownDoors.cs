using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>Dedicated-host factory for SDK-verified Downtown door openings.</summary>
internal static class DowntownDoors
{
	private const int SwingSteps = 18;
	private sealed record Instance( DowntownOpening Opening, GameObject Root );
	private static readonly Dictionary<(Scene Scene, string Id), Instance> Instances = new();

	internal static bool TryCreate( Scene scene, DowntownOpening opening, out GameObject instance )
	{
		instance = null;
		if ( !CurrentHostScene( scene ) || opening.Kind != DowntownOpeningKind.Door ||
			opening.Hinge is not (DowntownHinge.Left or DowntownHinge.Right) ||
			!DowntownOpenings.TryValidate( DowntownOpenings.Surveyed, out _ ) || !AuthoredOpening( opening ) ) return false;

		var key = (scene, opening.Id);
		if ( Instances.TryGetValue( key, out var previous ) )
		{
			if ( previous.Opening == opening && CurrentInstance( previous.Root, scene ) )
			{
				instance = previous.Root;
				return true;
			}

			Instances.Remove( key );
			if ( previous.Root.IsValid() ) previous.Root.Destroy();
		}

		GameObject root = null;
		try
		{
			// Each validated row is one finished leaf, including either half of a pair.
			var closed = new Transform( opening.Center, opening.Rotation );
			var right = opening.Hinge == DowntownHinge.Right;
			var swing = ClearSwing( scene, opening, closed, right ? -1f : 1f, out var pivot );

			root = scene.CreateObject( false );
			root.Name = swing.HasValue ? $"Downtown door {opening.Id}" : $"Downtown blocked door {opening.Id}";
			root.Flags |= GameObjectFlags.NotSaved;
			root.WorldTransform = closed;

			// Preserve the SDK row index even when map geometry blocks both swing directions.
			// The tracked inert root has no collider, pressable or visible surface.
			if ( !swing.HasValue )
			{
				if ( !CurrentHostScene( scene ) || !root.NetworkSpawn( true, null ) || !CurrentInstance( root, scene ) )
					return false;
				Instances[key] = new Instance( opening, root );
				instance = root;
				return true;
			}

			var collider = root.AddComponent<BoxCollider>();
			collider.Center = Vector3.Zero;
			collider.Scale = opening.Size;
			collider.Static = true;

			var presentation = root.AddComponent<DowntownDoorPresentation>();
#if SANDBOX
			presentation.Glazed = opening.Id is "downtown.single132" or "downtown.single148" or "downtown.single154";
#endif
			presentation.Configure( opening.Size, right, opening.Style == DowntownDoorStyle.Metal );

			// A door in a downtown building is a property door: Property binds it by this key after the batch installs.
			string group = null;
			if ( DowntownBuildings.TryFind( opening.Id, out var building ) )
			{
				group = building.GroupId;
				root.AddComponent<PropertyDoorMarker>().DoorKey = DowntownBuildings.DoorKey( opening.Id );
			}

			var door = root.AddComponent<DowntownDoor>();
			door.Configure( closed, pivot, swing.Value, group, DowntownCustody.CellDoors.Contains( opening.Id ),
				DowntownCity.Doors.Contains( opening.Id ) );

			if ( !CurrentHostScene( scene ) || !root.NetworkSpawn( true, null ) ||
				!CurrentInstance( root, scene ) || !door.IsValid() || !collider.IsValid() || !presentation.IsValid() )
				return false;

			Instances[key] = new Instance( opening, root );
			instance = root;
			return true;
		}
		catch
		{
			return false;
		}
		finally
		{
			if ( instance is null && root.IsValid() ) root.Destroy();
		}
	}

	private static float? ClearSwing( Scene scene, DowntownOpening opening, Transform closed, float side, out Vector3 pivot )
	{
		// Opposite hinges prefer the same world swing side for aligned leaves.
		var box = BBox.FromPositionAndSize( Vector3.Zero, opening.Size );
		pivot = default;
		foreach ( var angle in DowntownFit.AllowedTurns( opening ) )
		{
			// The pin sits on the face this direction swings toward (DowntownFit.Pivot).
			pivot = DowntownFit.Pivot( closed, opening, side, angle );
			var clear = true;
			for ( var step = 1; step <= SwingSteps; ++step )
			{
				var rotation = Rotation.FromAxis( closed.Rotation.Up, angle * step / SwingSteps );
				var sample = closed.RotateAround( pivot, rotation );
				var hit = scene.Trace.Box( box, sample.Position, sample.Position ).Rotated( sample.Rotation )
					.IgnoreDynamic().WithoutTags( "trigger" ).Run();
				if ( !hit.Hit && !hit.StartedSolid ) continue;
				clear = false;
				break;
			}
			if ( clear ) return angle;
		}
		return null;
	}

	private static bool CurrentHostScene( Scene scene ) =>
		DowntownHost.Active && Networking.IsHost && !Game.IsOnMenu && scene.IsValid() &&
		!scene.IsDestroyed && !scene.IsEditor && !scene.IsLoading && scene == Game.ActiveScene;

	private static bool CurrentInstance( GameObject root, Scene scene ) =>
		CurrentHostScene( scene ) && root.IsValid() && !root.IsDestroyed && root.Active && root.Scene == scene;

	private static bool AuthoredOpening( DowntownOpening opening )
	{
		foreach ( var authored in DowntownOpenings.Surveyed )
			if ( authored == opening ) return true;
		foreach ( var pair in DowntownFit.MeasuredPairs )
			if ( pair.Leaf( true ) == opening || pair.Leaf( false ) == opening ) return true;
		foreach ( var site in DowntownFit.MeasuredSingles )
			if ( site == opening ) return true;
		foreach ( var cell in DowntownFit.Cells )
			if ( cell == opening ) return true;
		foreach ( var single in DowntownOpenings.InsetSingles )
			if ( single == opening ) return true;
		foreach ( var frame in DowntownDoubleFrameCandidates.InsetPairs )
			if ( DowntownDoubleFrameCandidates.Closed( frame, frame.Left ) == opening ||
				DowntownDoubleFrameCandidates.Closed( frame, frame.Right ) == opening ) return true;
		return false;
	}
}

#if !SERVER
internal static class DowntownDoorModels
{
	// Mounted fallback for slow or unavailable public packages. A hinge-origin leaf
	// extends towards -Y. Mirroring turns the entire scaled child about its centre.
	private const string Root = "models/props/trim_sheets/doors/";
	private static readonly string[] Wood = { "wooden_doors/wooden_door_01c", "wooden_doors/wooden_door_01a", "wooden_doors/wooden_door_01d" };
	private static readonly string[] Steel = { "metal_doors/metal_door_01a", "metal_doors/metal_door_04b" };

#if SANDBOX
	// One request per public asset, shared by every visible leaf. Keep the local
	// mesh on screen while the package mounts, including on offline clients.
	private static readonly Dictionary<string, Model> fetched = new();
	internal static Model Fetch( string id )
	{
		if ( fetched.TryGetValue( id, out var cached ) ) return cached;
		fetched.Add( id, null );
		_ = LoadAsset( id );
		return null;
	}

	private static async System.Threading.Tasks.Task LoadAsset( string id )
	{
		try
		{
			var model = await Cloud.Load<Model>( id );
			if ( !model.IsValid() || model.IsError ) return;
			var box = model.Bounds;
			if ( !box.Center.IsFinite || !box.Size.IsFinite ) return;
			if ( id == "facepunch.door_handle_a" )
			{
				if ( box.Size.Distance( new Vector3( 8.45f, 2.72f, 2.96f ) ) > .1f ) return;
			}
			else if ( box.Size.Distance( new Vector3( 2, 48, 108 ) ) > .1f ||
				box.Center.Distance( new Vector3( id.EndsWith( "01c" ) ? 1 : 0, -23, 54 ) ) > .1f ) return;
			fetched[id] = model;
		}
		catch ( Exception )
		{
			Log.Warning( $"Downtown model {id} unavailable. Keeping the local presentation." );
		}
	}
#endif

	internal static Model Find( bool steel )
	{
		foreach ( var leaf in steel ? Steel : Wood )
		{
			try
			{
				var file = Root + leaf + ".vmdl";
				if ( !FileSystem.Mounted.FileExists( file + "_c" ) ) continue;
				if ( leaf == "metal_doors/metal_door_04b" && !FileSystem.Mounted.FileExists(
					"materials/trimsheets/metal/metal_trim_02_color_tga_a7db2101.generated.vtex_c" ) ) continue;
				var model = Model.Load( file );
				if ( !model.IsValid() || model.IsError ) continue;
				var box = model.Bounds;
				if ( !box.Center.IsFinite || !box.Size.IsFinite ||
					box.Size.Distance( new Vector3( 2, 48, 108 ) ) > 0.1f ||
					box.Center.Distance( new Vector3( leaf.EndsWith( "01c" ) ? 1 : 0, -23, 54 ) ) > 0.1f ) continue;
				return model;
			}
			catch ( Exception ) { continue; }
		}
		return null;
	}
}
#endif

/// <summary>One client-local, nonblocking presentation for a networked door root.</summary>
internal sealed class DowntownDoorPresentation : Component
{
#if SANDBOX
	[Sync] internal bool Glazed { get; set; }
#if !SERVER
	private Model lastLeaf;
	private Model lastHandle;
	private readonly List<(GameObject Grip, Rotation Neutral)> levers = new();
	private TimeSince turned = 1f;
	private bool turning;
	internal void Turn()
	{
		turned = 0;
		turning = true;
	}
#endif
#endif
	[Sync] internal bool Steel { get; private set; }
	[Sync] internal bool RightHinged { get; private set; }
	[Sync] internal Vector3 LeafSize { get; private set; }

#if !SERVER
	private const string FallbackModel = "models/dev/box.vmdl";
	// Every leaf leaves 1.5 units at each jamb. The hinge pin sits on the swing face at the leaf's hinge edge
	// (DowntownFit.Pivot), so the drawn leaf may cover that clearance right up to the jamb without its corner
	// crossing the jamb line while it turns: no frame-side gap. .05 is left to keep the faces from fighting.
	// The latch side stops at 1.4, leaving .2 between the two faces of a pair.
	private const float HingeReach = 1.45f;
	private const float LatchReach = 1.4f;
	private static readonly Dictionary<(Vector3, bool), Model> Models = new();
	private static readonly HashSet<(Vector3, bool)> FailedModels = new();
	private GameObject visual;
	private bool hasTrim;
	private Vector3 meshCenter;
	private Vector3 meshScale;
	private bool mirrored;
	private bool attempted;
	private (Vector3, bool) lastShape;
#endif

	internal void Configure( Vector3 leafSize, bool rightHinged, bool steel )
	{
		Steel = steel;
		RightHinged = rightHinged;
		LeafSize = leafSize;
	}

	protected override void OnStart()
	{
		base.OnStart();
#if !SERVER
		EnsureVisual();
#endif
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
#if !SERVER
		EnsureVisual();
#if SANDBOX
		if ( !turning ) return;
		turning = turned < .38f;
		var angle = -30f * MathF.Sin( Math.Clamp( turned / .38f, 0f, 1f ) * MathF.PI );
		foreach ( var lever in levers )
			if ( lever.Grip.IsValid() ) lever.Grip.LocalRotation = Rotation.FromAxis( Vector3.Forward, angle ) * lever.Neutral;
#endif
#endif
	}

#if !SERVER
	private global::Transform TrimTransform()
	{
		var turn = mirrored ? Rotation.FromYaw( 180f ) : Rotation.Identity;
		var offset = new global::Transform( Vector3.Zero, turn ).PointToWorld( -meshCenter * meshScale );
		return new global::Transform( offset, turn, meshScale );
	}

	private void EnsureVisual()
	{
		// A late style or dimension update must invalidate only this leaf's rendered copy.
		var shape = (LeafSize, Steel);
		var changed = lastShape != shape;
		Model preferred = null;
#if SANDBOX
		if ( LeafSize.z != 95 ) preferred = DowntownDoorModels.Fetch( Steel ? "facepunch.metal_door_01a" :
			Glazed ? "facepunch.wooden_door_01a" : "facepunch.wooden_door_01c" );
		var handle = DowntownDoorModels.Fetch( "facepunch.door_handle_a" );
		changed |= lastLeaf != preferred || lastHandle != handle;
		lastLeaf = preferred;
		lastHandle = handle;
#endif
		if ( changed )
		{
			#if SANDBOX
			levers.Clear();
#endif
			if ( visual.IsValid() ) visual.Destroy();
			visual = null;
			attempted = false;
			lastShape = shape;
		}
		// Both faces share a mesh. Turn only the local trim, including on late hinge sync.
		if ( visual.IsValid() )
		{
			if ( hasTrim && mirrored != RightHinged )
			{
				mirrored = RightHinged;
				visual.LocalTransform = TrimTransform();
			}
			return;
		}
		if ( attempted || !LeafSize.IsFinite ||
			LeafSize.x <= 0f || LeafSize.y <= 0f || LeafSize.z <= 0f )
			return;
		attempted = true;

		meshScale = new Vector3( 1, 1, 1 );
		meshCenter = Vector3.Zero;
		Model model = LeafSize.z == 95 ? null : preferred ?? DowntownDoorModels.Find( Steel );
		if ( model is not null )
		{
			meshCenter = model.Bounds.Center;
			var size = model.Bounds.Size;
			var finish = LeafSize;
#if SANDBOX
			// Extend the render surface over the sweep clearance (see HingeReach).
			finish += new Vector3( 0, HingeReach + LatchReach, .9f );
			meshCenter += new Vector3( 0, (LatchReach - HingeReach) * 0.5f * size.y / finish.y, 0 );
#endif
			meshScale = new Vector3( finish.x / size.x, finish.y / size.y, finish.z / size.z );
		}
		var mounted = model is not null;
		if ( model is null && !FailedModels.Contains( shape ) && !Models.TryGetValue( shape, out model ) )
		{
			try
			{
				model = CreateDoorModel( LeafSize + new Vector3( 0, HingeReach + LatchReach, 0 ), Steel );
			}
			catch
			{
				model = null;
			}

			if ( model is null ) FailedModels.Add( shape );
			else Models[shape] = model;
		}
		// The generated leaf is built at the finished width. Centre it the same way.
		if ( !mounted && model is not null ) meshCenter = new Vector3( 0, (LatchReach - HingeReach) * 0.5f, 0 );

		hasTrim = model is not null;
		mirrored = RightHinged;
		var localTransform = TrimTransform();
		if ( model is null )
		{
			try
			{
				model = Model.Load( FallbackModel );
				var modelSize = model?.Bounds.Size ?? default;
				if ( model is null || !modelSize.IsFinite || modelSize.x <= 0f || modelSize.y <= 0f || modelSize.z <= 0f )
					return;
				var scale = new Vector3( LeafSize.x / modelSize.x, LeafSize.y / modelSize.y, LeafSize.z / modelSize.z );
				localTransform = new global::Transform( -model.Bounds.Center * scale, Rotation.Identity, scale );
			}
			catch
			{
				return;
			}
		}

		try
		{
			visual = new GameObject( GameObject, true, "Door presentation" );
			visual.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			visual.LocalTransform = localTransform;
			var renderer = visual.AddComponent<ModelRenderer>();
			renderer.Model = model;
#if SANDBOX
			if ( renderer.SceneObject is { } obj ) obj.Batchable = false;
			if ( preferred is not null && handle is not null )
			{
				foreach ( var side in new[] { -1f, 1f } )
				{
					var grip = new GameObject( visual, true, "Door handle" );
					grip.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
					var rest = Rotation.LookAt( Vector3.Left, Vector3.Forward * side );
					grip.LocalTransform = new global::Transform( meshCenter + new Vector3( side, -19, -11 ),
						rest, new Vector3( .82f, .82f, .82f ) );
					grip.AddComponent<ModelRenderer>().Model = handle;
					levers.Add( (grip, rest) );
				}
			}
#endif
			renderer.Tint = hasTrim ? new Color( 1f, 1f, 1f ) : Steel ? new Color( .28f, .32f, .36f ) : new Color( .42f, .25f, .13f );
		}
		catch
		{
			if ( visual.IsValid() ) visual.Destroy();
			visual = null;
		}
	}

	private static Model CreateDoorModel( Vector3 size, bool steel )
	{
		// The material reads the baked vertex palette. No networked trim, secondary physics or map textures.
		var material = Material.Load( "materials/dev/primary_white_vertexcolor.vmat" );
		if ( material is null || material.IsError ) return null;
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		void Paint( int start, Color32 paint )
		{
			for ( var i = start; i < vertices.Count; i++ )
			{
				var v = vertices[i];
				v.Color = paint;
				vertices[i] = v;
			}
		}
		void Block( float x, float y, float z, float depth, float width, float height, Color32 paint )
		{
			var start = vertices.Count;
			AddBox( vertices, indices, new Vector3( x, y, z ), new Vector3( depth, width, height ) );
			Paint( start, paint );
		}
		var shadow = new Color32( 40, 37, 34 );
		var baseColor = steel ? new Color32( 78, 92, 98 ) : new Color32( 124, 80, 51 );
		var trim = steel ? new Color32( 99, 113, 119 ) : new Color32( 155, 104, 66 );
		var metal = steel ? new Color32( 182, 190, 192 ) : new Color32( 188, 148, 80 );
		var w = size.y;
		var h = size.z;
		if ( h == 95 )
		{
			foreach ( var edge in new[] { -1, 1 } )
			{
				Block( 0, edge * (w / 2 - 1), 0, 2, 4, h + .8f, trim );
				Block( 0, 0, edge * (h / 2 - 2), 2, w - 6, 4.8f, trim );
			}
			for ( var i = -7; i <= 7; i++ )
				Block( 0, i * 5.5f, 0, 1.35f, 1.35f, h - 8, baseColor );
			Block( 0, 0, -4, 1.8f, w - 6, 3, trim );
			Block( 0, -w / 2 + 5, -4, 2.8f, 7, 10, shadow );
			foreach ( var side in new[] { -1, 1 } )
				Block( side * 1.5f, -w / 2 + 5, -4, .3f, 4, 6, metal );
		}
		else
		{
		Block( 0, 0, 0, size.x, w, h, baseColor );
		foreach ( var side in new[] { -1f, 1f } )
		{
			void Face( float y, float z, float inset, float depth, float width, float height, Color32 paint )
				=> Block( side * (size.x / 2 + inset + depth / 2), y, z, depth, width, height, paint );

			if ( steel )
			{
				// A pressed steel utility leaf with a recessed vent and stainless kick plate.
				Face( 0, -h * .421f, 0, .09f, w - 3, h * .125f, metal );
				Face( 0, h * .235f, 0, .12f, w * .61f, 17, trim );
				Face( 0, h * .235f, .12f, .04f, w * .61f - 1.6f, 15.4f, shadow );
				for ( var i = -4; i <= 4; i++ )
					Face( 0, h * .235f + i * 1.65f, .16f, .33f, w * .61f - 2, 1.15f, trim );
				foreach ( var end in new[] { -1, 1 } )
					Face( end * (w / 2 - .68f), 0, 0, .09f, .52f, h - 1, trim );
			}
			else
			{
				// Two tall upper fields and four smaller panels with stepped mouldings.
				foreach ( var column in new[] { -1f, 1f } )
				foreach ( var row in new[] { (z: .245f, height: .38f), (z: -.104f, height: .209f), (z: -.338f, height: .158f) } )
				{
					var y = column * w * .197f;
					var z = h * row.z;
					var width = w * .322f;
					var height = h * row.height;
					Face( y, z, 0, .14f, width, height, trim );
					Face( y, z, .14f, .045f, width - 1, height - 1, new Color32( 76, 45, 29 ) );
					Face( y, z, .185f, .11f, width - 2, height - 2, new Color32( 143, 90, 54 ) );
					Face( y, z, .295f, .13f, width - 3.4f, height - 3.4f, baseColor );
				}
			}

			// Hardware is mirrored as one unit when the hinge is on the opposite jamb.
			var latch = -w / 2 + 3.35f;
			var grip = 46f - h / 2;
			Face( latch, grip - 1, 0, .16f, 2.8f, 8, shadow );
			Face( latch, grip - 1, .16f, .1f, 2.42f, 7.6f, metal );
			Face( latch, grip - 3.2f, .26f, .15f, .33f, 1.22f, shadow );
			Face( latch, grip, .26f, 1.52f, 1.25f, 1.25f, metal );
			Face( latch + 2.55f, grip, 1.78f, .95f, 6.35f, 1.16f, metal );
			Face( latch + 5.3f, grip, 1.08f, .7f, .85f, 1.16f, metal );
			foreach ( var z in new[] { -h * .28f, h * .28f } )
				Face( w / 2 - .67f, z, 0, .36f, 1.25f, 6, shadow );
		}
		}
		var bounds = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( size.x + 5.5f, w + 2, h + 1 ) );
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		var surface = steel ? "metal" : "wood";
		return Model.Builder.AddMesh( mesh ).WithHullBounds( bounds ).WithViewBounds( bounds )
			.WithName( $"downtown/door_{surface}_{size.x:0.##}x{w:0.##}x{h:0.##}" )
			.WithSurface( surface ).Create();
	}


	internal static void AddBox( List<Vertex> vertices, List<int> indices, Vector3 center, Vector3 size )
	{
		var half = size * 0.5f;
		AddFace( vertices, indices, center, new Vector3( half.x, -half.y, -half.z ),
			new Vector3( half.x, half.y, -half.z ), new Vector3( half.x, half.y, half.z ),
			new Vector3( half.x, -half.y, half.z ), new Vector3( 1, 0, 0 ), new Vector3( 0, 1, 0 ) );
		AddFace( vertices, indices, center, new Vector3( -half.x, half.y, -half.z ),
			new Vector3( -half.x, -half.y, -half.z ), new Vector3( -half.x, -half.y, half.z ),
			new Vector3( -half.x, half.y, half.z ), new Vector3( -1, 0, 0 ), new Vector3( 0, -1, 0 ) );
		AddFace( vertices, indices, center, new Vector3( -half.x, half.y, -half.z ),
			new Vector3( -half.x, half.y, half.z ), new Vector3( half.x, half.y, half.z ),
			new Vector3( half.x, half.y, -half.z ), new Vector3( 0, 1, 0 ), new Vector3( 0, 0, 1 ) );
		AddFace( vertices, indices, center, new Vector3( half.x, -half.y, -half.z ),
			new Vector3( half.x, -half.y, half.z ), new Vector3( -half.x, -half.y, half.z ),
			new Vector3( -half.x, -half.y, -half.z ), new Vector3( 0, -1, 0 ), new Vector3( 0, 0, 1 ) );
		AddFace( vertices, indices, center, new Vector3( -half.x, -half.y, half.z ),
			new Vector3( half.x, -half.y, half.z ), new Vector3( half.x, half.y, half.z ),
			new Vector3( -half.x, half.y, half.z ), new Vector3( 0, 0, 1 ), new Vector3( 1, 0, 0 ) );
		AddFace( vertices, indices, center, new Vector3( -half.x, half.y, -half.z ),
			new Vector3( half.x, half.y, -half.z ), new Vector3( half.x, -half.y, -half.z ),
			new Vector3( -half.x, -half.y, -half.z ), new Vector3( 0, 0, -1 ), new Vector3( 1, 0, 0 ) );
	}

	private static void AddFace( List<Vertex> vertices, List<int> indices, Vector3 center,
		Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector3 tangent )
	{
		var start = vertices.Count;
		vertices.Add( new Vertex( center + a, normal, tangent, new Vector4( 0, 0, 0, 0 ) ) );
		vertices.Add( new Vertex( center + b, normal, tangent, new Vector4( 1, 0, 0, 0 ) ) );
		vertices.Add( new Vertex( center + c, normal, tangent, new Vector4( 1, 1, 0, 0 ) ) );
		vertices.Add( new Vertex( center + d, normal, tangent, new Vector4( 0, 1, 0, 0 ) ) );
		indices.Add( start );
		indices.Add( start + 1 );
		indices.Add( start + 2 );
		indices.Add( start );
		indices.Add( start + 2 );
		indices.Add( start + 3 );
	}
#endif
}

/// <summary>
/// Sole player-facing press path for one clear Downtown door. A door in a downtown building (DowntownBuildings) is a
/// property door: it carries a PropertyDoorMarker, and Property decides on the host who may open it while it is locked
/// and who may lock it (DrnPropertyDoors). Every other door is public: anyone opens it, nobody locks it.
/// </summary>
internal sealed partial class DowntownDoor : Component, Component.IPressable
{
	private const float TravelSeconds = 0.6f;
	private Transform closed;
	private Vector3 pivot;
	private float openAngle;
	private TimeSince travel;
	private bool opening;
	// Host only: the property group this door belongs to, or null for a public door.
	private string groupId;
	// Host only: a city-locked door (custody cells). It never opens and keys never change it.
	private bool sealedShut;
	// Host only: a city-owned door, shut to all but police on duty and the Mayor during a city-door lockdown.
	private bool cityDoor;

	[Sync] internal int Revision { get; private set; } = 1;
	[Sync] private bool IsOpen { get; set; }
	[Sync] private bool IsMoving { get; set; }
	/// <summary>Set only by the host, after Property says the caller may lock. Shown in the tooltip.</summary>
	[Sync] internal bool IsLocked { get; private set; }

	internal void Configure( Transform closedTransform, Vector3 hinge, float angle, string group, bool cityLocked = false, bool cityOwned = false )
	{
		closed = closedTransform;
		pivot = hinge;
		openAngle = angle;
		groupId = group;
		sealedShut = cityLocked;
		cityDoor = cityOwned;
		IsLocked = cityLocked;
	}

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) =>
		Active && !IsMoving && Revision is > 0 and < int.MaxValue;

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController || IsMoving || Revision is < 1 or int.MaxValue ) return false;
		RequestUse( Revision );
		return true;
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		IsMoving ? null : IsOpen ? new( "Close", "touch_app", "" ) : IsLocked ? new( "Locked", "lock", "" ) : new( "Open", "touch_app", "" );

#if SANDBOX
	/// <summary>Keys: on a property door, primary locks and secondary unlocks; on a public door they open and close.</summary>
	internal void UseKeys( bool primary )
	{
		if ( !IsMoving ) RequestKeys( Revision, primary );
	}

	// 0 open, 1 close start, 2 close end, 3 locked (handle rattles), 4 lock or unlock.
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void Feedback( int stage )
	{
#if !SERVER
		if ( stage is 0 or 1 or 3 ) GetComponent<DowntownDoorPresentation>()?.Turn();
		var sound = stage switch
		{
			0 => "sounds/sbox/doors/door-open-wood.sound",
			1 => "sounds/sbox/doors/door-wood-close-start.sound",
			_ => "sounds/sbox/doors/door-wood-close-end.sound"
		};
		Sound.Play( sound, WorldPosition );
#endif
	}
#endif

	// Host RPCs run only in the server build; the editor dev session reaches the same handlers through the Dev*
	// stand-ins in DowntownDoors.Dev.cs (inert unless DrnDevSession.Active).
	[Rpc.Host]
	private void RequestUse( int expectedRevision )
	{
#if SERVER
		HandleUse( expectedRevision );
#else
		DevUse( expectedRevision );
#endif
	}

	private void HandleUse( int expectedRevision )
	{
		if ( !DowntownHost.Active ) return;
		if ( IsMoving || expectedRevision != Revision ||
			!DowntownDoorUse.TryUse( Rpc.Caller, this, expectedRevision, Revision ) ) return;

		// Anyone may close an open door. A locked one opens only for a caller Property allows; a city door in a
		// lockdown only for police on duty and the Mayor. A job-gated door (server owner's list) refuses everything,
		// closing included, to anyone without a listed job.
		var caller = Caller();
		DrnDoorRefusal? refusal = sealedShut ? DrnDoorRefusal.Sealed
			: !DrnJobDoors.Allows( Scene, caller, GameObject, out _ ) ? DrnDoorRefusal.JobOnly
			: !IsOpen && IsLocked && !Unlocked( caller ) ? DrnDoorRefusal.Locked
			: !IsOpen && cityDoor && DowntownCity.LockedDown( Scene, caller ) ? DrnDoorRefusal.Lockdown
			: null;
		if ( refusal is { } reason )
		{
			Revision++;
			GameManager.SendDoorRefusal( caller, GameObject, reason );
#if SANDBOX
			Feedback( 3 );
#endif
			return;
		}
		Move();
	}

	[Rpc.Host]
	private void RequestKeys( int expectedRevision, bool primary )
	{
#if SERVER
		HandleKeys( expectedRevision, primary );
#else
		DevKeys( expectedRevision, primary );
#endif
	}

	private void HandleKeys( int expectedRevision, bool primary )
	{
		if ( !DowntownHost.Active ) return;
		if ( IsMoving || expectedRevision != Revision ||
			!DowntownDoorUse.TryUse( Rpc.Caller, this, expectedRevision, Revision ) ) return;

		var caller = Caller();
		if ( sealedShut || !DrnJobDoors.Allows( Scene, caller, GameObject, out _ ) )
		{
			Revision++;
			GameManager.SendDoorRefusal( caller, GameObject, sealedShut ? DrnDoorRefusal.Sealed : DrnDoorRefusal.JobOnly );
#if SANDBOX
			Feedback( 3 );
#endif
			return;
		}
		if ( groupId is not null && DrnPropertyDoors.TryGetDoorRights( Scene, caller, GameObject, out _, out var canLock ) )
		{
			// Lock or unlock a shut door. The revision moves so the next request is fresh.
			Revision++;
			ClearIfVacant();
			if ( !canLock || IsOpen || IsLocked == primary )
			{
#if SANDBOX
				Feedback( 3 );
#endif
				return;
			}
			IsLocked = primary;
#if SANDBOX
			Feedback( 4 );
#endif
			return;
		}

		// A public door: keys open and close it, as before.
		if ( IsOpen == primary || (primary && cityDoor && DowntownCity.LockedDown( Scene, caller )) )
		{
			Revision++;
			return;
		}
		Move();
	}

	// Host only: a city door shuts once when a city-door lockdown starts (Government R-48), then is left alone. A door
	// in motion waits for its swing to end before the check settles.
	private bool lockdownSeen;

	private void CloseAtLockdown()
	{
		var now = DowntownCity.LockdownActive( Scene );
		if ( now && !lockdownSeen )
		{
			if ( IsMoving ) return;
			if ( IsOpen ) Move();
		}
		lockdownSeen = now;
	}

	private void Move()
	{
		Revision++;
		opening = !IsOpen;
		IsMoving = true;
		travel = 0;
#if SANDBOX
		Feedback( opening ? 0 : 1 );
#endif
	}

	// The RPC caller; the editor's own connection in the dev session, where the host may call itself without one.
	private static Connection Caller() => Rpc.Caller ?? (DrnDevSession.Active ? Connection.Local : null);

	// Host: may this caller open the locked door? A building nobody owns never stays locked.
	private bool Unlocked( Connection caller )
	{
		if ( ClearIfVacant() ) return true;
		return caller is not null && groupId is not null &&
			DrnPropertyDoors.TryGetDoorRights( Scene, caller, GameObject, out var canUse, out _ ) && canUse;
	}

	private bool ClearIfVacant()
	{
		if ( !IsLocked || sealedShut ) return false;
		// Held by a player owner, or premises of a business or city department: the lock stays. Unbound, untitled
		// or vacant: Property no longer stands behind the lock.
		if ( groupId is not null && DrnPropertyDoors.IsHeld( Scene, DowntownOpenings.MapId, groupId ) ) return false;
		IsLocked = false;
		return true;
	}

	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
		if ( cityDoor && DowntownHost.Active && !IsProxy ) CloseAtLockdown();
		if ( !DowntownHost.Active || IsProxy || !IsMoving ) return;

		var fraction = Math.Clamp( travel / TravelSeconds, 0f, 1f );
		var eased = fraction * fraction * (3f - 2f * fraction);
		var angle = opening ? openAngle * eased : openAngle * (1f - eased);
		WorldTransform = closed.RotateAround( pivot, Rotation.FromAxis( closed.Rotation.Up, angle ) );
		if ( fraction < 1f ) return;

		IsOpen = opening;
		IsMoving = false;
#if SANDBOX
		if ( !opening ) Feedback( 2 );
#endif
	}
}
