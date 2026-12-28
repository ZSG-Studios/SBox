using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string name )
	{
		checks++;
		if ( !ok ) throw new Exception( name );
	}

	Connection Person( long account )
	{
		var c = new Connection { SteamId = new() { Value = account } };
		Connection.All.Add( c );
		return c;
	}
	var owner = Person( 1 );
	var friend = Person( 2 );
	var stranger = Person( 3 );
	var scene = Game.ActiveScene = new Scene();
	Player Driver( Connection c ) => new() { Scene = scene, Network = { Owner = c } };

	// D-57, an owned car taken out of the garage.
	var car = new GameObject();
	var seat = new BaseChair { Scene = scene };
	car.Add( seat );
	car.Add( new FourWheelVehicle { Scene = scene, Seat = seat } );
	var guard = car.Add( new DrnOwnedCarGuard { Account = 1, Scene = scene } );
	bool Stays( Connection c )
	{
		seat.Occupant = Driver( c );
		TimeSince.Now += 1;
		guard.Tick();
		return seat.Occupant is not null;
	}
	Check( Stays( owner ), "the owner drives" );
	Check( !Stays( friend ) && !Stays( stranger ), "anyone else is put out of the driver seat" );
	DrnParties.Grants.Add( (1, 2) );
	Check( Stays( friend ) && !Stays( stranger ), "a Vehicles grant lets that player drive, nobody else" );
	DrnParties.Grants.Clear();
	Check( !Stays( friend ), "a withdrawn grant ends it" );
	seat.Occupant = new Player { Scene = scene };
	TimeSince.Now += 1;
	guard.Tick();
	Check( seat.Occupant is null, "a driver with no connection is put out" );
	Application.IsDedicatedServer = false;
	Check( Stays( stranger ), "off a dedicated host the guard does nothing" );
	Application.IsDedicatedServer = true;

	// D-57, an authored map garage car.
	var manager = GameManager.Current = new GameManager { Scene = scene };
	var chair = new BaseChair { Scene = scene, GameObject = new() };
	var bindings = GarageBindings.Current;
	bool Admits( Connection c )
	{
		var controller = new PlayerController { Scene = scene, GameObject = new(), Network = { Owner = c } };
		manager.Live = new Player { Scene = scene, GameObject = new(), Network = { Owner = c }, Controller = controller };
		return GameManager.Admit( chair, controller );
	}
	Check( Admits( stranger ), "an unassigned seat is open" );
	bindings.Account = 1;
	Check( Admits( owner ) && !Admits( friend ) && !Admits( stranger ), "an assigned car admits its owner only" );
	DrnParties.Grants.Add( (1, 2) );
	Check( Admits( friend ) && !Admits( stranger ), "the Vehicles grant admits the grantee" );
	bindings.Unreadable = true;
	Check( !Admits( owner ), "a binding being changed admits nobody" );
	bindings.Unreadable = false;
	manager.Ready = false;
	Check( !Admits( owner ), "an unready profile is refused" );
	manager.Ready = true;
	DrnParties.Grants.Clear();

	// R-04, the station ambulance and service van: registered driver checks by root tag.
	var onDuty = new HashSet<Connection> { friend };
	GameManager.SetDriverCheck( "drn_ems_vehicle", onDuty.Contains );
	GameManager.SetVehicleDriverCheck( "drn_service_van", ( c, root ) => c == owner && root.Tags.Has( "van_of_1" ) );
	var system = new DrnDriverChecksSystem( scene );
	(GameObject Root, BaseChair Seat) Vehicle( params string[] tags )
	{
		var go = new GameObject();
		foreach ( var tag in tags ) go.Tags.Add( tag );
		var chair2 = new BaseChair { Scene = scene, GameObject = go };
		scene.Components.Add( go.Add( new FourWheelVehicle { Scene = scene, Seat = chair2 } ) );
		return (go, chair2);
	}
	var ambulance = Vehicle( "drn_ems_vehicle" );
	var van = Vehicle( "drn_service_van", "van_of_1" );
	var otherVan = Vehicle( "drn_service_van" );
	var plain = Vehicle();
	bool Drives( (GameObject Root, BaseChair Seat) v, Connection c )
	{
		v.Seat.Occupant = Driver( c );
		TimeSince.Now += 1;
		system.Tick();
		return v.Seat.Occupant is not null;
	}
	Check( Drives( ambulance, friend ) && !Drives( ambulance, stranger ) && !Drives( ambulance, owner ), "only on-duty EMS drives the ambulance" );
	onDuty.Clear();
	Check( !Drives( ambulance, friend ), "going off duty ends it" );
	Check( Drives( van, owner ) && !Drives( van, stranger ) && !Drives( otherVan, owner ), "a van check can tie the van to its business" );
	Check( Drives( plain, stranger ), "an untagged vehicle is untouched" );
	GameManager.SetDriverCheck( "drn_ems_vehicle", _ => throw new InvalidOperationException() );
	Check( !Drives( ambulance, friend ), "a check that throws refuses" );
	GameManager.SetDriverCheck( "drn_ems_vehicle", null );
	Check( Drives( ambulance, stranger ), "a removed check no longer applies" );

	// R-56: a model in DisabledVehicles is neither sold nor granted; cars already owned stay.
	GameManager.Current = manager;
	Check( GameManager.CanGrant( "drn.buggy" ) == OwnedVehicleResult.Applied && GameManager.Grant( "drn.buggy" ) == OwnedVehicleResult.Applied, "a listed model is granted" );
	RpConfig.Current.Off.Add( "drn.buggy" );
	Check( GameManager.CanGrant( "drn.buggy" ) == OwnedVehicleResult.Refused && GameManager.Grant( "drn.buggy" ) == OwnedVehicleResult.Refused, "a disabled model is refused before payment and at the grant" );
	Check( manager.Garage.Cars.Count == 1, "the car already owned stays, none is added" );
	Check( GameManager.Grant( "drn.ambulance" ) == OwnedVehicleResult.Applied, "other models are unaffected" );
	RpConfig.Current.Off.Clear();
	Check( GameManager.Grant( "drn.buggy" ) == OwnedVehicleResult.Applied, "switching it back on allows it again" );

	// Job cars: when one stays out and when the host takes it back.
	Check( DrnJobCarRules.Stays( true, false, true, true, false, 999, 60 ), "a job car that is being driven stays, however far" );
	Check( DrnJobCarRules.Stays( false, true, false, false, true, 0, 60 ), "an empty job car in its bay stays when its driver goes off duty" );
	Check( DrnJobCarRules.Stays( false, false, false, false, false, 59, 60 ) && !DrnJobCarRules.Stays( false, false, false, false, false, 60, 60 ), "left away from its bay it goes back after the return time" );
	Check( DrnJobCarRules.Stays( false, false, false, false, false, 9, 1 ) && !DrnJobCarRules.Stays( false, false, false, false, false, 10, 1 ), "never sooner than ten seconds" );
	Check( !DrnJobCarRules.Stays( false, false, true, false, true, 0, 60 ), "when the job ends the car goes, even with a passenger still in it" );
	Check( DrnJobCarRules.Stays( false, false, true, true, true, 0, 60 ), "unless a colleague on duty is in the car" );
	Check( DrnJobCarRules.Stays( false, true, true, false, false, 0, 60 ), "a passenger waiting in a parked car is left alone" );

	Console.WriteLine( $"Vehicles: {checks} checks passed" );
} );
