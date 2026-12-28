using DarkRPNext;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	// Without the install, BuildLedger's hooks stay empty: permissive and silent (Protection d38aa77).
	Check( BuildingTools.Allows( typeof( SpawnerTool ) ) && BuildingTools.DeniesType == null, "before DrnBuildRules.Install the registry has no BuildAccess rules" );
	DrnSpawnHooks.Rule hideColour = (kind, id) => kind != "tool" || id != "ColourTool";
	DrnSpawnHooks.Filter += hideColour;
	try
	{
		Check( !DrnToolPolicy.Allows( "ColourTool" ) && DrnToolPolicy.Allows( "BuilderTool" ), "veto only removes the named mode" );
		Check( !DrnToolPolicy.Allows( "DuplicatorTool" ), "a positive filter cannot grant another mode" );
	}
	finally { DrnSpawnHooks.Filter -= hideColour; }
	Check( DrnToolPolicy.Allows( "ColourTool" ), "removing the veto restores the approved tool" );
	Check( DrnToolPolicy.Allows( "RemoverTool" ), "the remover is a listed tool" );
	Check( !DrnToolPolicy.Allows( "SelectTool" ) && !DrnToolPolicy.Allows( "DuplicatorTool" ), "Sandbox's other tools are not" );
	DrnBuildRules.Install();
	PrefabInstanceChecks.Run( Check );
	ToolSettingsChecks.Run( Check );
	RefusalReasonChecks.Run( Check );
	CityLockChecks.Run( Check );
	CopyCostChecks.Run( Check );
	ProtectionRowSourceChecks.Run( Check );
	WiringGuardChecks.Run( Check );
	PropCapChecks.Run( Check );
	MaterialPolicyChecks.Run( Check );
	MapMachineryChecks.Run( Check );
	CityVehicleChecks.Run( Check );
	Console.WriteLine( $"BuildAccess passed {checks} checks" );
}

// Pasted graphs must be plain serialized content: BuildingTools.LiveAllowed with the BuildAccess hooks.
static class PrefabInstanceChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var scene = Game.ActiveScene = new Scene();
		GameObject Tree( out GameObject child, out GameObject grandchild )
		{
			var root = new GameObject();
			child = new GameObject();
			grandchild = new GameObject();
			root.Children.Add( child );
			child.Children.Add( grandchild );
			root.Add<Component>();
			grandchild.Add<Component>();
			return root;
		}

		var plain = Tree( out _, out _ );
		check( BuildingTools.LiveAllowed( [plain] ), "plain serialized graph is allowed" );
		var root = Tree( out _, out _ );
		root.IsPrefabInstance = true;
		check( !BuildingTools.LiveAllowed( [plain, root] ), "a prefab instance root refuses the whole paste" );
		var nested = Tree( out var child, out var deep );
		deep.IsPrefabInstance = true;
		check( !BuildingTools.LiveAllowed( [nested] ), "a nested prefab instance refuses the paste" );
		var linked = Tree( out child, out _ );
		child.PrefabInstanceSource = "prefabs/vehicle.prefab";
		check( !BuildingTools.LiveAllowed( [linked] ), "a prefab source link without the instance flag still refuses" );
		var empty = Tree( out child, out _ );
		child.PrefabInstanceSource = "";
		check( BuildingTools.LiveAllowed( [empty] ), "an empty prefab source is not a link" );
		var gone = Tree( out child, out _ );
		child.IsDestroyed = true;
		var elsewhere = Tree( out child, out _ );
		child.Scene = new Scene();
		check( !BuildingTools.LiveAllowed( [gone] ) && !BuildingTools.LiveAllowed( [elsewhere] ),
			"destroyed or foreign-scene objects refuse the paste" );

		check( !BuildingTools.Allows( typeof( EntitySpawnerEntity ) ) && !BuildingTools.Allows( typeof( CustomSpawner ) ),
			"entity spawners and their subclasses are capabilities" );
		check( BuildingTools.Allows( typeof( BuilderTool ) ) && !BuildingTools.Allows( typeof( SelectTool ) ) && !BuildingTools.Allows( typeof( SpawnerTool ) ),
			"only reviewed tool modes may appear in a paste" );
		check( !BuildingTools.Allows( typeof( WheelEntity ) ) && BuildingTools.Allows( typeof( Component ) ) && !BuildingTools.Allows( null ),
			"prohibited components refused, ordinary components allowed" );
		var tooled = Tree( out child, out _ );
		child.Add<SpawnerTool>();
		check( !BuildingTools.LiveAllowed( [tooled] ), "an unreviewed tool mode anywhere in the graph refuses the paste" );

		// Weapons are equipment, never a building capability (BuildingTools.Weapons.Server.cs).
		check( !BuildingTools.Allows( typeof( BaseCombatWeapon ) ) && !BuildingTools.Allows( typeof( Rifle ) ),
			"weapons and weapon subclasses are refused in spawns and pastes" );
		var armed = Tree( out _, out deep );
		deep.Add<Rifle>();
		check( !BuildingTools.LiveAllowed( [armed] ), "a weapon anywhere in a live graph refuses the paste" );
	}
}

