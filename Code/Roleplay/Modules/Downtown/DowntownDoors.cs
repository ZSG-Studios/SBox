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
			var pivot = opening.Center;
			// Fitting-backed slides travel into their map recess; a static-world trace
			// reports the recess wall and would disable every roller and manhole.
			float? swing = opening.SlideOffset == Vector3.Zero
				? ClearSwing( scene, opening, closed, right ? -1f : 1f, out pivot )
				: 0f;
			// The fitting disables player-side swing only for pair018 and the nine sealed cells.
			// Keep the initial direction if the other arc intersects static map geometry.
			var playerSide = opening.SlideOffset == Vector3.Zero && swing.HasValue &&
				!opening.Id.StartsWith( "downtown.pair018_", StringComparison.Ordinal ) &&
				!DowntownCustody.CellDoors.Contains( opening.Id );
			var alternate = playerSide
				? ClearSwing( scene, opening, closed, right ? -1f : 1f, out _, swing ) : null;
			var alternatePivot = alternate.HasValue
				? DowntownFit.Pivot( closed, opening, right ? -1f : 1f, alternate.Value ) : pivot;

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
			var sill = DowntownFit.SillAllowance( opening );
			collider.Center = sill * .5f;
			collider.Scale = opening.Size - sill;
			collider.Static = true;

			var presentation = root.AddComponent<DowntownDoorPresentation>();
#if SANDBOX
			if ( opening.SlideOffset == Vector3.Zero ) presentation.SetHinge( opening, closed );
			// The fitted glass-panel family is confined to these seven basement leaves.
			presentation.Glazed = opening.Id is "downtown.door141" or "downtown.door142" or "downtown.door143" or
				"downtown.door144" or "downtown.door145" or "downtown.door148" or "downtown.door154";
#endif
			presentation.WoodPanel = FittedWoodPanel( opening.Id );
			presentation.FivePanelWood = FittedFivePanelWood( opening.Id );
			presentation.FlushSteel = FittedFlushSteel( opening.Id );
			presentation.Configure( opening.Size, right, opening.Style == DowntownDoorStyle.Metal,
				opening.SlideOffset != Vector3.Zero, opening.Id.StartsWith( "downtown.manhole", StringComparison.Ordinal ) );

			// A door in a downtown building is a property door: Property binds it by this key after the batch installs.
			string group = null;
			if ( DowntownBuildings.TryFind( opening.Id, out var building ) )
			{
				group = building.GroupId;
				root.AddComponent<PropertyDoorMarker>().DoorKey = DowntownBuildings.DoorKey( opening.Id );
			}

			var door = root.AddComponent<DowntownDoor>();
			var duration = TravelDurationFor( opening.Id );
			door.Configure( closed, pivot, swing.Value, group, DowntownBuildings.DoorKey( opening.Id ),
				DowntownCustody.CellDoors.Contains( opening.Id ), DowntownCity.Doors.Contains( opening.Id ), opening.SlideOffset,
				duration, right, alternate, alternatePivot );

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

	// The map-mountable 01d leaf is a plain two-panel wood door in these fitting roots.
	private static bool FittedWoodPanel( string id ) =>
		id is "downtown.door004" or "downtown.door005" or "downtown.door006" or
			"downtown.door007" or "downtown.door008" ||
		id.StartsWith( "downtown.pair016_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pair017_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pair031_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pairsite443_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pairsite450_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pairsite451_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pairsite452_", StringComparison.Ordinal );

	private static bool FittedFivePanelWood( string id ) =>
		id.StartsWith( "downtown.pair018_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pair027_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pair028_", StringComparison.Ordinal );

	// Fitted 04a references: flush metal face and lower kick plate, 36 singles and seven pairs.
	private static bool FittedFlushSteel( string id ) =>
		id is "downtown.door019" or "downtown.door020" or "downtown.door021" or
			"downtown.door022" or "downtown.door023" or "downtown.door024" or
			"downtown.door050" or "downtown.door051" or "downtown.door052" or
			"downtown.door053" or "downtown.door054" or "downtown.door055" or
			"downtown.door056" or "downtown.door057" or "downtown.door058" or
			"downtown.door059" or "downtown.door060" or "downtown.door061" or
			"downtown.door062" or "downtown.door087" or "downtown.door091" or
			"downtown.door092" or "downtown.door094" or "downtown.door146" or
			"downtown.door147" or "downtown.door149" or "downtown.door150" or
			"downtown.door151" or "downtown.door153" or
			"downtown.singlesite258" or "downtown.singlesite259" or "downtown.singlesite260" or
			"downtown.singlesite261" or "downtown.singlesite262" or "downtown.singlesite263" or
			"downtown.singlesite304" ||
		id.StartsWith( "downtown.pair001_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pair002_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pair003_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pair004_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pair008_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pairsite182_", StringComparison.Ordinal ) ||
		id.StartsWith( "downtown.pairsite305_", StringComparison.Ordinal );

	// Fitting prefab timings: ordinary leaves .5s, vertical rollers 4.5s, four side-travel
	// roller panels 2s, and the two manholes 1s.
	private static float TravelDurationFor( string id ) => id switch
	{
		"downtown.roller004" or "downtown.roller005" or "downtown.roller006" or "downtown.roller007" => 2f,
		"downtown.roller001" or "downtown.roller002" or "downtown.roller003" or
		"downtown.roller008" or "downtown.roller009" => 4.5f,
		"downtown.manhole001" or "downtown.manhole002" => 1f,
		_ => 0.5f
	};

	private static float? ClearSwing( Scene scene, DowntownOpening opening, Transform closed, float side, out Vector3 pivot,
		float? excludeAngle = null )
	{
		// Opposite hinges prefer the same world swing side for aligned leaves.
		var box = DowntownFit.SweepBox( opening );
		pivot = default;
		foreach ( var angle in DowntownFit.AllowedTurns( opening ) )
		{
			if ( excludeAngle.HasValue && angle == excludeAngle.Value ) continue;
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
		foreach ( var slide in DowntownSlides.Rows )
			if ( slide == opening ) return true;
		return false;
	}
}

