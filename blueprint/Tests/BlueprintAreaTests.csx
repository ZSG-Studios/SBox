using System.Text.Json.Nodes;

/// <summary>
/// The area copy's box: it takes what it touches, stands on a floor, keeps a chair someone sits in, and its
/// bounds aren't pulled to the world's zero point by an object with no collider.
/// </summary>
public static class BlueprintAreaTests
{
	public static string Run()
	{
		var check = new BlueprintCheck();
		var world = new BlueprintTestWorld( -8 );
		try
		{
			System.Func<GameObject, bool> all = ( GameObject go ) => true;
			var box = BlueprintSelector.AreaBox( world.Base, 200f, 4096f );

			var wall = world.Prop( new Vector3( 160f, 0f, 0f ) );
			wall.WorldScale = new Vector3( 4f, 1f, 1f );
			var outside = world.Prop( new Vector3( 0f, 200f, 0f ) );
			var taken = BlueprintSelector.Area( Game.ActiveScene, box, false, all );
			check.True( !box.Contains( wall.WorldPosition ) && taken.Contains( wall ), "a long wall reaching into the box is taken" );
			check.True( !taken.Contains( outside ), "a prop that doesn't touch the box is left" );

			// Welded to a taken prop from outside the box: something small comes along, a big prop stays out and is named.
			var hull = world.Prop( new Vector3( 0f, 320f, 0f ) );
			var lamp = world.Prop( new Vector3( 0f, 380f, 0f ) );
			var slab = world.Prop( new Vector3( 0f, 480f, 0f ) );
			slab.WorldScale = new Vector3( 4f, 4f, 1f );
			var chosen = new List<GameObject> { hull };
			var beyond = new HashSet<GameObject>();
			var links = new Dictionary<GameObject, List<GameObject>> { [hull] = new List<GameObject> { lamp, slab }, [lamp] = new List<GameObject> { hull } };
			BlueprintSelector.Attached( chosen, links, all, 0, beyond );
			check.True( chosen.Count == 2 && chosen[1] == lamp, "a small welded object comes along" );
			check.True( beyond.Count == 1 && beyond.Contains( slab ), "a big one stays out and is named" );
			chosen = new List<GameObject> { hull };
			beyond.Clear();
			BlueprintSelector.Attached( chosen, links, all, 1, beyond );
			check.True( chosen.Count == 1 && beyond.Count == 2, "with no room left, both are named" );

			// The kept reach passes a far object over without measuring it again, until it is resized or the time is up.
			var reach = new BlueprintReach();
			var away = world.Prop( new Vector3( 0f, 900f, 0f ) );
			check.True( !reach.Touches( box, away, 0 ) && !reach.Touches( box, away, 1 ) && reach.Measured == 1, "a far object is measured once" );
			check.True( reach.Touches( box, wall, 1 ), "a long wall is still touched" );
			away.WorldScale = new Vector3( 1f, 40f, 1f );
			check.True( reach.Touches( box, away, 2 ) && reach.Measured == 3, "a resized one is measured again" );
			away.WorldScale = Vector3.One;
			reach.Touches( box, away, 3 );
			check.True( !reach.Touches( box, away, 100 ) && reach.Measured == 5, "and so is one measured long ago" );

			// A sign grows its box collider and nothing else.
			var growing = away.GetComponent<BoxCollider>() ?? away.AddComponent<BoxCollider>();
			reach.Touches( box, away, 101 );
			growing.Scale = new Vector3( 16f, 2000f, 16f );
			check.True( reach.Touches( box, away, 102 ), "a grown box collider is measured again" );
			growing.Scale = new Vector3( 16f, 16f, 16f );

			// With more to measure than a request may, the job measures first and still takes what the box touches.
			var scanner = BlueprintPasteDriver.For( Game.ActiveScene );
			var atOnce = scanner.AreaScanAtOnce;
			scanner.AreaScanAtOnce = 0;
			try
			{
				check.Equal( null, world.CopyArea( Vector3.Zero, 200f, false ), "a copy that measures in slices" );
				check.True( world.LastCopyRefusal is null && world.LastCount >= 1, "and is held" );
			}
			finally { scanner.AreaScanAtOnce = atOnce; }

			// A loose prop welded to a taken one is copied, so it isn't named as left out.
			var bolted = world.Loose( new Vector3( 0f, -60f, 0f ) );
			bolted.AddComponent<Prop>( false );
			world.Weld( wall, bolted );
			var copying = BlueprintHost.Hooks().Copy( new BlueprintSelection { Caller = world.Caller, Player = world.Player, Point = world.Base, Area = true, AreaSize = 200f } );
			var made = BlueprintCallers.For( world.Caller ).CopyJob;
			check.True( !copying.Refused && made is not null && made.Unowned == 1, "only the loose prop that stayed out is named" );
			made?.Stop();

			// A small plain prop pulls in nothing further, a device does; a device is one by its own root.
			var block = world.Prop( new Vector3( -200f, 320f, 0f ) );
			var next = world.Prop( new Vector3( -200f, 380f, 0f ) );
			var last = world.Prop( new Vector3( -200f, 440f, 0f ) );
			var chain = new Dictionary<GameObject, List<GameObject>> { [hull] = new List<GameObject> { block }, [block] = new List<GameObject> { next }, [next] = new List<GameObject> { last } };
			chosen = new List<GameObject> { hull };
			beyond.Clear();
			BlueprintSelector.Attached( chosen, chain, all, 0, beyond );
			check.True( chosen.Count == 2 && beyond.Contains( next ), "a chain of small props isn't followed" );
			block.AddComponent<PointLightEntity>();
			chosen = new List<GameObject> { hull };
			beyond.Clear();
			BlueprintSelector.Attached( chosen, chain, all, 0, beyond );
			check.True( chosen.Count == 3 && beyond.Contains( last ), "what is fixed to a device comes too" );
			var motor = new GameObject( slab, true, "blueprint_test_motor" );
			motor.AddComponent<PointLightEntity>();
			chosen = new List<GameObject> { hull };
			BlueprintSelector.Attached( chosen, links, all, 0, beyond );
			check.True( !chosen.Contains( slab ), "a control on a child doesn't make a big prop a device" );

			var floor = BlueprintArea.Center( world.Base, Vector3.Up, 200f );
			check.Near( world.Base.z + 96f, floor.z, 0.01f, "on a floor the box stands on the surface" );
			check.Near( world.Base.z - 96f, BlueprintArea.Center( world.Base, Vector3.Down, 200f ).z, 0.01f, "under a ceiling it hangs" );
			check.Near( world.Base.z, BlueprintArea.Center( world.Base, Vector3.Forward, 200f ).z, 0.01f, "on a wall it stays centred" );

			var loose = world.Loose( new Vector3( 0f, -40f, 0f ) );
			loose.AddComponent<Prop>( false );
			var unowned = new List<GameObject>();
			BlueprintSelector.Area( Game.ActiveScene, box, false, all, 0, null, null, ( GameObject go ) => unowned.Add( go ) );
			check.True( unowned.Contains( loose ), "a loose prop with no owner is reported" );

			var chair = world.Prop( new Vector3( 0f, 40f, 0f ) );
			var sitter = new GameObject( chair, true, "blueprint_test_sitter" );
			sitter.AddComponent<Player>( false );
			check.True( BlueprintSelector.Area( Game.ActiveScene, box, false, all ).Contains( chair ), "a chair someone sits in is taken" );
			check.True( BlueprintSelector.Connected( chair, all ).Contains( chair ), "and copied when aimed at" );
			check.Equal( null, world.Copy( chair ), "it copies" );
			check.True( world.LastText is not null && !world.LastText.Contains( "blueprint_test_sitter" ), "without whoever sits in it" );

			// A copy that throws ends, says so and frees the player's copy slot.
			var session = new BlueprintCaller();
			var broken = new BlueprintCopyJob( Game.ActiveScene, session, Connection.Local, new List<GameObject> { chair }, new Transform( world.Base ), null );
			broken.Access = ( GameObject go ) => { throw new System.InvalidOperationException( "blueprint test" ); };
			session.CopyJob = broken;
			check.True( broken.Step( 1 ) && broken.Refusal == "blueprint.refuse.copy_failed" && session.CopyJob is null, "a copy that throws ends with a refusal" );

			var bare = new GameObject( true, "blueprint_test_bare" );
			bare.WorldPosition = world.Base;
			var bounds = BlueprintArea.CopyBounds( new List<GameObject> { bare }, new Transform( world.Base ) );
			check.True( bounds.Mins.Length < 1f && bounds.Maxs.Length < 1f, "an object with no collider counts where it is" );
			bare.Destroy();

			var loosePart = world.Prop( new Vector3( 0f, -80f, 0f ) );
			var frozenPart = world.Prop( new Vector3( 40f, -80f, 0f ) );
			var body = frozenPart.GetComponent<Rigidbody>();
			body.MotionEnabled = false;
			var held = new List<Rigidbody>();
			BlueprintConstraints.Hold( loosePart, held );
			BlueprintConstraints.Hold( frozenPart, held );
			check.True( held.Count == 1 && !loosePart.GetComponent<Rigidbody>().MotionEnabled, "a loose body is held while it comes in" );
			BlueprintConstraints.LetGo( held, new List<GameObject>() );
			check.True( loosePart.GetComponent<Rigidbody>().MotionEnabled && !body.MotionEnabled, "and let go, the frozen one staying frozen" );

			// A part whose prop is gone keeps its weld; on again, that weld would hold it to the world.
			var lone = world.Prop( new Vector3( 0f, -120f, 0f ) );
			var moved = world.Prop( new Vector3( 40f, -120f, 0f ) );
			var carrier = world.Prop( new Vector3( 80f, -120f, 0f ) );
			var dead = lone.AddComponent<FixedJoint>( false );
			var stale = moved.AddComponent<FixedJoint>( false );
			var live = moved.AddComponent<FixedJoint>( false );
			live.Body = carrier;
			var mounted = new List<GameObject>();
			BlueprintConstraints.Mounts( lone, mounted );
			BlueprintConstraints.Mounts( moved, mounted );
			var coming = new List<Rigidbody>();
			BlueprintConstraints.Hold( lone, coming );
			BlueprintConstraints.Hold( moved, coming );
			var joints = new List<Component> { dead, stale, live };
			BlueprintConstraints.DropLoose( new List<GameObject>(), joints, mounted, coming, new List<GameObject>() );
			BlueprintConstraints.LetGo( coming, new List<GameObject>() );
			check.True( joints.Count == 1 && joints[0] == live, "only the weld with its other end is left" );
			check.True( !lone.GetComponent<Rigidbody>().MotionEnabled, "what lost its only mount stays frozen" );
			check.True( moved.GetComponent<Rigidbody>().MotionEnabled, "what still has one is let go" );

			var alone = world.Prop( new Vector3( 120f, -120f, 0f ) );
			var spare = alone.AddComponent<FixedJoint>( false );
			var entry = new JsonObject { ["Components"] = new JsonArray(
				new JsonObject { [BlueprintSanitizer.IdKey] = spare.Id.ToString(), ["__type"] = "Sandbox.FixedJoint" },
				new JsonObject { ["__type"] = "Sandbox.Rigidbody", ["MotionEnabled"] = true } ) };
			BlueprintConstraints.DropDead( entry, alone );
			check.True( entry["Components"].AsArray().Count == 1, "a copy leaves a dead weld out" );
			check.True( entry["Components"][0]["MotionEnabled"].ToString() == "false", "and copies what hung only on it as frozen" );

			// Every paste runs this: welds and no-collide filters wait, each switched off and written down once.
			var welded = world.Prop( new Vector3( 160f, -120f, 0f ) );
			var weldPart = new GameObject( welded, true, "blueprint_test_weld_part" );
			weldPart.AddComponent<FixedJoint>().Body = carrier;
			var filterPart = new GameObject( welded, true, "blueprint_test_filter" );
			filterPart.AddComponent<PhysicsFilter>();
			var own = welded.AddComponent<FixedJoint>();
			own.Body = carrier;
			var offObjects = new List<GameObject>();
			var offJoints = new List<Component>();
			BlueprintConstraints.Defer( welded, offObjects, offJoints );
			check.True( offObjects.Count == 2 && !weldPart.Enabled && !filterPart.Enabled, "a weld and a filter on their own objects wait" );
			check.True( offJoints.Count == 1 && offJoints[0] == own && !own.Enabled, "so does a weld on the root" );

			var bridged = new JsonObject { ["Components"] = new JsonArray( new JsonObject { ["__type"] = "CircuitWireBridge" }, new JsonObject { ["__type"] = "CircuitWireReceiver" } ) };
			check.Equal( 0, BlueprintCircuitFormat.Check( bridged ), "what Circuit adds for a Sandbox wire is no unsupported part" );

			// The helpers other addons put on a player's object today. Check-Components.ps1 walks the sources for new ones.
			foreach ( var name in new[] { "CircuitDoorMotion", "CircuitDoorPressTarget", "CircuitDoorUndoToken", "CircuitHardwareUndo",
				"CircuitWireUndoToken", "CircuitChipHologram", "CircuitHelpDriver", "CircuitLabelScreens", "CircuitLookPanels",
				"CircuitTickRunner", "CircuitWireScene", "SignScreen", "SurfaceState", "SurfaceUndoMarker", "SafeguardGuard", "AccessTabletView" } )
			{
				var holder = new JsonObject { ["Components"] = new JsonArray( new JsonObject { ["__type"] = name } ) };
				var trimmed = BlueprintTrim.Trim( holder, new HashSet<string>() );
				check.True( trimmed != BlueprintTrim.Unfit && BlueprintCircuitFormat.Check( holder ) >= 0, $"{name} doesn't stop a copy" );
			}

			var door = new JsonObject { ["Components"] = new JsonArray(
				new JsonObject { ["__type"] = "Prop" },
				new JsonObject { ["__type"] = "CircuitDoorDevice", ["CatalogId"] = "control.door", ["CircuitFormat"] = 2 },
				new JsonObject { ["__type"] = "CircuitDoorMotion" } ) };
			check.Equal( BlueprintTrim.Trimmed, BlueprintTrim.Trim( door, new HashSet<string>() ), "a fitted door is trimmed" );
			check.True( door["Components"].AsArray().Count == 1 && BlueprintCircuitFormat.Check( door ) == 0, "to the plain door" );
			var unknown = new JsonObject { ["Components"] = new JsonArray( new JsonObject { ["__type"] = "OtherPart", ["CatalogId"] = "other.part", ["CircuitFormat"] = 2 } ) };
			check.Equal( BlueprintTrim.Unfit, BlueprintTrim.Trim( unknown, new HashSet<string>() ), "a part Blueprint doesn't know leaves its object out" );

			var names = BlueprintLeftOut.Names( new[] { wall, outside }, world.Caller );
			check.True( names.Length > 0 && !names.Contains( "[" ), "left-out objects are named without ids" );
		}
		finally { world.Clean(); }

		return check.Result();
	}
}
