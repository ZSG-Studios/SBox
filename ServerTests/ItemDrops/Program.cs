using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( "FAILED: " + what );
		checks++;
	}

	var host = GameManager.Current = new GameManager();
	var drops = () => host.Scene.GetAll<DrnItemDrop>().ToArray();
	long nextAccount = 76561190000000000;

	Connection Join( int bread = 0 )
	{
		var c = new Connection();
		c.SteamId = (++nextAccount, 0);
		Connection.All.Add( c );
		var go = host.Scene.CreateObject( true );
		var pawn = go.Components.Create<Player>();
		pawn.Inventory = go.Components.Create<PlayerInventory>();
		host.pawns[c.Id] = pawn;
		host.sessions[c.Id] = new GameManager.Session();
		var profile = host.Accounts.Ready[c.Id] = new Profile { Account = nextAccount };
		if ( bread > 0 ) profile.Inventory["goods.bread"] = bread;
		return c;
	}
	int Held( Connection c, string product = "goods.bread" ) => host.Accounts.Get( c.Id )?.Inventory.GetValueOrDefault( product ) ?? -1;
	// Each request goes in by the public call, a second apart so the rate limit is not what decides.
	DrnItemDropRefusal Drop( Connection c, int quantity = 1, Guid? request = null, string product = "goods.bread" )
	{
		Time.NowDouble += 1;
		Rpc.Caller = c;
		var before = host.results.Count;
		Check( GameManager.RequestItemDrop( request ?? Guid.NewGuid(), product, quantity ), "the request is sent" );
		return host.results.Count > before ? host.results[^1].Code : (DrnItemDropRefusal)(-1);
	}
	void PickUp( Connection c, Guid drop )
	{
		Time.NowDouble += 1;
		Rpc.Caller = c;
		GameManager.RequestItemPickup( drop );
	}
	void Expire( DrnItemDrop drop ) => ((IDrnSafePickup)drop).OnPickupExpired( "older than 600 s" );
	void Clear() { foreach ( var d in drops() ) { d.Taken = true; d.GameObject.Destroy(); } }

	// Drop and pick up, once each.
	var a = Join( 3 );
	var b = Join();
	var request = Guid.NewGuid();
	Check( Drop( a, 2, request ) == DrnItemDropRefusal.None && Held( a ) == 1, "D-12: a drop takes exactly the units asked for" );
	var one = drops().Single();
	Check( one.Product == "goods.bread" && one.Quantity == 2 && one.Source == host.Accounts.Get( a.Id ).Account
		&& DrnWorldPickups.Registered.Contains( one ), "D-12: one drop lies in the world with those units, under pickup handling" );
	Check( Drop( a, 1, request ) == DrnItemDropRefusal.Unavailable && Held( a ) == 1 && drops().Length == 1,
		"D-13: the same request sent again takes nothing and shows no second drop" );
	host.pawns[b.Id].WorldPosition = one.WorldPosition + new Vector3( 151, 0, 0 );
	PickUp( b, one.DropId );
	Check( Held( b ) == 0 && drops().Length == 1, "D-13: out of reach, nothing moves" );
	host.pawns[b.Id].WorldPosition = one.WorldPosition;
	host.pawns[b.Id].Health = 0;
	PickUp( b, one.DropId );
	Check( Held( b ) == 0, "D-13: a dead player picks nothing up" );
	host.pawns[b.Id].Health = 100;
	host.Accounts.Refuse = true;
	PickUp( b, one.DropId );
	Check( Held( b ) == 0 && drops().Length == 1 && !one.Taken, "D-13: storage refuses the credit: the drop stays for another try" );
	host.Accounts.Refuse = false;
	var gone = one.DropId;
	PickUp( b, gone );
	Check( Held( b ) == 2 && drops().Length == 0, "D-13: anyone in reach picks it up" );
	PickUp( b, gone );
	PickUp( a, gone );
	Expire( one );
	Check( Held( b ) == 2 && Held( a ) == 1, "D-13: a taken drop is never credited again, by pickup or despawn" );

	// Despawn.
	Check( Drop( a ) == DrnItemDropRefusal.None && Held( a ) == 0, "drop the last one" );
	var old = drops().Single();
	Expire( old );
	Check( Held( a ) == 1, "D-13: a despawned drop goes back to the player who dropped it" );
	Expire( old );
	PickUp( b, old.DropId );
	Check( Held( a ) == 1 && Held( b ) == 2, "D-13: once returned it can't be returned or picked up again" );
	old.GameObject.Destroy();
	// A dropper who has left is owed the units until they are back (CLAUDE.md, "never duplicating or losing items").
	Drop( a );
	var orphan = drops().Single();
	a.IsActive = false;
	Expire( orphan );
	Check( Held( a ) == 0 && DrnItemReturnStore.For( a.SteamId.Value ).Single() == new DrnItemReturnStore.Owed( orphan.DropId, "goods.bread", 1 ),
		"D-12: a dropper who has left is owed the despawned units, saved" );
	PickUp( b, orphan.DropId );
	Check( Held( b ) == 2, "D-13: and nobody else gets it after it expired" );
	orphan.GameObject.Destroy();

	// The same account joins again: a new connection with its saved profile.
	Connection Rejoin( Connection old )
	{
		var c = new Connection { SteamId = old.SteamId };
		Connection.All.Add( c );
		var profile = host.Accounts.Ready[c.Id] = host.Accounts.Ready[old.Id];
		host.Accounts.Ready.Remove( old.Id );
		host.sessions[c.Id] = new GameManager.Session();
		var go = host.Scene.CreateObject( true );
		var pawn = go.Components.Create<Player>();
		pawn.Inventory = go.Components.Create<PlayerInventory>();
		host.pawns[c.Id] = pawn;
		old.IsActive = false;
		return c;
	}

	var back = Rejoin( a );
	var record = DrnItemReturnStore.For( back.SteamId.Value ).Single();
	host.Accounts.Refuse = true;
	host.Joined( back );
	host.Accounts.Refuse = false;
	Check( Held( back ) == 0 && DrnItemReturnStore.For( back.SteamId.Value ).Count == 1, "D-12: a refused credit keeps the units owed" );
	host.Joined( back );
	Check( Held( back ) == 1 && DrnItemReturnStore.For( back.SteamId.Value ).Count == 0, "D-12: the next join returns them and clears the debt" );
	host.Joined( back );
	DrnItemReturnStore.Add( back.SteamId.Value, record );
	host.Joined( back );
	Check( Held( back ) == 1, "D-12: returned once, even if the record survived a crash after the credit" );
	DrnItemReturnStore.Remove( back.SteamId.Value, record.Drop );

	// Reconnected before the despawn: paid at once, although the session that dropped it is gone.
	Drop( back );
	var later = drops().Single();
	var again = Rejoin( back );
	Expire( later );
	Check( Held( again ) == 1 && DrnItemReturnStore.For( again.SteamId.Value ).Count == 0, "D-12: a reconnected dropper is paid at once" );
	later.GameObject.Destroy();

	// The record can't be written: an online dropper is still paid.
	Drop( again );
	var unsaved = drops().Single();
	DrnRevisionStore.Refuse = true;
	Expire( unsaved );
	DrnRevisionStore.Refuse = false;
	Check( Held( again ) == 1, "D-12: an online dropper is paid even if the debt can't be saved" );
	unsaved.GameObject.Destroy();

	// A join write that may have committed: the profile recovers, and the units are not paid a second time.
	Drop( again );
	var doubt = drops().Single();
	again.IsActive = false;
	Expire( doubt );
	var last = Rejoin( again );
	var profileNow = host.Accounts.Ready[last.Id];
	host.Accounts.Throw = true;
	host.Joined( last );
	host.Accounts.Throw = false;
	Check( host.unavailable.Contains( last.Id ) && DrnItemReturnStore.For( last.SteamId.Value ).Any( x => x.Drop == doubt.DropId ),
		"D-12: an uncertain return sends the profile to recovery and keeps the record" );
	host.Accounts.Ready[last.Id] = profileNow;
	host.Joined( last );
	Check( Held( last ) == 1, "D-12: and the recovered join does not pay it again" );
	Clear();

	// Refusals.
	var c = Join( 20 );
	host.jobGear.Add( "goods.bread" );
	Check( Drop( c ) == DrnItemDropRefusal.NotDroppable, "D-13: per-item block: job gear can't be dropped" );
	host.jobGear.Clear();
	RpConfig.Current.Locked.Add( "goods.bread" );
	Check( Drop( c ) == DrnItemDropRefusal.NotDroppable, "D-13: per-item block: a product the server locks can't be dropped" );
	RpConfig.Current.Locked.Clear();
	host.sessions[c.Id].ProtectedDiscards.Add( "goods.bread" );
	Check( Drop( c ) == DrnItemDropRefusal.NotDroppable, "D-13: per-item block: the player's own discard lock holds" );
	host.sessions[c.Id].ProtectedDiscards.Clear();
	host.equipped[c.Id] = 20;
	Check( Drop( c ) == DrnItemDropRefusal.NotOwned, "equipped units can't be dropped" );
	host.equipped.Clear();
	Check( Drop( c, product: "goods.apple" ) == DrnItemDropRefusal.NotOwned, "an item not owned can't be dropped" );
	RpConfig.Current.DropsOn = false;
	Check( Drop( c ) == DrnItemDropRefusal.Disabled, "a server can turn dropping off" );
	RpConfig.Current.DropsOn = true;
	host.Scene.Trace.Next = new( false, default, true );
	Check( Drop( c ) == DrnItemDropRefusal.NoRoom, "no room inside a wall" );
	host.Scene.Trace.Next = new( false, default, false );
	Check( Held( c ) == 20 && drops().Length == 0, "no refusal takes an item or shows a drop" );
	Check( Drop( c ) == DrnItemDropRefusal.None, "a normal drop again" );
	Rpc.Caller = c;
	GameManager.RequestItemDrop( Guid.NewGuid(), "goods.bread", 1 );
	Check( host.results[^1].Code == DrnItemDropRefusal.Busy && Held( c ) == 19, "a second request at once is refused" );
	for ( var i = 0; i < 7; i++ ) Drop( c );
	Check( Drop( c ) == DrnItemDropRefusal.TooMany && Held( c ) == 12 && drops().Length == 8, "eight drops a player" );
	Clear();

	// Storage failures never lose or double units.
	var d = Join( 5 );
	host.Accounts.ThrowAfterDebits = 2;
	Drop( d, 4 );
	Check( drops().Single().Quantity == 2 && host.unavailable.Contains( d.Id ),
		"a drop cut off part-way shows the units already taken and sends the profile to recovery" );
	host.Accounts.ThrowAfterDebits = -1;
	var e = Join();
	var cut = drops().Single();
	host.pawns[e.Id].WorldPosition = cut.WorldPosition;
	var receipts = host.Accounts.Receipts.Count;
	host.Accounts.Throw = true;
	PickUp( e, cut.DropId );
	host.Accounts.Throw = false;
	Check( host.unavailable.Contains( e.Id ) && drops().Length == 0 && host.Accounts.Receipts.Count == receipts + 1,
		"D-13: a credit that may have been written removes the drop instead of offering it again" );

	// The drop key: only a weapon that one of the player's own items gave them.
	var f = Join();
	var bought = new Weapon();
	host.pawns[f.Id].Inventory.ActiveWeapon = new Weapon();
	Time.NowDouble += 1;
	Rpc.Caller = f;
	GameManager.RequestHeldWeaponDrop( Guid.NewGuid() );
	Check( host.results[^1].Code == DrnItemDropRefusal.NotDroppable && drops().Length == 0, "D-12: a starting tool or job weapon can't be dropped by key" );
	host.pawns[f.Id].Inventory.ActiveWeapon = bought;
	host.sessions[f.Id].GrantedWeapons["weapon.pistol"] = bought;
	host.Accounts.Get( f.Id ).Inventory["weapon.pistol"] = 1;
	Time.NowDouble += 1;
	GameManager.RequestHeldWeaponDrop( Guid.NewGuid() );
	Check( Held( f, "weapon.pistol" ) == 0 && drops().Single().Product == "weapon.pistol", "D-12: the drop key drops the bought weapon in hand" );

	// Saved drops: a restart, a map change or the remover never loses the units, and nobody is paid twice.
	List<DrnItemReturnStore.Owed> Saved( Connection c ) => DrnItemReturnStore.For( c.SteamId.Value );
	// A new host on the same disk and profiles. A restart kills the old scene without running anything in it.
	void Restart()
	{
		var accounts = host.Accounts;
		accounts.Ready.Clear();
		host = GameManager.Current = new GameManager { Accounts = accounts };
		foreach ( var c in Connection.All ) c.IsActive = false;
	}
	Connection Connect( Profile profile )
	{
		var c = new Connection { SteamId = (profile.Account, 0) };
		Connection.All.Add( c );
		host.Accounts.Ready[c.Id] = profile;
		host.sessions[c.Id] = new GameManager.Session();
		var go = host.Scene.CreateObject( true );
		var pawn = go.Components.Create<Player>();
		pawn.Inventory = go.Components.Create<PlayerInventory>();
		host.pawns[c.Id] = pawn;
		host.Joined( c );
		return c;
	}
	Clear();

	var g = Join( 5 );
	var gp = host.Accounts.Get( g.Id );
	Drop( g, 2 );
	var lying = drops().Single();
	Check( Saved( g ).Single() == new DrnItemReturnStore.Owed( lying.DropId, "goods.bread", 2 ), "D-12: a drop is saved as it is made" );
	host.Joined( g );
	Check( Held( g ) == 3 && Saved( g ).Count == 1, "D-12: a drop still on the ground is not paid to its dropper" );
	Restart();
	g = Connect( gp );
	Check( Held( g ) == 5 && Saved( g ).Count == 0, "D-12: a drop lost to a server restart comes back on the next join" );
	host.Joined( g );
	Check( Held( g ) == 5, "D-12: once" );

	// Map change: the scene is torn down, so nothing is paid from inside it.
	Drop( g );
	host.SceneActive = false;
	drops().Single().GameObject.Destroy();
	Check( Held( g ) == 4 && Saved( g ).Count == 1, "D-12: a map change keeps the drop owed" );
	Restart();
	g = Connect( gp );
	Check( Held( g ) == 5 && Saved( g ).Count == 0, "D-12: and it comes back on the next join" );

	// The remover.
	Drop( g );
	drops().Single().GameObject.Destroy();
	Check( Held( g ) == 5 && Saved( g ).Count == 0, "D-12: a removed drop goes straight back to an online dropper" );
	Drop( g );
	g.IsActive = false;
	drops().Single().GameObject.Destroy();
	Check( Held( g ) == 4 && Saved( g ).Count == 1, "D-12: a removed drop is owed to a dropper who has left" );
	g = Connect( gp );
	Check( Held( g ) == 5 && Saved( g ).Count == 0, "D-12: and paid on their next join" );

	// A picked-up drop is the picker's, before and after a restart.
	var h = Join();
	var hp = host.Accounts.Get( h.Id );
	Drop( g );
	var taken = drops().Single();
	host.pawns[h.Id].WorldPosition = taken.WorldPosition;
	PickUp( h, taken.DropId );
	Check( Held( h ) == 1 && Saved( g ).Count == 0 && Saved( h ).Count == 0, "D-12: a pickup clears the saved drop" );
	Restart();
	g = Connect( gp );
	h = Connect( hp );
	Check( Held( g ) == 4 && Held( h ) == 1, "D-12: a picked-up drop never comes back to its dropper" );

	// A refused pickup gives the record back to the dropper.
	Drop( g );
	var refused = drops().Single();
	host.pawns[h.Id].WorldPosition = refused.WorldPosition;
	host.Accounts.Refuse = true;
	PickUp( h, refused.DropId );
	host.Accounts.Refuse = false;
	Check( Saved( h ).Count == 0 && Saved( g ).Single().Claimant == 0, "D-12: a refused pickup leaves the drop its dropper's" );
	Restart();
	g = Connect( gp );
	h = Connect( hp );
	Check( Held( g ) == 4 && Held( h ) == 1, "D-12: so it goes back to them" );

	// A pickup cut off before the units were written: they are the picker's, whoever joins first.
	Drop( g );
	var torn = drops().Single();
	DrnItemReturnStore.Claim( gp.Account, torn.DropId, hp.Account );
	Restart();
	g = Connect( gp );
	Check( Held( g ) == 3 && Saved( g ).Count == 0 && Saved( h ).Count == 1, "D-12: a cut-off pickup is passed to the picker, not the dropper" );
	h = Connect( hp );
	Check( Held( h ) == 2 && Saved( h ).Count == 0, "D-12: who gets it on their next join" );

	// A pickup cut off after the units were written is not paid again.
	Drop( g );
	var written = drops().Single();
	var credited = Saved( g ).Single();
	host.pawns[h.Id].WorldPosition = written.WorldPosition;
	PickUp( h, written.DropId );
	DrnItemReturnStore.Add( gp.Account, credited with { Claimant = hp.Account } );
	DrnItemReturnStore.Add( hp.Account, credited );
	Restart();
	g = Connect( gp );
	h = Connect( hp );
	Check( Held( g ) == 2 && Held( h ) == 3, "D-12: records left behind after a credit never pay twice" );
	Check( Saved( g ).Count == 0 && Saved( h ).Count == 0, "D-12: and are removed, so they never fill the list" );

	// A dropper's own cut-off pickup: one credit, whether or not it was written.
	Drop( g );
	var own = drops().Single();
	var mine = Saved( g ).Last();
	host.pawns[g.Id].WorldPosition = own.WorldPosition;
	PickUp( g, own.DropId );
	DrnItemReturnStore.Add( gp.Account, mine );
	Restart();
	g = Connect( gp );
	Check( Held( g ) == 2 && Saved( g ).Count == 0, "D-12: picking up your own drop and a restart pays once" );

	// A refused pickup whose record can't be taken back from the picker: they are owed it, so it can't stay.
	h = Connect( hp );
	gp.Inventory["goods.bread"] = 2;
	Drop( g );
	var stuck = drops().Single();
	host.pawns[h.Id].WorldPosition = stuck.WorldPosition;
	host.Accounts.Refuse = true;
	DrnRevisionStore.RefuseEmptying = hp.Account;
	PickUp( h, stuck.DropId );
	DrnRevisionStore.RefuseEmptying = 0;
	host.Accounts.Refuse = false;
	Check( drops().Length == 0 && Saved( h ).Single().Drop == stuck.DropId, "D-12: a picker's record that can't be removed takes the drop off the ground" );
	Restart();
	g = Connect( gp );
	h = Connect( hp );
	Check( Held( g ) == 1 && Held( h ) == 4 && Saved( g ).Count == 0 && Saved( h ).Count == 0, "D-12: the picker gets it once and the dropper does not" );

	// The owner's inventory limits hold for pickups and returns too, and nothing is lost when they refuse.
	RpConfig.Current.MaxInventoryUnits = 3;
	var j = Join( 2 );
	var full = Join( 3 );
	Check( Drop( j ) == DrnItemDropRefusal.None, "limits: dropping is never blocked" );
	var spare = drops().Single();
	host.pawns[full.Id].WorldPosition = spare.WorldPosition;
	PickUp( full, spare.DropId );
	Check( Held( full ) == 3 && drops().Length == 1 && !spare.Taken,
		"limits: a full player picks nothing up and the drop stays" );
	host.Accounts.Get( j.Id ).Inventory["goods.bread"] = 3;
	Expire( spare );
	spare.GameObject.Destroy();
	Check( Held( j ) == 3 && DrnItemReturnStore.For( j.SteamId.Value ).Count == 1, "limits: a return over the limit stays owed" );
	host.Accounts.Get( j.Id ).Inventory["goods.bread"] = 2;
	host.Joined( j );
	Check( Held( j ) == 3 && DrnItemReturnStore.For( j.SteamId.Value ).Count == 0, "limits: and is paid once there is room" );
	RpConfig.Current.MaxInventoryUnits = 1;
	host.Joined( j );
	Check( Held( j ) == 3, "limits: a player already over a lowered limit keeps everything" );
	Check( Drop( j ) == DrnItemDropRefusal.None, "limits: and can still drop" );
	var over = drops().Single();
	Expire( over );
	over.GameObject.Destroy();
	Check( Held( j ) == 2 && DrnItemReturnStore.For( j.SteamId.Value ).Count == 1, "limits: what cannot come back yet is owed, not lost" );
	RpConfig.Current.MaxInventoryUnits = 0;
	host.Joined( j );
	Check( Held( j ) == 3 && DrnItemReturnStore.For( j.SteamId.Value ).Count == 0, "limits: and returns once the limit allows" );

	// The list of saved drops has a limit, so a drop is never made that could not be saved.
	for ( var i = 0; i < 40; i++ ) DrnItemReturnStore.Add( gp.Account, new( Guid.NewGuid(), "goods.bread", 1 ) );
	gp.Inventory["goods.bread"] = 2;
	Check( Drop( g ) == DrnItemDropRefusal.TooMany && Held( g ) == 2, "D-12: a full list refuses a new drop and takes nothing" );


	// A weapon item without a model of its own drops as the weapon, not a box.
	Check( DrnItemModels.Held( "weapons/colt1911/colt1911.prefab" ) == "weapons/1911/w_1911.vmdl" && DrnItemModels.Held( "" ) == ""
		&& DrnItemModels.Held( null ) == "", "D-12: a dropped weapon item uses its weapon's world model" );

	Console.WriteLine( $"Passed {checks} item drop checks." );
} );
