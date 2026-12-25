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

	/// <summary>Drops a removed map's doors, so this registry never keeps an old scene in memory.</summary>
	internal static void Forget( Scene scene )
	{
		foreach ( var key in Instances.Keys )
			if ( ReferenceEquals( key.Scene, scene ) ) Instances.Remove( key );
	}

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
				root.AddComponent<DrnPropertyDoorStatus>();
			}

			var door = root.AddComponent<DowntownDoor>();
#if SANDBOX
			// Only the nine vertical garages expose a button receiver. Storefront sliders use Circuit.
			if ( opening.Id is "downtown.roller001" or "downtown.roller002" or "downtown.roller003"
				or "downtown.roller008" or "downtown.roller009" or "downtown.roller010" or "downtown.roller011" or "downtown.roller012" or "downtown.roller013" )
				root.AddComponent<DowntownGarageSignals>();
#endif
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
	internal static bool FittedFlushSteel( string id ) =>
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
		"downtown.roller008" or "downtown.roller009" or "downtown.roller010" or "downtown.roller011" or "downtown.roller012" or "downtown.roller013" => 4.5f,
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

	/// <summary>The surveyed row of a door: its closed place.</summary>
	internal static bool TryRow( string id, out DowntownOpening row )
	{
		foreach ( var authored in DowntownOpenings.Surveyed )
			if ( authored.Id == id ) { row = authored; return true; }
		foreach ( var pair in DowntownFit.MeasuredPairs )
			foreach ( var left in new[] { true, false } )
				if ( pair.Leaf( left ).Id == id ) { row = pair.Leaf( left ); return true; }
		foreach ( var site in DowntownFit.MeasuredSingles )
			if ( site.Id == id ) { row = site; return true; }
		row = default;
		return false;
	}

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
		return DowntownOpenings.IsPublicSingle( opening ) ||
			DowntownFit.PublicPair.Leaf( true ) == opening || DowntownFit.PublicPair.Leaf( false ) == opening;
	}
}

#if !SERVER
internal static class DowntownDoorModels
{
	// Every swinging leaf is an official Facepunch door. The map mounts 01d and 04b itself; they also stand in
	// while the other families download, or offline. A hinge-origin leaf extends towards -Y.
	// Mirroring turns the entire scaled child about its centre.
	private const string Root = "models/props/trim_sheets/doors/";
	private static readonly string[] Wood = { "wooden_doors/wooden_door_01d", "wooden_doors/wooden_door_01c" };
	private static readonly string[] Steel = { "metal_doors/metal_door_04b", "metal_doors/metal_door_01a" };
	private static Model woodFromMap;
	private static Model steelFromMap;

#if SANDBOX
	// Share positive and negative probes across all leaves of each of the six fitted families.
	// Retry even after a cloud hit so a late local mount still takes priority.
	[SkipHotload]
	private static readonly Dictionary<string, double> ProbedUntil = new();
	// Models on their own: the engine empties static model tables at shutdown, but cannot see a model inside a tuple.
	[SkipHotload]
	private static readonly Dictionary<string, Model> Leaves = new();
	internal static Model Resolve( string family, bool steel, out double nextDoorModelProbeAt )
	{
		var now = RealTime.NowDouble;
		if ( !ProbedUntil.TryGetValue( family, out var until ) || now >= until )
		{
			var folder = steel ? "metal_doors" : "wooden_doors";
			var leaf = FindMounted( $"{folder}/{family}" ) ?? Fetch( $"facepunch.{family}" );
			if ( !leaf.IsValid() || leaf.IsError ) leaf = null;
			ProbedUntil[family] = until = now + .25;
			Leaves[family] = leaf;
		}
		nextDoorModelProbeAt = until;
		return Leaves.GetValueOrDefault( family );
	}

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

#if SANDBOX && !SERVER
// Enabling a renderer creates a fresh scene object and replays its material slots.
internal sealed class DowntownDoorRenderer : ModelRenderer
{
	/// <summary>The door whose baked light this uses, for parts that do not hang under it.</summary>
	internal string Door { get; set; }

	protected override void OnEnabled()
	{
		base.OnEnabled();
		ApplyDoorLighting();
	}

