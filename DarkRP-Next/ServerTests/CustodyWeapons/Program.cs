var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool ok, string what ) { if ( !ok ) throw new Exception( what ); checks++; }
	const string Keys = "darkrp/property/downtown/keys.prefab", Phys = "weapons/physgun/physgun.prefab",
		Tool = "weapons/toolgun/toolgun.prefab", Pistol = "weapons/usp/usp.prefab", Baton = "weapons/baton/baton.prefab";

	RpConfig.Current = new RpSettings();
	var manager = GameManager.Current = new GameManager { Job = new[] { Baton } };
	Player Join( long account )
	{
		var owner = new Connection { SteamId = new SteamId { Value = account } };
		var player = new Player { Owner = owner };
		foreach ( var path in new[] { Phys, Tool, Pistol, Baton, Keys } ) player.Bag.Pickup( path, false );
		manager.sessions[owner.Id] = new() { Owner = owner };
		manager.Pawns[owner] = player;
		manager.Accounts.Profiles[owner.Id] = new() { Inventory = { ["test.pistol"] = 1 } };
		return player;
	}
	static string[] Held( Player p ) => p.Bag.Weapons.Select( w => w.GameObject.PrefabInstanceSource ).OrderBy( x => x ).ToArray();
	static bool Same( Player p, params string[] paths ) => Held( p ).SequenceEqual( paths.OrderBy( x => x ) );

	var suspect = Join( 1 );
	var bystander = Join( 2 );
	manager.Tick();
	Check( Same( suspect, Phys, Tool, Pistol, Baton, Keys ) && !manager.InCustodyHold( 1 ) && !manager.SpawnAt( suspect.Owner, out _ ), "a free player keeps everything and spawns normally" );

	manager.CustodyLeft[1] = 120;
	manager.Tick();
	Check( manager.InCustodyHold( 1 ) && Same( suspect, Keys ), "arrest takes every weapon from their hands, the physics and tool gun included; Keys stay" );
	Check( manager.Accounts.Profiles[suspect.Owner.Id].Inventory["test.pistol"] == 1, "the owned weapon stays in their inventory" );
	Check( Same( bystander, Phys, Tool, Pistol, Baton, Keys ) && !manager.InCustodyHold( 2 ), "nobody else loses anything" );
	Check( GameManager.LoadoutRuleFor( suspect.Owner ) is { StripAll: true, Start.Count: 0, Allowed.Count: 0 }, "a detained spawn is given no starting or job weapons" );
	Check( manager.SpawnAt( suspect.Owner, out var cell ) && cell.Position == 42 && !manager.SpawnAt( bystander.Owner, out _ ), "a detained respawn goes back to the cell" );

	suspect.Bag.Pickup( Pistol, false );
	manager.Tick();
	Check( Same( suspect, Keys ), "a weapon picked up in the cell is taken again" );

	manager.CustodyLeft.Remove( 1 );
	manager.Tick();
	Check( !manager.InCustodyHold( 1 ) && Same( suspect, Phys, Tool, Baton, Keys ), "release gives the starting tools and job weapons back" );
	Check( GameManager.LoadoutRuleFor( suspect.Owner ) is { StripAll: false } rule && rule.Allowed.Contains( Pistol ) && !manager.SpawnAt( suspect.Owner, out _ ),
		"and their owned weapon is allowed again" );

	manager.CustodyLeft[1] = 60;
	RpConfig.Current.Modules.Clear();
	manager.Tick();
	Check( !manager.InCustodyHold( 1 ) && Same( suspect, Phys, Tool, Baton, Keys ), "with the Custody module off nothing is taken" );

	RpConfig.Current.Modules.Add( "Custody" );
	Application.IsDedicatedServer = false;
	manager.Tick();
	Check( !manager.InCustodyHold( 1 ), "only a dedicated host runs the hold" );
	Application.IsDedicatedServer = true;
	Check( Log.Warnings.Count == 0, "no warnings" );

	// Equipment hands owned weapons back; it is not run here, so hold its one custody line in place.
	var equipment = File.ReadAllText( Path.Combine( Repo(), "Code", "Roleplay", "Modules", "Equipment", "Server", "GameManager.Equipment.Server.cs" ) );
	Check( equipment.Contains( "if ( InCustodyHold( profile.Account ) ) carried.Clear();" ), "Equipment gives no owned weapons during the hold (read from source)" );
	Console.WriteLine( $"CustodyWeapons passed {checks} checks" );
} );

static string Repo( [System.Runtime.CompilerServices.CallerFilePath] string here = "" ) => Path.GetFullPath( Path.Combine( Path.GetDirectoryName( here ), "..", ".." ) );
