// U4-33: the staff map change through to Game.ChangeScene, which is a stand-in here. A real load is not covered.
var count = 0;
var row = "";
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( $"{row}: {label}" ); count++; }

return GuardedRunner.Run( () =>
{
	var owner = new Connection( 76561198000000001, "Olive" );
	var admin = new Connection( 76561198000000002, "Ada" );
	var mod = new Connection( 76561198000000003, "Max" );
	var pat = new Connection( 76561198000000004, "Pat" );
	Connection.All = new() { owner, admin, mod, pat };
	var scene = new Scene();
	Game.ActiveScene = scene;
	scene.Components.Add( new MapInstance() ); // running thieves.rpdowntown3t

	var access = StaffAccess.Current = new StaffAccess { Scene = scene };
	Check( access.Groups.TryChange( g =>
	{
		g.First( x => x.Id == "owner" ).Members.Add( new() { Account = owner.SteamId.Value.ToString() } );
		g.First( x => x.Id == "admin" ).Members.Add( new() { Account = admin.SteamId.Value.ToString() } );
		g.First( x => x.Id == "moderator" ).Members.Add( new() { Account = mod.SteamId.Value.ToString() } );
		return null;
	}, out var problem ), problem );
	DrnStaffAdmin Server() => new() { Scene = scene };
	static void Wait() => Thread.Sleep( 10_800 );
	void Later() => RealTimeSince.Clock += 130;
	const string other = "facepunch.flatgrass";

	// ---- who may, and which maps ----
	row = "U4-33 refusals";
	var staff = Server();
	Check( staff.Send( owner, DrnStaffOp.SaveMaps, $"[\"{other}\"]" ).Ok, "save a list" );
	Check( !staff.Send( owner, DrnStaffOp.ChangeMap, "facepunch.construct" ).Ok, "an unlisted id is refused" );
	Check( !staff.Send( owner, DrnStaffOp.ChangeMap, "not a map" ).Ok && !staff.Send( owner, DrnStaffOp.ChangeMap, "" ).Ok, "a malformed or empty id is refused" );
	foreach ( var who in new[] { pat, mod, admin } )
	{
		Later();
		Check( !staff.Send( who, DrnStaffOp.ChangeMap, other ).Ok && !staff.Send( who, DrnStaffOp.RestartMap ).Ok, $"{who.DisplayName} has no map capability" );
	}
	Check( Game.Loaded.Count == 0 && LaunchArguments.Map is null, "nothing was scheduled by a refusal" );

	// ---- a listed map, by the owner ----
	row = "U4-33 change";
	Check( staff.Send( owner, DrnStaffOp.ChangeMap, other ).Ok, "a listed map is accepted" );
	Check( Game.Loaded.Count == 0 && LaunchArguments.Map is null, "nothing loads before the ten seconds" );
	Check( staff.Send( owner, DrnStaffOp.RestartMap ) is { Ok: false, Message: "A map change is already under way." }, "one change at a time" );
	Wait();
	Check( Game.Loaded is ["scenes/minimal.scene"] && LaunchArguments.Map == other, "the startup scene loads with the chosen map" );
	// The engine loads a new map into the same Scene and keeps its GameObjectSystems, so this object handles the next request too.
	Later();
	var again = staff.Send( owner, DrnStaffOp.RestartMap );
	Check( again.Ok, $"after a successful change the next one is accepted: {again.Message}" );
	Wait();
	Check( Game.Loaded.Count == 2, "and it loads too" );

	// ---- the capability decides, not the rank: a low group given Maps ----
	row = "U4-33 capability";
	staff = Server();
	Later();
	Check( staff.Send( owner, DrnStaffOp.SaveGroup, System.Text.Json.JsonSerializer.Serialize( new DrnStaffGroupEdit( "mapper", "Mapper", 10, "", new[] { DrnStaffCapability.View, DrnStaffCapability.Maps } ) ) ).Ok
		&& staff.Send( owner, DrnStaffOp.Assign, pat.SteamId.Value.ToString(), "mapper" ).Ok, "a mapper group" );
	Game.Loaded.Clear();
	Check( staff.Send( pat, DrnStaffOp.RestartMap ).Ok, "a mapper may restart" );
	Wait();
	Check( Game.Loaded.Count == 1 && LaunchArguments.Map == "thieves.rpdowntown3t", "restart loads the running map" );

	// ---- a load that fails, and a scene that went away ----
	row = "U4-33 failure";
	staff = Server();
	Game.Loaded.Clear();
	Game.SceneLoads = false;
	Later();
	Check( staff.Send( owner, DrnStaffOp.ChangeMap, other ).Ok, "accepted" );
	Wait();
	Check( Game.Loaded.Count == 1 && StaffAudit.Recent( 1 ) is [{ Ok: false, Detail: "Scene change failed" }], "a failed load is audited" );
	Game.SceneLoads = true;
	Later();
	Check( staff.Send( owner, DrnStaffOp.ChangeMap, other ).Ok, "and can be tried again" );
	Game.ActiveScene = new Scene();
	Game.Loaded.Clear();
	Wait();
	Check( Game.Loaded.Count == 0, "nothing loads once that scene is no longer active" );

	Console.WriteLine( $"MapChange passed {count} checks" );
} );