	internal void ApplyDoorLighting()
	{
		if ( SceneObject is not { } obj ) return;
		obj.Batchable = false;
		var door = Door ?? GameObject.Parent?.Name;
		obj.Flags.NeedsLightProbe = !DowntownDoorLighting.Bind( obj, door, Model );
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
	private double nextLeafCheck;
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
	// Nominal render stock. TrimTransform seats the hinge edge against the double-action
	// link without shifting the latch. An inset spindle keeps the full width.
	// Single latches stop at 1.4. TrimTransform extends paired latches to the meeting line.
	private const float HingeReach = 1.45f;
	private const float LatchReach = 1.4f;
	private readonly record struct Shape( Vector3 Size, bool Steel, bool Sliding, bool Manhole, bool Flush, bool TwoPanel, bool FivePanel, bool Glazed );
#if SANDBOX
	// Procedural geometry can change without changing its shape key.
	[SkipHotload]
#endif
	private static readonly Dictionary<Shape, Model> Models = new();
	private TimeSince lastAttempt;
	private GameObject visual;
	private bool hasTrim;
	private Vector3 meshCenter;
	private Vector3 meshScale;
	private bool mirrored;
	private bool attempted;
#if SANDBOX
	// Rebind surviving visuals once to the rebuilt cache, keeping the old child for cleanup.
	[SkipHotload]
#endif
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
	private global::Transform TrimTransform( float swing = 0f )
	{
		var turn = mirrored ? Rotation.FromYaw( 180f ) : Rotation.Identity;
		var scale = meshScale;
		var center = Vector3.Zero;
#if SANDBOX
		if ( !Sliding && PinDistance > 0 )
		{
			// Close the meeting seam without putting a stationary mullion across a double door.
			var width = LeafSize.y + HingeReach + LatchReach;
			// A face pivot lets the opposite latch corner cross the seam at small angles.
			// Limit the moving edge to its half of the opening. Keep full width at rest.
			var reach = LeafSize.y + 1.5f;
			var retreat = MathF.Min( LeafSize.x * MathF.Abs( swing ), LeafSize.x * LeafSize.x / reach );
			var extra = PairClearance > 0 ? 1.5f - LatchReach - retreat : 0f;
			var cut = PinDistance < LeafSize.y * .5f - .01f ? 0f : HingeReach + HingeReveal;
			var ratio = (width + extra - cut) / width;
			var height = PairClearance > 0 ? (LeafSize.z + PairClearance - .1f) / (LeafSize.z + .9f) : 1f;
			scale *= new Vector3( 1, ratio, height );
			center = new Vector3( 0, (LeafSize.y * .5f + HingeReach) * (1 - ratio) - cut, 0 );
		}
#endif
		var offset = new global::Transform( Vector3.Zero, turn ).PointToWorld( center - meshCenter * scale );
		return new global::Transform( offset, turn, scale );
	}

	private void EnsureVisual()
	{
#if SANDBOX
		if ( Sliding && !Manhole && UpdateShutter() )
		{
			if ( visual.IsValid() ) visual.Destroy();
			visual = null;
			return;
		}
#endif
		// A late style or dimension update must invalidate only this leaf's rendered copy.
		var glazed = false;
#if SANDBOX
		glazed = Glazed;
#endif
		var shape = new Shape( LeafSize, Steel, Sliding, Manhole, FlushSteel, WoodPanel, FivePanelWood, glazed );
		var changed = lastShape != shape;
		Model preferred = null;
#if SANDBOX
		if ( Manhole ) EnsureStreetSeat();
		else if ( streetSeat is not null ) RemoveStreetSeat();
		var needsAsset = !Sliding && LeafSize.z != 95;
		// Only skip visual selection. OnUpdate still aligns the moving hinge and retries hardware.
		if ( !changed && mirrored == RightHinged && visual.IsValid() &&
			(!needsAsset || RealTime.NowDouble < nextLeafCheck) ) return;

		// A substitute 01a wood leaf would introduce a window into a solid door, so the stand-in is
		// always the map's own solid 01d or 04b, until the exact mounted or public asset is available.
		if ( needsAsset )
		{
			var family = FlushSteel ? "metal_door_04b" : Steel ? "metal_door_01a" : glazed ? "wooden_door_01a" : FivePanelWood ? "wooden_door_01b" :
				WoodPanel ? "wooden_door_01d" : "wooden_door_01c";
			preferred = DowntownDoorModels.Resolve( family, Steel || FlushSteel, out nextLeafCheck ) ??
				DowntownDoorModels.Find( Steel || FlushSteel );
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
		if ( !Sliding && LeafSize.z != 95 ) model = DowntownDoorModels.Find( Steel || FlushSteel );
#endif
		var mounted = model is not null;
		// The custody grilles and manholes are ours, and a storefront slider is our panel in the engine's shutter finish.
		// Anything with no model yet falls through to the engine's plain box below: a solid door must never be invisible.
		if ( model is null && (Sliding || LeafSize.z == 95) && (!Models.TryGetValue( shape, out model ) || !model.IsValid() || model.IsError) )
		{
			try
			{
				model = Manhole ? Model.Load( ManholeLid ) : Sliding ? CreateSlideModel( LeafSize ) :
					CreateCellModel( LeafSize + new Vector3( 0, HingeReach + LatchReach, 0 ) );
				if ( model is not null && model.IsError ) model = null;
			}
			catch
			{
				model = null;
			}

			if ( model is not null ) Models[shape] = model;
		}
		// The lid has no stand-in. Try its model again shortly.
		if ( model is null && Manhole ) return;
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
#if SANDBOX
			var renderer = visual.AddComponent<DowntownDoorRenderer>();
			model = DowntownDoorLighting.Chart( model, GameObject.Name );
#else
			var renderer = visual.AddComponent<ModelRenderer>();
#endif
			renderer.Model = model;
			renderer.Tint = hasTrim ? new Color( 1f, 1f, 1f ) : Steel ? new Color( .28f, .32f, .36f ) : new Color( .42f, .25f, .13f );
#if SANDBOX
			renderer.ApplyDoorLighting();
#endif
		}
		catch
		{
			if ( visual.IsValid() ) visual.Destroy();
			visual = null;
		}
	}

	// A storefront panel. The nine vertical shutters are drawn by UpdateShutter instead.
	private static Model CreateSlideModel( Vector3 size )
	{
#if SANDBOX
		return size.y < size.x ? DowntownShutter.Panel( size ) : null;
#else
		return null;
#endif
	}

#if SANDBOX
	// Iron frame and concrete pad seated in the map's shaft lip. A fixed visual,
	// independent of the sliding lid, including for clients joining mid-travel.
	private GameObject streetSeat;
	[SkipHotload] private bool seatReady;
	private TimeSince seatAttempt;

	protected override void OnDisabled()
	{
		RemoveStreetSeat();
		RemoveShutter();
		base.OnDisabled();
	}

	private void RemoveStreetSeat()
	{
		if ( streetSeat.IsValid() ) streetSeat.Destroy();
		streetSeat = null;
		seatReady = false;
	}

	private void EnsureStreetSeat()
	{
		if ( seatReady && streetSeat.IsValid() ) return;
		if ( streetSeat.IsValid() ) RemoveStreetSeat();
		if ( seatAttempt < 1f ) return;
		seatAttempt = 0;
		foreach ( var opening in DowntownSlides.Rows )
		{
			if ( GameObject.Name != "Downtown door " + opening.Id ) continue;
			var frame = Model.Load( "models/drn/street/manhole_frame.vmdl" );
			var pad = Model.Load( "models/drn/street/manhole_apron.vmdl" );
			if ( frame is null || frame.IsError || pad is null || pad.IsError ) return;
			streetSeat = Scene.CreateObject( false );
			streetSeat.Name = "Downtown street manhole surround";
			streetSeat.NetworkMode = NetworkMode.Never;
			streetSeat.Flags |= GameObjectFlags.NotSaved;
			// The road and the shaft lip are both at world Z -8.
			streetSeat.WorldPosition = new Vector3( opening.Center.x, opening.Center.y, -8f );
			streetSeat.AddComponent<ModelRenderer>().Model = frame;
			streetSeat.AddComponent<ModelRenderer>().Model = pad;
			streetSeat.Enabled = true;
			seatReady = true;
			return;
		}
	}
#endif

	// Built by Assets/models/drn/street/build-street.py. Local X is up, as in the fitted row.
	private const string ManholeLid = "models/drn/street/manhole_lid.vmdl";

#if SANDBOX
	// Coated and oxidized steel retains a diffuse response in shade. Keep the
	// shared source materials untouched (rollers and reveal strips use them too).
	[SkipHotload]
	private static readonly Dictionary<Material, Material> CoatedFinishes = new();

	private static Material CoatedFinish( Material source, float metalness )
	{
		if ( CoatedFinishes.TryGetValue( source, out var cached ) && cached.IsValid && !cached.IsError ) return cached;
		var finish = source.CreateCopy();
		if ( finish is null || finish.IsError || ReferenceEquals( finish, source ) ) return source;
		finish.SetFeature( "F_METALNESS_TEXTURE", 0 );
		finish.Set( "g_flMetalness", metalness );
		CoatedFinishes[source] = finish;
		return finish;
	}
#endif

	// Only the nine custody leaves are open grilles. No official cell door is mounted by the map.
	private static Model CreateCellModel( Vector3 size )
	{
		var body = Material.Load( "materials/drn/door/cell_bars.vmat" );
#if SANDBOX
		if ( body is not null && !body.IsError ) body = CoatedFinish( body, .22f );
#endif
		if ( body is null || body.IsError ) body = Material.Load( "materials/dev/primary_white_vertexcolor.vmat" );
		if ( body is null || body.IsError ) return null;

		var w = size.y;
		var h = size.z + .8f;
		var bounds = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( size.x + 5.5f, w, h ) );
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		void Block( float y, float z, float depth, float width, float height ) =>
			AddBox( vertices, indices, new Vector3( 0, y, z ), new Vector3( depth, width, height ) );

		// Keep the perimeter inside the same finished width used by the pivot and stationary jamb.
		foreach ( var edge in new[] { -1, 1 } )
		{
			Block( edge * (w / 2 - 1.5f), 0, 2, 3, h );
			Block( 0, edge * (h / 2 - 2), 2, w - 6, 4 );
		}
		for ( var i = -7; i <= 7; i++ )
			Block( i * (w - 6) / 16, 0, 1.35f, 1.35f, h - 8 );
		Block( 0, -4, 1.8f, w - 6, 3 );

		var mesh = new Mesh( body );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;
		return Model.Builder.AddMesh( mesh ).WithHullBounds( bounds ).WithViewBounds( bounds )
			.WithName( $"downtown/door_cell_{size.x:0.##}x{w:0.##}x{h:0.##}" ).WithSurface( "metal" ).Create();
	}

