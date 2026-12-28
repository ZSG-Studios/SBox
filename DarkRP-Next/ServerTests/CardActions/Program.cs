// U3-22: what the host lets the C card change, that clients are told, and that each change is in the admin log.
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var scene = new Scene();
	Connection Join( bool admin = false )
	{
		var connection = new Connection { Admin = admin };
		var body = new GameObject { Scene = scene };
		Player.All[connection] = body.Add<Player>();
		return connection;
	}
	var owner = Join();
	var other = Join();
	var staff = Join( admin: true );
	(GameObject Root, Rigidbody Body, Prop Skin) Build( Connection by )
	{
		var root = new GameObject { Scene = scene };
		root.Add<Ownable>().Owner = by;
		return (root, root.Add<Rigidbody>(), root.Add<Prop>());
	}
	void Act( Connection who, GameObject target, DrnCardActions.Kind kind, Color colour = default, string material = null )
	{
		Time.NowDouble += 2;
		DrnCardActions.Apply( who, target, kind, colour, material );
	}

	var (crate, rigid, skin) = Build( owner );

	Act( owner, crate, DrnCardActions.Kind.Freeze );
	Check( !rigid.MotionEnabled && crate.Network.Refreshes == 1, "freeze: the body stops and clients are told" );
	Check( DrnAdminLog.Entries.Count == 1 && DrnAdminLog.Entries[0] == ("card freeze", owner, "crate", owner), "freeze: one admin log entry" );
	Act( owner, crate, DrnCardActions.Kind.Freeze );
	Check( crate.Network.Refreshes == 1 && DrnAdminLog.Entries.Count == 1, "freezing a frozen prop sends and logs nothing" );
	Act( owner, crate, DrnCardActions.Kind.Unfreeze );
	Check( rigid.MotionEnabled && crate.Network.Refreshes == 2 && DrnAdminLog.Entries[^1].Action == "card unfreeze", "unfreeze: moves, told, logged" );

	Act( owner, crate, DrnCardActions.Kind.Colour, Color.Red );
	Check( skin.Tint == Color.Red && DrnAdminLog.Entries[^1] == ("card colour", owner, "crate Red", owner), "colour: applied and logged" );
	Act( owner, crate, DrnCardActions.Kind.Material, material: "materials/default.vmat" );
	Check( skin.MaterialOverride is not null && DrnAdminLog.Entries[^1].Detail == "crate materials/default.vmat", "material: applied and logged" );
	Act( owner, crate, DrnCardActions.Kind.Material, material: "" );
	Check( skin.MaterialOverride is null && DrnAdminLog.Entries[^1].Detail == "crate original", "material: reset and logged" );

	// Everything below must change nothing and log no change.
	var logged = DrnAdminLog.Entries.Count;
	var told = crate.Network.Refreshes;
	void Refused( string label, DrnBuildRefusal? why, Action act )
	{
		var sent = DrnBuildRefusals.Sent.Count;
		act();
		Check( rigid.MotionEnabled && skin.Tint == Color.Red && skin.MaterialOverride is null
			&& DrnAdminLog.Entries.Count == logged && crate.Network.Refreshes == told, label + ": nothing changes" );
		Check( why is null ? DrnBuildRefusals.Sent.Count == sent : DrnBuildRefusals.Sent.Count == sent + 1 && DrnBuildRefusals.Sent[^1] == why, label + ": the reason" );
	}
	DrnPropGrants.Asked.Clear();
	Refused( "another player freezing", DrnBuildRefusal.NotYours, () => Act( other, crate, DrnCardActions.Kind.Freeze ) );
	Refused( "another player colouring", DrnBuildRefusal.NotYours, () => Act( other, crate, DrnCardActions.Kind.Colour, Color.Blue ) );
	Check( DrnPropGrants.Asked.SequenceEqual( [DrnPartyPermission.Physgun, DrnPartyPermission.Tool] ), "freeze asks the physgun right, colour the tool right" );
	Refused( "a colour not on the list", null, () => Act( owner, crate, DrnCardActions.Kind.Colour, new Color( float.NaN, 0, 0, 1 ) ) );
	Refused( "a refused material", DrnBuildRefusal.MaterialNotAllowed, () => Act( owner, crate, DrnCardActions.Kind.Material, material: "package.thing" ) );
	Refused( "a missing material", DrnBuildRefusal.MaterialNotAllowed, () => Act( owner, crate, DrnCardActions.Kind.Material, material: "materials/missing.vmat" ) );
	DrnBuildAccess.On = false;
	Refused( "Building off", DrnBuildRefusal.BuildingOff, () => Act( owner, crate, DrnCardActions.Kind.Freeze ) );
	DrnBuildAccess.On = true;
	crate.Tags.Add( "drn_city" );
	Refused( "a city object", DrnBuildRefusal.CityProperty, () => Act( owner, crate, DrnCardActions.Kind.Freeze ) );
	crate.Tags.Remove( "drn_city" );
	var ownable = crate.GetComponent<Ownable>();
	ownable.Owner = null;
	Refused( "an owner who has left", DrnBuildRefusal.NotYours, () => Act( other, crate, DrnCardActions.Kind.Freeze ) );
	ownable.Owner = owner;
	Player.All[owner].Health = 0;
	Refused( "a dead caller", null, () => Act( owner, crate, DrnCardActions.Kind.Freeze ) );
	Player.All[owner].Health = 100;
	Networking.IsHost = false;
	Refused( "not the host", null, () => Act( owner, crate, DrnCardActions.Kind.Freeze ) );
	Networking.IsHost = true;

	// A grant opens one right only.
	DrnPropGrants.Granted.Add( DrnPartyPermission.Physgun );
	Refused( "a physgun grant colouring", DrnBuildRefusal.NotYours, () => Act( other, crate, DrnCardActions.Kind.Colour, Color.Blue ) );
	Act( other, crate, DrnCardActions.Kind.Freeze );
	Check( !rigid.MotionEnabled && DrnAdminLog.Entries[^1] == ("card freeze", other, "crate", owner), "a physgun grant freezes, and the log names both players" );

	// The rate limit: 64 requests a second for one caller.
	var before = DrnAdminLog.Entries.Count;
	Time.NowDouble += 2;
	for ( var i = 0; i < 100; i++ )
		DrnCardActions.Apply( staff, crate, i % 2 == 0 ? DrnCardActions.Kind.Unfreeze : DrnCardActions.Kind.Freeze, default, null );
	Check( DrnAdminLog.Entries.Count - before == 64, "no more than 64 changes a second" );

	// The menu offers the one that applies, and the request carries the caller.
	List<string> Menu()
	{
		var menu = new ContextMenuBuilder( crate );
		typeof( DrnCardActions ).GetMethod( "Build", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic ).Invoke( null, [menu] );
		if ( menu.Menu.Clicks.TryGetValue( rigid.MotionEnabled ? "Freeze" : "Unfreeze", out var click ) ) { Time.NowDouble += 2; Rpc.Caller = owner; click(); }
		return menu.Menu.Options;
	}
	rigid.MotionEnabled = true;
	Check( Menu() is var first && first.Contains( "Freeze" ) && !first.Contains( "Unfreeze" ) && !rigid.MotionEnabled, "a moving prop is offered Freeze, and it works" );
	Check( Menu() is var second && second.Contains( "Unfreeze" ) && !second.Contains( "Freeze" ) && rigid.MotionEnabled, "a frozen one is offered Unfreeze" );

	// Staff changes to a city object go to the staff log with who, what, where and both values.
	Time.NowDouble += 2;
	var fixture = Build( other );
	fixture.Root.Name = "counter";
	fixture.Root.WorldPosition = new Vector3( 1, 2, 3 );
	fixture.Root.Tags.Add( "drn_city" );
	Act( staff, fixture.Root, DrnCardActions.Kind.Material, material: "materials/default.vmat" );
	Check( DrnAdminLog.Entries[^1] == ("city material", staff, "material on counter: original -> materials/default.vmat", null)
		&& DrnAdminLog.Places[^1] == fixture.Root.WorldPosition, "a city object's material change is in the staff log, before and after, with its place" );
	var cityLogged = DrnAdminLog.Places.Count;
	Act( staff, fixture.Root, DrnCardActions.Kind.Material, material: "materials/default.vmat" );
	DrnCardActions.CityChange( staff, crate, "breakable", "breakable", "unbreakable" );
	Check( DrnAdminLog.Places.Count == cityLogged, "no entry when nothing changed or the object is a player's build" );
	DrnCardActions.CityChange( staff, fixture.Root, "breakable", "breakable", "unbreakable" );
	Check( DrnAdminLog.Entries[^1].Detail == "breakable on counter: breakable -> unbreakable", "a breakable change reads the same way" );


	Console.WriteLine( $"CardActions passed {checks} checks." );
} );