class Rifle : BaseCombatWeapon { }

class CustomSpawner : EntitySpawnerEntity { }
class BuilderTool : ToolMode { }
class SelectTool : ToolMode { } // refused since UI Spawn hid pips (Protection, after 952ae52)
class SpawnerTool : ToolMode { }

enum Shape { Box, Sphere }
[Flags] enum Layers { None = 0, World = 1, Props = 2, Players = 4 }

class SettingsTool : ToolMode
{
	[Property, Range( 0, 100 )] public float Zoom { get; set; } = 50;
	[Property, Range( 1, 8 )] public int Count { get; set; } = 2;
	[Property, Range( 0, 10, false )] public float Soft { get; set; } = 1;
	[Property, Range( float.NegativeInfinity, 5 )] public double OpenEnded { get; set; }
	[Property] public long Big { get; set; }
	[Property] public Vector2 Size { get; set; }
	[Property] public Vector3 Offset { get; set; }
	[Property] public Angles Aim { get; set; }
	[Property] public Rotation Turn { get; set; } = new( 0, 0, 0, 1 );
	[Property] public Color Tint { get; set; } = new( 1, 1, 1, 1 );
	[Property] public string Label { get; set; } = "";
	[Property] public Shape Kind { get; set; }
	[Property] public Layers Mask { get; set; } = Layers.World;
	[Property] public static float Shared { get; set; }
	public float Unexposed { get; set; }
	internal bool Throw;
	[Property] public int Fragile => Throw ? throw new InvalidOperationException() : 0;
}

class SettingsEntity
{
	[ClientEditable, Range( 10, 120 )] public float Fov { get; set; } = 90;
	[ClientEditable] public string Name { get; set; } = "";
	[ClientEditable] public Shape Kind { get; set; }
	[Range( 0, 1 )] public float NotEditable { get; set; }
	[ClientEditable] public float ReadOnly => 1;
}

