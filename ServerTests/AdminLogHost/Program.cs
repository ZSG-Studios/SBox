using System.Text.Json;

return GuardedRunner.Run( Checks );

static void Checks()
{
	var count = 0;
	void Check( bool ok, string what ) { count++; if ( !ok ) throw new Exception( "Failed: " + what ); }

	var scene = Scene.Current;
	var files = FileSystem.Data.Files;
	var city = GameManager.Current;

	Connection Join( ulong account, string name )
	{
		var c = new Connection { SteamId = new SteamId( account ), DisplayName = name };
		Connection.All.Add( c );
		return c;
	}
	GameObject Pawn( Connection owner, string name )
	{
		var go = new GameObject { Name = name, WorldPosition = new Vector3( 1, 2, 3 ) };
		var player = go.Add( new Player() );
		player.Network.Owner = owner;
		scene.Objects.Add( go );
		return go;
	}
	GameObject Prop( Connection owner, string name )
	{
		var go = new GameObject { Name = name };
		go.Add( new Ownable { Owner = owner } );
		scene.Objects.Add( go );
		return go;
	}

	var log = new DrnAdminLog( scene );
	void Tick( double seconds = 3 ) { Clock.Now += seconds; log.Ticking(); log.Ticking(); }
	DrnLogEntry[] Saved() => files.Where( f => f.Key.StartsWith( "drn_logs/" ) ).OrderBy( f => f.Key )
		.SelectMany( f => System.Text.Encoding.UTF8.GetString( f.Value ).Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		.Select( line => { try { return JsonSerializer.Deserialize<DrnLogEntry>( line ); } catch ( JsonException ) { return null; } } )
		.Where( e => e is not null ).ToArray();
	DrnLogEntry Find( DrnLogCategory category, string action, Connection actor = null ) => Saved().LastOrDefault( e =>
		e.Category == category && e.Action == action && (actor is null || e.Actor == actor.SteamId.Value.ToString()) );
	void Has( string row, DrnLogCategory category, string action, Connection actor = null, string detail = null, Connection target = null )
	{
		var e = Find( category, action, actor );
		Check( e is not null && (detail is null || e.Detail.Contains( detail )) && (target is null || e.Target == target.SteamId.Value.ToString()),
			$"{row}: {category} '{action}'{(detail is null ? "" : $" with '{detail}'")} is saved; got {e?.Detail}" );
	}

	var alice = Join( 76561190000000001, "Alice" );
	var bob = Join( 76561190000000002, "Bob" );
	var alicePawn = Pawn( alice, "alice" );
	var bobPawn = Pawn( bob, "bob" );
	var data = new PlayerData { Network = new Network { Owner = alice } };
	var events = (Global.IPlayerEvents)log;

	// ---- L-02: joins, leaves, names, chat, commands, jobs ----
	((Global.IConnectionEvents)log).OnPlayerJoined( data );
	city.characterNames.Names[alice.Id] = "Al Capone";
	foreach ( var line in new[] { "hello", "/p crew", "/b shop", "/pm Bob psst", "/roll" } )
		((IChatEvent)log).OnChatMessage( new ChatMessageEvent { Sender = alice, Message = line } );
	DrnCommsHost.Done( alice, DrnCommsAction.Send, (long)bob.SteamId.Value, 0, "", "secret text" );
	DrnCommsHost.Done( alice, DrnCommsAction.LetterPost, (long)bob.SteamId.Value, 0, "Rent", "pay up" );
	DrnCommsHost.Done( alice, DrnCommsAction.LetterHand, (long)bob.SteamId.Value, 0, "Rent", "by hand" );
	DrnCommsHost.Letter( alice, (long)bob.SteamId.Value, "Hi", "from the sea" );
	DrnCommsHost.Done( alice, DrnCommsAction.Channel, 0, (int)DrnChannel.Team, "", "team words" );
	DrnCommsHost.Done( alice, DrnCommsAction.BoardPost, 0, 0, "Wanted", "a chair" );
	DrnCommandRegistry.Run( alice, "rp_wave", "big" );
	Tick();
	Rp.Server.Jobs( new JobChange( (long)alice.SteamId.Value, "citizen", "courier" ) );
	Tick();
	Has( "L-02", DrnLogCategory.Session, "joined", alice );
	Has( "L-02", DrnLogCategory.Session, "character name", alice, "Al Capone" );
	city.characterNames.Names[alice.Id] = "Al";
	Tick();
	Has( "L-02", DrnLogCategory.Session, "character name", alice, "'Al Capone' -> 'Al'" );
	Has( "L-02", DrnLogCategory.Chat, "local", alice, "hello" );
	Has( "L-02", DrnLogCategory.Chat, "party", alice, "crew" );
	Has( "L-02", DrnLogCategory.Chat, "business", alice, "shop" );
	Has( "L-02", DrnLogCategory.Message, "pm", alice, "psst" );
	Has( "L-02", DrnLogCategory.Chat, "roll", alice );
	Has( "L-02", DrnLogCategory.Message, "private message", alice, "secret text", bob );
	Has( "L-02", DrnLogCategory.Message, "letter posted", alice, "pay up", bob );
	Has( "L-02", DrnLogCategory.Message, "letter handed", alice, "by hand", bob );
	Has( "L-02", DrnLogCategory.Message, "postcard", alice, "from the sea", bob );
	Has( "L-02", DrnLogCategory.Chat, "team channel", alice, "team words" );
	Has( "L-02", DrnLogCategory.Chat, "board post", alice, "a chair" );
	Has( "L-02", DrnLogCategory.Command, "rp_wave", alice, "big" );
	Has( "L-02", DrnLogCategory.Job, "job changed", alice, "citizen -> courier" );
	((Global.IConnectionEvents)log).OnPlayerLeft( data );
	Tick();
	Has( "L-02", DrnLogCategory.Session, "left", alice );

	// ---- L-03: kills, deaths, damage, arrests, warrants, demotions, votes, laws ----
	events.OnPlayerDamage( bobPawn.GetComponent<Player>(), new PlayerDamageParams { Instigator = alicePawn, DamageTaken = 30 } );
	events.OnPlayerDied( bobPawn.GetComponent<Player>(), new PlayerDiedParams { Instigator = alicePawn, Weapon = new GameObject { Name = "pistol" } } );
	events.OnPlayerDied( bobPawn.GetComponent<Player>(), new PlayerDiedParams() );
	Rp.Server.Custody( new CustodyChange( (long)bob.SteamId.Value, "Arrested", 120 ) );
	city.CityRecord( "Alice issued a warrant for Bob" );
	city.Government( alice, DrnGovernmentAction.EnactLaw, "no-weapons" );
	Clock.Now += 1;
	city.Government( alice, DrnGovernmentAction.RepealLaw, "no-weapons" );
	Clock.Now += 1;
	city.Government( alice, DrnGovernmentAction.IssueWarrant, "theft" );
	Clock.Now += 1;
	city.Government( bob, DrnGovernmentAction.DemoteVote, "" );
	Clock.Now += 1;
	city.NextAnswer = DrnGovernmentRefusal.NotMayor;
	city.Government( bob, DrnGovernmentAction.EnactLaw, "curfew" );
	city.NextAnswer = DrnGovernmentRefusal.None;
	city.Ballot( bob, "Raise tax?", ["yes", "no"], 2 );
	Rp.CityOffice.Mayor( 0, (long)alice.SteamId.Value );
	Tick();
	Has( "L-03", DrnLogCategory.Combat, "damage", alice, "30 damage", bob );
	Has( "L-03", DrnLogCategory.Combat, "killed", alice, "with pistol", bob );
	Has( "L-03", DrnLogCategory.Combat, "died", bob );
	Has( "L-03", DrnLogCategory.Police, "custody arrested", bob, "120s" );
	Has( "L-03", DrnLogCategory.Police, "city record", detail: "warrant for Bob" );
	Check( Saved().Any( e => e.Action == "government" && e.Detail == "EnactLaw: no-weapons" ), "L-03: a law enacted is saved" );
	Check( Saved().Any( e => e.Action == "government" && e.Detail == "RepealLaw: no-weapons" ), "L-03: a law repealed is saved" );
	Has( "L-03", DrnLogCategory.Police, "government", alice, "IssueWarrant: theft" );
	Check( Saved().Any( e => e.Action == DrnLogRules.VoteAction && e.Detail == "demotion: yes" ), "L-03: a demotion vote is saved" );
	Has( "L-03", DrnLogCategory.Suspicious, "refused", bob, "government EnactLaw: NotMayor" );
	Has( "L-03", DrnLogCategory.Police, DrnLogRules.VoteAction, bob, "Raise tax?: no" );
	Has( "L-03", DrnLogCategory.Police, "mayor changed", alice );

	// ---- L-04: spawns, removals, tools, physgun on others' things, duplications, property, doors ----
	var spawns = (Global.ISpawnEvents)log;
	spawns.OnPostSpawn( new() { Player = alice, Spawner = new PropSpawner(), Objects = [new GameObject()] } );
	spawns.OnPostSpawn( new() { Player = alice, Spawner = new DuplicatorSpawner(), Objects = [new GameObject(), new GameObject()] } );
	((Global.IUndoEvents)log).OnUndone( new UndoEvent { Client = alice, Name = "Chair", Objects = [new GameObject()] } );
	var chair = Prop( bob, "Bobs chair" );
	var tools = (IToolActionEvents)log;
	scene.Trace.Aimed = chair;
	tools.OnToolAction( new() { Player = alice } );
	chair.IsDestroyed = true;   // a remover: the aim was read before the tool acted
	tools.OnPostToolAction( new() { Player = alice, Tool = new RemoverTool(), Input = "attack1", CreatedObjects = [] } );
	chair.IsDestroyed = false;

	// The real physgun refusal and its log hook, as the engine calls them.
	var table = Prop( bob, "Bobs table" );
	var lifetime = table.Add( new DrnBuildLifetime() );
	BuildLedger.Instance.Allow = false;
	var grab = new IPhysgunEvent.GrabEvent { Grabber = alice };
	((IPhysgunEvent)lifetime).OnPhysgunGrab( grab );
	Check( grab.Cancelled, "a grab of another's table with no grant is refused" );
	BuildLedger.Instance.Allow = true;
	var sofa = Prop( bob, "Bobs sofa" );
	((IPhysgunEvent)sofa.Add( new DrnBuildLifetime() )).OnPhysgunGrab( new() { Grabber = alice } );
	var own = Prop( alice, "Alices lamp" );
	((IPhysgunEvent)own.Add( new DrnBuildLifetime() )).OnPhysgunGrab( new() { Grabber = alice } );

	var holder = new GameObject();
	var gun = holder.Add( new Physgun() );
	gun.Network.Owner = alice;
	gun._state = new GrabState { Active = true, GameObject = bobPawn };
	scene.Objects.Add( holder );
	Tick();
	gun._state = default;

	city.PropertyBought( alice, "downtown.shop" );
	city.PropertySold( alice, "downtown.shop" );
	var door = new GameObject { Name = "Front door" };
	city.Door( alice, door, true );
	Clock.Now += 6;
	city.Door( alice, door, false );
	new DowntownDoor().Keypad( alice, "pin" );
	new DowntownDoor().Keys( bob, true );
	new DowntownGlass().Break( new DamageInfo { Attacker = alicePawn } );
	Tick();
	Has( "L-04", DrnLogCategory.Building, "spawned", alice, "Chair prop" );
	Has( "L-04", DrnLogCategory.Building, "duplication", alice, "2 object(s)" );
	Has( "L-04", DrnLogCategory.Building, "undo", alice, "Chair" );
	Has( "L-04", DrnLogCategory.Building, "tool", alice, "RemoverTool (attack1) on Bobs chair owned by Bob" );
	Has( "L-04", DrnLogCategory.Building, "physgun refused", alice, "Bobs table", bob );
	Check( Saved().Any( e => e.Action == "physgun pickup" && e.Detail == "Bobs sofa" && e.Target == bob.SteamId.Value.ToString() ), "L-04: picking up another's prop with a grant is saved" );
	Check( !Saved().Any( e => e.Detail.Contains( "Alices lamp" ) ), "handling your own thing is not logged" );
	Has( "L-04", DrnLogCategory.Building, "physgun pickup", alice, "player", bob );
	Has( "L-04", DrnLogCategory.Property, "bought", alice, "downtown.shop" );
	Has( "L-04", DrnLogCategory.Property, "sold", alice, "downtown.shop" );
	Has( "L-04", DrnLogCategory.Property, "locked", alice, "Front door" );
	Has( "L-04", DrnLogCategory.Property, "unlocked", alice, "Front door" );
	Has( "L-04", DrnLogCategory.Property, "keypad opened lock", alice, "Door 4" );
	Has( "L-04", DrnLogCategory.Property, "locked", bob, "Door 4" );
	Has( "L-04", DrnLogCategory.Property, "window broken", alice, "Window 2" );

	// ---- L-05: money, items, refusals, rate limits ----
	var journal = new ProfileJournal.Instance();
	journal.Row( new() { Version = 1, Account = (long)alice.SteamId.Value, Credit = 77, Balance = 577 } );
	journal.Row( new() { Version = 2, Account = (long)alice.SteamId.Value, ProductId = "pistol", Amount = 100, Debit = 100, Balance = 477 } );
	journal.Row( new() { Version = 4, Account = (long)alice.SteamId.Value, Items = "-1 crate", Balance = 477 } );
	journal.Linked( new() { Pair = new( new( new( (long)alice.SteamId.Value ), -55 ), new( new( (long)bob.SteamId.Value ), 50 ), false ) } );
	city.ItemDrop( alice, "crate" );
	city.BankRefused( alice );
	DrnBuildRefusals.Refuse( alice, DrnBuildRefusal.BurstLimit );
	// The real read budget: six at once, the seventh is turned away and noted once.
	var reads = Enumerable.Range( 0, 12 ).Count( _ => city.TakeReadBudget( bob ) );
	Check( reads == GameManager.ReadBurst, "the read budget turns the seventh read away" );
	Tick();
	Has( "L-05", DrnLogCategory.Money, "bank credit", alice, "$77" );
	Has( "L-05", DrnLogCategory.Money, "purchase", alice, "pistol" );
	Has( "L-05", DrnLogCategory.Money, "item removed", alice, "-1 crate" );
	Has( "L-05", DrnLogCategory.Money, "transfer", alice, "$50 bank, fee $5", bob );
	Has( "L-05", DrnLogCategory.Money, "item drop", alice, "2 x crate" );
	Has( "L-05", DrnLogCategory.Suspicious, "refused", alice, "bank Deposit: TooFar" );
	Has( "L-05", DrnLogCategory.Suspicious, "building refused", alice, "BurstLimit" );
	Check( Saved().Count( e => e.Action == "rate limit" && e.Actor == bob.SteamId.Value.ToString() ) == 1, "L-05: a rate-limit hit is saved once, not once a request" );

	// ---- what Sandbox does quietly, and what changes hands in the world ----
	var walker = alicePawn.GetComponent<Player>();
	walker.IsNoclipping = true; walker.PlayerData.IsGodMode = true;
	Tick();
	Has( "L-04", DrnLogCategory.Command, "noclip on", alice );
	Has( "L-04", DrnLogCategory.Command, "god mode on", alice );
	var toggles = Saved().Count( e => e.Action.StartsWith( "noclip" ) || e.Action.StartsWith( "god mode" ) );
	Tick();
	Check( Saved().Count( e => e.Action.StartsWith( "noclip" ) || e.Action.StartsWith( "god mode" ) ) == toggles, "a mode left on is saved once" );
	walker.IsNoclipping = false; walker.PlayerData.IsGodMode = false;
	Tick();
	Has( "L-04", DrnLogCategory.Command, "noclip off", alice );
	Has( "L-04", DrnLogCategory.Command, "god mode off", alice );

	var carBody = new GameObject { Name = "bobs car" };
	var car = carBody.Add( new FourWheelVehicle() );
	car.Seat = carBody.Add( new VehicleSeat() );
	city.ownedOut[Guid.NewGuid()] = new OwnedCar( carBody, (long)bob.SteamId.Value );
	walker.Car = car;
	Tick();
	Has( "L-04", DrnLogCategory.Building, "vehicle entered", alice, "bobs car", bob );
	car.Seat.Occupant = walker;
	Tick();
	Has( "L-04", DrnLogCategory.Building, "driving vehicle", alice, "bobs car", bob );
	walker.Car = null;
	Tick();
	Has( "L-04", DrnLogCategory.Building, "vehicle left", alice, "bobs car", bob );

	Rpc.Caller = alice;
	((ICleanupEvents)log).OnCleaningUp( new CleanupEvent { Client = bob, Objects = [carBody, alicePawn] } );
	Rpc.Caller = null;
	((ICleanupEvents)log).OnCleaningUp( new CleanupEvent { Objects = [carBody] } );
	city.PickedUpAndShared( alice, bob, carBody );
	Tick();
	Has( "L-04", DrnLogCategory.Building, "cleanup", alice, "one player's objects, 2 objects", bob );
	Check( Saved().Any( e => e.Action == "cleanup" && e.Actor == "" && e.Detail == "whole map, 1 objects" ), "a cleanup from the server console has no actor" );
	Has( "L-05", DrnLogCategory.Money, "cash pickup", alice, "$40", bob );
	Has( "L-05", DrnLogCategory.Money, "item pickup", alice, "3 x crate", bob );
	Has( "L-04", DrnLogCategory.Building, "prop access granted", bob, "collisions on bobs car", alice );
	Has( "L-04", DrnLogCategory.Building, "prop access revoked", bob, "clear on bobs car" );

	// ---- what each side had at the time ----
	var alicePlayer = alicePawn.GetComponent<Player>();
	alicePlayer.Health = 37; alicePlayer.Armour = 12; city.Jobs[alice.Id] = "courier";
	var held = new GameObject { Name = "pistol" };
	alicePawn.Add( new PlayerInventory { ActiveWeapon = held.Add( new Weapon() ) } );
	((IChatEvent)log).OnChatMessage( new ChatMessageEvent { Sender = alice, Message = "state" } );
	Tick();
	Check( Find( DrnLogCategory.Chat, "local" ).ActorState == "courier · 37 hp · 12 armor · pistol", "an entry carries job, health, armor and weapon" );

	// ---- Discord: off until set, public entries only, no mentions ----
	Check( Http.Sent.Count == 0, "nothing is sent without a webhook" );
	var forwards = new DrnLogForward();
	var hooked = new DrnLogPolicy { Webhooks = [new() { Url = "https://discord.com/api/webhooks/1/x" }, new() { Url = "https://example.com/steal" }], StaffOnlyCategories = ["Money"] };
	DrnLogEntry One( DrnLogCategory c, string action ) => new() { Category = c, Action = action, ActorName = "A", Actor = "1", Detail = "secret-" + action };
	forwards.Offer( [One( DrnLogCategory.Combat, "killed" ), One( DrnLogCategory.Chat, "local" ), One( DrnLogCategory.Message, "pm" ), One( DrnLogCategory.Police, DrnLogRules.VoteAction ), One( DrnLogCategory.Staff, "map" ),
		One( DrnLogCategory.Chat, "team channel" ), One( DrnLogCategory.Chat, "party" ), One( DrnLogCategory.Suspicious, "report filed" ), One( DrnLogCategory.Money, "transfer" ), One( DrnLogCategory.Command, "rp_thing" )], hooked );
	Check( forwards.Next( 100, out var url, out var post ) && url == "https://discord.com/api/webhooks/1/x", "only a Discord address is used" );
	Check( post.Contains( "secret-killed" ) && !post.Contains( "secret-local" ) && !post.Contains( "rp_thing" ) && !post.Contains( "secret-pm" ) && !post.Contains( "secret-vote" ) && !post.Contains( "secret-map" )
		&& !post.Contains( "secret-team" ) && !post.Contains( "secret-party" ) && !post.Contains( "secret-report" ) && !post.Contains( "secret-transfer" ) && !post.Contains( "secret-rp_thing" ),
		"chat, private, staff, report and staff-only entries stay on the server, and commands unless named" );
	Check( !forwards.Next( 100, out _, out _ ), "each entry is posted once" );
	for ( var i = 0; i < DrnLogForward.Waiting + 5; i++ ) forwards.Offer( [One( DrnLogCategory.Combat, "killed" )], hooked );
	Check( !forwards.Next( 101, out _, out _ ) && forwards.Next( 103, out _, out post ) && post.StartsWith( "(5 entries were skipped)" ) && post.Length < 2000, "posts are paced and bounded" );

	var named = new DrnLogForward();
	var asked = new DrnLogPolicy { Webhooks = [new() { Url = "https://discord.com/api/webhooks/2/x", Categories = ["command"] }] };
	named.Offer( [One( DrnLogCategory.Command, "rp_thing" )], asked );
	Check( named.Next( 100, out _, out post ) && post.Contains( "rp_thing" ) && !post.Contains( "secret-rp_thing" ), "a named category is posted, without command arguments" );
	Check( new DrnLogPolicy { StaffOnlyCategories = ["Monney"] }.OpenCategories == 0, "a misspelt restriction restricts everything" );
	Check( !new DrnLogPolicy { StaffOnlyCategories = ["money"] }.StaffOnly( DrnLogCategory.Chat ), "a correct one only itself" );

	// ---- L-01: batched, rotated, retention, crash-safe, not editable ----
	string[] Logs() => files.Keys.Where( k => k.StartsWith( "drn_logs/" ) ).OrderBy( k => k ).ToArray();
	var before = Saved().Length;
	((IChatEvent)log).OnChatMessage( new ChatMessageEvent { Sender = alice, Message = "batched" } );
	Clock.Now += 0.5; log.Ticking();
	Check( Saved().Length == before, "L-01: an entry is queued, not written at once" );
	Tick();
	Check( Saved().Length > before && Find( DrnLogCategory.Chat, "local" ).Detail == "batched", "L-01: and written by the next flush" );

	var earlier = Logs().Length;
	// Many players, because one player's lines are capped by the flood limit.
	var crowd = Enumerable.Range( 0, 100 ).Select( i => Join( 76561190000000100 + (ulong)i, $"P{i}" ) ).ToArray();
	foreach ( var group in crowd.Chunk( 10 ) )
	{
		Clock.Now += 11;
		foreach ( var c in group )
			for ( var n = 0; n < DrnLogQueue.BurstLimit; n++ ) ((IChatEvent)log).OnChatMessage( new ChatMessageEvent { Sender = c, Message = $"{n} {new string( 'x', 500 )}" } );
		log.Ticking();
	}
	Check( Logs().Length > earlier && Logs().All( k => files[k].Length <= 3 * 1024 * 1024 ), $"L-01: files rotate by size ({Logs().Length} files)" );

	// A crash leaves a half line: the rest is still read and searched.
	var newest = Logs()[^1];
	files[newest] = [.. files[newest], .. System.Text.Encoding.UTF8.GetBytes( "{\"t\":1,\"c\":1,\"a\":\"loc" )];
	Check( Find( DrnLogCategory.Chat, "local" ) is not null, "L-01: a torn line is skipped" );

	// ---- L-06, host side only: permission, private entries, paging, audit, join notice ----
	var link = new DrnLogLink( scene );
	var search = typeof( DrnLogLink ).GetMethod( "Search", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic );
	DrnLogPage Ask( Connection who, DrnLogQuery query )
	{
		Clock.Now += 2;
		var had = Saved().Length;
		Rpc.Caller = who;
		search.Invoke( link, [Guid.NewGuid(), JsonSerializer.Serialize( query )] );
		log.Ticking(); log.Ticking();
		// The link's own search is queued for the worker: these ticks run it.
		if ( !StaffAccess.Instance.Has( who, DrnStaffCapability.Logs ) ) return null;
		var page = DrnAdminLog.Search( query, DrnLogSight.All );
		for ( var i = 0; i < 4 && !page.IsCompleted; i++ ) log.Ticking();
		Check( page.IsCompletedSuccessfully, "L-06: a queued search is answered" );
		return page.Result;
	}
	Ask( bob, new DrnLogQuery() );
	Tick();
	Has( "L-06", DrnLogCategory.Suspicious, "logs.search refused", bob );
	StaffAccess.Instance.Grants[alice] = [DrnStaffCapability.Logs];
	var found = Ask( alice, new DrnLogQuery { Text = "batched" } );
	Check( found?.Rows.Any( e => e.Detail == "batched" ) == true, "L-06: a search by text finds the entry" );
	Tick();
	Has( "L-06", DrnLogCategory.Staff, "logs.search", alice, "batched" );
	Check( StaffAudit.Actions.Contains( "logs.open" ), "L-06: reading is audited" );
	events.OnPlayerSpawned( bobPawn.GetComponent<Player>() );
	Clock.Now += 7; log.Ticking();
	Check( DrnCommsHost.Notices.Any( n => n.To == bob && n.Text.Contains( "logged" ) ), "L-06: a player is told activity is logged" );

	NoEdit.Run( Check, log, alice, bob, Tick, Saved );

	// Retention: the hourly prune drops files older than the owner's days.
	files["drn_logs/20000101-000000-000.jsonl"] = System.Text.Encoding.UTF8.GetBytes( "{}\n" );
	Clock.Now += 3601; log.Ticking(); log.Ticking();
	Check( !files.ContainsKey( "drn_logs/20000101-000000-000.jsonl" ), "L-01: old files are deleted by the running server" );
	FileSystem.Data.Put( DrnLogPolicy.Path, "{\"maxMegabytes\":10,\"logDamage\":false}" );
	for ( var i = 0; i < 6; i++ ) files[$"drn_logs/{DateTime.UtcNow:yyyyMMdd}-00000{i}-000.jsonl"] = new byte[2 * 1024 * 1024];
	Clock.Now += 3601; log.Ticking(); log.Ticking();
	Check( Logs().Sum( k => (long)files[k].Length ) <= 10L * 1024 * 1024, "L-01: the folder is kept under the owner's size" );

	// Not editable from the game: the log module offers one request, a search, and no console command.
	var root = Path.Combine( AppContext.BaseDirectory, "sources" );
	var module = Directory.GetFiles( Path.Combine( root, "Modules", "Logging" ), "*.cs", SearchOption.AllDirectories ).Select( File.ReadAllText ).ToArray();
	Check( module.Sum( s => System.Text.RegularExpressions.Regex.Matches( s, @"\[Rpc\.Host" ).Count ) == 1, "L-01: one host request" );
	Check( module.All( s => !s.Contains( "[ConCmd" ) && !s.Contains( "[ConVar" ) ), "L-01: no console command or variable" );
	Check( Log.Lines.Count == 0, "nothing failed to log: " + string.Join( " | ", Log.Lines.Take( 3 ) ) );

	Console.WriteLine( $"AdminLogHost: {count} checks passed." );
}

sealed class PropSpawner : ISpawner { public string DisplayName => "Chair prop"; public string FullIdent => "prop:chair"; }
sealed class DuplicatorSpawner : ISpawner { public string DisplayName => "Dupe"; public string FullIdent => "dupe:x"; }
sealed class RemoverTool { }
