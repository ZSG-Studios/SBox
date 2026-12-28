using System.Reflection;

var passed = 0;
var failed = new List<string>();
void Check( bool ok, string what ) { if ( ok ) passed++; else failed.Add( what ); Console.WriteLine( (ok ? "ok   " : "FAIL ") + what ); }

return GuardedRunner.Run( () =>
{
	SafeguardGhostSettings.Configure( "drn_ghost", "drn_pickup", "drn_fixture", "drn_fixture_pass", "player", "playercontroller", true, 0.45f );
	Scene scene = null;
	SafeguardPhysicsRules rules = null;
	SafeguardGhosting ghosting = null;
	SafeguardFixtures fixtures = null;
	var owner = new Connection();
	Connection.All.Add( owner );

	void Fresh()
	{
		scene = new Scene();
		Game.ActiveScene = scene;
		rules = new();
		ghosting = new();
		fixtures = new();
		DamageBlame.Thrown.Clear();
	}
	GameObject Prop( float x, float speed = 0, Connection by = null )
	{
		var go = new GameObject( scene ) { WorldPosition = new( x, 0, 20 ) };
		go.AddComponent<Rigidbody>().Velocity = new( speed, 0, 0 );
		go.AddComponent<Collider>();
		go.AddComponent<Ownable>().Owner = by ?? owner;
		return go;
	}
	Player Person( float x )
	{
		var go = new GameObject( scene ) { Name = "player", WorldPosition = new( x, 0, 0 ), Half = new( 16, 16, 36 ) };
		go.Tags.Add( "player" );
		return go.AddComponent<Player>();
	}
	SafeguardPropSafety Watch( GameObject go ) { var s = go.AddComponent<SafeguardPropSafety>(); s.SinceAdopted = 1; return s; }
	void Judge( params SafeguardPropSafety[] all )
	{
		ghosting.Collect( scene, all.ToList(), fixtures, rules );
		foreach ( var s in all ) ghosting.Evaluate( s, rules );
	}
	bool Ghost( SafeguardPropSafety s ) => s.GameObject.Tags.Has( "drn_ghost" );

	// ---- no prop damage ----
	Fresh();
	var victim = Person( 0 );
	var chair = Prop( 500 );
	Component.IDamageable.DamageEvent Hit( GameObject attacker, GameObject weapon, params string[] tags )
	{
		var e = new Component.IDamageable.DamageEvent { Victim = victim.GameObject, DamageInfo = new() { Attacker = attacker, Weapon = weapon, Tags = [.. tags] } };
		SafeguardDamage.Apply( e, rules );
		return e;
	}
	bool Blocked( Component.IDamageable.DamageEvent e ) => e.Cancelled && e.AcceptedDamage == 0;
	Check( Blocked( Hit( chair, null, "impact" ) ) && Blocked( Hit( chair, null, "crush" ) ) && Blocked( Hit( null, chair, "crush" ) ) && Blocked( Hit( null, chair, "fall" ) ),
		"a prop's impact, crush or the fall it caused does no damage" );
	Check( Blocked( Hit( chair, chair, "explosion" ) ), "nor does a player-made explosive" );
	var other = Person( 900 ).GameObject;
	var gun = new GameObject( scene ); gun.AddComponent<Rigidbody>(); gun.AddComponent<Ownable>(); gun.AddComponent<BaseCombatWeapon>();
	Check( !Hit( other, gun, "bullet" ).Cancelled && !Hit( null, null, "fall" ).Cancelled && !Hit( other, null, "impact" ).Cancelled,
		"a player's gun, an ordinary fall and another player still do damage" );
	var car = Prop( 1200 ); var seat = car.AddComponent<Seat>(); car.AddComponent<FourWheelVehicle>().Seat = seat;
	Check( Blocked( Hit( car, null, "impact" ) ), "an empty vehicle pushed into someone does nothing" );
	seat.Occupant = other.GetComponent<Player>();
	Check( !Hit( car, null, "impact" ).Cancelled, "a driven one still can" );
	rules.AllowVehicleDamage = false;
	Check( Blocked( Hit( car, null, "impact" ) ), "unless the owner of the server turns that off" );
	rules.BlockPropDamage = rules.BlockSpawnedDamage = false;
	Check( !Hit( chair, null, "impact" ).Cancelled, "both damage switches off lets a prop hurt" );
	rules.BlockPropDamage = true; rules.Enabled = false;
	Check( !Hit( chair, null, "impact" ).Cancelled, "Enabled off turns it all off" );

	// ---- ghosting on spawn and hold ----
	Fresh();
	var p = Person( 0 );
	var inside = Watch( Prop( 10 ) ); var clear = Watch( Prop( 400 ) );
	Judge( inside, clear );
	Check( Ghost( inside ) && !Ghost( clear ) && inside.GhostReason == "spawned inside a player", "a prop spawned inside a player is ghosted, one clear of them is not" );
	Check( inside.GameObject.Tags.Has( "drn_ghost" ) && inside.GameObject.GetComponent<Collider>().GameObject.Tags.Has( "drn_ghost" ), "the tag is on the whole prop" );
	Clock.Now += 1; Judge( inside );
	Check( Ghost( inside ), "it stays ghosted while the player is inside" );
	inside.GameObject.WorldPosition = new( 300, 0, 20 ); Judge( inside );
	var quick = Watch( Prop( 10 ) ); Judge( quick ); quick.GameObject.WorldPosition = new( 500, 0, 20 ); Clock.Now += 0.1; Judge( quick );
	var soon = Ghost( quick ); Clock.Now += 0.3; Judge( quick );
	Check( !Ghost( inside ) && soon && !Ghost( quick ), "and turns solid once clear, but not within 0.3 s of being ghosted" );
	var held = Watch( Prop( 150 ) ); held.SpawnCheck = false; held.Holders = 1; DamageBlame.Thrown.Add( held.GameObject ); Judge( held );
	Check( Ghost( held ) && held.GhostReason == "held near a player", "a held prop near a player is ghosted" );
	var far = Watch( Prop( 2000 ) ); far.SpawnCheck = false; far.Holders = 1; DamageBlame.Thrown.Add( far.GameObject ); Judge( far );
	Check( !Ghost( far ), "a held prop far from everyone is not" );
	var grabbed = Watch( Prop( 150 ) ); grabbed.SpawnCheck = false;
	var gunner = new GameObject( scene ); gunner.AddComponent<Physgun>()._state = new() { Active = true, GameObject = grabbed.GameObject };
	Judge( grabbed );
	Check( Ghost( grabbed ), "the physgun's grab counts even without its pickup event" );
	var carried = Watch( Prop( 150 ) ); carried.SpawnCheck = false; new GameObject( scene ).AddComponent<PlayerCarry>().Held = carried.GameObject; Judge( carried );
	Check( Ghost( carried ), "so does a prop carried by hand" );

	// ---- anti push, surf, climb ----
	Fresh();
	var stander = Person( 0 );
	var pusher = Watch( Prop( 20, speed: 100 ) ); pusher.SpawnCheck = false; Judge( pusher );
	Check( Ghost( pusher ) && pusher.GhostReason == "pushing a player", "a moving prop touching a player is ghosted so it cannot push them" );
	var resting = Watch( Prop( 20, speed: 30 ) ); resting.SpawnCheck = false; Judge( resting );
	Check( !Ghost( resting ), "one at rest against them stays solid" );
	Fresh(); stander = Person( 0 );
	var board = Watch( Prop( 200, speed: 100 ) ); board.SpawnCheck = false; stander.Controller.GroundObject = board.GameObject; Judge( board );
	Check( Ghost( board ) && board.GhostReason == "moving under a player", "a moving prop someone stands on is ghosted: no surfing" );
	var step = Watch( Prop( 200 ) ); step.SpawnCheck = false; stander.Controller.GroundObject = step.GameObject; Judge( step );
	Check( !Ghost( step ), "standing on a still prop is allowed" );
	step.Holders = 1; DamageBlame.Thrown.Add( step.GameObject ); Judge( step );
	Check( Ghost( step ), "lifting it while someone stands on it ghosts it: no climbing" );
	Fresh(); stander = Person( 0 );
	rules.AntiPush = rules.AntiSurf = rules.AntiClimb = rules.GhostOnSpawn = rules.GhostHeld = false;
	var free = Watch( Prop( 20, speed: 100 ) ); free.Holders = 1; DamageBlame.Thrown.Add( free.GameObject ); stander.Controller.GroundObject = free.GameObject; Judge( free );
	Check( !Ghost( free ), "each ghosting switch off leaves the prop solid" );

	// The ghost tag is what keeps players out of it.
	var ignore = Sandbox.Physics.CollisionRules.Result.Ignore;
	SafeguardCollisionRules.Ensure( scene );
	var world = scene.PhysicsWorld;
	var written = world.CollisionRules;
	SafeguardCollisionRules.Ensure( scene );
	Check( world.GetCollisionRule( "player", "drn_ghost" ) == ignore && world.GetCollisionRule( "playercontroller", "drn_ghost" ) == ignore
		&& ReferenceEquals( written, world.CollisionRules ), "a ghosted prop does not collide with players, set once" );

	// ---- throw limit ----
	Fresh();
	var guards = new SafeguardMotionGuards();
	var thrown = Watch( Prop( 0, speed: 1500 ) ); DamageBlame.Thrown.Add( thrown.GameObject ); guards.LimitThrow( thrown, rules );
	var body = thrown.GameObject.GetComponent<Rigidbody>();
	Check( body.MotionEnabled && MathF.Abs( body.Velocity.Length - 500 ) < 1, "a thrown prop is slowed to 500" );
	var cannon = Watch( Prop( 0, speed: 9000 ) ); DamageBlame.Thrown.Add( cannon.GameObject ); guards.LimitThrow( cannon, rules );
	Check( !cannon.GameObject.GetComponent<Rigidbody>().MotionEnabled, "one far too fast is frozen" );

	// ---- lag and crash guards ----
	Fresh(); guards = new();
	var many = Enumerable.Range( 0, 50 ).Select( i => { var s = Watch( Prop( 100 * i ) ); s.Order = i; return s; } ).ToList();
	Clock.Now += 1; guards.Guard( many, rules );
	bool Frozen( SafeguardPropSafety s ) => !s.GameObject.GetComponent<Rigidbody>().MotionEnabled;
	Check( many.Count( Frozen ) == 10 && many.Skip( 40 ).All( Frozen ), "past 40 unfrozen props for one player the newest are frozen" );
	Fresh(); guards = new(); rules.MaxUnfrozenPerPlayer = 0; rules.MaxUnfrozenTotal = 5;
	var crowd = Enumerable.Range( 0, 8 ).Select( i => { var s = Watch( Prop( 100 * i, by: new Connection() ) ); s.Order = i; return s; } ).ToList();
	Clock.Now += 1; guards.Guard( crowd, rules );
	Check( crowd.Count( Frozen ) == 3, "and past the server's total" );
	Fresh(); guards = new();
	guards.Guard( new(), rules );
	var spam = Watch( Prop( 0 ) ); spam.Collisions = 200; var calm = Watch( Prop( 300 ) ); calm.Collisions = 20;
	Clock.Now += 1; guards.Guard( new() { spam, calm }, rules );
	Check( Frozen( spam ) && !Frozen( calm ), "a prop colliding over 80 times a second is frozen" );
	var broken = Watch( Prop( 600 ) ); broken.GameObject.GetComponent<Rigidbody>().Velocity = new( float.NaN, 0, 0 );
	Clock.Now += 1; guards.Guard( new() { broken, calm }, rules );
	Check( broken.GameObject.IsDestroyed && !calm.GameObject.IsDestroyed, "a prop with broken physics is removed before it can crash the step" );
	foreach ( var action in new[] { SafeguardLagAction.Freeze, SafeguardLagAction.Remove } )
	{
		Fresh(); guards = new(); rules.LagAction = action;
		var moving = Watch( Prop( 0, speed: 50 ) ); var still = Watch( Prop( 300 ) ); still.GameObject.GetComponent<Rigidbody>().Sleeping = true;
		var mine = Watch( Prop( 600 ) ); mine.Holders = 1;
		var list = new List<SafeguardPropSafety> { moving, still, mine };
		guards.LagGuard( list, rules );
		for ( var frame = 0; frame < 4; frame++ ) { Clock.Now += 0.2; guards.LagGuard( list, rules ); }
		var early = Frozen( moving ) || moving.GameObject.IsDestroyed;
		Clock.Now += 0.2; guards.LagGuard( list, rules );
		var acted = action == SafeguardLagAction.Freeze ? Frozen( moving ) : moving.GameObject.IsDestroyed;
		Check( !early && acted && !Frozen( still ) && !still.GameObject.IsDestroyed && !mine.GameObject.IsDestroyed && !Frozen( mine ),
			$"lag guard ({action}): after five frames over 150 ms only moving, unheld props are dealt with" );
	}

	// ---- configurable ----
	var host = new SafeguardHost();
	var names = new (string Key, int Value)[] { ("Enabled", 0), ("BlockPropDamage", 0), ("BlockSpawnedDamage", 0), ("AllowVehicleDamage", 0), ("ThrowLimit", 0),
		("MaxThrowSpeed", 900), ("FreezeThrowAbove", 3000), ("Ghosting", 0), ("GhostOnSpawn", 0), ("GhostHeld", 0), ("GhostHeldRadius", 100), ("AntiPush", 0), ("PushSpeed", 80),
		("AntiSurf", 0), ("SurfSpeed", 90), ("AntiClimb", 0), ("ProtectFixtures", 0), ("Guards", 0), ("MaxUnfrozenPerPlayer", 5), ("MaxUnfrozenTotal", 50), ("LagFrameMs", 300),
		("LagFrames", 9), ("LagAction", 1) };
	var applied = names.Where( n => SafeguardAdminRules.SetRule( host, n.Key, n.Value ) ).Count();
	var lines = new List<string>();
	SafeguardAdminRules.AppendRules( host, lines );
	Check( applied == names.Length && names.All( n => lines.Contains( $"{n.Key}={n.Value}" ) ), $"every prop-safety rule can be set and reads back ({applied}/{names.Length})" );
	Check( !SafeguardAdminRules.SetRule( host, "MaxThrowSpeed", 5 ) && !SafeguardAdminRules.SetRule( host, "LagFrames", 0 ) && !SafeguardAdminRules.SetRule( host, "Nonsense", 1 )
		&& !SafeguardAdminRules.SetRule( host, "GhostHeld", 2 ), "out-of-range and unknown rules are refused" );
	var defaults = new SafeguardPhysicsRules();
	Check( defaults is { Enabled: true, BlockPropDamage: true, Ghosting: true, AntiPush: true, AntiSurf: true, AntiClimb: true, Guards: true }, "all of it is on by default" );

	// ---- what runs it (source) ----
	var root = typeof( Program ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
	string Read( string path ) => File.ReadAllText( Path.Combine( root, "Assets", path ) );
	var loop = Read( "safeguard/Server/SafeguardPhysics.server.csx" );
	var hosting = Read( "safeguard/Server/SafeguardHost.server.csx" );
	Check( loop.Contains( "ghosting.Collect( Scene, tracked, fixtures, current );" ) && loop.Contains( "ghosting.Evaluate( safety, current );" )
		&& loop.Contains( "if ( current.ThrowOn ) guards.LimitThrow( safety, current );" ) && loop.Contains( "if ( current.GuardsOn ) guards.Guard( tracked, current );" )
		&& loop.Contains( "guards.LagGuard( tracked, rules );" ) && loop.Contains( "SafeguardDamage.Apply( e, rules )" ), "the physics service runs every guard" );
	Check( hosting.Contains( "if ( running ) physics.Damage( e );" ) && hosting.Contains( "if ( running ) physics.Frame();" ) && hosting.Contains( "physics.FixedTick();" ), "the host feeds it damage and frames" );
	Check( Read( "drn/Shared/DrnBuildkitTags.csx" ).Contains( "\"drn_ghost\", \"drn_pickup\", \"drn_fixture\", \"drn_fixture_pass\"" ), "DarkRP names the ghost tag drn_ghost" );

	Console.WriteLine( failed.Count == 0 ? $"SafeguardGuards passed {passed} checks" : $"{failed.Count} FAILED" );
	if ( failed.Count > 0 ) throw new Exception( string.Join( " | ", failed ) );
} );