	// Project in leaf units so adjacent mouldings share the same grain and texel density.
	private static Vertex TiledVertex( Vector3 p, Vector3 normal, bool verticalX )
	{
		// V follows the upright axis. End caps use the other axis instead.
		var alongX = verticalX ? normal.x == 0 : normal.z != 0;
		var tangent = alongX ? new Vector3( 0, -normal.z, normal.y ) : new Vector3( -normal.y, normal.x, 0 );
		var u = p.x * tangent.x + p.y * tangent.y + p.z * tangent.z;
		return new Vertex( p, normal, tangent, new Vector4( u / 48f, (alongX ? p.x : p.z) / 48f, 0, 0 ) );
	}

	internal static void AddBox( List<Vertex> vertices, List<int> indices, Vector3 center, Vector3 size, bool verticalX = false )
	{
		var half = size * 0.5f;
		AddFace( vertices, indices, center, new Vector3( half.x, -half.y, -half.z ),
			new Vector3( half.x, half.y, -half.z ), new Vector3( half.x, half.y, half.z ),
			new Vector3( half.x, -half.y, half.z ), new Vector3( 1, 0, 0 ), verticalX );
		AddFace( vertices, indices, center, new Vector3( -half.x, half.y, -half.z ),
			new Vector3( -half.x, -half.y, -half.z ), new Vector3( -half.x, -half.y, half.z ),
			new Vector3( -half.x, half.y, half.z ), new Vector3( -1, 0, 0 ), verticalX );
		AddFace( vertices, indices, center, new Vector3( -half.x, half.y, -half.z ),
			new Vector3( -half.x, half.y, half.z ), new Vector3( half.x, half.y, half.z ),
			new Vector3( half.x, half.y, -half.z ), new Vector3( 0, 1, 0 ), verticalX );
		AddFace( vertices, indices, center, new Vector3( half.x, -half.y, -half.z ),
			new Vector3( half.x, -half.y, half.z ), new Vector3( -half.x, -half.y, half.z ),
			new Vector3( -half.x, -half.y, -half.z ), new Vector3( 0, -1, 0 ), verticalX );
		AddFace( vertices, indices, center, new Vector3( -half.x, -half.y, half.z ),
			new Vector3( half.x, -half.y, half.z ), new Vector3( half.x, half.y, half.z ),
			new Vector3( -half.x, half.y, half.z ), new Vector3( 0, 0, 1 ), verticalX );
		AddFace( vertices, indices, center, new Vector3( -half.x, half.y, -half.z ),
			new Vector3( half.x, half.y, -half.z ), new Vector3( half.x, -half.y, -half.z ),
			new Vector3( -half.x, -half.y, -half.z ), new Vector3( 0, 0, -1 ), verticalX );
	}

