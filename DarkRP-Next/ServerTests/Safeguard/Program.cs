return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	AdmissionChecks.Run( Check );
	ToolListChecks.Run( Check );
	ToolAccessChecks.Run( Check );
	GrantChecks.Run( Check );
	SavedGrantChecks.Run( Check );
	Console.WriteLine( $"Safeguard passed {checks} checks" );
}

// A city with an owner, a guest and a prop of the owner's.
sealed class City
{
	public readonly Scene Scene;
	public readonly Connection Owner, Guest;
	public readonly GameObject Prop;
	public DrnBuildRefusal Refused;

	public City()
	{
		Scene = Game.ActiveScene = new Scene();
		Connection.All.Clear();
		Player.Pawns.Clear();
		BuildLedger.Paid.Clear();
		BuildLedger.Missing = false;
		DrnParties.Files.Clear();
		DrnParties.Load();
		DrnCityLock.City.Clear();
		RpConfig.Current = new();
		DrnToolSettings.Result = true;
		DarkRPNext.Api.Rp.Government.Lockdown = false;
		DarkRPNext.Api.Rp.Government.Police = DarkRPNext.Api.Rp.CityOffice.Mayor = null;
		GameManager.Current = new();
		Owner = Join( 1 );
		Guest = Join( 2 );
		Prop = new GameObject();
		Prop.Add<Ownable>().Owner = Owner;
		// HasAccess answers only once the grants are there, as in a running city.
		_ = new DrnPropGrants( Scene );
		DrnBuildRefusals.Received += r => Refused = r;
	}

	public Connection Join( long steam )
	{
		var connection = new Connection { SteamId = new( steam ) };
		Connection.All.Add( connection );
		var body = new GameObject();
		var pawn = body.Add<Player>();
		pawn.Network.Owner = connection;
		Player.Pawns[connection] = pawn;
		return connection;
	}

	// Each refusal is read on its own throttle window.
	public void Fresh()
	{
		RealTime.NowDouble += 1;
		Refused = DrnBuildRefusal.None;
	}
}

static class AdmissionChecks
{
	public sealed class ColourTool : ToolMode { }
	public sealed class WeldTool : ToolMode { }

