// Every call below enters the game's own store code.
public sealed partial class GameManager
{
	private static int failures, count;
	private static void Check( bool ok, string what )
	{
		count++;
		if ( ok ) return;
		failures++;
		Console.WriteLine( "FAIL " + what );
	}

	private sealed class Books : IStoreBusiness, IStoreStaffBusiness
	{
		public readonly HashSet<long> Stockers = new();
		public bool IsOwned, Down;
		public int Rate = 40, Registered;
		public DrnStoreMode? Answer;
		public string Register( string s, DrnStoreKind k, string t, string g, Vector3 p ) { Registered++; return "biz." + s; }
		public bool Owned( string id ) => Down ? throw new IOException( "business down" ) : IsOwned;
		public int Markup( string id ) => Rate;
		public DrnStoreMode? Staffing( string id ) => Answer;
		public bool CreditMarkup( string id, long amount, Guid receipt ) => true;
		public bool CanSell( string id, Connection c ) => Stockers.Contains( c.SteamId.Value );
		public bool CanStock( string id, Connection c ) => Stockers.Contains( c.SteamId.Value );
		public bool CanPrice( string id, Connection c ) => Stockers.Contains( c.SteamId.Value );
		public bool CreditSale( string id, Connection seller, int amount, Guid receipt ) => true;
		public StoreCreditResult CreditSaleOnce( string id, Connection seller, int amount, Guid receipt ) => StoreCreditResult.Credited;
		public bool PayWholesale( string id, Connection c, int amount, Guid receipt ) => true;
	}

	private static Books books;
	private static IDisposable bound;
	private MapInstance mapInstance;

	private static readonly Vector3 CounterAt = new( 100, 0, 0 ), CarsAt = new( 2000, 0, 0 ), LotAt = new( 2300, 0, 0 );

	private static StoreSiteSpec General( string id = "test.general", Vector3? at = null, bool mapCounter = false, params StoreShelfSpec[] shelves ) =>
		new( id, DrnStoreKind.General, "Corner", at ?? CounterAt, 90, "", Array.Empty<string>(), shelves, MapCounter: mapCounter );
	private static StoreSiteSpec CarDealer() =>
		new( "test.cars", DrnStoreKind.Car, "Motors", CarsAt, 0, "", Array.Empty<string>(), null, new StoreLotSpec( LotAt, 0, 3 ) );
	private static StoreShelfSpec Apples => new( "food.apple", CounterAt + new Vector3( 40, 40, 0 ), 180 );

	private static void SaveFile( params StoreSiteSpec[] sites ) => Check( StoreSites.Save( "test", StoreSites.Default( "test" ) with
	{
		Sites = sites, CarPrices = new Dictionary<string, int> { ["drn.buggy"] = 900, ["drn.van"] = 1500 }
	}, out _ ), "store file written" );

	private static GameManager World( bool map = true )
	{
		Connection.All.Clear(); FileSystem.Data.Files.Clear(); FileSystem.Data.ReadOnly = false; Log.Lines.Clear();
		Model.Missing.Clear(); ResourceLibrary.Items.Clear(); GameObject.NetworkFails = false;
		foreach ( var site in DrnStoresApi.Sites ) DrnStoresApi.UnregisterSite( site.Id );
		Networking.IsHost = true; Application.IsDedicatedServer = true; Permissions.Admins.Clear(); Player.Local = null;
		bound?.Dispose();
		books = new Books();
		bound = StoreBusiness.Bind( books );
		ShopStartup.Value = new ShopStartup();
		ShopStartup.Value.List( "food.apple", "Apple", 100 );
		ResourceLibrary.Items[StoreSites.DefaultClerkPrefab] = new PrefabFile
		{
			Build = go => { var child = go.Scene.CreateObject(); child.SetParent( go, false ); child.Components.Create<DrnBusinessNpc>(); go.Components.Create<NavMeshAgent>(); }
		};
		foreach ( var car in new[] { "buggy", "van" } )
			ResourceLibrary.Items[$"prefabs/{car}.prefab"] = new PrefabFile
			{
				Build = go =>
				{
					go.Components.Create<Rigidbody>();
					var body = go.Scene.CreateObject(); body.Name = car + " body"; body.SetParent( go, false );
					var r = body.Components.Create<ModelRenderer>(); r.Model = Model.Load( car + ".vmdl" ); r.Tint = new( "red" );
				}
			};
		return Restart( map );
	}

	// A new host: the files and the scene's map stay as they are on disk.
	private static GameManager Restart( bool map = true )
	{
		var m = new GameManager();
		Current = m;
		Game.ActiveScene = m.Scene;
		if ( map )
		{
			m.mapInstance = m.Scene.CreateObject().Components.Create<MapInstance>();
			m.mapInstance.MapName = "Test";
		}
		return m;
	}

	private void Tick( double seconds = 0.3 ) { RealTime.NowDouble += seconds; AdvanceStores(); }
	private StoreSpawn At( string id ) => storeSpawns.FirstOrDefault( x => x.Spec.Id == id );
	private int Live( string prefix ) => Scene.Objects.Count( x => x.Name?.StartsWith( prefix ) == true );

