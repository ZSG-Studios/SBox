// Behaviour checks for Status rows R-20, R-47, R-49, R-50, R-72 and R-78. Host logic only: what players see on the
// Scoreboard, HUD and Inventory page, and real movement on a client, are not covered here.
var count = 0;
var row = "";
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( $"{row}: {label}" ); count++; }

GameManager World( int cells )
{
	Connection.All = new();
	FileSystem.Data = new();
	CustodyEvents.Seen = new();
	RpConfig.Current = new();
	var scene = Game.ActiveScene = new Scene();
	var manager = GameManager.Current = new GameManager { Scene = scene };
	scene.Components.Add( new MapInstance { Scene = scene, GameObject = new GameObject { Scene = scene } } );
	// Sharing a cell needs a public spawn to fall back to, as the real map has.
	scene.Components.Add( new SpawnPoint { Scene = scene, GameObject = new GameObject { Scene = scene, WorldPosition = new Vector3( -3000, 0, 0 ) } } );
	CustodyPointCatalog.Points = Enumerable.Range( 0, cells )
		.Select( i => new CustodyPoint( $"cell{i}", CustodyPointPurpose.Detention, new Vector3( 1000 + i * 400, 0, 0 ), default ) )
		.Append( new CustodyPoint( "out", CustodyPointPurpose.Release, new Vector3( -2000, 0, 0 ), default ) ).ToList();
	return manager;
}
var release = new Vector3( -2000, 0, 0 );

return GuardedRunner.Run( () =>
{
	Capacity();
	Warrants();
	Police();
	CellCapacity();
	CustodySpawnAndRelease();
	ArrestPath();
	SwitchedOffVehicles();
	DoorRights();
	KeysPrefab();
	Console.WriteLine( $"ServerRows passed {count} checks" );
} );

// ---- R-20: the host sends the inventory's fill and limit ----
void Capacity()
{
	row = "R-20";
	var m = World( 1 );
	var player = m.Join( 1, "Ann" ).Owner;
	var other = m.Join( 2, "Ben" ).Owner;
	m.Accounts.Profiles[player.Id] = new() { Inventory = { ["a"] = 3, ["b"] = 2, ["c"] = 0 } };
	var request = Guid.NewGuid();
	m.Capacities( player, request );
	Check( m.Capacity.Count == 1 && m.Capacity[0] == (player.Id, request, 2, 0, 5), "two kinds, five units, no limit set, empty stacks not counted" );
	m.Capacities( player, Guid.NewGuid() );
	Check( m.Capacity.Count == 1, "a second read within a quarter second is dropped" );
	Time.NowDouble += 0.3;
	m.Capacities( player, Guid.NewGuid() );
	Check( m.Capacity.Count == 2, "and allowed after it" );
	Time.NowDouble += 0.3;
	m.Capacities( player, Guid.Empty );
	m.Capacities( other, Guid.NewGuid() );
	Application.IsDedicatedServer = false;
	m.Capacities( player, Guid.NewGuid() );
	Application.IsDedicatedServer = true;
	Check( m.Capacity.Count == 2, "no reply without a request id, without a profile, or off a dedicated server" );
}

// ---- R-47: warrants and the wanted list ----
void Warrants()
{
	row = "R-47";
	var m = World( 1 );
	var cop = m.Join( 1, "Cop" ).Owner;
	var mayor = m.Join( 2, "Mayor" ).Owner;
	var thief = m.Join( 3, "Thief" ).Owner;
	var civilian = m.Join( 4, "Civ" ).Owner;
	m.Police.Add( cop );
	m.Mayor = mayor;
	Check( m.Issue( civilian, thief, "theft", 0 ) == DrnGovernmentRefusal.NotAuthorized && m.Wanted.Length == 0, "a civilian cannot issue" );
	Check( m.Issue( cop, cop, "theft", 0 ) == DrnGovernmentRefusal.Self && m.Issue( cop, null, "theft", 0 ) == DrnGovernmentRefusal.NotOnline, "not on yourself or nobody" );
	Check( m.Issue( cop, thief, "x", 0 ) == DrnGovernmentRefusal.InvalidInput && m.Issue( cop, thief, "theft", 61 ) == DrnGovernmentRefusal.InvalidInput, "a reason and at most the longest length" );
	var pushes = m.StatusPushes;
	Check( m.Issue( cop, thief, "theft", 0 ) == DrnGovernmentRefusal.None, "police issue" );
	Check( m.Wanted.Single() is { Account: 3, Name: "Thief", Reason: "theft", IssuedBy: "Cop" } w && w.ExpiresUnix == m.GovernmentUnix + 1800 && m.IsWanted( 3 ), "the list has who, why, by whom and the 30 minute default" );
	Check( m.StatusPushes == pushes + 1 && m.JobAlerts.Single().StartsWith( "drn.police|" ) && m.Notices.Count == 1, "everyone is told and police get a banner" );
	Check( m.Issue( mayor, thief, "again", 0 ) == DrnGovernmentRefusal.AlreadyActive, "one warrant per player" );
	Check( m.Revoke( civilian, thief, "" ) == DrnGovernmentRefusal.NotAuthorized && m.IsWanted( 3 ), "a civilian cannot revoke" );
	Check( m.Revoke( mayor, null, "3" ) == DrnGovernmentRefusal.None && !m.IsWanted( 3 ), "the Mayor revokes by SteamID, also when they are offline" );
	Check( m.Revoke( mayor, null, "3" ) == DrnGovernmentRefusal.NoWarrant, "nothing left to revoke" );
	m.Issue( mayor, thief, "escape", 1 );
	m.GovernmentUnix += 60;
	Check( !m.IsWanted( 3 ) && m.Wanted.Length == 0, "it expires on time" );
	m.Prune();
	var audit = FileSystem.Data.Files["drn_government/audit.log"];
	Check( audit.Contains( "warrant issued on 3" ) && audit.Contains( "revoked by 2" ) && audit.Contains( "expired" ), "issue, revoke and expiry are audited" );
	var host = File.ReadAllText( Path.Combine( Repo(), "Code/Roleplay/Modules/Law/Server/GameManager.Government.Server.cs" ) );
	Check( host.Contains( "ClearWarrant(" ), "an arrest clears the warrant (call site, read from source)" );
}