#if !SERVER
internal static class DowntownDoorModels
{
	// Mounted fallback for slow or unavailable public packages. A hinge-origin leaf
	// extends towards -Y. Mirroring turns the entire scaled child about its centre.
	private const string Root = "models/props/trim_sheets/doors/";
	private static readonly string[] Wood = { "wooden_doors/wooden_door_01d", "wooden_doors/wooden_door_01c" };
	private static readonly string[] Steel = { "metal_doors/metal_door_04b", "metal_doors/metal_door_01a" };
	private static Model woodFromMap;
	private static Model steelFromMap;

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
			if ( box.Size.Distance( new Vector3( 2, 48, 108 ) ) > .1f ||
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
		var cached = steel ? steelFromMap : woodFromMap;
		if ( cached is not null && cached.IsValid() && !cached.IsError ) return cached;
		foreach ( var leaf in steel ? Steel : Wood )
		{
			var model = FindMounted( leaf );
			if ( model is null ) continue;
			if ( steel ) steelFromMap = model;
			else woodFromMap = model;
			return model;
		}
		return null;
	}

	internal static Model FindMounted( string leaf )
	{
		try
		{
			var file = Root + leaf + ".vmdl";
			if ( !FileSystem.Mounted.FileExists( file + "_c" ) ) return null;
			if ( leaf == "metal_doors/metal_door_04b" && !FileSystem.Mounted.FileExists(
				"materials/trimsheets/metal/metal_trim_02_color_tga_a7db2101.generated.vtex_c" ) ) return null;
			var model = Model.Load( file );
			if ( !model.IsValid() || model.IsError ) return null;
			var box = model.Bounds;
			if ( !box.Center.IsFinite || !box.Size.IsFinite ||
				box.Size.Distance( new Vector3( 2, 48, 108 ) ) > 0.1f ||
				box.Center.Distance( new Vector3( leaf.EndsWith( "01c" ) ? 1 : 0, -23, 54 ) ) > 0.1f ) return null;
			return model;
		}
		catch ( Exception ) { return null; }
	}
}
#endif

/// <summary>One client-local, nonblocking presentation for a networked door root.</summary>
internal sealed partial class DowntownDoorPresentation : Component
{
#if SANDBOX
	[Sync] internal bool Glazed { get; set; }
#if !SERVER
	private Model lastLeaf;
#endif
#endif
	[Sync] internal bool Steel { get; private set; }
	[Sync] internal bool WoodPanel { get; set; }
	[Sync] internal bool FivePanelWood { get; set; }
	[Sync] internal bool FlushSteel { get; set; }
	[Sync] internal bool Sliding { get; private set; }
	[Sync] internal bool Manhole { get; private set; }
	[Sync] internal bool RightHinged { get; private set; }
	[Sync] internal Vector3 LeafSize { get; private set; }

#if !SERVER
	private const string FallbackModel = "models/dev/box.vmdl";
	// Every leaf leaves 1.5 units at each jamb. The hinge pin sits on the swing face at the leaf's hinge edge
	// (DowntownFit.Pivot), so the drawn leaf may cover that clearance right up to the jamb without its corner
	// crossing the jamb line while it turns: no frame-side gap. .05 is left to keep the faces from fighting.
	// Single latches stop at 1.4. TrimTransform extends paired latches to the meeting line.
	private const float HingeReach = 1.45f;
	private const float LatchReach = 1.4f;
	private readonly record struct Shape( Vector3 Size, bool Steel, bool Sliding, bool Manhole, bool Flush, bool TwoPanel, bool FivePanel, bool Glazed );
	private static readonly Dictionary<Shape, Model> Models = new();
	private TimeSince lastAttempt;
	private GameObject visual;
	private bool hasTrim;
	private Vector3 meshCenter;
	private Vector3 meshScale;
	private bool mirrored;
	private bool attempted;
	private Shape lastShape;
#endif

