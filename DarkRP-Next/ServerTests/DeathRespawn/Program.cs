// P-05 death to respawn through the real kill, observer, request, spawn and hook code. A second machine, the corpse
// and the camera are not covered.
return GuardedRunner.Run( () =>
{
	var count = 0;
	var row = "";
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( $"{row}: {label}" ); count++; }

	// The engine gives listeners no order, so every case runs with each of the two first.
	foreach ( var medicalFirst in new[] { false, true } )
	{
		var scene = new Scene();
		Game.ActiveScene = scene;
		var game = GameManager.Current = new GameManager { Scene = scene };
		var medical = new DrnMedicalSystem( scene );
		Global.IPlayerEvents.Listeners.Clear();
		Global.IPlayerEvents.Listeners.AddRange( medicalFirst ? new Global.IPlayerEvents[] { medical, game } : new Global.IPlayerEvents[] { game, medical } );
		scene.Damage.Clear();
		scene.Damage.Add( medical );
		var pat = new Connection( 76561198000000004, "Pat" );
		Connection.All = new() { pat };
		new GameObject( true, "data" ).Add( pat.Data = new PlayerData() ).GameObject.NetworkSpawn( pat );
		game.Profiles.Add( pat );
		var order = medicalFirst ? "medical first" : "roleplay first";

		PlayerObserver Observer() => scene.GetAll<PlayerObserver>().SingleOrDefault();
		void Wait( double seconds ) { TimeSince.Now += seconds; GameManager.Clock += seconds; }
		void Frame() => Observer()?.Update();
		Rpc.Caller = pat;

		row = $"spawn ({order})";
		game.Ask( pat );
		var first = game.Live( pat );
		Check( first is not null && first.WorldPosition == GameManager.CityHall, "a joined player with a profile spawns" );
		game.Ask( pat );
		Check( ReferenceEquals( game.Live( pat ), first ), "asking again while alive spawns nobody else" );

		row = $"death with nobody to call ({order})";
		game.CanCall = false;
		first.WorldPosition = new Vector3( 40, 50, 0 );
		first.Die();
		Check( game.Live( pat ) is null && first.GameObject.IsDestroyed && Observer() is not null, "the body is gone and an observer takes over" );
		Check( game.medicalBook.Get( pat.SteamId.Value ) is { X: 40, Y: 50 }, "the death is a patient at that spot" );
		Input.Down.Add( "jump" );
		Frame();
		Check( game.Live( pat ) is null, "no respawn in the first second, even with jump held" );
		Wait( 1.5 );
		Frame();
		Input.Down.Clear();
		Check( game.Live( pat ) is { } back && back.WorldPosition == GameManager.CityHall && Observer() is null, "jump respawns one pawn and removes the observer" );
		Check( game.medicalBook.Get( pat.SteamId.Value ) is null, "no longer a patient" );

		row = $"held respawn ({order})";
		game.CanCall = true;
		game.Live( pat ).Die();
		Wait( 4.5 );
		Frame();
		Check( game.Live( pat ) is null && Observer() is not null, "while EMS can be called the automatic request is refused and the observer stays" );
		Wait( 30 );
		Frame();
		Check( game.Live( pat ) is not null && Observer() is null, "after the hold the next request goes through" );

		row = $"paid revive ({order})";
		game.HasJobPoint = true;
		var victim = game.Live( pat );
		victim.WorldPosition = new Vector3( 70, 80, 0 );
		victim.Die();
		game.Revive( pat );
		Check( game.Live( pat ) is { Health: 40 } revived && revived.WorldPosition == new Vector3( 70, 80, 0 ) && Observer() is null,
			"revived at the body with revive health, not at the job point, observer gone" );

		row = $"job point ({order})";
		game.CanCall = false;
		game.Live( pat ).Die();
		Wait( 4.5 );
		Frame();
		Check( game.Live( pat ).WorldPosition == GameManager.JobPoint, "a normal respawn uses the job point" );

		row = $"custody ({order})";
		game.Detained.Add( pat );
		game.Live( pat ).Die();
		Wait( 4.5 );
		Frame();
		Check( game.Live( pat ).WorldPosition == GameManager.Cell, "a detained player comes back in the cell, not at the job point" );
		game.Detained.Clear();

		row = $"no profile ({order})";
		game.Live( pat ).Die();
		game.Profiles.Clear();
		Wait( 4.5 );
		Frame();
		Check( game.Live( pat ) is null && Observer() is not null, "no spawn without an open profile" );
		game.Profiles.Add( pat );
		Wait( 4.5 );
		Frame();
		Check( game.Live( pat ) is not null && Observer() is null, "and it goes through once the profile is open" );
		Check( scene.GetAll<Player>().Count() == 1, "one live pawn at the end" );
	}

	// Reported, not asserted: a detained player who is paid for while down.
	foreach ( var medicalFirst in new[] { false, true } )
	{
		var scene = new Scene();
		Game.ActiveScene = scene;
		var game = GameManager.Current = new GameManager { Scene = scene };
		var medical = new DrnMedicalSystem( scene );
		Global.IPlayerEvents.Listeners.Clear();
		Global.IPlayerEvents.Listeners.AddRange( medicalFirst ? new Global.IPlayerEvents[] { medical, game } : new Global.IPlayerEvents[] { game, medical } );
		scene.Damage.Add( medical );
		var pat = new Connection( 76561198000000004, "Pat" );
		Connection.All = new() { pat };
		new GameObject( true, "data" ).Add( pat.Data = new PlayerData() ).GameObject.NetworkSpawn( pat );
		game.Profiles.Add( pat );
		game.Ask( pat );
		game.Detained.Add( pat );
		game.Live( pat ).WorldPosition = new Vector3( 70, 80, 0 );
		game.Live( pat ).Die();
		game.Revive( pat );
		var where = game.Live( pat )?.WorldPosition;
		Console.WriteLine( $"note: detained and revived, {(medicalFirst ? "medical" : "roleplay")} listener first -> {(where == GameManager.Cell ? "cell" : "body")}" );
	}

	Console.WriteLine( $"DeathRespawn passed {count} checks" );
} );