	private static void AddFace( List<Vertex> vertices, List<int> indices, Vector3 center,
		Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, bool verticalX )
	{
		var start = vertices.Count;
		vertices.Add( TiledVertex( center + a, normal, verticalX ) );
		vertices.Add( TiledVertex( center + b, normal, verticalX ) );
		vertices.Add( TiledVertex( center + c, normal, verticalX ) );
		vertices.Add( TiledVertex( center + d, normal, verticalX ) );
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

	// Only vertical rollers have an inside switch. Remote clients get the receiver
	// at spawn, while the host also has the travel vector if the switch is missing.
	private bool IsButtonGarage
	{
		get
		{
#if SANDBOX && !SERVER
			if ( GameObject.GetComponent<DowntownGarageSignals>( true ) is not null ) return true;
#endif
			return slideOffset.z > 0 && slideOffset.x == 0 && slideOffset.y == 0;
		}
	}

	// Known on every client. The job door key is not.
	private bool IsManhole => GetComponent<DowntownDoorPresentation>()?.Manhole == true;

	private bool CanUseLeaf => Active && !IsMoving && Revision is > 0 and < int.MaxValue && !IsButtonGarage;

	private bool CanInteract( Component.IPressable.Event e )
	{
#if SANDBOX && !SERVER
		return e.Source is PlayerController controller && CanReach( controller );
#else
		return CanUseLeaf;
#endif
	}

#if SANDBOX && !SERVER
	// Hover can report a swept hit past the usable edge. A fresh eye ray must hit this leaf first.
	internal bool CanReach( PlayerController controller )
	{
		var pawn = Player.FindLocalPlayer();
		return (CanUseLeaf || CanUseFitting) &&
			controller.IsValid() && controller.Active && controller.EnablePressing &&
			pawn.IsValid() && ReferenceEquals( pawn.Controller, controller ) &&
			DowntownDoorUse.LocalPawnAims( GameObject );
	}
#endif

#if SANDBOX && !SERVER
	// A garage leaf is never usable itself, but a keypad fitted to it is. The game presses the first pressable on the
	// object, which is this leaf, so the leaf must accept the press and hand it on.
	private bool CanUseFitting => Active && !IsMoving && Revision is > 0 and < int.MaxValue && IsButtonGarage &&
		DrnCircuitPreview.HasHardware( GameObject );
#endif

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => CanInteract( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController || !CanInteract( e ) ) return false;
#if SANDBOX && !SERVER
		if ( DrnCircuitPreview.TryPress( GameObject, e, out var handled ) ) return handled;
#endif
		if ( IsButtonGarage ) return false;
		RequestUse( Revision );
		return true;
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		if ( !CanInteract( e ) ) return null;
		var description = IsManhole ? "Manhole cover" :
			IsOpen ? "Door is open" : IsLocked ? "Door is locked" : "Door is closed";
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
		if ( !IsMoving && GetComponent<DowntownDoorPresentation>()?.Manhole != true ) RequestKeys( Revision, primary );
	}