// ---- R-49: handcuffs and the baton ----
void Police()
{
	row = "R-49";
	var m = World( 1 );
	var cop = m.Join( 1, "Cop" ).Owner;
	var suspect = m.Join( 2, "Sus" );
	m.Police.Add( cop );
	var target = suspect.Owner;
	Check( m.Stun( target, cop, 10 ) == DrnGovernmentRefusal.NotAuthorized, "only police on duty stun" );
	Check( m.Stun( cop, cop, 10 ) == DrnGovernmentRefusal.Self, "not yourself" );
	m.InRange = false;
	Check( m.Stun( cop, target, 10 ) == DrnGovernmentRefusal.TooFar, "only within reach" );
	m.InRange = true;
	Check( m.Stun( cop, target, 10 ) == DrnGovernmentRefusal.None && m.Stuns.Single() == (target.Id, 3) && suspect.Health == 100, "a three second stun and no damage" );
	Check( m.Stun( cop, target, 11 ) == DrnGovernmentRefusal.Cooldown && m.Stun( cop, target, 11.6 ) == DrnGovernmentRefusal.None, "one strike every 1.5 seconds" );
	m.governmentConfig.Current.BatonStunSeconds = 0;
	Check( m.Stun( cop, target, 20 ) == DrnGovernmentRefusal.Disabled, "the server can turn the stun off" );
	m.governmentConfig.Current.BatonStunSeconds = 3;
	m.Detain( cop, target );
	Check( m.Stun( cop, target, 30 ) == DrnGovernmentRefusal.InCustody, "a detained player is not stunned" );

	var scene = new Scene();
	scene.Trace.Aimed = suspect.GameObject;
	GameManager.WeaponRequests.Clear();
	var cuffs = new DrnHandcuffsWeapon { Scene = scene };
	cuffs.PrimaryAttack();
	var baton = new DrnBatonWeapon { Scene = scene, Damage = 50 };
	baton.PrimaryAttack();
	Check( cuffs.Damage == 0 && GameManager.WeaponRequests.SequenceEqual( new[] { (DrnGovernmentAction.Arrest, target.Id), (DrnGovernmentAction.Stun, target.Id) } ),
		"handcuffs ask to arrest and the baton asks to stun the player aimed at" );
	scene.Trace.Aimed = null;
	cuffs.PrimaryAttack();
	baton.PrimaryAttack();
	Check( GameManager.WeaponRequests.Count == 2 && cuffs.PlainSwings == 0 && baton.PlainSwings == 1 && baton.Damage == 0, "with nobody there nothing is asked and the baton swing does no damage" );
}

