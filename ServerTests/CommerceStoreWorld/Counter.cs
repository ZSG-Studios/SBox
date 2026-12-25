// The founded-store counter (B-13 / D-24): stand-ins for the business book and premises lookup it asks, then its checks.
public sealed class PropertyDoorMarker : Component { public long PremisesOwner; public string Premises; }

namespace DarkRPNext
{
	internal sealed record BusinessRecord( string Id, string Type, long Owner, string Premises, string Name, bool Founded = true );
	internal sealed class BusinessBook { public readonly List<BusinessRecord> All = new(); public bool MoveIn( string id, long owner, string premises ) => false; public BusinessRecord Get( string id ) => All.Find( r => r.Id == id ); }
}

public sealed partial class GameManager
{
	private readonly BusinessBook businessBook = new();
	private bool businessesDown;
	private bool EnsureBusinesses() => !businessesDown;

	// Core's premises lookup: the door's property group, when this account holds it.
	private bool TryOwnedBusinessPremises( GameObject door, long account, out string premises )
	{
		var marker = door.Components.Items.OfType<PropertyDoorMarker>().FirstOrDefault();
		premises = marker?.PremisesOwner == account ? marker.Premises : null;
		return premises is not null;
	}

	private static void Counter()
	{
		var m = World();
		SaveFile( General() );
		var owner = m.Join( new( 0, 0, 0 ) );
		var other = m.Join( new( 0, 0, 0 ) );
		var account = (long)owner.SteamId.Value;
		m.Tick();
		// The indoors check: a roof over every spot, and a clear line from it to the door unless walled says otherwise.
		var walled = false;
		m.Scene.Trace.PerRay = ( from, to ) =>
			to.x == from.x && to.y == from.y && to.z > from.z ? new TraceResult( true, 100, null, new Vector3( 0, 0, -1 ), to, false )
			: from == m.Scene.Trace.Result.HitPosition + Vector3.Up * 40 && to.z == from.z ? (walled ? new TraceResult( true, 1, null, default, from, false ) : default(TraceResult))
			: null;
		var door = m.Scene.CreateObject();
		var marker = door.Components.Create<PropertyDoorMarker>();
		(marker.PremisesOwner, marker.Premises) = (account, "group.shop");
		door.WorldPosition = new( 300, 0, 0 );
		void Place( Connection who ) => m.As( who, StoreCounterCommand );
		bool Told( string key ) => m.Said( "say " + key );

		m.LookAt( new( 200, 0, 0 ), up: 0.2f );
		Place( owner );
		Check( Told( "counterFloor" ) && m.storeConfig.Sites.Count == 1, "counter: a wall is refused" );
		m.LookAt( new( 200, 0, 0 ) );
		Place( owner );
		Check( Told( "counterNotYours" ) && m.storeConfig.Sites.Count == 1, "counter: no founded store, no counter" );
		var type = StoreBusiness.TypeId( DrnStoreKind.Gun );
		m.businessBook.All.Add( new( "founded.guns", type, account, "group.shop", "Sam's Guns" ) );
		Place( other );
		Check( Told( "counterNotYours" ), "counter: not for another player" );
		door.WorldPosition = new( 5000, 0, 0 );
		Place( owner );
		Check( Told( "counterNotYours" ), "counter: too far from the owner's building" );
		door.WorldPosition = new( 300, 0, 0 );
		walled = true;
		Place( owner );
		Check( Told( "counterIndoors" ) && m.storeConfig.Sites.Count == 1, "counter: a wall between the spot and the door" );
		walled = false;
		m.businessesDown = true;
		Place( owner );
		Check( Told( "reason " + (int)DrnStoreRefusal.Unavailable ), "counter: businesses unavailable" );
		m.businessesDown = false;
		Place( owner );
		var saved = StoreSites.Load( "test", out _ ).Sites.FirstOrDefault( x => x.Id == "founded.guns" );
		Check( Told( "counterPlaced" ) && saved is { Kind: DrnStoreKind.Gun, Title: "Sam's Guns", Group: "group.shop" }
			&& saved.Position == new Vector3( 200, 0, 0 ), "counter: saved in the map's store file under the business id" );
		m.Tick();
		Check( m.At( "founded.guns" ) is not null && m.storeSpawns.Count == 2, "counter: the next tick stands it" );
		m.LookAt( new( 220, 0, 0 ) );
		Place( owner );
		m.Tick();
		Check( m.storeConfig.Sites.Count( x => x.Id == "founded.guns" ) == 1 && m.storeSpawns.Count == 2
			&& m.At( "founded.guns" ).Site.GameObject.WorldPosition == new Vector3( 220, 0, 0 ), "counter: running it again moves it" );
		var after = Restart();
		after.Tick();
		Check( after.At( "founded.guns" ) is not null, "counter: still there after a restart" );
		Types();
		Founded();
		UseRange();
		EditsBeforeTick();
	}