	private Connection Join( Vector3 at, bool admin = false )
	{
		var c = new Connection { SteamId = new( 100 + Connection.All.Count ), DisplayName = "P" + Connection.All.Count };
		Connection.All.Add( c );
		sessions[c.Id] = new Session( new Route( 1 ) );
		pawns[c.Id] = new Player { WorldPosition = at, Scene = Scene };
		pawns[c.Id].Network.Owner = c;
		Accounts.Profiles[c.Id] = new Profile { Account = c.SteamId.Value, Balance = 1000 };
		if ( admin ) Permissions.Admins.Add( c.Id );
		return c;
	}

	private void As( Connection c, Action act ) { RealTime.NowDouble += 2; Rpc.Caller = c; sent.Clear(); act(); }
	private bool Said( string part ) => sent.Any( x => x.Contains( part, StringComparison.OrdinalIgnoreCase ) );
	private void LookAt( Vector3 floor, GameObject on = null, float up = 1 ) =>
		Scene.Trace.Result = new( true, 50, on, new Vector3( 0, 0, up ), floor, false );

	// An open process keeps room for what it can give back, so a purchase can't take it.
	private static void KeptRoom()
	{
		var limits = new RpSettings { MaxInventoryUnits = 10 };
		var buyer = new Profile { Inventory = new() { ["a.a"] = 7 } };
		Check( PurchaseQuotes.CapacityRefusal( buyer, limits, "a.a" ) is null, "limits: three units of room" );
		buyer.Processes[Guid.NewGuid()] = new( "i.i", "o.o", 1, 0 );
		Check( PurchaseQuotes.CapacityRefusal( buyer, limits, "a.a" ) is null, "limits: two are kept, one can still be bought" );
		buyer.Inventory["a.a"] = 8;
		Check( PurchaseQuotes.CapacityRefusal( buyer, limits, "a.a" ) is not null, "limits: the kept units can't be bought" );
	}

	public static int RunChecks()
	{
		Spawning();
		Lots();
		Clerks();
		Editing();
		Shelves();
		Cleanup();
		Addons();
		KeptRoom();
		Components_();
		Counter();
		Console.WriteLine( failures == 0 ? $"CommerceStoreWorld passed {count} checks" : $"{failures} of {count} checks FAILED" );
		return failures == 0 ? 0 : 1;
	}