// ---- R-50: two to a cell ----
void CellCapacity()
{
	row = "R-50";
	var m = World( 2 );
	var cop = m.Join( 1, "Cop" ).Owner;
	m.Police.Add( cop );
	var people = Enumerable.Range( 10, 6 ).Select( i => m.Join( i, "P" + i ).Owner ).ToArray();
	Check( m.Detain( cop, people[0] ) == DrnGovernmentRefusal.None && m.Detain( cop, people[1] ) == DrnGovernmentRefusal.None, "two arrests" );
	Check( m.CellOf( 10 ).Distance( m.CellOf( 11 ) ) > 96, "empty cells fill first" );
	Check( m.Detain( cop, people[2] ) == DrnGovernmentRefusal.None && m.Detain( cop, people[3] ) == DrnGovernmentRefusal.None, "then each cell takes a second" );
	int In( float x ) => new long[] { 10, 11, 12, 13 }.Count( a => m.CellOf( a ).Distance( new Vector3( x, 0, 0 ) ) <= 96 );
	Check( In( 1000 ) == 2 && In( 1400 ) == 2, "two in each, never three" );
	Check( m.Detain( cop, people[4] ) == DrnGovernmentRefusal.NoJail && m.CustodySecondsLeft( 14 ) == 0, "a full jail refuses and takes nobody" );
	Check( m.Detain( cop, people[0] ) == DrnGovernmentRefusal.InCustody, "no double arrest" );

	m = World( 2 );
	m.governmentConfig.Current.CellCapacity = 1;
	cop = m.Join( 1, "Cop" ).Owner;
	m.Police.Add( cop );
	people = Enumerable.Range( 10, 3 ).Select( i => m.Join( i, "P" + i ).Owner ).ToArray();
	m.Detain( cop, people[0] );
	m.Detain( cop, people[1] );
	Check( m.Detain( cop, people[2] ) == DrnGovernmentRefusal.NoJail, "capacity is the server's setting" );
}

// ---- R-72 and R-78: respawn in the cell, release on a dedicated server ----
void CustodySpawnAndRelease()
{
	row = "R-72";
	var m = World( 1 );
	var cop = m.Join( 1, "Cop" ).Owner;
	m.Police.Add( cop );
	var pawn = m.Join( 2, "Sus" );
	var suspect = pawn.Owner;
	Check( !m.SpawnCustody( suspect, out _ ), "a free player spawns normally" );
	m.Detain( cop, suspect );
	Check( m.OwnerMoves.Single() == (suspect.Id, new Vector3( 1000, 0, 0 )), "the arrest asks the owner's client to move into the cell" );
	Check( m.SpawnCustody( suspect, out var at ) && at.Position == new Vector3( 1000, 0, 0 ), "a detained respawn goes to the cell" );
	pawn.WorldPosition = new Vector3( 1000, 0, 0 );
	m.Tick( 1 );
	Check( m.OwnerMoves.Count == 1, "someone inside the leash is left alone" );
	pawn.WorldPosition = new Vector3( 1600, 0, 0 );
	m.Tick( 1 );
	Check( m.OwnerMoves.Count == 2 && m.OwnerMoves[1].Position == new Vector3( 1000, 0, 0 ), "someone who strays is put back" );
	pawn.WorldPosition = new Vector3( 1000, 0, 0 );

	row = "R-78";
	Check( m.Release( suspect, suspect ) == DrnGovernmentRefusal.NotAuthorized && m.CustodySecondsLeft( 2 ) > 0, "the detained cannot release themselves" );
	Check( m.Release( cop, suspect ) == DrnGovernmentRefusal.None && m.CustodySecondsLeft( 2 ) == 0, "police release ends the timer" );
	Check( m.SpawnCustody( suspect, out at ) && at.Position == release, "a respawn before they are out goes to the release point, not the cell" );
	m.OwnerMoves.Clear();
	m.Tick( 1.1 );
	m.Tick( 1.1 );
	Check( m.OwnerMoves.Count == 2 && m.OwnerMoves.All( x => x == (suspect.Id, release) ), "the owner's client is asked again every second until it arrives" );
	Check( pawn.WorldPosition == new Vector3( 1000, 0, 0 ), "the host does not write a client's position itself" );
	pawn.WorldPosition = release + new Vector3( 49, 0, 0 );
	m.OwnerMoves.Clear();
	m.Tick( 1.1 );
	Check( m.OwnerMoves.Count == 1 && m.SpawnCustody( suspect, out _ ), "49 units out is not there yet: asked again, the exit still pending" );
	pawn.WorldPosition = release + new Vector3( 47, 0, 0 );
	m.OwnerMoves.Clear();
	m.Tick( 1.1 );
	Check( m.OwnerMoves.Count == 0 && !m.SpawnCustody( suspect, out _ ), "within 48 units the exit is complete" );
	m.Tick( 1.1 );
	Check( m.OwnerMoves.Count == 0, "and nothing more is sent" );

	// Expiry takes the same exit.
	m.Detain( cop, suspect );
	pawn.WorldPosition = new Vector3( 1000, 0, 0 );
	m.OwnerMoves.Clear();
	m.Tick( 121 );
	Check( m.CustodySecondsLeft( 2 ) == 0 && m.OwnerMoves.Any( x => x == (suspect.Id, release) ), "an expired sentence moves them out too" );
	Check( CustodyEvents.Seen.Select( e => e.Outcome ).SequenceEqual( new[] { CustodyOutcome.Detained, CustodyOutcome.Released, CustodyOutcome.Detained, CustodyOutcome.Expired } ), "each change is published once" );
}