static class ToolSettingsChecks
{
	internal static void Run( Action<bool, string> check )
	{
		bool With( Action<SettingsTool> change )
		{
			var tool = new SettingsTool();
			change( tool );
			return DrnToolSettings.Valid( tool );
		}

		check( With( _ => { } ), "default tool settings are usable" );
		check( !DrnToolSettings.Valid( null ) && !With( t => t.Destroyed = true ), "missing or destroyed tool is refused" );
		Game.TypeLibrary.Unknown.Add( typeof( SettingsTool ) );
		check( !With( _ => { } ), "a tool type the type library does not know is refused" );
		Game.TypeLibrary.Unknown.Clear();

		foreach ( var (bad, label) in new (Action<SettingsTool>, string)[]
		{
			(t => t.Zoom = float.NaN, "NaN number"),
			(t => t.Zoom = float.PositiveInfinity, "infinite number"),
			(t => t.Zoom = 100.01f, "above a clamped range"),
			(t => t.Zoom = -0.01f, "below a clamped range"),
			(t => t.Count = 9, "integer above a clamped range"),
			(t => t.Soft = float.NaN, "NaN under an unclamped range"),
			(t => t.OpenEnded = double.NegativeInfinity, "infinite double"),
			(t => t.Size = new( float.NaN, 0 ), "Vector2 component"),
			(t => t.Offset = new( 0, float.PositiveInfinity, 0 ), "Vector3 component"),
			(t => t.Aim = new( 0, 0, float.NaN ), "Angles component"),
			(t => t.Turn = new( 0, 0, 0, float.NaN ), "Rotation component"),
			(t => t.Tint = new( 1, 1, float.NegativeInfinity, 1 ), "Color channel"),
			(t => t.Label = new string( 'x', DrnToolSettings.MaxText + 1 ), "text over 512 characters"),
			(t => t.Kind = (Shape)7, "undefined enum value"),
			(t => t.Throw = true, "a setting that throws when read"),
		} )
			check( !With( bad ), "tool settings refuse " + label );

		foreach ( var (good, label) in new (Action<SettingsTool>, string)[]
		{
			(t => { t.Zoom = 100; t.Count = 8; }, "clamped bounds themselves"),
			(t => t.Zoom = 100.00005f, "rounding inside the 1e-4 tolerance"),
			(t => t.Soft = 1e6f, "values past an unclamped range (UI hint only)"),
			(t => t.OpenEnded = 1e9, "an open-ended range"),
			(t => t.Big = long.MaxValue, "large finite integers"),
			(t => t.Label = new string( 'x', DrnToolSettings.MaxText ), "text of exactly 512 characters"),
			(t => t.Mask = Layers.World | Layers.Players | (Layers)64, "any flags combination"),
			(t => t.Unexposed = float.NaN, "non-[Property] members"),
			(_ => SettingsTool.Shared = float.NaN, "static [Property] members"),
		} )
			check( With( good ), "tool settings accept " + label );
		SettingsTool.Shared = 0;

		var entity = typeof( SettingsEntity );
		bool Config( string json ) => DrnToolSettings.ValidConfiguration( entity, json );
		check( Config( null ) && Config( "" ), "no configuration is usable" );
		check( !DrnToolSettings.ValidConfiguration( null, "{}" ) && !Config( "{\"Name\":\"" + new string( 'x', 16 * 1024 ) + "\"}" ),
			"missing entity type or oversized configuration refused" );
		Game.TypeLibrary.Unknown.Add( entity );
		check( !Config( "{}" ), "configuration for an unknown entity type refused" );
		Game.TypeLibrary.Unknown.Clear();
		check( Config( "{\"Fov\":90,\"Name\":\"Lobby\",\"Kind\":\"Sphere\"}" ) && Config( "{\"Fov\":120}" ), "well-formed configuration accepted" );
		foreach ( var (bad, label) in new[]
		{
			("{", "malformed JSON"), ("[]", "a non-object root"), ("{\"Fov\":500}", "a value above a clamped range"),
			("{\"Fov\":\"NaN\"}", "a NaN number"), ("{\"Fov\":\"wide\"}", "a value that cannot become the property type"),
			("{\"Name\":\"" + new string( 'x', 513 ) + "\"}", "text over 512 characters"),
			("{\"Kind\":\"Cone\"}", "an unknown enum name"), ("{\"Kind\":7}", "an undefined enum value"),
		} )
			check( !Config( bad ), "placement configuration refuses " + label );
		check( Config( "{\"NotEditable\":5,\"ReadOnly\":999,\"Unknown\":\"x\"}" ),
			"keys the entity does not expose to clients are ignored, as ApplyConfiguration ignores them" );
	}
}