	private static void Spawning()
	{
		var m = World( map: false );
		SaveFile( General( shelves: Apples ), CarDealer(), General( "test.map", new( -500, 0, 0 ), mapCounter: true ) );
		var system = new DrnStoresSystem( m.Scene );
		Check( system.Listener is not null, "the stores system listens for frames on a dedicated server" );
		system.Listener();
		Check( m.storeSpawns.Count == 0, "no map: nothing spawns" );
		m.mapInstance = m.Scene.CreateObject().Components.Create<MapInstance>();
		m.mapInstance.MapName = "Test";
		m.mapInstance.IsLoaded = false;
		m.Tick();
		Check( m.storeSpawns.Count == 0, "a map still loading spawns nothing" );
		m.mapInstance.IsLoaded = true;
		Networking.IsHost = false; m.Tick();
		Networking.IsHost = true; Application.IsDedicatedServer = false; m.Tick();
		Application.IsDedicatedServer = true;
		Game.ActiveScene = new Scene(); m.Tick(); Game.ActiveScene = m.Scene;
		Check( m.storeSpawns.Count == 0, "not on a client, a listen host or an inactive scene" );
		RealTime.NowDouble += 0.3; system.Listener();
		Check( m.storeSpawns.Count == 3, "three stores from the map's file, through the system's listener" );

		var spawn = m.At( "test.general" );
		var go = spawn.Site.GameObject;
		Check( go.Name == "drn_store test.general" && go.WorldPosition == CounterAt && go.WorldRotation.Yaw() == 90 && go.Enabled && go.Networked
			&& go.Tags.Contains( "drn_fixture" ) && go.Flags.HasFlag( GameObjectFlags.NotSaved ), "the counter object" );
		Check( go.Components.Get<ModelRenderer>().Model.Path == DrnStoreSite.DefaultCounterModel
			&& go.Components.Get<ModelCollider>().Model.Path == DrnStoreSite.DefaultCounterModel, "counter model and collider" );
		var site = spawn.Site;
		Check( site.SiteId == "test.general" && site.Kind == DrnStoreKind.General && site.Title == "Corner" && site.Mode == DrnStoreMode.City
			&& site.Markup == DrnStoreRules.CityMarkup && site.Spawned && site.BusinessId == "biz.test.general"
			&& site.TradeDistance == m.storeConfig.TradeDistance && site.TradeSeconds == m.storeConfig.TradeSeconds, "the site's synced state" );
		Check( go.Components.Get<DrnStoreUse>().Site == site.SiteKey, "Use on the counter names the site" );
		Check( DrnStoreSite.Find( m.Scene, site.SiteKey ) == site && DrnStoreSite.Find( m.Scene, Guid.Empty ) is null
			&& DrnStoreSite.In( m.Scene ).Count() == 3, "sites are found by key" );
		Check( m.At( "test.map" ).Site.GameObject.Components.Get<ModelRenderer>() is null
			&& m.At( "test.map" ).Site.GameObject.Components.Get<ModelCollider>() is not null, "a map counter has a collider and no model of ours" );

		var shelf = spawn.Shelves.Single();
		Check( shelf.Site == site.SiteKey && shelf.GameObject.WorldPosition == Apples.Position && shelf.GameObject.WorldRotation.Yaw() == 180
			&& shelf.GameObject.Networked && shelf.GameObject.Components.Get<ModelRenderer>().Model.Path == DrnStoreShelf.DefaultModel, "the shelf object" );
		Check( shelf.ProductName == "Apple" && shelf.Price == 125 && shelf.Stock == -1, "the shelf label: name and city price, no counted stock" );
		Check( FileSystem.Data.FileExists( StoreShelfBook.PathFor( "test" ) )
			&& StoreShelfBook.Load( "test", out _ ) is { Count: 1 } book && book["test.general"].Single().Product == "food.apple", "the file's shelves move to the shelf book" );

		var clerk = spawn.Clerk;
		Check( clerk.IsValid() && clerk.Name == "drn_store_clerk test.general" && clerk.Networked && clerk.Enabled
			&& clerk.WorldPosition.Distance( CounterAt - Rotation.FromYaw( 90 ).Forward * StoreSites.ClerkBehind ) < 0.1f, "the clerk stands behind the counter" );
		Check( clerk.Components.Get<DrnStoreUse>().Site == site.SiteKey && clerk.Components.Get<DrnBusinessNpc>().Yaw == 90, "Use on the clerk, facing the counter's way" );

		var objects = m.Scene.Objects.Count;
		m.Tick( 2.1 );
		objects = m.Scene.Objects.Count;
		m.Tick( 0.1 );
		m.Tick(); m.Tick( 2 ); m.Tick( 2 );
		Check( m.Scene.Objects.Count == objects && m.storeSpawns.Count == 3 && books.Registered == 3, "later ticks spawn and register nothing again" );

		m.storeMarkups.Add( new StoreCredit( "biz.test.general", Guid.Empty, 5, Guid.NewGuid(), "queued" ) );
		m.storeCarGrants.Add( new StoreCarGrant( 1, "drn.buggy", Guid.NewGuid(), 1, "queued" ) );
		m.Tick( 11 );
		Check( m.storeMarkups.Count == 0 && m.storeCarGrants is [{ Tries: 2 }], "the tick retries queued money and cars" );
		m.storeCarGrants.Clear();

		books.IsOwned = true; m.Tick( 1.5 );
		Check( site.Markup == 40 && shelf.Price == 140, "an owned store: the owner's markup on the site and the shelf" );
		books.Down = true; books.IsOwned = false; m.Tick();
		Check( site.Markup == 40 && Log.Lines.Any( x => x.Contains( "handover" ) ), "Business failing leaves the store as it was" );
		books.Down = false;

		m.mapInstance.MapName = "Other"; m.Tick();
		Check( m.storeSpawns.Count == 0 && !go.IsValid() && !clerk.IsValid() && !shelf.GameObject.IsValid() && m.Live( "drn_store" ) == 0, "another map with no sites clears every object" );
		m.mapInstance.MapName = "Test"; m.Tick();
		Check( m.storeSpawns.Count == 3, "and back again" );

		FileSystem.Data.Files[StoreSites.PathFor( "test" )] = "{ broken";
		m.storeReload = true; m.Tick();
		Check( m.storeSpawns.Count == 3 && Log.Lines.Any( x => x.Contains( "not used" ) ), "an unreadable store file keeps the previous config" );
		StoreSites.Save( "test", m.storeConfig with { Enabled = false }, out _ );
		m.storeReload = true; m.Tick();
		Check( m.storeSpawns.Count == 0 && m.Live( "drn_store" ) == 0, "stores switched off in the file: nothing stands" );

		m = World();
		Model.Missing.Add( DrnStoreSite.DefaultCounterModel ); Model.Missing.Add( DrnStoreShelf.DefaultModel );
		SaveFile( General( shelves: Apples ) );
		m.Tick();
		Check( m.At( "test.general" ).Site.GameObject.Components.Get<ModelCollider>().Model.Path == DrnStoreSite.FallbackCounterModel
			&& m.At( "test.general" ).Shelves[0].GameObject.Components.Get<ModelRenderer>().Model.Path == DrnStoreSite.FallbackCounterModel, "missing models show the engine box" );

		m = World();
		ResourceLibrary.Items.Remove( StoreSites.DefaultClerkPrefab );
		SaveFile( General() );
		m.Tick();
		Check( m.storeSpawns.Count == 1 && !m.At( "test.general" ).Clerk.IsValid(), "a missing clerk prefab leaves the counter working" );

		m = World();
		m.Tick();
		Check( m.storeConfig is { Enabled: true } && m.storeSpawns.Count == m.storeConfig.Sites.Count, "no store file: the built-in sites for the map" );
	}