	internal void Knock()
	{
		if ( !IsButtonGarage && GetComponent<DowntownDoorPresentation>()?.Manhole != true ) RequestKnock( Revision );
	}

	// 0 open, 1 close start, 2 close end, 3 locked, 4 lock, 5 knock, 6 unlock.
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void Feedback( int stage )
	{
#if !SERVER
		var presentation = GetComponent<DowntownDoorPresentation>();
		var sliding = presentation?.Sliding == true;
		var manhole = presentation?.Manhole == true;
		var steel = presentation?.Steel == true;
		var steelSwing = steel && !sliding;
		var roller = TravelDuration > 3f ? "sounds/drn/door/roller_long.sound" : "sounds/drn/door/roller.sound";
		// The fitted roller and manhole prefabs have movement cues, not a second wood latch at travel end.
		if ( stage == 2 && sliding ) return;
		var sound = stage switch
		{
			0 when manhole => "sounds/drn/door/manhole_open.sound",
			0 when sliding => roller,
			0 when steelSwing => "sounds/drn/door/metal_open.sound",
			0 => "sounds/drn/door/wood_open.sound",
			1 when manhole => "sounds/drn/door/manhole_close.sound",
			1 when sliding => roller,
			1 when steelSwing => "sounds/drn/door/metal_close.sound",
			1 => "sounds/drn/door/wood_close.sound",
			2 when steelSwing => "sounds/drn/door/metal_close_end.sound",
			2 => "sounds/drn/door/wood_close_end.sound",
			3 => "sounds/drn/door/locked.sound",
			4 => "sounds/drn/door/lock.sound",
			5 when steel => "sounds/drn/door/metal_knock.sound",
			5 => "sounds/drn/door/knock.sound",
			6 => "sounds/drn/door/unlock.sound",
			_ => null
		};
		if ( sound is null ) return;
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
		if ( !DowntownHost.Active || IsButtonGarage ) return;
#if SERVER && SANDBOX
		// Installed hardware handles Use.
		if ( DrnCircuitPreview.HasHardware( GameObject ) ) return;
#endif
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

	// Use the host-assigned key, independent of the client presentation or a historical title.
	private bool IsPublicHatch => JobDoorKey is "downtown-manhole001" or "downtown-manhole002";

	private void HandleKnock( int expectedRevision )
	{
		if ( !DowntownHost.Active || IsPublicHatch || IsButtonGarage || expectedRevision != Revision || Revision is < 1 or int.MaxValue ||
			!DowntownDoorUse.TryUse( Rpc.Caller, this, expectedRevision, Revision ) ) return;
		Revision++;
		var now = RealTime.NowDouble;
		if ( now < nextKnock ) return;
		nextKnock = now + 1.0;
#if SANDBOX
		Feedback( 5 );
#endif
	}

	// Activity log (Docs/Logging.md): a property door locked or unlocked with the keys.
	partial void LogKeys( Connection caller, bool locked );

	private void HandleKeys( int expectedRevision, bool primary )
	{
		if ( IsPublicHatch || !DowntownHost.Active ) return;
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
			LogKeys( caller, primary );
#if SANDBOX
			Feedback( primary ? 4 : 6 );
#endif
			return;
		}

		// Keys can still secure owned garages, but never drive the roller. TryUse has spent this
		// revision, so move it on or the inside button would be refused until the map reloads.
		if ( IsButtonGarage )
		{
			Revision++;
			return;
		}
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

	private void Move( Connection caller = null, bool pull = false )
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
				// Pull toward the caller only when both arcs are clear.
				var towardPositive = rightHinged ? -MathF.Abs( primaryAngle ) : MathF.Abs( primaryAngle );
				var desired = (local.x > 0f) != pull ? -towardPositive : towardPositive;
				var alternate = alternateAngle.Value == desired;
				openAngle = alternate ? alternateAngle.Value : primaryAngle;
				pivot = alternate ? alternatePivot : primaryPivot;
			}
		}
		IsMoving = true;
		travel = 0;
		if ( opening ) ShutOtherPanel();
#if SANDBOX
		Feedback( opening ? 0 : 1 );
#endif
	}

	// Host only: storefront panels slide past each other, so with both open each stands in the other's gap and
	// nobody can walk through. The panel that opened last stays open and the other one shuts.
	private void ShutOtherPanel()
	{
		var key = JobDoorKey switch
		{
			"downtown-roller004" => "downtown-roller005",
			"downtown-roller005" => "downtown-roller004",
			"downtown-roller006" => "downtown-roller007",
			"downtown-roller007" => "downtown-roller006",
			_ => null
		};
		if ( key is null ) return;
		DowntownDoor other = null;
		foreach ( var door in Scene.GetAllComponents<DowntownDoor>() )
			if ( door.JobDoorKey == key ) { other = door; break; }
		if ( other.IsValid() && other.IsOpen && !other.IsMoving ) other.Move();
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
		if ( !IsPublicHatch && groupId is not null && DrnPropertyDoors.IsHeld( Scene, DowntownOpenings.MapId, groupId ) ) return false;
		IsLocked = false;
		return true;
	}