	internal void Configure( Vector3 leafSize, bool rightHinged, bool steel, bool sliding = false, bool manhole = false )
	{
		Steel = steel;
		Sliding = sliding;
		Manhole = manhole;
		RightHinged = rightHinged;
		LeafSize = leafSize;
	}

	protected override void OnStart()
	{
		base.OnStart();
#if !SERVER
		EnsureVisual();
#if SANDBOX
		AlignHinge();
#endif
#endif
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
#if !SERVER
		EnsureVisual();
#if SANDBOX
		AlignHinge();
#endif
#endif
	}

#if !SERVER
	private global::Transform TrimTransform()
	{
		var turn = mirrored ? Rotation.FromYaw( 180f ) : Rotation.Identity;
		var scale = meshScale;
		var center = Vector3.Zero;
#if SANDBOX
		if ( PairClearance > 0 && !Sliding )
		{
			// Close the meeting seam without putting a stationary mullion across a double door.
			var width = LeafSize.y + HingeReach + LatchReach;
			var extra = 1.5f - LatchReach;
			var ratio = (width + extra) / width;
			scale *= new Vector3( 1, ratio, (LeafSize.z + PairClearance - .1f) / (LeafSize.z + .9f) );
			center = new Vector3( 0, (LeafSize.y * .5f + HingeReach) * (1 - ratio), 0 );
		}
#endif
		var offset = new global::Transform( Vector3.Zero, turn ).PointToWorld( center - meshCenter * scale );
		return new global::Transform( offset, turn, scale );
	}