	private static void Lots()
	{
		var m = World();
		SaveFile( CarDealer() );
		m.Tick();
		var spawn = m.At( "test.cars" );
		Check( spawn.LotSign.IsValid() && spawn.LotSign.WorldPosition == LotAt && spawn.LotSign.Networked
			&& spawn.LotSign.Components.Get<ModelRenderer>().Model.Path == "models/drn/store/lot_sign.vmdl", "the lot sign" );
		var edge = spawn.LotBollards;
		Check( edge.IsValid() && edge.Networked && edge.Enabled && edge.Children.Count == DrnStoreLot.Bollards( 3 ).Count && edge.Children.Count > 0
			&& edge.Children.All( x => x.Components.Get<ModelCollider>() is not null && x.Tags.Contains( "drn_fixture" ) && x.WorldPosition.Distance( LotAt ) < 600 ), "the bollards along the lot's edge" );
		m.Tick( 2.1 );
		Check( spawn.LotCars.Count == 2 && spawn.LotShown == "drn.buggy,drn.van", "a display car per car on sale" );
		var car = spawn.LotCars[0];
		Check( car.IsValid() && car.Networked && car.Enabled && car.Tags.Contains( "drn_fixture" ) && car.Flags.HasFlag( GameObjectFlags.NotSaved )
			&& car.Components.Get<Rigidbody>() is null && car.Children.Single().Components.Get<ModelRenderer>() is { Model.Path: "buggy.vmdl", Tint.Name: "red" }
			&& car.Children.Single().Components.Get<ModelCollider>() is not null, "a display car is looks and colliders only" );
		var (x, y) = DrnStoreLot.Bay( 0, 3 );
		Check( car.WorldPosition.Distance( LotAt + new Vector3( x, y, 0 ) ) < 0.1f, "in its bay" );
		Check( !m.Scene.Objects.Any( o => o.Components.Get<Rigidbody>() is not null ), "the cloned prefab is destroyed" );
		m.Tick( 2.1 );
		Check( spawn.LotCars.Count == 2 && spawn.LotCars[0] == car, "unchanged stock is not rebuilt" );
		car.Destroy(); m.Tick( 2.1 );
		Check( spawn.LotCars.Count == 2 && spawn.LotCars.All( c => c.IsValid() ), "a lost display car is put back" );

		books.IsOwned = true; books.Answer = DrnStoreMode.Staffed; m.Tick( 2.1 ); m.Tick( 2.1 );
		Check( spawn.Site.Mode == DrnStoreMode.Staffed && spawn.LotCars.Count == 0, "staffed with nothing in stock: an empty lot" );
		Check( spawn.Stock.Append( StoreStockKind.Restock, "drn.van", 1, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Applied, "a van restocked" );
		m.Tick( 2.1 );
		Check( spawn.LotCars.Count == 1 && spawn.LotShown == "drn.van", "staffed: only the cars in stock" );
		books.Answer = DrnStoreMode.Closed; m.Tick( 2.1 ); m.Tick( 2.1 );
		Check( spawn.LotCars.Count == 0, "closed: no cars" );
		books.Answer = null; books.IsOwned = false; books.Answer = DrnStoreMode.City; m.Tick( 2.1 ); m.Tick( 2.1 );
		var cars = spawn.LotCars.ToArray();
		Check( cars.Length == 2, "the NPC again: both cars" );
		m.mapInstance.MapName = "Other"; m.Tick();
		Check( cars.All( c => !c.IsValid() ) && !edge.IsValid() && m.Live( "drn_store" ) == 0, "the lot goes with its store" );

		m = World();
		ResourceLibrary.Items.Remove( "prefabs/van.prefab" );
		Model.Missing.Add( "models/drn/store/lot_bollard.vmdl" );
		SaveFile( CarDealer() );
		m.Tick(); m.Tick( 2.1 );
		spawn = m.At( "test.cars" );
		Check( spawn.LotCars.Count == 1 && spawn.LotBollards is null && spawn.LotSign.IsValid(), "a car with no prefab and missing bollards are left out" );
		GameObject.NetworkFails = true;
		spawn.LotCars[0].Destroy(); m.Tick( 2.1 );
		Check( spawn.LotCars.Count == 0 && m.Live( "drn_store_lot_car" ) == 0 && Log.Lines.Any( l => l.Contains( "display car" ) ), "a car that can't be networked is removed" );
	}

	private static (GameManager, StoreSpawn) Staffable()
	{
		var m = World();
		SaveFile( General() );
		m.Tick();
		return (m, m.At( "test.general" ));
	}

	private void GoOnDuty() { books.IsOwned = true; books.Answer = DrnStoreMode.Staffed; Tick(); }

	private static void Clerks()
	{
		var (m, spawn) = Staffable();
		var clerk = spawn.Clerk;
		var start = clerk.WorldPosition;
		m.GoOnDuty();
		var agent = clerk.Components.Get<NavMeshAgent>();
		var exit = CounterAt + Rotation.FromYaw( 90 ).Backward * 320f;
		Check( spawn.Site.Mode == DrnStoreMode.Staffed && spawn.Clerk is null && clerk.IsValid() && m.storeLeaving.Count == 1, "staff on duty: the clerk starts leaving" );
		Check( clerk.Components.Get<DrnStoreUse>() is null && !clerk.Components.Get<DrnBusinessNpc>().Enabled
			&& agent.Target is { } to && to.Distance( exit ) < 0.1f, "no more Use, no post-keeping, walking out the back" );
		m.Tick( 0.5 );
		Check( clerk.IsValid(), "still walking" );
		clerk.WorldPosition = exit; m.Tick();
		Check( !clerk.IsValid() && m.storeLeaving.Count == 0, "gone at the exit" );
		books.Answer = null; books.IsOwned = false; books.Answer = DrnStoreMode.City; m.Tick();
		Check( spawn.Clerk.IsValid() && spawn.Clerk != clerk && spawn.Clerk.WorldPosition == start, "nobody on duty: a new clerk at the post" );

		clerk = spawn.Clerk; m.GoOnDuty();
		m.Tick( 1 ); clerk.WorldPosition += new Vector3( 0, -20, 0 ); m.Tick( 1 ); m.Tick( 1.5 );
		Check( clerk.IsValid(), "moving clerks are not blocked" );
		m.Tick( 1 );
		Check( !clerk.IsValid(), "a blocked clerk despawns after two still seconds" );

		(m, spawn) = Staffable(); clerk = spawn.Clerk; m.GoOnDuty();
		for ( var i = 0; i < 9; i++ ) { clerk.WorldPosition += new Vector3( 15, 0, 0 ); m.Tick( 1 ); }
		Check( clerk.IsValid(), "nine seconds of walking" );
		clerk.WorldPosition += new Vector3( 15, 0, 0 ); m.Tick( 1.1 );
		Check( !clerk.IsValid(), "gone after ten seconds anyway" );

		(m, spawn) = Staffable(); clerk = spawn.Clerk; m.Scene.NavMesh.IsEnabled = false; m.GoOnDuty();
		Check( !clerk.IsValid() && m.storeLeaving.Count == 0, "no nav mesh: despawns at once" );
		(m, spawn) = Staffable(); clerk = spawn.Clerk; m.Scene.NavMesh.Closest = clerk.WorldPosition; m.GoOnDuty();
		Check( !clerk.IsValid() && m.storeLeaving.Count == 0, "nowhere to walk: despawns at once" );
		(m, spawn) = Staffable(); clerk = spawn.Clerk; clerk.Components.Get<NavMeshAgent>().Throws = true; m.GoOnDuty();
		Check( !clerk.IsValid() && m.storeLeaving.Count == 0 && Log.Lines.Any( l => l.Contains( "instead of walking" ) ), "a failed walk despawns the clerk" );
		(m, spawn) = Staffable(); clerk = spawn.Clerk; m.GoOnDuty(); clerk.Destroy(); m.Tick();
		Check( m.storeLeaving.Count == 0, "a clerk removed by something else is forgotten" );
		(m, spawn) = Staffable(); clerk = spawn.Clerk; m.GoOnDuty(); m.storeReload = true; m.Tick();
		Check( !clerk.IsValid() && m.storeLeaving.Count == 0, "a reload removes a leaving clerk" );
	}

	private static void Editing()
	{
		var m = World();
		SaveFile( General() );
		var admin = m.Join( new( 0, 0, 0 ), admin: true );
		var other = m.Join( new( 0, 0, 0 ) );
		m.As( admin, StoreList );
		Check( m.Said( "not loaded" ), "no edits before stores load" );
		m.Tick();
		m.As( other, () => StoreAdd( "gun", "test.guns", "Guns" ) );
		Check( m.sent.Count == 1 && m.At( "test.guns" ) is null && m.Said( DrnStoreRules.Reason( DrnStoreRefusal.NoPermission ) ), "not for a non-admin" );
		m.LookAt( new( 200, 0, 0 ) );
		m.As( admin, () => StoreAdd( "boats", "test.guns" ) );
		Check( m.Said( "rp_store_add" ), "unknown kind" );
		m.As( admin, () => StoreAdd( "gun", "Bad Id" ) );
		Check( m.Said( "rp_store_add" ), "bad id" );
		m.As( admin, () => StoreAdd( "gun", "test.general" ) );
		Check( m.Said( "already exists" ), "duplicate id" );
		m.As( admin, () => StoreAdd( "gun", "test.guns", "<b>\n" ) );
		Check( m.Said( "plain characters" ), "bad title" );
		m.pawns[admin.Id].Health = 0;
		m.As( admin, () => StoreAdd( "gun", "test.guns" ) );
		Check( m.Said( DrnStoreRules.Reason( DrnStoreRefusal.NotAlive ) ), "dead" );
		m.pawns[admin.Id].Health = 100;
		m.LookAt( new( 200, 0, 0 ), up: 0.2f );
		m.As( admin, () => StoreAdd( "gun", "test.guns" ) );
		Check( m.Said( "Look at the floor" ) && m.storeConfig.Sites.Count == 1, "a wall is refused" );
		m.LookAt( new( 200, 0, 0 ) );
		m.As( admin, () => StoreAdd( "gun", "test.guns", "Guns" ) );
		Check( m.Said( "Added gun" ) && m.Said( "Saved to darkrp/stores/test.json" ), "added and saved" );
		m.Tick();
		var added = m.At( "test.guns" );
		Check( added is not null && added.Site.GameObject.WorldPosition == new Vector3( 200, 0, 0 ) && added.Site.GameObject.WorldRotation.Yaw() == 180
			&& added.Site.Title == "Guns" && m.storeSpawns.Count == 2, "the next tick stands it, facing the staff member" );
		var after = Restart();
		after.Tick();
		Check( after.At( "test.guns" ) is { Spec.Kind: DrnStoreKind.Gun } && after.storeSpawns.Count == 2, "still there after a restart" );
		Current = m; Game.ActiveScene = m.Scene;
		m.As( admin, StoreList );
		Check( m.Said( "test.guns" ) && m.Said( "test.general" ) && m.Said( "City +25%" ), "the list names each store and its state" );
		m.As( admin, () => StoreRemove( "test.nothing" ) );
		Check( m.Said( "No store test.nothing" ), "unknown store" );
		var gone = added.Spec.Id;
		m.As( admin, () => StoreRemove( gone ) );
		m.Tick();
		Check( m.At( gone ) is null && m.storeSpawns.Count == 1 && m.Live( "drn_store test.guns" ) == 0, "removed" );
		FileSystem.Data.ReadOnly = true;
		m.As( admin, () => StoreRemove( "test.general" ) );
		Check( m.Said( "Could not save" ) && !m.storeReload, "a failed save changes nothing" );
		FileSystem.Data.ReadOnly = false;
		SaveFile( General(), General( "test.second", new( 600, 0, 0 ) ) );
		m.As( admin, StoreReload );
		m.Tick();
		Check( m.At( "test.second" ) is not null, "rp_store_reload reads a hand-edited file" );
	}

	private static void Shelves()
	{
		var m = World();
		SaveFile( General( shelves: Apples ), General( "test.second", new( 600, 0, 0 ) ) );
		m.Tick();
		var staff = m.Join( new( 110, 0, 0 ) );
		books.Stockers.Add( staff.SteamId.Value );
		ShopStartup.Value.List( "food.bread", "Bread", 40 );
		m.GoOnDuty();
		var at = CounterAt + new Vector3( -30, 50, 0 );
		m.LookAt( at );
		var customer = m.Join( new( 100, 10, 0 ) );
		m.As( customer, () => StoreShelfCommand( "food.bread" ) );
		Check( m.At( "test.general" ).Shelves.Count == 1 && !m.storeReload, "only staff place shelves" );
		m.LookAt( at, up: 0.1f );
		m.As( staff, () => StoreShelfCommand( "food.bread" ) );
		Check( m.Said( "Look at the floor" ), "not on a wall" );
		m.LookAt( CounterAt + new Vector3( 900, 0, 0 ) );
		m.As( staff, () => StoreShelfCommand( "food.bread" ) );
		Check( m.Said( "inside the store" ), "not outside the store" );
		m.LookAt( at );
		m.As( staff, () => StoreShelfCommand( "food.none" ) );
		Check( m.Said( DrnStoreRules.Reason( DrnStoreRefusal.NotListed ) ), "not for something it can't sell" );
		FileSystem.Data.ReadOnly = true;
		m.As( staff, () => StoreShelfCommand( "food.bread" ) );
		Check( m.Said( "Could not save" ) && !m.storeReload, "a failed save is reported and nothing respawns" );
		FileSystem.Data.ReadOnly = false;
		m.As( staff, () => StoreShelfCommand( "food.bread" ) );
		Check( m.Said( "Placed a food.bread shelf" ) && m.storeReload, "placed" );
		m.Tick();
		var spawn = m.At( "test.general" );
		var bread = spawn.Shelves.FirstOrDefault( x => x.ProductId == "food.bread" );
		Check( spawn.Shelves.Count == 2 && bread.GameObject.WorldPosition == at && bread.ProductName == "Bread", "both shelves stand after the respawn" );
		var book = StoreShelfBook.Load( "test", out _ );
		Check( book["test.general"].Count == 2, "the shelf book has both" );
		Check( StoreSites.Load( "test", out _ ).Sites[0].Shelves.Count == 1, "the server owner's file is not rewritten" );
		var after = Restart();
		after.Tick();
		Check( after.At( "test.general" ).Shelves.Count == 2 && after.At( "test.general" ).Shelves.Any( x => x.GameObject.WorldPosition == at ), "the placed shelf survives a restart" );
		Current = m; Game.ActiveScene = m.Scene;

		// An admin edit after the shelves moved leaves them in the book, not the store file.
		var admin = m.Join( new( 0, 0, 0 ), admin: true );
		m.As( admin, () => StoreRemove( "test.second" ) );
		Check( !FileSystem.Data.Files[StoreSites.PathFor( "test" )].Contains( "Shelves" ), "admin saves write no shelves once moved" );
		m.Tick();
		spawn = m.At( "test.general" );
		Check( spawn.Shelves.Count == 2, "and the shelves stay" );

		books.Answer = DrnStoreMode.Staffed; m.Tick();
		foreach ( var expected in new[] { 1, 0 } )
		{
			var target = spawn.Shelves[0];
			m.LookAt( target.GameObject.WorldPosition, target.GameObject );
			m.As( staff, StoreUnshelfCommand );
			Check( m.Said( "Removed the" ), "removed a shelf" );
			m.Tick();
			spawn = m.At( "test.general" );
			Check( spawn.Shelves.Count == expected, $"{expected} shelves left" );
			m.Tick();
		}
		m.LookAt( at, m.Scene.CreateObject() );
		m.As( staff, StoreUnshelfCommand );
		Check( m.Said( "Look at one of this store's shelves" ), "nothing to remove" );
		SaveFile( General( shelves: Apples ) );
		after = Restart();
		after.Tick();
		Check( after.At( "test.general" ).Shelves.Count == 0, "removed shelves don't come back from the store file" );

		FileSystem.Data.Files[StoreShelfBook.PathFor( "test" )] = "[broken";
		after = Restart();
		after.Tick();
		Check( after.At( "test.general" ).Shelves.Count == 1 && Log.Lines.Any( l => l.Contains( "not used" ) ), "an unreadable shelf book falls back to the store file" );
		FileSystem.Data.Files.Remove( StoreShelfBook.PathFor( "test" ) );
		FileSystem.Data.ReadOnly = true;
		after = Restart();
		after.Tick();
		Check( after.At( "test.general" ).Shelves.Count == 1 && Log.Lines.Any( l => l.Contains( "not moved" ) ), "shelves that can't be moved still stand" );
		FileSystem.Data.ReadOnly = false;
	}

	private static void Cleanup()
	{
		var m = World();
		SaveFile( General( shelves: Apples ), CarDealer() );
		m.Tick(); m.Tick( 2.1 );
		var placed = m.StoreObjects();
		var general = m.At( "test.general" );
		var cars = m.At( "test.cars" );
		Check( placed.Contains( general.Site.GameObject ) && placed.Contains( general.Clerk ) && placed.Contains( general.Shelves[0].GameObject )
			&& placed.Contains( cars.LotSign ) && placed.Contains( cars.LotBollards ) && cars.LotCars.Count == 2 && cars.LotCars.All( placed.Contains )
			&& placed.Count == 9, "every object the stores placed" );
		ICleanupEvents system = new DrnStoresSystem( m.Scene );
		var prop = m.Scene.CreateObject();
		List<GameObject> List() => placed.Append( prop ).ToList();
		var e = new CleanupEvent { Objects = List() };
		system.OnCleaningUp( e );
		Check( e.Objects.Count == 1 && e.Objects[0] == prop, "a map cleanup keeps the stores and takes the rest" );
		e = new CleanupEvent { Objects = List(), Client = new Connection() };
		system.OnCleaningUp( e );
		Check( e.Objects.Count == placed.Count + 1, "one player's cleanup is left alone" );
		Networking.IsHost = false; e = new CleanupEvent { Objects = List() }; system.OnCleaningUp( e ); Networking.IsHost = true;
		Check( e.Objects.Count == placed.Count + 1, "only on the host" );
		ICleanupEvents elsewhere = new DrnStoresSystem( new Scene() );
		e = new CleanupEvent { Objects = List() }; elsewhere.OnCleaningUp( e );
		Check( e.Objects.Count == placed.Count + 1, "only for the manager's scene" );
		var clerk = general.Clerk;
		m.GoOnDuty();
		Check( !m.StoreObjects().Contains( clerk ), "a clerk walking out is left to the cleanup" );
	}

	private static void Addons()
	{
		var m = World();
		SaveFile( General() );
		m.Tick();
		var at = new Vector3( 800, 0, 0 );
		Check( DarkRPNext.Api.Rp.Stores.TryRegisterSite( "test.addon", "test.kiosk", DrnStoreKind.General, "Kiosk", at, 45, null, out var handle, out var error )
			&& error is null, "an addon registers a site through the public API" );
		m.Tick(); m.Tick();
		var kiosk = m.At( "test.kiosk" );
		Check( kiosk is not null && kiosk.Site.GameObject.WorldPosition == at && kiosk.Site.Title == "Kiosk" && kiosk.Clerk.IsValid() && m.storeSpawns.Count == 2, "and it stands with its clerk" );
		var objects = m.Scene.Objects.Count;
		m.Tick();
		Check( m.Scene.Objects.Count == objects && !m.storeReload, "no respawn while the list is unchanged" );
		Check( !StoreSites.Load( "test", out _ ).Sites.Any( x => x.Id == "test.kiosk" ), "never written to the store file" );
		var staff = m.Join( new( 810, 0, 0 ) );
		var admin = m.Join( new( 0, 0, 0 ), admin: true );
		books.Stockers.Add( staff.SteamId.Value );
		m.GoOnDuty();
		m.LookAt( at + new Vector3( 30, 0, 0 ) );
		m.As( staff, () => StoreShelfCommand( "food.apple" ) );
		Check( m.Said( "comes from an addon" ), "shelves can't be saved on an addon site" );
		m.As( staff, StoreUnshelfCommand );
		Check( m.Said( "comes from an addon" ), "nor removed" );
		m.As( admin, StoreList );
		Check( m.Said( "test.kiosk" ), "staff see it in the list" );
		handle.Dispose(); handle.Dispose();
		m.Tick(); m.Tick();
		Check( m.At( "test.kiosk" ) is null && !kiosk.Site.GameObject.IsValid() && m.storeSpawns.Count == 1, "disposing the registration takes it down" );

		Check( DarkRPNext.Api.Rp.Stores.TryRegisterSite( "test.addon", "test.general", DrnStoreKind.Gun, "Clash", at, 0, null, out _, out _ ), "an addon may register an id the file has" );
		m.Tick(); m.Tick();
		Check( m.storeSpawns.Count == 1 && m.At( "test.general" ).Spec.Kind == DrnStoreKind.General, "the file's site wins" );
		for ( var i = 0; i < StoreSites.MaxSites; i++ ) DrnStoresApi.RegisterSite( "test.addon", $"test.a{i:00}", DrnStoreKind.General, "", at, 0 );
		m.Tick(); m.Tick();
		Check( m.storeSpawns.Count == StoreSites.MaxSites && m.At( "test.general" ) is not null, "the map cap counts file sites first" );
		Check( DarkRPNext.Api.Rp.Stores.UnregisterAddon( "test.addon" ) > 0, "an addon unloading removes its sites" );
		m.Tick(); m.Tick();
		Check( m.storeSpawns.Count == 1, "only the file's site remains" );
		StoreSites.Save( "test", m.storeConfig with { Enabled = false }, out _ );
		m.storeReload = true; m.Tick();
		DrnStoresApi.RegisterSite( "test.addon", "test.kiosk", DrnStoreKind.General, "", at, 0 );
		m.Tick(); m.Tick();
		Check( m.storeSpawns.Count == 0, "nothing from an addon while stores are off" );
		Application.IsDedicatedServer = false;
		Check( !DarkRPNext.Api.Rp.Stores.TryRegisterSite( "test.addon", "test.no", DrnStoreKind.General, "", at, 0, null, out var none, out var why )
			&& none is null && why.Contains( "dedicated" ) && DarkRPNext.Api.Rp.Stores.UnregisterAddon( "test.addon" ) == 0, "the public API is for the dedicated host only" );
		Application.IsDedicatedServer = true;
	}

	// The Use components, and a local press going through the request members to the host.
	private static void Components_()
	{
		var m = World();
		SaveFile( General( shelves: Apples ) );
		m.Tick();
		var spawn = m.At( "test.general" );
		var use = (Component.IPressable)spawn.Site.GameObject.Components.Get<DrnStoreUse>();
		var shelf = (Component.IPressable)spawn.Shelves[0];
		var player = m.Join( new( 110, 0, 0 ) );
		var pawn = m.pawns[player.Id];
		var mine = new Component.IPressable.Event( pawn.Controller );
		foreach ( var (mode, word) in new[] { (DrnStoreMode.City, "Shop"), (DrnStoreMode.Staffed, "Ask staff"), (DrnStoreMode.Grace, "Changing shift"), (DrnStoreMode.Closed, "Closed") } )
		{
			spawn.Site.Mode = mode;
			Check( use.GetTooltip( mine ) is { Name: "Corner" } tip && tip.Description == word, $"counter prompt while {mode}" );
		}
		spawn.Site.Mode = DrnStoreMode.City;
		Check( shelf.GetTooltip( mine ) is { Name: "Apple", Description: "$125" }, "shelf prompt: name and price" );
		Check( DrnStoreShelf.Describe( DrnStoreMode.Staffed, 110, 3 ) == "$110 · 3 left" && DrnStoreShelf.Describe( DrnStoreMode.Staffed, 0, 0 ) == "Out of stock"
			&& DrnStoreShelf.Describe( DrnStoreMode.City, 0, -1 ) == "Not for sale here" && DrnStoreShelf.Describe( DrnStoreMode.Closed, 110, 3 ) == "Not selling right now", "shelf states" );
		Check( !use.CanPress( mine ) && !shelf.Press( mine ), "no local player, no press" );
		Player.Local = pawn;
		Check( !use.Press( new( new PlayerController { GameObject = new() } ) ) && m.sent.Count == 0, "another player's controller does nothing" );
		m.As( player, () => Check( use.CanPress( mine ) && use.Press( mine ), "the local player presses the counter" ) );
		Check( m.Said( "opened Corner" ) && DrnStoreRules.Unpack( m.openedRows ).Any( r => r.ProductId == "food.apple" && r.Price == 125 ), "the host opens the store with its rows" );
		m.As( player, () => Check( shelf.Press( mine ), "and the shelf" ) );
		Check( m.Said( "opened Corner" ), "opens the same store" );
		pawn.Health = 0;
		Check( !use.CanPress( mine ), "not while dead" );
		spawn.Site.GameObject.Destroy();
		pawn.Health = 100;
		Check( use.GetTooltip( mine ) is null && !shelf.CanPress( mine ), "no site, no prompt" );
		m.Tick();
		Check( m.storeSpawns.Count == 1, "the tick survives a destroyed counter" );
	}
}