	public static void Run( Action<bool, string> check )
	{
		var city = new City();
		var access = new DrnBuildAccess( city.Scene );

		bool Spawn( ISpawner source, Connection who )
		{
			city.Fresh();
			var e = new Global.ISpawnEvents.SpawnData { Spawner = source, Player = who };
			((Global.ISpawnEvents)access).OnSpawn( e );
			return !e.Cancelled;
		}
		bool Use( ToolMode tool, Connection who )
		{
			city.Fresh();
			tool.Player = Player.FindForConnection( who );
			var e = new IToolActionEvents.ActionData { Tool = tool, Player = who };
			((IToolActionEvents)access).OnToolAction( e );
			return !e.Cancelled;
		}

		var prop = new PropSpawner { Model = "ok" };
		check( Spawn( prop, city.Guest ) && city.Refused == DrnBuildRefusal.None, "an ordinary prop spawn is admitted" );
		check( !Spawn( new DuplicatorSpawner(), city.Guest ) && city.Refused == DrnBuildRefusal.ToolNotApproved,
			"a saved Duplicator paste is refused without any tool selected" );
		check( !Spawn( new PropSpawner { Model = "bad" }, city.Guest ) && city.Refused == DrnBuildRefusal.ModelPolicy, "a refused model never spawns" );
		check( !Spawn( new BuilderSpawner { Data = "block|bad" }, city.Guest ) && city.Refused == DrnBuildRefusal.MaterialNotAllowed
			&& Spawn( new BuilderSpawner { Data = "block|ok" }, city.Guest ) && Spawn( new BuilderSpawner { Data = "block" }, city.Guest ),
			"a builder block is judged by its material" );
		var prefab = new GameObject();
		prefab.Add<Component>();
		check( Spawn( new EntitySpawner { Prefab = prefab }, city.Guest ), "a plain entity prefab is admitted" );
		prefab.Add<Thruster>();
		check( !Spawn( new EntitySpawner { Prefab = prefab }, city.Guest ) && city.Refused == DrnBuildRefusal.ProhibitedPart,
			"an entity prefab with a prohibited part is refused" );
		check( !Spawn( new EntitySpawner { IsReady = false, Prefab = prefab }, city.Guest ), "an unresolved entity is not let through" );

		RpConfig.Current.Building = false;
		check( !Spawn( prop, city.Guest ) && city.Refused == DrnBuildRefusal.BuildingOff, "Building off refuses every spawn" );
		RpConfig.Current.Building = true;

		DarkRPNext.Api.Rp.Government.Lockdown = true;
		DarkRPNext.Api.Rp.Government.Police = city.Owner;
		check( !Spawn( prop, city.Guest ) && city.Refused == DrnBuildRefusal.Lockdown && Spawn( prop, city.Owner ),
			"a lockdown stops spawning except for on-duty police" );
		DarkRPNext.Api.Rp.CityOffice.Mayor = city.Guest;
		check( Spawn( prop, city.Guest ), "and except for the Mayor" );
		DarkRPNext.Api.Rp.Government.Lockdown = false;

		// The request finished loading after the player left, or their pawn went away.
		Connection.All.Remove( city.Guest );
		check( !Spawn( prop, city.Guest ), "a spawn finishing after the player left is cancelled" );
		Connection.All.Add( city.Guest );
		Player.Pawns.Remove( city.Guest, out var pawn );
		check( !Spawn( prop, city.Guest ), "a spawn without a live pawn is cancelled" );
		Player.Pawns[city.Guest] = pawn;
		Game.ActiveScene = new Scene();
		check( !Spawn( prop, city.Guest ), "a spawn finishing in a changed scene is cancelled" );
		Game.ActiveScene = city.Scene;

		var colour = new ColourTool();
		check( Use( colour, city.Guest ), "an approved tool may act" );
		check( !Use( new WeldTool(), city.Guest ) && city.Refused == DrnBuildRefusal.ToolNotApproved, "an unapproved tool is cancelled at use" );
		DrnToolSettings.Result = false;
		check( !Use( colour, city.Guest ) && city.Refused == DrnBuildRefusal.SettingInvalid, "unusable tool settings are cancelled at use" );
		DrnToolSettings.Result = true;
		RpConfig.Current.Building = false;
		check( !Use( colour, city.Guest ) && city.Refused == DrnBuildRefusal.BuildingOff, "turning Building off stops an already selected tool" );
		RpConfig.Current.Building = true;
		Player.FindForConnection( city.Guest ).Health = 0;
		check( !Use( colour, city.Guest ) && city.Refused == DrnBuildRefusal.None, "a dead player's action is cancelled silently" );
	}

	public sealed class Thruster : Component { }
}

static class ToolListChecks
{
	static readonly string[] Approved =
		["BuilderTool", "RemoverTool", "ColourTool", "MaterialTool", "NoCollideTool"];
	static readonly string[] Buildkit =
		["AlignTool", "StackTool", "BlueprintTool", "SignTool", "SurfaceTool", "CircuitWireTool", "CircuitDoorTool", "CircuitGateTool", "CircuitChipTool", "CircuitSpawnTool"];

	public static void Run( Action<bool, string> check )
	{
		var folder = Path.Combine( AppContext.BaseDirectory, "modes" );
		var modes = Directory.GetFiles( folder, "*.cs", SearchOption.AllDirectories )
			.SelectMany( f => System.Text.RegularExpressions.Regex.Matches( File.ReadAllText( f ), @"sealed (?:partial )?class (\w+Tool|FacePoser) *:" ) )
			.Select( m => m.Groups[1].Value ).Distinct().ToArray();
		check( modes.Length >= 25, $"found the stock tool modes ({modes.Length})" );
		foreach ( var mode in modes )
			check( DrnToolPolicy.Allows( mode ) == Approved.Contains( mode ), $"{mode} is {(Approved.Contains( mode ) ? "allowed" : "refused")}" );
		check( Approved.All( modes.Contains ), "all five approved stock modes exist" );
		check( Buildkit.All( DrnToolPolicy.Allows ), "the ten Buildkit modes are allowed" );
		check( !DrnToolPolicy.Allows( "SelectTool" ) && !DrnToolPolicy.Allows( "DuplicatorTool" ) && !DrnToolPolicy.Allows( "SpawnerTool" )
			&& !DrnToolPolicy.Allows( "colourtool" ) && !DrnToolPolicy.Allows( "" ), "no near-miss name is allowed" );
	}
}