#if SANDBOX
	private bool IsRollUp => slideOffset.z > 0 && slideOffset.x == 0 && slideOffset.y == 0;

	// A motor: a short run-up, a steady speed and a short stop, ending on the sound's closing thud.
	private static float Roll( float t )
	{
		const float ramp = .12f;
		t = Math.Clamp( t, 0f, 1f );
		var near = MathF.Min( t, 1f - t );
		var part = near < ramp ? near * near / (2f * ramp * (1f - ramp)) : (near - ramp * .5f) / (1f - ramp);
		return t < .5f ? part : 1f - part;
	}
#endif

	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
#if SERVER && SANDBOX
		if ( circuitTitle is not null && DowntownHost.Active && !IsProxy ) CheckCircuitTitle();
#endif
		if ( cityDoor && DowntownHost.Active && !IsProxy ) CloseAtLockdown();
		if ( !DowntownHost.Active || IsProxy || !IsMoving ) return;

		var fraction = Math.Clamp( travel / TravelDuration, 0f, 1f );
		var eased = fraction * fraction * (3f - 2f * fraction);
		var angle = opening ? openAngle * eased : openAngle * (1f - eased);
		if ( slideOffset == Vector3.Zero )
			WorldTransform = closed.RotateAround( pivot, Rotation.FromAxis( closed.Rotation.Up, angle ) );
		else
		{
#if SANDBOX
			if ( !IsPublicHatch ) eased = Roll( fraction );
#endif
			var offset = slideOffset * (opening ? eased : 1f - eased);
			if ( IsPublicHatch )
			{
				// Lift clear of the lip before sliding. Reverse the same path when closing.
				var t = opening ? fraction : 1f - fraction;
				static float Ease( float x )
				{
					x = Math.Clamp( x, 0f, 1f );
					return x * x * (3f - 2f * x);
				}
				const float lift = 4.1f;
				var height = lift * Ease( t / .2f ) - (lift - slideOffset.z) * Ease( (t - .9f) / .1f );
				offset = (slideOffset * Ease( (t - .2f) / .7f )).WithZ( height );
			}
#if SANDBOX
			// A roll-up shutter shortens into its header. Keep the top of the box fixed so the collision ends at
			// the bottom bar and never enters the floor above. The drawn curtain follows this height.
			if ( IsRollUp )
			{
				var remaining = 1f - offset.z / GetComponent<DowntownDoorPresentation>().LeafSize.z;
				WorldTransform = new Transform( closed.Position + offset * .5f, closed.Rotation, new Vector3( 1, 1, remaining ) );
			}
			else
#endif
				WorldTransform = new Transform( closed.Position + offset, closed.Rotation );
		}
		if ( fraction < 1f ) return;

		IsOpen = opening;
		IsMoving = false;
		// Both can be on their way open at once. Settle it when the later one arrives.
		if ( opening ) ShutOtherPanel();
#if SANDBOX
		if ( !opening ) Feedback( 2 );
#endif
	}
}