	private void EnsureVisual()
	{
		// A late style or dimension update must invalidate only this leaf's rendered copy.
		var glazed = false;
#if SANDBOX
		glazed = Glazed;
#endif
		var shape = new Shape( LeafSize, Steel, Sliding, Manhole, FlushSteel, WoodPanel, FivePanelWood, glazed );
		var changed = lastShape != shape;
		Model preferred = null;
#if SANDBOX
		// A substitute 01a wood leaf would introduce a window into a solid door.
		// Keep the fitted local model visible until the exact mounted or public asset is available.
		if ( !Sliding && LeafSize.z != 95 && !FlushSteel )
		{
			var family = Steel ? "metal_door_01a" : glazed ? "wooden_door_01a" : FivePanelWood ? "wooden_door_01b" :
				WoodPanel ? "wooden_door_01d" : "wooden_door_01c";
			var folder = Steel ? "metal_doors" : "wooden_doors";
			preferred = DowntownDoorModels.FindMounted( $"{folder}/{family}" ) ?? DowntownDoorModels.Fetch( $"facepunch.{family}" );
		}
		changed |= lastLeaf != preferred;
		lastLeaf = preferred;
#endif
		if ( changed )
		{
			if ( visual.IsValid() ) visual.Destroy();
			visual = null;
			attempted = false;
			lastShape = shape;
		}
		// Both faces share a mesh. Turn only the local trim, including on late hinge sync.
		if ( visual.IsValid() )
		{
			if ( mirrored != RightHinged )
			{
				mirrored = RightHinged;
				visual.LocalTransform = TrimTransform();
			}
			return;
		}
		if ( (attempted && lastAttempt < 2f) || !LeafSize.IsFinite ||
			LeafSize.x <= 0f || LeafSize.y <= 0f || LeafSize.z <= 0f )
			return;
		attempted = true;
		lastAttempt = 0;

		meshScale = new Vector3( 1, 1, 1 );
		meshCenter = Vector3.Zero;
		Model model = preferred;
#if !SANDBOX
		if ( !Sliding && LeafSize.z != 95 && !FlushSteel ) model = DowntownDoorModels.Find( Steel );
#endif
		var mounted = model is not null;
		if ( model is null && (!Models.TryGetValue( shape, out model ) || !model.IsValid() || model.IsError) )
		{
			try
			{
				model = Manhole ? CreateManholeModel( LeafSize ) : Sliding ? CreateSlideModel( LeafSize ) :
					CreateDoorModel( LeafSize + new Vector3( 0, HingeReach + LatchReach, 0 ), shape );
				if ( model is not null && model.IsError ) model = null;
			}
			catch
			{
				model = null;
			}

			if ( model is not null ) Models[shape] = model;
		}
		// Prefer another solid leaf of the right material over the emergency box.
		if ( model is null && !Sliding && LeafSize.z != 95 )
		{
			model = DowntownDoorModels.Find( Steel );
			mounted = model is not null;
		}
		if ( mounted )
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
		// The generated leaf is built at the finished width. Centre it the same way.
		if ( !mounted && model is not null && !Sliding ) meshCenter = new Vector3( 0, (LatchReach - HingeReach) * 0.5f, 0 );

		hasTrim = model is not null;
		mirrored = RightHinged;
		var localTransform = TrimTransform();
		if ( model is null )
		{
			try
			{
				model = Model.Load( FallbackModel );
				var modelSize = model?.Bounds.Size ?? default;
				if ( model is null || model.IsError || !modelSize.IsFinite || modelSize.x <= 0f || modelSize.y <= 0f || modelSize.z <= 0f )
					return;
				var finish = Sliding ? LeafSize : LeafSize + new Vector3( 0, HingeReach + LatchReach, .9f );
				meshScale = new Vector3( finish.x / modelSize.x, finish.y / modelSize.y, finish.z / modelSize.z );
				meshCenter = model.Bounds.Center;
				if ( !Sliding ) meshCenter += new Vector3( 0, (LatchReach - HingeReach) * .5f / meshScale.y, 0 );
				localTransform = TrimTransform();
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
#endif
			renderer.Tint = hasTrim ? new Color( 1f, 1f, 1f ) : Steel ? new Color( .28f, .32f, .36f ) : new Color( .42f, .25f, .13f );
		}
		catch
		{
			if ( visual.IsValid() ) visual.Destroy();
			visual = null;
		}
	}

	private static Model CreateSlideModel( Vector3 size )
	{
		// The fitting's nine rollers all use the five-panel wood family. Four rotate
		// local X into world height, while the other five keep local Z vertical.
		var material = Material.Load( "materials/drn/door/roller_wood.vmat" );
		var grooveMaterial = Material.Load( "materials/drn/door/roller_groove.vmat" );
		if ( material is null || material.IsError || grooveMaterial is null || grooveMaterial.IsError ) return null;
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		var grooves = new List<Vertex>();
		var grooveIndices = new List<int>();
		AddBox( vertices, indices, Vector3.Zero, size );
		var sideTravel = size.y < size.x;
		// Roller004–007 travel on staggered tracks. Their 70.5-unit host boxes
		// must stay separate, but the fitting's 72.973-unit edge laps seal the seam.
		// Inset the lips slightly so the two top surfaces cannot fight.
		var span = sideTravel ? 72.973f : size.z;
		if ( sideTravel )
		{
			var lip = (span - size.z) * .5f;
			foreach ( var edge in new[] { -1f, 1f } )
				AddBox( grooves, grooveIndices, new Vector3( 0, 0, edge * (size.z + lip) * .5f ),
					new Vector3( size.x - .1f, size.y - .2f, lip ) );
		}
		var height = sideTravel ? size.x : size.z;
		var panelHeight = height / 5f;
		for ( var panel = 0; panel < 5; ++panel )
		{
			var level = -height / 2f + (panel + .5f) * panelHeight;
			foreach ( var side in new[] { -1f, 1f } )
			{
				var center = sideTravel ? new Vector3( level, side * (size.y + .1f) / 2f, 0 ) :
					new Vector3( side * (size.x + .1f) / 2f, 0, level );
				var plate = sideTravel ? new Vector3( panelHeight - 2f, .1f, size.z - 5f ) :
					new Vector3( .1f, size.y - 5f, panelHeight - 2f );
				AddBox( vertices, indices, center, plate );
			}
		}
		// Four recessed-looking separators and narrow side rails stay legible in daylight
		// even when the raised panel faces share the same normal and base color.
		for ( var band = 1; band < 5; ++band )
		{
			var level = -height / 2f + band * panelHeight;
			foreach ( var side in new[] { -1f, 1f } )
			{
				var center = sideTravel ? new Vector3( level, side * (size.y + .18f) / 2f, 0 ) :
					new Vector3( side * (size.x + .18f) / 2f, 0, level );
				var strip = sideTravel ? new Vector3( 1.15f, .08f, size.z - 3f ) :
					new Vector3( .08f, size.y - 3f, 1.15f );
				AddBox( grooves, grooveIndices, center, strip );
			}
		}
		foreach ( var edge in new[] { -1f, 1f } )
		foreach ( var side in new[] { -1f, 1f } )
		{
			var center = sideTravel ? new Vector3( 0, side * (size.y + .18f) / 2f, edge * (size.z / 2f - 1.5f) ) :
				new Vector3( side * (size.x + .18f) / 2f, edge * (size.y / 2f - 1.5f), 0 );
			var rail = sideTravel ? new Vector3( height - 2f, .08f, 1f ) :
				new Vector3( .08f, 1f, height - 2f );
			AddBox( grooves, grooveIndices, center, rail );
		}
		var bounds = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( size.x + .3f, size.y + .3f, span ) );
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		var grooveMesh = new Mesh( grooveMaterial );
		grooveMesh.CreateVertexBuffer( grooves.Count, grooves );
		grooveMesh.CreateIndexBuffer( grooveIndices.Count, grooveIndices );
		grooveMesh.Bounds = bounds;
		return Model.Builder.AddMesh( mesh ).AddMesh( grooveMesh ).WithHullBounds( bounds ).WithViewBounds( bounds )
			.WithName( $"downtown/wood_roller_grooved_{size.x:0.##}x{size.y:0.##}x{size.z:0.##}" ).WithSurface( "wood" ).Create();
	}

