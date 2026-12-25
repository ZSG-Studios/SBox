using DarkRPNext;

var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }

var game = new GameManager();
var owner = new Connection { SteamId = new( 7 ) };
var door = new PropertyDoorMarker();
game.Scene.Doors.Add( door );
game.Owned[door.GameObject] = (7, "shop");
game.records.Add( new( "ann.mart", "Ann Mart", "store.general", true, 7, "shop" ) );
TraceResult Floor( float x ) => new() { Hit = true, HitPosition = new( x, 0, 0 ), Normal = new( 0, 0, 1 ) };

game.Scene.Looking = Floor( 100 ) with { Normal = new( 1, 0, 0 ) };
game.Place( owner );
Check( game.Said[^1] == "counterFloor" && game.Saves == 0, "a wall is not a floor" );
game.Scene.Looking = Floor( 700 );
game.Place( owner );
Check( game.Said[^1] == "counterNotYours" && game.Saves == 0, "too far from the building's door" );
game.Scene.Looking = Floor( 100 );
game.Place( new Connection { SteamId = new( 8 ) } );
Check( game.Said[^1] == "counterNotYours" && game.Saves == 0, "another player cannot place it" );
game.Place( owner );
var site = game.storeConfig.Sites.SingleOrDefault();
Check( game.Said[^1] == "counterPlaced" && site is { Id: "ann.mart", Kind: DrnStoreKind.General, Group: "shop", Title: "Ann Mart" } && site.Position.x == 100,
	"the owner's counter is saved under the business id" );
game.Scene.Looking = Floor( 200 );
game.Place( owner );
Check( game.storeConfig.Sites.Count == 1 && game.storeConfig.Sites[0].Position.x == 200, "placing again moves it" );
Check( game.Logged.SequenceEqual( new[] { "counter ann.mart", "counter ann.mart" } ), "each saved counter is logged, refusals are not" );

game.storeConfig = (Enumerable.Range( 0, StoreSites.MaxSites ).Select( i => new StoreSiteSpec( "s" + i, DrnStoreKind.Gun, "t", default, 0, "p", [] ) ).ToList(), 0);
var saves = game.Saves;
game.Place( owner );
Check( game.Said[^1] == "counterFull" && game.Saves == saves, "a full map takes no new counter" );

game.storeConfig = (new(), 0);
saves = game.Saves;
game.Scene.Above = default;
game.Place( owner );
Check( game.Said[^1] == "counterIndoors" && game.Saves == saves, "a spot with open sky above is refused" );
game.Scene.Above = new() { Hit = true, Sky = true };
game.Place( owner );
Check( game.Said[^1] == "counterIndoors" && game.Saves == saves, "the map's sky ceiling is not a roof" );
game.Scene.Above = new() { Hit = true };
game.Scene.Sight = ( from, to ) => new() { Hit = true, HitPosition = from };
game.Place( owner );
Check( game.Said[^1] == "counterIndoors" && game.Saves == saves, "a wall between the spot and the door is refused" );
game.Scene.Sight = ( from, to ) => new() { Hit = true, HitPosition = to };
game.Place( owner );
Check( game.Said[^1] == "counterPlaced" && game.Saves == saves + 1, "a closed door ending the line still counts" );
Check( game.Scene.RoofSkips.Contains( "removable" ) && game.Scene.RoofSkips.Contains( "player" ), "a spawned prop or a player overhead is not a roof" );

Console.WriteLine( failures == 0 ? "StoreCounter passed" : $"StoreCounter: {failures} failed" );
return failures == 0 ? 0 : 1;