// Building refusal reasons (Protection 60dcc67): codes, delivery throttle, the BuildingModels mapping, the
// admission order and the client wording. The host picks the reason; the client only words it.
static class RefusalReasonChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var codes = Enum.GetValues<DrnBuildRefusal>();
		// The range follows Protection's Highest (9 at b6d7d94: MaterialNotAllowed 8, NotYours 9), so a new reason only needs its wording.
		var highest = (int)DrnBuildRefusals.Highest;
		var unknown = (DrnBuildRefusal)(highest + 1);
		check( Enum.GetValues<DrnBuildRefusal>().Select( c => (int)c ).SequenceEqual( Enumerable.Range( 0, highest + 1 ) ) && highest >= 9,
			$"reason codes are 0 (None) to {highest} (Highest) in order, at least through NotYours (9); the wire value is the number" );
		check( codes.Where( c => c != DrnBuildRefusal.None ).All( DrnBuildRefusals.Known ),
			$"every named reason from 1 to {highest} is known" );
		check( !DrnBuildRefusals.Known( DrnBuildRefusal.None ) && !DrnBuildRefusals.Known( unknown )
			&& !DrnBuildRefusals.Known( (DrnBuildRefusal)(-1) ), "None, Highest + 1 and negative codes are unknown" );

		// Throttle: one reason per player per 0.75 s window.
		check( DrnBuildRefusals.Window == 0.75, "the refusal window is 0.75 seconds" );
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		check( DrnBuildRefusals.Admit( a, 100 ), "first reason for a player is admitted" );
		check( !DrnBuildRefusals.Admit( a, 100 ) && !DrnBuildRefusals.Admit( a, 100.5 ) && !DrnBuildRefusals.Admit( a, 100.7499 ),
			"the same player within the window is dropped" );
		check( DrnBuildRefusals.Admit( b, 100.5 ), "another player is unaffected by the first one's window" );
		check( DrnBuildRefusals.Admit( a, 100.75 ), "exactly one window later is admitted" );
		check( DrnBuildRefusals.Admit( a, 50 ), "a clock that went backwards is admitted" );
		check( !DrnBuildRefusals.Admit( a, 50.1 ), "and starts a new window from there" );

		// Send: host only, known reasons only, to the validated actor only, throttled.
		var received = new List<DrnBuildRefusal>();
		DrnBuildRefusals.Received += received.Add;
		try
		{
			var actor = new Connection();
			RealTime.NowDouble = 1000;
			int Sent() => Rpc.Filtered.Count;
			var before = Sent();
			Networking.IsHost = false;
			DrnBuildRefusals.Send( actor, DrnBuildRefusal.BuildingOff );
			Networking.IsHost = true;
			DrnBuildRefusals.Send( actor, DrnBuildRefusal.None );
			DrnBuildRefusals.Send( actor, unknown );
			DrnBuildRefusals.Send( null, DrnBuildRefusal.BuildingOff );
			DrnBuildRefusals.Send( new Connection { Id = Guid.Empty }, DrnBuildRefusal.BuildingOff );
			check( Sent() == before && received.Count == 0,
				"nothing is sent from a client, for None or an unknown code, or without a validated actor" );
			DrnBuildRefusals.Send( actor, DrnBuildRefusal.PrefabLink );
			check( Sent() == before + 1 && Rpc.Filtered[^1] == actor && received.SequenceEqual( [DrnBuildRefusal.PrefabLink] )
				&& DrnBuildRefusals.Last == DrnBuildRefusal.PrefabLink, "a known reason reaches that actor only" );
			RealTime.NowDouble += 0.5;
			DrnBuildRefusals.Send( actor, DrnBuildRefusal.ProhibitedPart );
			check( Sent() == before + 1 && received.Count == 1, "a second layer refusing the same action is dropped" );
			RealTime.NowDouble += 0.25;
			DrnBuildRefusals.Send( actor, DrnBuildRefusal.ProhibitedPart );
			check( Sent() == before + 2 && received[^1] == DrnBuildRefusal.ProhibitedPart, "the next window delivers again" );

			// BuildingModels.Refusal maps name for name; None and anything unmapped send nothing.
			var source = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "BuildingModels.Server.cs" ) );
			var declared = System.Text.RegularExpressions.Regex.Match( source, @"internal enum Refusal \{([^}]*)\}" ).Groups[1].Value
				.Split( ',' ).Select( n => n.Trim() ).ToArray();
			check( declared.SequenceEqual( Enum.GetNames<BuildingModels.Refusal>() ),
				"the test's Refusal list matches BuildingModels.Server.cs (" + string.Join( ",", declared ) + ")" );
			foreach ( var refusal in Enum.GetValues<BuildingModels.Refusal>() )
			{
				var expected = refusal == BuildingModels.Refusal.None ? DrnBuildRefusal.None : Enum.Parse<DrnBuildRefusal>( refusal.ToString() );
				check( DrnBuildRules.Code( refusal ) == expected, $"Refusal.{refusal} → DrnBuildRefusal.{expected}" );
			}
			check( DrnBuildRules.Code( (BuildingModels.Refusal)99 ) == DrnBuildRefusal.None, "an unmapped Refusal sends nothing" );
			RealTime.NowDouble += 1;
			var reporter = new Connection();
			before = Sent();
			BuildingModels.Report( reporter, BuildingModels.Refusal.None );
			BuildingModels.Report( reporter, BuildingModels.Refusal.BurstLimit );
			check( Sent() == before + 1 && Rpc.Filtered[^1] == reporter && received[^1] == DrnBuildRefusal.BurstLimit,
				"a BuildingModels refusal reaches its actor as the mapped code" );
		}
		finally
		{
			DrnBuildRefusals.Received -= received.Add;
			Networking.IsHost = true;
		}

		// Admission order (DrnBuildAccess.Admits): stale actor → no reason; then Building off, then an unapproved
		// tool, then invalid settings, as one else-if chain so the first applicable reason wins.
		var access = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "DrnBuildAccess.Server.cs" ) );
		var admits = access.Split( "private bool Admits(" ) is { Length: 2 } parts ? parts[1].Split( "\n\t}" )[0] : "";
		int At( string text ) => admits.IndexOf( text, StringComparison.Ordinal );
		var stale = At( "!CurrentActor( owner, mode.Player ) ) return false;" );
		var off = At( "if ( !BuildingEnabled() ) reason = DrnBuildRefusal.BuildingOff;" );
		var tool = At( "else if ( !DrnToolPolicy.Allows( mode.GetType().Name ) ) reason = DrnBuildRefusal.ToolNotApproved;" );
		var settings = At( "else if ( !DrnToolSettings.Valid( mode ) ) reason = DrnBuildRefusal.SettingInvalid;" );
		check( At( "reason = DrnBuildRefusal.None;" ) is >= 0 and var none && none < stale && stale < off && off < tool && tool < settings
			&& At( "return reason == DrnBuildRefusal.None;" ) > settings,
			"Admits: a stale actor is refused with no reason; Building off, then unapproved tool, then invalid settings" );
		check( access.Contains( "DrnBuildRefusals.Send( e.Player, reason );" ) && !access.Contains( "StillAdmits" ),
			"tool use sends the reason to the validated actor; the old post-wait recheck (StillAdmits) is gone" );
		// Protection b6d7d94: the chosen material travels inside the tool's own RPC, out of the action event's reach, so the
		// event admits the tool as usual and DrnMaterialGuard checks the result right after the action (DrnMaterialPolicy).
		var onAction = access.Split( "void IToolActionEvents.OnToolAction(" ) is { Length: 2 } on ? on[1].Split( "\n\t}" )[0] : "";
		check( System.Text.RegularExpressions.Regex.IsMatch( onAction,
				@"if \( Admits\( e\.Tool, e\.Player, out var reason \) \) return;\s*e\.Cancelled = true;\s*DrnBuildRefusals\.Send\( e\.Player, reason \);" )
			&& !onAction.Contains( "LocalMaterial" ),
			"a refused tool action is cancelled and the player told why; materials are judged after the action, not here" );
		var guard = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "DrnMaterialGuard.Server.cs" ) ).ReplaceLineEndings( "\n" );
		var post = guard.Split( "void IToolActionEvents.OnPostToolAction(" ) is { Length: 2 } pa ? pa[1].Split( "\n\t}" )[0] : "";
		check( System.Text.RegularExpressions.Regex.IsMatch( post,
				@"case RopeTool or ElasticTool or SliderTool:.*?if \( !created\.Any\( Disallowed \) \) return;\s*foreach \( var go in created \) go\.Destroy\(\);\s*DrnBuildRefusals\.Send\( e\.Player, DrnBuildRefusal\.MaterialNotAllowed \);",
				System.Text.RegularExpressions.RegexOptions.Singleline ),
			"a rope, elastic or slider line with a disallowed material is removed (every created object) and the player told MaterialNotAllowed" );
		check( post.Contains( "case MaterialTool when e.Input != ToolInput.Reload:" )
			&& post.Contains( "if ( ResetTracked() ) DrnBuildRefusals.Send( e.Player, DrnBuildRefusal.MaterialNotAllowed );" ),
			"the Material tool (not reload) resets any disallowed override and tells the player" );
		check( System.Text.RegularExpressions.Regex.IsMatch( access,
				@"if \( Application\.IsDedicatedServer && source is BuilderSpawner block && !BlockMaterialAllowed\( block\.Data \) \)\s*\{\s*Refuse\( e, DrnBuildRefusal\.MaterialNotAllowed \);\s*return;" )
			&& access.Contains( "return parts.Length < 2 || DrnMaterialPolicy.Allows( parts[1] );" ),
			"a builder block with a disallowed material is refused before it exists (no material = builder default)" );

		// Client wording (client-only file): one short English sentence per known code, nothing for others.
		var notice = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "DrnBuildRefusalNotice.cs" ) );
		var lines = System.Text.RegularExpressions.Regex.Matches( notice, @"DrnBuildRefusal\.(\w+) => ""([^""]+)""," )
			.ToDictionary( m => m.Groups[1].Value, m => m.Groups[2].Value );
		check( codes.Where( DrnBuildRefusals.Known ).All( c => lines.TryGetValue( c.ToString(), out var text )
				&& text.Length is > 10 and < 120 && text.EndsWith( '.' ) && text.All( ch => ch < 0x2000 || ch is '’' ) )
			&& lines.Count == highest && notice.Contains( "_ => null" ) && notice.Contains( "if ( Text( reason ) is not { } text ) return;" ),
			$"the client words each of the {highest} reasons in one English sentence and shows nothing for an unknown code" );
		check( lines.Values.Distinct().Count() == highest, "each reason has its own wording" );
	}
}