// Who else may touch a player's prop: party, business staff and Safeguard's inspector grants.
static class GrantChecks
{
	public static void Run( Action<bool, string> check )
	{
		var city = new City();
		var bridge = new DrnSafeguardBridge( city.Scene );
		var calls = new List<DrnSafeguardRequest>();
		var granted = new HashSet<(Guid, string)>();
		var handlerResult = true;
		DrnSafeguardBridge.Bind( city.Scene, r =>
		{
			calls.Add( r );
			if ( r.Operation == "can" ) return granted.Contains( (r.Caller.Id, r.Key) );
			return handlerResult;
		}, null );

		check( calls.Any( c => c.Operation == "configure" && c.Seconds == 600 && c.Limit == 8 ), "settings reach the addon on bind" );
		check( !calls.Any( c => c.Operation == "rule" ), "without a saved file Safeguard keeps its defaults" );

		// The operator's saved rules reach Safeguard on bind and again after a reload, a refused one retried once.
		FileSystem.Data.Files[DrnSafeguardRules.File] = """{ /* prop safety */ "MaxThrowSpeed": 900, "Ghosting": 0, "Typo": 1, "LagFrames": "x", }""";
		var rules = new List<DrnSafeguardRequest>();
		var first = true;
		DrnSafeguardBridge.Bind( city.Scene, r =>
		{
			if ( r.Operation != "rule" ) return true;
			rules.Add( r );
			if ( r.Key == "MaxThrowSpeed" && first ) { first = false; return false; }
			return r.Key != "Typo";
		}, null );
		check( rules.Count( r => r.Key == "Ghosting" && r.Limit == 0 ) == 1, "a saved switch is applied" );
		check( rules.Count( r => r.Key == "MaxThrowSpeed" && r.Limit == 900 ) == 2, "a rule that only fits after another is retried" );
		check( !rules.Any( r => r.Key == "LagFrames" ) && Log.Warnings.Any( w => w.Contains( "Typo" ) ) && Log.Warnings.Any( w => w.Contains( "LagFrames" ) ),
			"unknown names and non-numbers are reported" );
		rules.Clear();
		RpConfig.Current = new();
		bridge.Tick();
		check( rules.Any( r => r.Key == "Ghosting" ), "a settings reload applies the file again" );
		check( DrnSafeguardRules.Parse( "[1]" ).Count == 0 && DrnSafeguardRules.Parse( "{" ).Count == 0, "a broken file applies nothing" );
		FileSystem.Data.Files.Clear();
		DrnSafeguardBridge.Bind( city.Scene, r =>
		{
			calls.Add( r );
			if ( r.Operation == "can" ) return granted.Contains( (r.Caller.Id, r.Key) );
			return handlerResult;
		}, null );

		// The owner's live shares are read back through the addon, for the object card.
		DrnSafeguardBridge.Bind( city.Scene, r =>
		{
			if ( r.Operation == "grants" ) r.Lines.Add( r.Caller == city.Owner && r.Target == city.Prop ? "prop.a.keypad=60" : "wrong" );
			return handlerResult;
		}, null );
		check( DrnSafeguardBridge.Shares( city.Owner, city.Prop ) is ["prop.a.keypad=60"], "shares are read for the asking owner and prop" );
		handlerResult = false;
		check( DrnSafeguardBridge.Shares( city.Owner, city.Prop ) is null, "an addon that refuses gives no shares" );
		handlerResult = true;
		check( DrnSafeguardBridge.Shares( city.Owner, null ) is null, "no target, no shares" );
		DrnSafeguardBridge.Bind( city.Scene, r =>
		{
			calls.Add( r );
			if ( r.Operation == "can" ) return granted.Contains( (r.Caller.Id, r.Key) );
			return handlerResult;
		}, null );

		bool Group() => DrnSafeguardBridge.GroupAllows( city.Owner, city.Guest, city.Prop );
		check( !Group(), "a stranger gets nothing" );
		DrnParties.Book.SetGrant( 1, 2, "Guest", DrnPartyPermission.Tool, DrnParties.Policy );
		check( Group(), "a party member with the Tool permission is allowed" );
		DrnParties.Book.SetGrant( 1, 2, "Guest", DrnPartyPermission.None, DrnParties.Policy );
		GameManager.Current.Interior.Add( (1, 2) );
		check( Group(), "business staff are allowed on the business's props" );
		GameManager.Current.Interior.Clear();
		DrnParties.Book.SetGrant( 1, 2, "Guest", DrnPartyPermission.Tool, DrnParties.Policy );
		BuildLedger.Paid.Add( city.Prop );
		check( !Group(), "a paid build is never shared" );
		BuildLedger.Paid.Clear();
		DrnCityLock.City.Add( city.Prop );
		check( !Group(), "a city object is never shared" );
		DrnCityLock.City.Clear();
		BuildLedger.Missing = true;
		check( !Group(), "no ledger means no grant" );
		BuildLedger.Missing = false;
		RpConfig.Current.PropProtection = false;
		check( !Group(), "protection off: nothing for this hook to grant" );
		RpConfig.Current.PropProtection = true;
		RpConfig.Current.Building = false;
		check( !Group(), "Building off: no party grant" );
		RpConfig.Current.Building = true;
		check( !DrnSafeguardBridge.GroupAllows( city.Owner, city.Owner, city.Prop ), "owners are not their own guests" );
		Connection.All.Remove( city.Owner );
		check( !Group(), "an offline owner's party grant stops" );
		Connection.All.Add( city.Owner );
		DrnParties.Book.SetGrant( 1, 2, "Guest", DrnPartyPermission.None, DrnParties.Policy );

		bool Look( string key = "axis" ) => DrnSafeguardBridge.Inspector( city.Prop, city.Guest, key );
		check( !Look(), "inspector: a stranger is refused" );
		granted.Add( (city.Guest.Id, "axis") );
		check( Look() && !Look( "collisions" ) && !Look( "delete" ), "a grant covers only its own inspector action" );
		check( !city.Prop.HasAccess( city.Guest ), "an inspector grant never becomes general access" );
		check( DrnSafeguardBridge.Inspector( city.Prop, city.Owner, "axis" ), "the owner keeps the inspector" );
		city.Guest.Admin = true;
		granted.Clear();
		check( !Look() || city.Prop.HasAccess( city.Guest ), "staff follow the stock access rule" );
		city.Guest.Admin = false;
		granted.Add( (city.Guest.Id, "axis") );
		BuildLedger.Paid.Add( city.Prop );
		check( !Look(), "no inspector grant on a paid build" );
		BuildLedger.Paid.Clear();
		DrnCityLock.City.Add( city.Prop );
		check( !Look(), "no inspector grant on a city object" );
		DrnCityLock.City.Clear();
		RpConfig.Current = new();
		bridge.Tick();
		check( Look(), "a reloaded configuration is applied and the grant still counts" );
		granted.Clear();
		check( !Look(), "revoking takes effect at the next look" );

		check( DrnSafeguardBridge.Change( city.Owner, city.Prop, city.Guest, "axis", true ), "the owner may share" );
		check( !DrnSafeguardBridge.Change( city.Owner, city.Prop, null, "axis", true ), "not with nobody" );
		RpConfig.Current.Building = false;
		check( !DrnSafeguardBridge.Change( city.Owner, city.Prop, city.Guest, "axis", true )
			&& DrnSafeguardBridge.Change( city.Owner, city.Prop, city.Guest, "axis", false ), "Building off stops new shares but not revoking" );
		RpConfig.Current.Building = true;

		var other = new City();
		var broken = new DrnSafeguardBridge( other.Scene );
		var fail = false;
		DrnSafeguardBridge.Bind( other.Scene, r => fail ? throw new InvalidOperationException() : true, null );
		check( DrnSafeguardBridge.Ready( other.Scene ), "bound and ready" );
		fail = true;
		check( !DrnSafeguardBridge.Ready( other.Scene ) && !DrnSafeguardBridge.Inspector( other.Prop, other.Guest, "axis" )
			&& !DrnSafeguardBridge.Change( other.Owner, other.Prop, other.Guest, "axis", true ),
			"an addon that throws disables sharing for the scene and nothing falls open" );
	}
}