	private static Model CreateManholeModel( Vector3 size )
	{
		var material = Material.Load( "materials/drn/door/manhole.vmat" );
		if ( material is null || material.IsError ) return null;
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		const int sides = 32;
		// Circumscribe the aperture so even the midpoints of the faceted rim meet the lip.
		var radius = MathF.Max( size.y, size.z ) * .5f / MathF.Cos( MathF.PI / sides );
		var face = size.x * .5f;
		void Point( Vector3 position, Vector3 normal, Color32 color )
		{
			var vertex = new Vertex( position, normal, new Vector3( 0, 1, 0 ), new Vector4( 0, 0, 0, 0 ) );
			vertex.Color = color;
			vertices.Add( vertex );
		}
		Vector3 Rim( float x, float r, int step )
		{
			var angle = step * MathF.Tau / sides;
			return new Vector3( x, MathF.Cos( angle ) * r, MathF.Sin( angle ) * r );
		}
		void Disc( float x, bool front, Color32 color )
		{
			var start = vertices.Count;
			var normal = front ? Vector3.Forward : Vector3.Backward;
			Point( new Vector3( x, 0, 0 ), normal, color );
			for ( var i = 0; i <= sides; ++i ) Point( Rim( x, radius, i ), normal, color );
			for ( var i = 0; i < sides; ++i )
			{
				indices.Add( start );
				indices.Add( start + 1 + (front ? i : i + 1) );
				indices.Add( start + 1 + (front ? i + 1 : i) );
			}
		}
		void Ring( float x, float inner, float outer, Color32 color )
		{
			for ( var i = 0; i < sides; ++i )
			{
				var start = vertices.Count;
				Point( Rim( x, inner, i ), Vector3.Forward, color );
				Point( Rim( x, outer, i ), Vector3.Forward, color );
				Point( Rim( x, outer, i + 1 ), Vector3.Forward, color );
				Point( Rim( x, inner, i + 1 ), Vector3.Forward, color );
				indices.AddRange( new[] { start, start + 1, start + 2, start, start + 2, start + 3 } );
			}
		}
		Disc( face, true, new Color32( 59, 54, 44 ) );
		Disc( -face, false, new Color32( 39, 37, 33 ) );
		for ( var i = 0; i < sides; ++i )
		{
			var start = vertices.Count;
			var normal = (Rim( 0, 1, i ) + Rim( 0, 1, i + 1 )).Normal;
			foreach ( var p in new[] { Rim( -face, radius, i ), Rim( -face, radius, i + 1 ),
				Rim( face, radius, i + 1 ), Rim( face, radius, i ) } ) Point( p, normal, new Color32( 71, 65, 51 ) );
			indices.AddRange( new[] { start, start + 1, start + 2, start, start + 2, start + 3 } );
		}
		Ring( face + .025f, radius - 3f, radius - .5f, new Color32( 88, 79, 60 ) );
		Ring( face + .05f, radius - 5f, radius - 4f, new Color32( 29, 29, 25 ) );
		Ring( face + .075f, radius * .42f, radius * .47f, new Color32( 78, 70, 54 ) );
		var bounds = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( size.x + .2f, radius * 2, radius * 2 ) );
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		return Model.Builder.AddMesh( mesh ).WithHullBounds( bounds ).WithViewBounds( bounds )
			.WithName( $"downtown/manhole_{size.y:0.##}x{size.z:0.##}" ).WithSurface( "metal" ).Create();
	}

	private static Model CreateDoorModel( Vector3 size, Shape shape )
	{
		// Opaque painted surfaces, including the reverse and all four edges. Keep
		// the finish, recessed outlines and hardware separate: vertex tint alone
		// can disappear on procedural meshes with the stock white material.
		var cell = size.z == 95;
		var steel = shape.Steel || cell;
		var body = Material.Load( cell ? "materials/drn/door/cell_bars.vmat" :
			steel ? "materials/drn/door/flush_steel.vmat" : "materials/drn/door/roller_wood.vmat" );
		if ( body is null || body.IsError ) body = Material.Load( "materials/dev/primary_white_vertexcolor.vmat" );
		if ( body is null || body.IsError ) return null;
		var reveal = Material.Load( steel && !cell ? "materials/drn/door/cell_bars.vmat" : "materials/drn/door/roller_groove.vmat" );
		var hardware = Material.Load( steel && !cell ? "materials/drn/door/manhole.vmat" : "materials/drn/door/flush_steel.vmat" );

		var w = size.y;
		var h = size.z + (cell ? .8f : .9f);
		var bounds = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( size.x + 5.5f, w, h ) );
		var surfaces = new Dictionary<Material, (List<Vertex> Vertices, List<int> Indices)>();
		void Block( Material finish, float x, float y, float z, float depth, float width, float height )
		{
			if ( finish is null || finish.IsError ) finish = body;
			if ( !surfaces.TryGetValue( finish, out var buffers ) )
				surfaces[finish] = buffers = (new List<Vertex>(), new List<int>());
			AddBox( buffers.Vertices, buffers.Indices, new Vector3( x, y, z ), new Vector3( depth, width, height ) );
		}

		if ( cell )
		{
			// Only the custody leaves are open grilles. Keep the perimeter inside
			// the same finished width used by the pivot and stationary jamb.
			foreach ( var edge in new[] { -1, 1 } )
			{
				Block( body, 0, edge * (w / 2 - 1.5f), 0, 2, 3, h );
				Block( body, 0, 0, edge * (h / 2 - 2), 2, w - 6, 4 );
			}
			for ( var i = -7; i <= 7; i++ )
				Block( body, 0, i * (w - 6) / 16, 0, 1.35f, 1.35f, h - 8 );
			Block( body, 0, 0, -4, 1.8f, w - 6, 3 );
			Block( reveal, 0, -w / 2 + 5, -4, 2.8f, 7, 10 );
			foreach ( var side in new[] { -1, 1 } )
				Block( hardware, side * 1.5f, -w / 2 + 5, -4, .3f, 4, 6 );
		}
		else
		{
			Block( body, 0, 0, 0, size.x, w, h );
			foreach ( var side in new[] { -1f, 1f } )
			{
				void Face( Material finish, float y, float z, float inset, float depth, float width, float height )
					=> Block( finish, side * (size.x / 2 + inset + depth / 2), y, z, depth, width, height );

				void Panel( float y, float z, float width, float height )
				{
					Face( reveal, y, z, 0, .045f, width, height );
					Face( body, y, z, .045f, .15f, width - .8f, height - .8f );
					Face( reveal, y, z, .195f, .04f, width - 2.5f, height - 2.5f );
					Face( body, y, z, .235f, .13f, width - 3.1f, height - 3.1f );
				}

				if ( steel )
				{
					Face( hardware, 0, -h * .415f, 0, .08f, w - 3f, h * .14f );
					Face( reveal, 0, -h * .341f, 0, .03f, w - 3f, .45f );
					foreach ( var edge in new[] { -1, 1 } )
						Face( reveal, edge * (w / 2 - .68f), 0, 0, .025f, .52f, h - 1f );
					if ( !shape.Flush )
					{
						Panel( 0, -h * .14f, w - 13, h * .3f );
						Face( reveal, 0, h * .235f, 0, .13f, w * .61f, 17 );
						for ( var i = -4; i <= 4; i++ )
							Face( body, 0, h * .235f + i * 1.65f, .13f, .33f, w * .61f - 2, 1.15f );
					}
				}
				else if ( shape.FivePanel )
				{
					for ( var i = -2; i <= 2; ++i ) Panel( 0, i * h * .178f, w * .7f, h * .15f );
				}
				else if ( shape.TwoPanel || shape.Glazed )
				{
					Panel( 0, -.26f * h, w * .7f, h * .33f );
					Panel( 0, .21f * h, w * .7f, h * .44f );
					// A backed light until the exact glazed asset arrives. Never cut a
					// bare hole when a material or cloud package cannot be loaded.
					if ( shape.Glazed )
					{
						Face( hardware, 0, .21f * h, .365f, .035f, w * .7f - 4, h * .44f - 4 );
						Face( body, 0, .21f * h, .4f, .11f, 1.1f, h * .44f - 4 );
						Face( body, 0, .21f * h, .4f, .11f, w * .7f - 4, 1.1f );
					}
				}
				else
				{
					foreach ( var column in new[] { -1f, 1f } )
					{
						Panel( column * w * .197f, h * .245f, w * .322f, h * .38f );
						Panel( column * w * .197f, -h * .104f, w * .322f, h * .209f );
						Panel( column * w * .197f, -h * .338f, w * .322f, h * .158f );
					}
				}

				// The presentation turns the complete model for right-hand leaves.
				var latch = -w * .425f;
				var level = -h * .085f;
				Face( reveal, latch, level, 0, .15f, 2.8f, 7.5f );
				Face( hardware, latch, level, .15f, .13f, 2.35f, 7 );
				Face( reveal, latch, level - 1.9f, .28f, .12f, .55f, 1.3f );
				Face( hardware, latch, level + 1, .28f, 1.45f, 1.2f, 1.2f );
				Face( hardware, latch + 2.2f, level + 1, 1.73f, .8f, 5.6f, .95f );
			}
		}
		var builder = Model.Builder;
		foreach ( var pair in surfaces )
		{
			var mesh = new Mesh( pair.Key );
			mesh.CreateVertexBuffer( pair.Value.Vertices.Count, pair.Value.Vertices );
			mesh.CreateIndexBuffer( pair.Value.Indices.Count, pair.Value.Indices );
			mesh.Bounds = bounds;
			builder = builder.AddMesh( mesh );
		}
		var family = cell ? "cell" : shape.Flush ? "flush" : steel ? "vented" :
			shape.Glazed ? "glazed" : shape.TwoPanel ? "two" : shape.FivePanel ? "five" : "six";
		return builder.WithHullBounds( bounds ).WithViewBounds( bounds )
			.WithName( $"downtown/door_{family}_{size.x:0.##}x{w:0.##}x{h:0.##}" )
			.WithSurface( steel ? "metal" : "wood" ).Create();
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
	private Transform closed;
	private Vector3 pivot;
	private float openAngle;
	private Vector3 primaryPivot;
	private float primaryAngle;
	private Vector3 alternatePivot;
	private float? alternateAngle;
	private bool rightHinged;
	private Vector3 slideOffset;
	private TimeSince travel;
	private bool opening;
	// Host only: the property group this door belongs to, or null for a public door.
	private string groupId;
	// Host only: every fitted leaf has a stable key, including doors outside Property groups.
	internal string JobDoorKey { get; private set; }
	// Host only: a city-locked door (custody cells). It never opens and keys never change it.
	private bool sealedShut;
	// Host only: a city-owned door, shut to all but police on duty and the Mayor during a city-door lockdown.
	private bool cityDoor;
	private double nextKnock;

	[Sync] internal int Revision { get; private set; } = 1;
	[Sync] private bool IsOpen { get; set; }
	[Sync] private bool IsMoving { get; set; }
	[Sync] internal float TravelDuration { get; private set; } = 0.5f;
	/// <summary>Set only by the host, after Property says the caller may lock. Shown in the tooltip.</summary>
	[Sync] internal bool IsLocked { get; private set; }

	internal void Configure( Transform closedTransform, Vector3 hinge, float angle, string group, string jobDoorKey, bool cityLocked = false, bool cityOwned = false,
		Vector3 travel = default, float duration = 0.5f, bool right = false, float? otherAngle = null, Vector3 otherPivot = default )
	{
		closed = closedTransform;
		pivot = hinge;
		openAngle = angle;
		primaryPivot = hinge;
		primaryAngle = angle;
		alternateAngle = otherAngle;
		alternatePivot = otherPivot;
		rightHinged = right;
		slideOffset = travel;
		TravelDuration = MathF.Max( duration, 0.01f );
		groupId = group;
		JobDoorKey = jobDoorKey;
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

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		if ( IsMoving ) return null;
		var description = IsOpen ? "Door is open" : IsLocked ? "Door is locked" : "Door is closed";
#if SANDBOX
		// Only use a host-published title on this exact door. Public doors may have no property summary.
		var summary = GameObject.Components.Get<PropertyDoorInteraction>();
		if ( summary.IsValid() && summary.Active && summary.GameObject == GameObject && !string.IsNullOrWhiteSpace( summary.PropertyTitle ) )
			description = summary.PropertyTitle.Trim();
#endif
		return IsOpen ? new( "Close", "touch_app", description )
			: IsLocked ? new( "Locked", "lock", description ) : new( "Open", "touch_app", description );
	}

