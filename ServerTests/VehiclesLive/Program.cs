// P-13 shop-owned cars and passengers, two online players, on the real host code.
using System.Text;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	var faults = new List<string>();
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}
	// A requirement the product does not meet: keep going, fail the run at the end.
	void Require( bool ok, string what )
	{
		if ( ok ) { passed++; return; }
		faults.Add( what );
		Console.WriteLine( "FAIL " + what );
	}
	const long A = 76561198000000011, B = 76561198000000022;

	static void CarPrefab( string path ) => ResourceLibrary.Prefabs[path] = new PrefabFile
	{
		Path = path,
		Build = root =>
		{
			var car = root.AddComponent<FourWheelVehicle>();
			root.AddComponent<Rigidbody>();
			car.Seat = new GameObject( root.Scene, root ).AddComponent<BaseChair>();
			new GameObject( root.Scene, root ).AddComponent<BaseChair>();
		}
	};
	CarPrefab( "buggy.prefab" );
	CarPrefab( "van.prefab" );

	GameManager Host()
	{
		var scene = Game.ActiveScene = new Scene();
		Connection.All.Clear();
		var files = new Dictionary<string, byte[]>();
		var book = new PartyBook( new PartyStore( r => files.Keys.Where( k => k.StartsWith( r + "/" ) ).Select( k => r + "/" + k[(r.Length + 1)..].Split( '/' )[0] ).Distinct().ToArray(),
			d => files.Keys.Where( k => k.StartsWith( d + "/" ) ).Select( k => k[(d.Length + 1)..] ).ToArray(),
			p => files.TryGetValue( p, out var bytes ) ? Encoding.UTF8.GetString( bytes ) : null,
			( p, bytes ) => files.Add( p, bytes ), p => files.Remove( p ) ) );
		book.Load();
		return GameManager.Current = new GameManager { Scene = scene, LoadedPartyBook = book };
	}
	Guid Grant( long account, string model )
	{
		if ( GameManager.GrantVehicle( account, model, Guid.NewGuid(), 0, out var car ) != OwnedVehicleResult.Applied ) throw new Exception( "grant" );
		return car;
	}
	GameObject[] Out( GameManager m ) => m.Scene.Objects.Where( o => !o.IsDestroyed && o.Tags.All.Contains( "drn_owned_vehicle" ) ).ToArray();

	// ---- retrieve, locate, park ----
	{
		var m = Host();
		var (a, b) = (m.Join( A ), m.Join( B ));
		var car = Grant( A, "drn.buggy" );
		var van = Grant( A, "drn.van" );
		var ghost = Grant( B, "drn.ghost" );
		var list = m.Garage( a, "list", default );
		Check( list.Status == "list" && list.Rows.Length == 2 && list.Rows.All( r => r.EndsWith( ":parked" ) ), "the list shows both owned cars parked" );
		Check( m.Garage( b, "retrieve", car ).Status == "none" && Out( m ).Length == 0, "another player cannot take the car out" );
		m.Pawn( a ).Health = 0;
		Check( m.Garage( a, "retrieve", car ).Status == "blocked" && Out( m ).Length == 0, "dead: blocked" );
		m.Pawn( a ).Health = 100;
		Check( m.Garage( b, "retrieve", ghost ).Status == "unavailable", "no prefab: unavailable" );
		GameManager.Pose = null;
		Check( m.Garage( a, "retrieve", car ).Status == "obstructed" && Out( m ).Length == 0, "no room: obstructed" );
		GameManager.Pose = new Transform( new Vector3( 120, 0, 0 ) );
		GameObject.SpawnFails = true;
		Check( m.Garage( a, "retrieve", car ).Status == "unavailable" && Out( m ).Length == 0, "failed network spawn leaves nothing behind" );
		GameObject.SpawnFails = false;
		var got = m.Garage( a, "retrieve", car );
		var root = Out( m ).Single();
		Check( got.Status == "retrieved" && root.GetComponent<DrnOwnedCarGuard>().Account == A && root.GetComponent<Ownable>().Owner == a, "retrieve: spawned, owned and guarded" );
		Check( got.Rows.Single( r => r.StartsWith( car.ToString( "N" ) ) ).EndsWith( ":active" ), "listed once, as active" );
		Check( m.Garage( a, "retrieve", car ).Status == "blocked" && Out( m ).Length == 1, "the same car is not spawned twice" );
		Check( m.Garage( a, "retrieve", van ).Status == "one_out" && Out( m ).Length == 1, "one car out at a time" );
		Check( m.Locate( a, car ) is ("near", 120), "locate answers the owner" );
		Check( m.Locate( b, car ) is null, "locate does not answer another player" );
		Check( m.Garage( b, "park", car ).Status == "none" && !root.IsDestroyed, "another player cannot park it" );

		var seats = root.GetComponentsInChildren<BaseChair>().ToArray();
		seats[1].Occupant = m.Pawn( b );
		Check( m.Garage( a, "park", car ).Status == "occupied" && !root.IsDestroyed, "a passenger blocks parking" );
		seats[1].Occupant = null;
		m.Pawn( a ).WorldPosition = new Vector3( 1000, 0, 0 );
		Check( m.Garage( a, "park", car ).Status == "too_far", "too far" );
		m.Pawn( a ).WorldPosition = default;
		root.GetComponent<Rigidbody>().Velocity = new Vector3( 200, 0, 0 );
		Check( m.Garage( a, "park", car ).Status == "moving", "moving" );
		root.GetComponent<Rigidbody>().Velocity = default;
		var parked = m.Garage( a, "park", car );
		Check( parked.Status == "parked" && root.IsDestroyed && parked.Rows.All( r => r.EndsWith( ":parked" ) ), "park removes it from the world" );
		Check( m.Garage( a, "retrieve", van ).Status == "retrieved", "another car can now come out" );
		Out( m ).Single().Destroy();
		Check( m.Garage( a, "retrieve", van ).Status == "retrieved" && Out( m ).Length == 1, "a car removed from the world can be taken out again" );
	}

	// ---- driver seat: owner and Vehicles grant, revoked while both are online ----
	{
		var m = Host();
		var (a, b) = (m.Join( A ), m.Join( B ));
		var car = Grant( A, "drn.buggy" );
		m.Garage( a, "retrieve", car );
		var root = Out( m ).Single();
		var guard = root.GetComponent<DrnOwnedCarGuard>();
		var driver = root.GetComponent<FourWheelVehicle>().Seat;
		bool Sits( Connection c )
		{
			driver.Occupant = m.Pawn( c );
			RealTime.NowDouble += 1;
			guard.Fixed();
			return driver.Occupant == m.Pawn( c );
		}
		Check( Sits( a ), "the owner drives" );
		Check( !Sits( b ), "a stranger is ejected from the driver seat" );
		Check( m.LoadedPartyBook.SetGrant( A, B, "Bea", DrnPartyPermission.Vehicles, m.PartySettings ) == DrnPartyRefusal.None && Sits( b ), "a Vehicles grantee drives" );
		Check( m.LoadedPartyBook.SetGrant( A, B, "Bea", 0, m.PartySettings ) == DrnPartyRefusal.None, "revoke while both online" );
		RealTime.NowDouble += 1;
		guard.Fixed();
		Check( driver.Occupant is null, "the revoked driver is ejected from the seat already occupied" );
	}

	// ---- sweep ----
	{
		var m = Host();
		var (a, b) = (m.Join( A ), m.Join( B ));
		var car = Grant( A, "drn.buggy" );
		m.Garage( a, "retrieve", car );
		var root = Out( m ).Single();
		var system = new OwnedVehicleSweep( m.Scene );
		RealTime.NowDouble += 4; system.Listener();
		Check( !root.IsDestroyed, "the sweep leaves an online owner's car" );
		m.Leave( a );
		RealTime.NowDouble += 1; system.Listener();
		Check( !root.IsDestroyed, "the sweep waits its 3 seconds" );
		RealTime.NowDouble += 3; system.Listener();
		Check( root.IsDestroyed, "the sweep stores a car whose owner left" );
		var again = m.Join( A );
		Check( m.Garage( again, "retrieve", car ).Status == "retrieved" && Out( m ).Length == 1, "the owner rejoins and takes it out again" );

		// The owner leaves while someone else is still sitting in the car.
		root = Out( m ).Single();
		var seat = root.GetComponentsInChildren<BaseChair>().Last();
		seat.Occupant = m.Pawn( b );
		m.Leave( again );
		m.SweepOwnedVehicles();
		Check( !root.IsDestroyed, "an occupied car is not pulled from under its passenger" );
		seat.Occupant = null;
		RealTime.NowDouble += 4; system.Listener();
		Require( root.IsDestroyed, "a car whose owner left while occupied is stored once it empties" );
		var third = m.Join( A );
		m.Garage( third, "retrieve", car );
		Require( Out( m ).Length == 1, "one owned car never exists twice in the world (owner leaves with a passenger aboard, rejoins, retrieves)" );

		// The owner is back before the passenger gets out.
		root = Out( m ).Single();
		seat = root.GetComponentsInChildren<BaseChair>().Last();
		seat.Occupant = m.Pawn( b );
		m.Leave( third );
		m.SweepOwnedVehicles();
		var fourth = m.Join( A );
		RealTime.NowDouble += 4; system.Listener();
		Check( m.Garage( fourth, "retrieve", car ).Status == "blocked" && Out( m ).Length == 1, "an owner who rejoins while it is occupied cannot take out a second one" );
		seat.Occupant = null;
		RealTime.NowDouble += 4; system.Listener();
		Check( !root.IsDestroyed && root.GetComponent<Ownable>().Owner == fourth, "the returned owner keeps the car once it empties" );
	}

	// ---- passengers ----
	{
		var m = Host();
		var scene = m.Scene;
		var b = m.Join( B );
		var root = new GameObject( scene );
		var car = root.AddComponent<FourWheelVehicle>();
		car.Seat = new GameObject( scene, root ).AddComponent<BaseChair>();
		var rear = new GameObject( scene, root ).AddComponent<BaseChair>();
		var bindings = new GarageBindings( scene );
		scene.Systems.Add( bindings );
		((ISceneStartup)bindings).OnHostInitialize();
		var pawn = m.Pawn( b );
		bool? Ask( BaseChair seat, Guid? request = null )
		{
			pawn.Seat = seat;
			seat.Occupant = pawn;
			RealTime.NowDouble += 3;
			return m.Visit( b, pawn.GameObject.Id, root.Id, seat.GameObject.Id, request );
		}
		Check( Ask( rear ) == true, "an authored passenger seat is approved" );
		Check( Ask( car.Seat ) == false, "the driver seat is not a passenger visit" );
		var added = new GameObject( scene, root ).AddComponent<BaseChair>();
		Check( Ask( added ) == false, "a seat added after startup is refused" );
		var other = new GameObject( scene );
		Check( m.Visit( b, pawn.GameObject.Id, other.Id, added.GameObject.Id ) is null, "a wrong vehicle gets no reply" );
		var once = Guid.NewGuid();
		Check( Ask( rear, once ) == true, "a fresh token is answered" );
		Check( m.Visit( b, pawn.GameObject.Id, root.Id, rear.GameObject.Id ) is null, "a second probe within half a second gets no reply" );
		RealTime.NowDouble += 0.6;
		Check( m.Visit( b, pawn.GameObject.Id, root.Id, rear.GameObject.Id, once ) is null, "a replayed token gets no reply" );
		pawn.Seat = null;
		RealTime.NowDouble += 3;
		Check( m.Visit( b, pawn.GameObject.Id, root.Id, rear.GameObject.Id ) is null, "not seated: no reply" );
		pawn.Seat = rear;
		rear.Occupant = null;
		RealTime.NowDouble += 3;
		Check( m.Visit( b, pawn.GameObject.Id, root.Id, rear.GameObject.Id ) is null, "a seat not occupied by the caller: no reply" );
		RpConfig.Current.Off.Add( "Vehicles" );
		Check( Ask( rear ) == false, "Vehicles off: refused" );
		RpConfig.Current.Off.Clear();
		bindings.Bind( car, root, rear.GameObject );
		Check( Ask( rear ) == true, "a bound car keeps its member seat" );
		bindings.Bind( car, root );
		Check( Ask( rear ) == false, "a seat outside the bound car's members is refused" );
		bindings.Bind( car, root, rear.GameObject );
		pawn.Health = 0;
		Check( Ask( rear ) is null, "dead: no reply" );
	}

	Console.WriteLine( $"VehiclesLive: {passed} checks passed, {faults.Count} failed" );
	if ( faults.Count > 0 ) throw new Exception( "VehiclesLive: product faults found" );
} );
