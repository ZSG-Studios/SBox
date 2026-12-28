using DarkRPNext;

var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }

const long ann = 76561198000000001, bob = 76561198000000002;
const int price = 500;

// Real profile journal.
var disk = new TestJournal();
disk.WriteOverride = ( path, text ) => disk.Data.Add( path, text );
disk.PropertyRoster = () => disk.Data.Keys.Where( p => p.StartsWith( "drn_profiles/" ) ).Select( p => p.Split( '/' )[1] ).Distinct();
var profiles = new Profiles( disk );

// Real title journal.
var rows = new Dictionary<string, byte[]>();
var game = new GameManager();
var titles = new Titles( session => Connection.Find( session ) is { } c ? new PropertyActor( c.SteamId, false ) : default, rows );
titles.Recover();
game.Attach( titles, profiles );
GameManager.Current = game;
Game.ActiveScene = game.Scene;

Connection Join( long account, string name, int balance )
{
	var c = new Connection { SteamId = new( account ), DisplayName = name };
	Connection.All.Add( c );
	if ( !profiles.Open( account, c.Id, balance ) ) throw new Exception( "join " + name );
	game.Join( c );
	return c;
}
var buyer = Join( ann, "Ann", 2000 );
var other = Join( bob, "Bob", 2000 );

// A vacant, player-buyable building that is the Gun Store's premises.
var door = new GameObject { Scene = game.Scene };
var bindings = PropertyBindings.Value;
bindings.Doors[door] = (new( new( "drn.market", "downtown.guns" ), "door" ), price);
var key = new PropertyKey( "drn.market", "downtown.guns" );
var builder = Join( 99, "Builder", 0 );
if ( !titles.Initialize( key, 99 ) || !titles.Sell( titles.Find( key ), builder.Id ) ) throw new Exception( "no vacant title" );
var lookup = new PropertyTitleLookup( game.Scene, titles );
PropertyTitleLookup.Current = lookup;

var policy = BusinessPolicy.Parse( "{}" );
var files = new Dictionary<string, byte[]>();
var store = new BusinessStore(
	root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
	dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
	path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
	( path, bytes ) => files.Add( path, bytes ) );
var book = new BusinessBook( store, () => RealTime.NowDouble ) { GroupOf = id => policy.Type( id )?.Group };
book.Load();
game.LoadedBusinessBook = book;
game.BusinessSettings = policy;
book.Ensure( "site.guns", "Gun Store", policy.Type( "store.gun" ), "downtown.guns", policy, 1000 );
var groups = new[] { (key, door, (int?)price) };

game.Sync( lookup, groups );
Check( book.Get( "site.guns" ).Owner == 0, "B-05 before the purchase the store belongs to the city" );

game.Scene.LookedAt = door;
game.Ask( buyer );
Check( game.QuoteReason == PropertyMarketReason.None && game.QuotePrice == price, $"B-05 the host quotes the building at its price ({game.QuoteReason})" );
var balance = disk.Load( ann ).Balance;
game.Confirm( buyer, game.QuoteCode );
Check( game.Bought && game.BuyReason == PropertyMarketReason.None, $"B-05 the host's purchase completes ({game.BuyReason})" );
Check( disk.Load( ann ).Balance == balance - price, "B-05 the price is paid once" );
Check( titles.Find( key ).Owner == ann, "B-05 the buyer holds the title" );
Check( book.Get( "site.guns" ).Owner == 0, "B-05 the business has not moved yet" );
game.Sync( lookup, groups );
Check( book.Get( "site.guns" ).Owner == ann && book.Get( "site.guns" ).OwnerName == "Ann", "B-05 and the next sync makes the buyer the store's owner" );

var bobs = disk.Load( bob ).Balance;
Time.NowDouble += 1;
game.Ask( other );
game.Confirm( other, game.QuoteCode );
game.Sync( lookup, groups );
Check( game.QuoteReason == PropertyMarketReason.Owned && disk.Load( bob ).Balance == bobs && book.Get( "site.guns" ).Owner == ann,
	$"B-05 a second buyer is refused, pays nothing and the owner stays ({game.QuoteReason})" );

Console.WriteLine( failures == 0 ? "PropertyBuy passed" : $"PropertyBuy: {failures} failed" );
return failures == 0 ? 0 : 1;

sealed class Titles( Func<Guid, PropertyActor> resolve, Dictionary<string, byte[]> rows ) : PropertyJournal( resolve )
{
	protected override IEnumerable<string> Files() => rows.Keys.Select( Path.GetFileName ).Reverse();
	protected override byte[] Read( string path ) => rows[path];
	protected override void Create( string path, byte[] bytes ) => rows.Add( path, bytes );
}