	// B-13: the five store types, many of each, each with its counter and Use point; a car dealer can have a lot.
	private static void Types()
	{
		var m = World();
		var kinds = Enum.GetValues<DrnStoreKind>();
		var sites = new List<StoreSiteSpec>();
		for ( var i = 0; i < 2; i++ )
			foreach ( var kind in kinds )
			{
				var at = new Vector3( 3000 * (int)kind, 5000 * (i + 1), 0 );
				var lot = kind == DrnStoreKind.Car ? new StoreLotSpec( at + new Vector3( 300, 0, 0 ), 0, 3 ) : null;
				sites.Add( new( $"test.{kind.ToString().ToLowerInvariant()}_{i}", kind, $"{kind} {i}", at, 0, "", Array.Empty<string>(), null, lot ) );
			}
		SaveFile( sites.ToArray() );
		m.Tick();
		m.Tick( 2.1 );
		bool Standing( StoreSpawn s ) => s.Site.IsValid() && s.Site.GameObject.Components.Get<ModelCollider>() is not null
			&& s.Site.GameObject.Components.Get<DrnStoreUse>()?.Site == s.Site.SiteKey;
		Check( kinds.Length == 5 && m.storeSpawns.Count == 10 && kinds.All( k => m.storeSpawns.Count( s => s.Site.Kind == k ) == 2 ),
			"types: five kinds, two of each, stand at once" );
		Check( m.storeSpawns.All( Standing ), "types: every one has its counter and its own Use point" );
		Check( m.storeSpawns.Select( s => s.Site.SiteKey ).Distinct().Count() == 10 && m.storeSpawns.Select( s => s.Site.BusinessId ).Distinct().Count() == 10
			&& books.Registered == 10, "types: each is its own site and business" );
		Check( m.storeSpawns.Where( s => s.Site.Kind == DrnStoreKind.Car ).All( s => s.LotSign.IsValid() && s.LotBollards.IsValid() && s.LotCars.Count == 2 )
			&& m.storeSpawns.Where( s => s.Site.Kind != DrnStoreKind.Car ).All( s => !s.LotSign.IsValid() && !s.LotBollards.IsValid() ),
			"types: both car dealers have their lot, sign and display cars; no other kind has one" );

		m = World();
		m.mapInstance.MapName = "thieves.rpdowntown3t";
		m.Tick();
		Check( m.storeSpawns.Count == DrnStoreBuiltIns.For( "thieves.rpdowntown3t" ).Count && m.storeSpawns.All( Standing )
			&& kinds.All( k => m.storeSpawns.Any( s => s.Site.Kind == k ) ), "types: the downtown map's built-ins cover all five, each with a counter and Use point" );
		Console.WriteLine( $"B-13: {m.storeSpawns.Count} built-ins; with a lot: {m.storeSpawns.Count( s => s.LotSign.IsValid() )}" );
	}

	// D-24: custom stores, two of every kind, each founded by its own player, get counters and keep them.
	private static void Founded()
	{
		var m = World();
		SaveFile();
		m.Tick();
		m.Scene.Trace.PerRay = ( from, to ) =>
			to.x == from.x && to.y == from.y && to.z > from.z ? new TraceResult( true, 100, null, new Vector3( 0, 0, -1 ), to, false )
			: from == m.Scene.Trace.Result.HitPosition + Vector3.Up * 40 && to.z == from.z ? default(TraceResult)
			: null;
		var ids = new List<(string Id, DrnStoreKind Kind)>();
		foreach ( var kind in Enum.GetValues<DrnStoreKind>() )
			for ( var i = 0; i < 2; i++ )
			{
				var owner = m.Join( new( 0, 0, 0 ) );
				var at = new Vector3( 3000 * (int)kind, 3000 * (i + 1), 0 );
				var name = kind.ToString().ToLowerInvariant();
				var door = m.Scene.CreateObject();
				var marker = door.Components.Create<PropertyDoorMarker>();
				(marker.PremisesOwner, marker.Premises) = ((long)owner.SteamId.Value, $"group.{name}{i}");
				door.WorldPosition = at + new Vector3( 300, 0, 0 );
				m.businessBook.All.Add( new( $"founded.{name}{i}", StoreBusiness.TypeId( kind ), (long)owner.SteamId.Value, $"group.{name}{i}", $"Own {name} {i}" ) );
				ids.Add( ($"founded.{name}{i}", kind) );
				m.LookAt( at );
				m.As( owner, StoreCounterCommand );
				m.Tick();
			}
		m.Tick();
		bool Stands( GameManager host ) => host.storeSpawns.Count == 10 && ids.All( x => host.At( x.Id ) is { } s && s.Site.Kind == x.Kind
			&& s.Site.BusinessId is not null && s.Site.GameObject.Components.Get<DrnStoreUse>()?.Site == s.Site.SiteKey );
		Check( ids.Count == 10 && Stands( m ), "founded: two custom stores of every kind stand, each with its counter and Use point" );
		var after = Restart();
		after.Tick();
		Check( Stands( after ), "founded: all ten are back after a restart" );
	}