#if SANDBOX
	/// <summary>Keys: on a property door, primary locks and secondary unlocks; on a public door they open and close.</summary>
	internal void UseKeys( bool primary )
	{
		if ( !IsMoving ) RequestKeys( Revision, primary );
	}

	internal void Knock() => RequestKnock( Revision );

	// 0 open, 1 close start, 2 close end, 3 locked, 4 lock, 5 knock, 6 unlock.
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void Feedback( int stage )
	{
#if !SERVER
		var presentation = GetComponent<DowntownDoorPresentation>();
		var sliding = presentation?.Sliding == true;
		var manhole = presentation?.Manhole == true;
		var steel = presentation?.Steel == true;
		var steelSwing = steel && !sliding && presentation.LeafSize.z != 95;
		// The fitted roller and manhole prefabs have movement cues, not a second wood latch at travel end.
		if ( stage == 2 && sliding ) return;
		var sound = stage switch
		{
			0 when manhole => "sounds/drn/door/manhole_open.sound",
			0 when sliding => "sounds/drn/door/roller.sound",
			0 when steelSwing => "sounds/drn/door/metal_open.sound",
			0 => "sounds/sbox/doors/door-open-wood.sound",
			1 when manhole => "sounds/drn/door/manhole_close.sound",
			1 when sliding => "sounds/drn/door/roller.sound",
			1 when steelSwing => "sounds/drn/door/metal_close.sound",
			1 => "sounds/sbox/doors/door-wood-close-start.sound",
			2 when steelSwing => "sounds/drn/door/metal_close_end.sound",
			2 => "sounds/sbox/doors/door-wood-close-end.sound",
			3 => "sounds/drn/door/locked.sound",
			4 => "sounds/drn/door/lock.sound",
			5 when steel => "sounds/drn/door/metal_knock.sound",
			5 => "sounds/drn/door/knock.sound",
			6 => "sounds/drn/door/unlock.sound",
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
		Move( caller );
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

	[Rpc.Host]
	private void RequestKnock( int expectedRevision )
	{
#if SERVER
		HandleKnock( expectedRevision );
#else
		DevKnock( expectedRevision );
#endif
	}

	private void HandleKnock( int expectedRevision )
	{
		if ( !DowntownHost.Active || expectedRevision != Revision || Revision is < 1 or int.MaxValue ||
			!DowntownDoorUse.TryUse( Rpc.Caller, this, expectedRevision, Revision ) ) return;
		Revision++;
		var now = RealTime.NowDouble;
		if ( now < nextKnock ) return;
		nextKnock = now + 1.0;
#if SANDBOX
		Feedback( 5 );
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
		// Keys still open a proven vacant door. An unreadable title must never be treated as vacant.
		var vacant = groupId is not null &&
			DrnPropertyDoors.TryGetOwner( Scene, DowntownOpenings.MapId, groupId, out var owner ) && owner == 0 &&
			!DrnPropertyDoors.IsHeld( Scene, DowntownOpenings.MapId, groupId );
		if ( groupId is not null && !vacant )
		{
			if ( !DrnPropertyDoors.TryGetDoorRights( Scene, caller, GameObject, out _, out var canLock ) )
			{
				Revision++;
#if SANDBOX
				Feedback( 3 );
#endif
				return;
			}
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
			Feedback( primary ? 4 : 6 );
#endif
			return;
		}

		// A public door: keys open and close it, as before.
		if ( IsOpen == primary || (primary && cityDoor && DowntownCity.LockedDown( Scene, caller )) )
		{
			Revision++;
			return;
		}
		Move( caller );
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

	private void Move( Connection caller = null )
	{
		Revision++;
		opening = !IsOpen;
		if ( opening && alternateAngle.HasValue && caller is not null &&
			DowntownDoorUse.ActorPosition( caller, this ) is Vector3 actorPosition )
		{
			var local = closed.PointToLocal( actorPosition );
			if ( local.IsFinite )
			{
				// The usual left/right hinge turn moves the leaf toward local +X.
				// Choose the clear arc on the opposite side of the caller.
				var towardPositive = rightHinged ? -MathF.Abs( primaryAngle ) : MathF.Abs( primaryAngle );
				var desired = local.x > 0f ? -towardPositive : towardPositive;
				var alternate = alternateAngle.Value == desired;
				openAngle = alternate ? alternateAngle.Value : primaryAngle;
				pivot = alternate ? alternatePivot : primaryPivot;
			}
		}
		IsMoving = true;
		travel = 0;
#if SANDBOX
		Feedback( opening ? 0 : 1 );
#endif
	}

	internal void CloseLockedShutter()
	{
		if ( DowntownHost.Active && Networking.IsHost && !IsProxy && IsLocked && IsOpen && !IsMoving ) Move();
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

		var fraction = Math.Clamp( travel / TravelDuration, 0f, 1f );
		var eased = fraction * fraction * (3f - 2f * fraction);
		var angle = opening ? openAngle * eased : openAngle * (1f - eased);
		WorldTransform = slideOffset == Vector3.Zero
			? closed.RotateAround( pivot, Rotation.FromAxis( closed.Rotation.Up, angle ) )
			: new Transform( closed.Position + slideOffset * (opening ? eased : 1f - eased), closed.Rotation );
		if ( fraction < 1f ) return;

		IsOpen = opening;
		IsMoving = false;
#if SANDBOX
		if ( !opening ) Feedback( 2 );
#endif
	}
}