// ---- R-49: what the handcuffs' request does on the host ----
void ArrestPath()
{
	row = "R-49 arrest";
	var m = World( 2 );
	var cop = m.Join( 1, "Cop" ).Owner;
	var other = m.Join( 2, "Civ" ).Owner;
	var suspect = m.Join( 3, "Sus" );
	m.Police.Add( cop );
	var on = suspect.Owner;
	Check( m.Arrest( other, on, 100 ) == DrnGovernmentRefusal.NotAuthorized, "only police on duty or custody staff" );
	Check( m.Arrest( cop, cop, 100 ) == DrnGovernmentRefusal.Self, "not yourself" );
	suspect.WorldPosition = new Vector3( 201, 0, 0 );
	Check( m.Arrest( cop, on, 100 ) == DrnGovernmentRefusal.TooFar && m.CustodySecondsLeft( 3 ) == 0, "beyond the action range nothing happens" );
	suspect.WorldPosition = new Vector3( 199, 0, 0 );
	m.Issue( cop, on, "theft", 0 );
	Check( m.Arrest( cop, on, 100 ) == DrnGovernmentRefusal.None && m.CustodySecondsLeft( 3 ) > 0, "in range and on duty the suspect is detained" );
	Check( !m.IsWanted( 3 ), "and their warrant is cleared" );
	Check( FileSystem.Data.Files["drn_government/audit.log"].Contains( "arrest 3" ), "and it is audited" );
}

// ---- R-56: switched-off vehicles ----
void SwitchedOffVehicles()
{
	row = "R-56";
	var m = World( 1 );
	Check( GameManager.GrantVehicle( 7, "drn.buggy", Guid.NewGuid(), 0, out _ ) == OwnedVehicleResult.Applied, "a listed car is granted" );
	RpConfig.Current.OffVehicles.Add( "drn.buggy" );
	Check( GameManager.CanGrantVehicle( 8, "drn.buggy" ) == OwnedVehicleResult.Refused && GameManager.GrantVehicle( 8, "drn.buggy", Guid.NewGuid(), 0, out var car ) == OwnedVehicleResult.Refused && car == Guid.Empty,
		"a switched-off model is refused before charging and at the grant" );
	Check( GameManager.CanGrantVehicle( 8, "drn.coupe" ) == OwnedVehicleResult.Applied && m.Books[7].Cars.Count == 1, "others still sell and owned cars stay" );
}

// ---- D-56: party and Doors grantees use and lock like a co-owner ----
void DoorRights()
{
	row = "D-56";
	var m = World( 1 );
	var owner = m.Join( 1, "Own" ).Owner;
	var guest = m.Join( 2, "Gus" ).Owner;
	var worker = m.Join( 3, "Wen" ).Owner;
	var door = new GameObject { Scene = m.Scene };
	PropertyTitleLookup.Current = new PropertyTitleLookup { Door = door, Owner = 1 };
	DarkRPNext.Api.Rp.Property.Owners = new() { owner };
	bool Rights( Connection c, out bool use, out bool locks ) => DrnPropertyDoors.TryGetDoorRights( m.Scene, c, door, out use, out locks );
	Check( Rights( owner, out var u, out var l ) && u && l, "the owner" );
	Check( Rights( guest, out u, out l ) && !u && !l, "a stranger has neither" );
	DrnParties.Doors.Add( (1, 2) );
	Check( Rights( guest, out u, out l ) && u && l, "a Doors grantee has both" );
	Check( Rights( worker, out u, out l ) && !u && !l, "the grant is per player" );
	PropertyTitleLookup.Current.Owner = null;
	Check( Rights( guest, out u, out l ) && !u && !l, "a grant from nobody means nothing on a vacant door" );
	Check( !DrnPropertyDoors.TryGetDoorRights( m.Scene, guest, new GameObject { Scene = m.Scene }, out u, out l ) && !u, "an unbound door answers false" );
}

// ---- R-63: Keys is its own prefab, so Sandbox can remember and re-equip it (CustodyWeapons: the guard never takes it) ----
void KeysPrefab()
{
	row = "R-63";
	var path = "darkrp/property/downtown/keys.prefab";
	Check( File.ReadAllText( Path.Combine( Repo(), "Assets", path ) ).Contains( "\"__type\": \"DowntownKeys\"" ), "the prefab carries the Keys weapon" );
	Check( File.ReadAllText( Path.Combine( Repo(), "Code/Roleplay/Modules/Downtown/DowntownKeys.cs" ) ).Contains( "GameObject.Clone( KeysPrefab" ), "and the player's Keys are cloned from it (read from source)" );
}

static string Repo( [System.Runtime.CompilerServices.CallerFilePath] string here = "" ) => Path.GetFullPath( Path.Combine( Path.GetDirectoryName( here ), "..", ".." ) );