	// Edits that arrive before the store tick reloads the files must build on each other, never undo or delete one another.
	private static void EditsBeforeTick()
	{
		var m = World();
		var secondShelf = new StoreShelfSpec( "food.apple", new( 640, 40, 0 ), 180 );
		SaveFile( General( shelves: Apples ), General( "test.second", new( 600, 0, 0 ), shelves: secondShelf ) );
		m.Tick();
		var staff = m.Join( new( 110, 0, 0 ) );
		books.Stockers.Add( staff.SteamId.Value );
		ShopStartup.Value.List( "food.bread", "Bread", 40 );
		m.GoOnDuty();
		int Shelved( string id ) => StoreShelfBook.Load( "test", out _ ) is { } book && book.TryGetValue( id, out var list ) ? list.Count : 0;
		void Move( string id, Vector3 to ) => m.TrySaveStoreSites( m.storeConfig.Sites.Select( x => x.Id == id ? x with { Position = to } : x ).ToArray(), out _ );
		void Place( Vector3 at )
		{
			m.LookAt( at );
			m.As( staff, () => StoreShelfCommand( "food.bread" ) );
		}

		Move( "test.second", new( 600, 20, 0 ) );
		Place( CounterAt + new Vector3( -30, 50, 0 ) );
		Check( Shelved( "test.general" ) == 2 && Shelved( "test.second" ) == 1, "edits: a counter move, then a shelf, keeps every store's shelves" );
		Place( CounterAt + new Vector3( -30, -50, 0 ) );
		Check( Shelved( "test.general" ) == 3 && Shelved( "test.second" ) == 1, "edits: two shelves placed before the same tick are both kept" );
		Move( "test.general", CounterAt + new Vector3( 0, 10, 0 ) );
		Check( StoreSites.Load( "test", out _ ).Sites.Single( x => x.Id == "test.second" ).Position == new Vector3( 600, 20, 0 ),
			"edits: and a second move keeps the first" );
		m.Tick();
		var spawn = m.At( "test.general" );
		Check( spawn.Shelves.Count == 3 && m.At( "test.second" ).Shelves.Count == 1, "edits: every shelf stands after the reload" );

		var target = spawn.Shelves[^1];
		m.LookAt( target.GameObject.WorldPosition, target.GameObject );
		m.As( staff, StoreUnshelfCommand );
		m.As( staff, StoreUnshelfCommand );
		Check( Shelved( "test.general" ) == 2, "edits: removing the same shelf twice before the tick removes only that one" );
	}

	// B-33: the host opens a store's screen only within reach and with a clear line to its counter, a shelf or its clerk.
	private static void UseRange()
	{
		var m = World();
		SaveFile( General( shelves: Apples ) );
		m.Tick();
		var spawn = m.At( "test.general" );
		var buyer = m.Join( CounterAt + new Vector3( 60, 0, 0 ) );
		var wall = m.Scene.CreateObject();
		GameObject blocker = null;
		var at = 10f;
		var shelfClear = false;
		m.Scene.Trace.PerRay = ( from, to ) => blocker is null || (shelfClear && to.WithZ( 0 ) == Apples.Position.WithZ( 0 ))
			? default(TraceResult) : new TraceResult( true, at, blocker, default, from, false );
		bool Opens()
		{
			m.As( buyer, () => m.OpenStoreOnHost( buyer, spawn.Site.SiteKey ) );
			return m.Said( "opened Corner" );
		}
		Check( spawn.Clerk.IsValid() && Opens(), "use: within reach and in sight, the screen opens" );
		blocker = wall;
		Check( !Opens(), "use: a wall in between refuses it" );
		blocker = spawn.Site.GameObject;
		Check( Opens(), "use: the counter itself does not block" );
		blocker = spawn.Clerk;
		Check( Opens(), "use: nor does the clerk" );
		(blocker, shelfClear) = (wall, true);
		Check( Opens(), "use: a wall before the counter, but a shelf in sight and reach, opens it" );
		(blocker, shelfClear) = (null, false);
		m.pawns[buyer.Id].WorldPosition = CounterAt + new Vector3( DrnStoreRules.UseDistance + 200, 0, 0 );
		Check( !Opens(), "use: out of reach refuses it, even in clear sight" );
		m.pawns[buyer.Id].WorldPosition = CounterAt + new Vector3( 60, 0, 0 );
		m.pawns[buyer.Id].Health = 0;
		Check( !Opens(), "use: a dead player opens nothing" );
	}
}
