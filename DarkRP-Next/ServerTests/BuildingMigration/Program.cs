using DarkRPNext;

const string map = "thieves.rpdowntown3t";
const long ann = 76561198000000001, bob = 76561198000000002, cat = 76561198000000003, dee = 76561198000000004,
	eve = 76561198000000005, fay = 76561198000000006;
const int start = 20000;

// Today's Downtown units and list prices (shared note downtown-buildings.md). The building ids are placeholders for Doors'.
var units = new (string Group, int Price, string Building)[]
{
	("trade_single150", 3000, "Birch"), ("trade_single145", 2250, "Birch"), ("trade_single154", 2250, "Birch"),
	("trade_door124", 3000, "CentralTower"), ("trade_door125", 3000, "CentralTower"), ("trade_door126x", 1500, "CentralTower"),
	("trade_roller012", 1500, null), ("trade_singlesite161", 6500, null),
};
PropertyKey Key( string group ) => new( map, "downtown." + group );
var retired = units.Where( u => u.Building is not null ).ToDictionary( u => Key( u.Group ), u => "downtown.bldg_" + u.Building.ToLowerInvariant() );
var list = units.ToDictionary( u => Key( u.Group ), u => u.Price );

var sessions = new Dictionary<Guid, PropertyActor>();
Guid ActAs( long account )
{
	var id = new Guid( (int)(account % 1000), 0, 0, 0, 0, 0, 0, 0, 0, 0, 1 );
	sessions[id] = new( account, false );
	return id;
}
Guid Fixed( int n ) => new( n, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2 );

var folder = Path.Combine( AppContext.BaseDirectory, "sample" );
if ( args.Contains( "--write-sample" ) )
{
	// Source folder: the build copies sample/ from there.
	var root = new DirectoryInfo( Directory.GetCurrentDirectory() );
	while ( root is not null && !File.Exists( Path.Combine( root.FullName, "darkrp_next.sbproj" ) ) ) root = root.Parent;
	folder = Path.Combine( root?.FullName ?? throw new Exception( "run from inside the project" ), "ServerTests", "BuildingMigration", "sample" );
	var seed = new World( new(), new(), sessions );
	int tx = 0;
	void Buy( long who, string group, int paid )
	{
		var key = Key( group );
		var session = ActAs( who );
		if ( seed.Profiles.Get( session ) is null && !seed.Profiles.Open( who, session, start ) ) throw new Exception( "open" );
		if ( seed.Titles.Find( key ) is null && !seed.Titles.ProvisionVacant( seed.Titles.ObserveMissing( key ) ) ) throw new Exception( "vacant " + group );
		var vacant = seed.Titles.Find( key );
		var id = Fixed( ++tx );
		var claim = seed.Titles.ReserveAcquisition( vacant, who, 16, session );
		if ( seed.Profiles.DebitProperty( session, seed.Profiles.Get( session ), id, Fixed( 1000 + tx ), paid ) != PropertyDebitResult.Applied
			|| seed.Titles.CommitAcquisition( new( id, key, vacant.Revision, who ), claim, () => 16 ) != AcquisitionResult.Committed )
			throw new Exception( "buy " + group );
	}
	void Ok( bool ok ) { if ( !ok ) throw new Exception( "seed" ); }
	// Ann: two flats of Birch, one bought below today's list price (an owner's price file), and a whole one-unit building.
	Buy( ann, "trade_single150", 3000 );
	Buy( ann, "trade_single145", 1800 );
	Buy( ann, "trade_roller012", 1500 );
	Ok( seed.Titles.SetCoOwner( seed.Titles.Find( Key( "trade_roller012" ) ), ActAs( ann ), bob, PropertyAction.Use, true ) );
	// Bob: a Birch flat shared with Ann and Cat.
	Buy( bob, "trade_single154", 2250 );
	Ok( seed.Titles.SetCoOwner( seed.Titles.Find( Key( "trade_single154" ) ), ActAs( bob ), ann, PropertyAction.Use, true ) );
	Ok( seed.Titles.SetCoOwner( seed.Titles.Find( Key( "trade_single154" ) ), ActAs( bob ), cat, PropertyAction.Lock, true ) );
	// Cat bought a flat and sold it for half; Dee bought it afterwards at a higher price.
	Buy( cat, "trade_door124", 3000 );
	var sold = Fixed( 2000 );
	Ok( seed.Titles.Release( seed.Titles.Find( Key( "trade_door124" ) ), ActAs( cat ), sold, 1500 ) );
	Ok( seed.Profiles.CreditOnce( cat, 1500, sold, out _ ) );
	Buy( dee, "trade_door124", 3600 );
	// Eve holds a title that was assigned, never bought: no recorded price.
	Ok( seed.Profiles.Open( eve, ActAs( eve ), start ) );
	Ok( seed.Titles.Initialize( Key( "trade_door125" ), eve ) );
	// Fay holds a title Cat bought and handed over; Fay paid nothing for it.
	Ok( seed.Profiles.Open( fay, ActAs( fay ), start ) );
	Buy( cat, "trade_door126x", 1500 );
	Ok( seed.Titles.Transfer( seed.Titles.Find( Key( "trade_door126x" ) ), ActAs( cat ), fay ) );
	// An unowned shop front.
	Ok( seed.Titles.ProvisionVacant( seed.Titles.ObserveMissing( Key( "trade_singlesite161" ) ) ) );

	if ( Directory.Exists( folder ) ) Directory.Delete( folder, true );
	foreach ( var (path, bytes) in seed.Rows.Concat( seed.Disk.Data.Select( p => KeyValuePair.Create( p.Key, System.Text.Encoding.UTF8.GetBytes( p.Value ) ) ) ) )
	{
		var file = Path.Combine( folder, path );
		Directory.CreateDirectory( Path.GetDirectoryName( file ) );
		File.WriteAllBytes( file, bytes );
	}
	Console.WriteLine( $"Wrote {seed.Rows.Count} title rows and {seed.Disk.Data.Count} profile rows to {folder}" );
	return 0;
}

List<PropertyConversion.Converted> ConvertUnits( World w, IReadOnlyDictionary<PropertyKey, string> groups ) =>
	Converter.Run( w.Titles, groups.Keys, w.Profiles.PropertyPrice, ( who, amount, receipt ) => w.Profiles.CreditOnce( who, amount, receipt, out _ ) );

var failures = 0;
var count = 0;
void Check( bool ok, string what ) { count++; if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } }

World Load()
{
	var rows = new Dictionary<string, byte[]>();
	var files = new Dictionary<string, string>();
	foreach ( var file in Directory.GetFiles( folder, "*.json", SearchOption.AllDirectories ) )
	{
		var path = Path.GetRelativePath( folder, file ).Replace( '\\', '/' );
		if ( path.StartsWith( "drn_property/titles/" ) ) rows[path] = File.ReadAllBytes( file );
		else files[path] = File.ReadAllText( file );
	}
	return new( rows, files, sessions );
}
long Money( World w, long who ) => w.Disk.Load( who ).Balance;
string Saved( World w ) => string.Join( "\n", w.Rows.OrderBy( p => p.Key ).Select( p => p.Key + Convert.ToHexString( p.Value ) )
	.Concat( w.Disk.Data.OrderBy( p => p.Key ).Select( p => p.Key + p.Value ) ) );

// ---- what was saved loads with today's code
var world = Load();
var accounts = new[] { ann, bob, cat, dee, eve, fay };
var before = accounts.ToDictionary( a => a, a => Money( world, a ) );
Check( world.Titles.Find( Key( "trade_single154" ) ) is { Owner: bob, Grants.Count: 2 } && world.Titles.Find( Key( "trade_door124" ) ) is { Owner: dee }
	&& world.Titles.Find( Key( "trade_door126x" ) ) is { Owner: fay }, "the sample loads with its owners and sharing" );
var oldRows = world.Rows.ToDictionary( p => p.Key, p => p.Value.ToArray() );

// ---- convert
var done = ConvertUnits( world, retired );
Check( retired.Keys.All( k => world.Titles.Find( k ) is not { Owner: not null } ), "no unit of a combined building stays owned" );
Check( Money( world, ann ) == before[ann] + 4800, "Ann gets the two prices actually paid, not list price" );
Check( Money( world, bob ) == before[bob] + 2250, "Bob gets the price paid" );
Check( Money( world, dee ) == before[dee] + 3600, "Dee gets what Dee paid" );
Check( Money( world, cat ) == before[cat], "Cat, who sold or handed theirs over, gets nothing more" );
Check( Money( world, eve ) == before[eve], "a title nobody paid for pays nothing, so it cannot turn into money" );
Check( Money( world, fay ) == before[fay], "nor does a handed-over title" );
Check( world.Titles.Find( Key( "trade_roller012" ) ) is { Owner: ann, Grants.Count: 1 }, "a one-unit building keeps its title and sharing" );
Check( world.Titles.Find( Key( "trade_singlesite161" ) ) is { Owner: null }, "an unowned unit is left alone" );
Check( done.Count == 6 && done.Single( d => d.Owner == bob ).LostGrants == 2, "every converted title is reported, with the sharing that ends" );
Check( oldRows.All( p => world.Rows[p.Key].SequenceEqual( p.Value ) ), "old title history is never rewritten" );

// ---- restart: the saved data loads again and a second conversion changes nothing
var saved = Saved( world );
var balances = accounts.ToDictionary( a => a, a => Money( world, a ) );
var again = new World( world.Rows, world.Disk.Data, sessions );
Check( ConvertUnits( again, retired ).Count == 0, "after a restart there is nothing left to convert" );
Check( again.Repair() && Saved( again ) == saved, "nor does the host's startup repair pay anything again" );
Check( accounts.All( a => Money( again, a ) == balances[a] ), "balances survive the round trip" );

// ---- a crash between any release and its payment: startup repair pays, once
var crashed = Load();
var lost = new World( crashed.Rows, new( crashed.Disk.Data ), sessions );
ConvertUnits( lost, retired );
// Keep the titles as converted, put the money back as it was before any credit.
var restart = new World( lost.Rows, new( crashed.Disk.Data ), sessions );
Check( accounts.All( a => Money( restart, a ) == before[a] ), "crash: titles released, nobody paid yet" );
Check( restart.Repair() && accounts.All( a => Money( restart, a ) == balances[a] ), "crash: startup repair pays every release" );
var repaired = Saved( restart );
Check( new World( restart.Rows, restart.Disk.Data, sessions ) is var twice && twice.Repair() && Saved( twice ) == repaired, "crash: and pays it only once" );

// ---- a crash part way through the titles
var half = Load();
ConvertUnits( half, retired.Take( 2 ).ToDictionary() );
var resumed = new World( half.Rows, half.Disk.Data, sessions );
ConvertUnits( resumed, retired );
Check( accounts.All( a => Money( resumed, a ) == balances[a] ), "stopped half way, the next start finishes with the same balances" );

// ---- the real list, through the host's own call: one owner holds every retired unit
var real = DarkRPNext.DowntownBuildings.Retired;
var all = new World( new(), new(), sessions );
Check( all.Profiles.Open( ann, ActAs( ann ), start ), "owner opens" );
foreach ( var unit in real ) Check( all.Titles.Initialize( new( DarkRPNext.DowntownOpenings.MapId, unit.Id ), ann ), "title on " + unit.Id );
new Host( all.Profiles ).Convert( all.Titles );
Check( real.Length > 0 && real.All( u => all.Titles.Find( new( DarkRPNext.DowntownOpenings.MapId, u.Id ) ) is { Owner: null } ), "every retired unit is released" );
Check( Money( all, ann ) == start, "and titles written without payment reach the bank as nothing" );
var once = Saved( all );
new Host( all.Profiles ).Convert( all.Titles );
Check( Saved( all ) == once, "a second start through the host pays nothing" );
// ---- a paid price that cannot be read is not a price of nothing: every title waits
var unread = new World( new(), new(), sessions );
Check( unread.Profiles.Open( ann, ActAs( ann ), start ), "owner opens again" );
foreach ( var unit in real ) Check( unread.Titles.Initialize( new( DarkRPNext.DowntownOpenings.MapId, unit.Id ), ann ), "title again on " + unit.Id );
foreach ( var key in unread.Disk.Data.Keys.ToArray() ) unread.Disk.Data[key] = "not json";
// A history there is, whether or not opening the account already wrote one.
unread.Disk.Data[$"drn_profiles/{ann}/1.json"] = "not json";
// As after a restart: a journal that already read the files would answer from its index.
var disk = new TestJournal();
foreach ( var (path, text) in unread.Disk.Data ) disk.Data[path] = text;
disk.PropertyRoster = () => disk.Data.Keys.Where( p => p.StartsWith( "drn_profiles/" ) ).Select( p => p.Split( '/' )[1] ).Distinct();
var cold = new Profiles( disk );
new Host( cold ).Convert( unread.Titles );
Check( cold.AllPropertyDebits() is null && real.All( u => unread.Titles.Find( new( DarkRPNext.DowntownOpenings.MapId, u.Id ) ) is { Owner: ann } ), "unreadable history releases nothing" );
Console.WriteLine( $"Real retired units: {real.Length} in {real.Select( u => u.Building ).Distinct().Count()} buildings, ${real.Sum( u => u.Price ):N0} of list price. Sample units not on the real list: {string.Join( ", ", retired.Keys.Select( k => k.GroupId ).Where( id => real.All( u => u.Id != id ) ) )}" );

Console.WriteLine( failures == 0 ? $"BuildingMigration passed {count} checks" : $"{failures} of {count} checks FAILED" );
return failures == 0 ? 0 : 1;

sealed class Titles( Func<Guid, PropertyActor> resolve, Dictionary<string, byte[]> rows ) : PropertyJournal( resolve )
{
	protected override IEnumerable<string> Files() => rows.Keys.Select( p => Path.GetFileName( p ) );
	protected override byte[] Read( string path ) => rows[path];
	protected override void Create( string path, byte[] bytes ) => rows.Add( path, bytes );
}

/// <summary>One host start over saved data.</summary>
sealed class World
{
	internal readonly Dictionary<string, byte[]> Rows;
	internal readonly TestJournal Disk = new();
	internal readonly Profiles Profiles;
	internal readonly Titles Titles;

	internal World( Dictionary<string, byte[]> rows, Dictionary<string, string> files, Dictionary<Guid, PropertyActor> sessions )
	{
		Rows = rows;
		foreach ( var (path, text) in files ) Disk.Data[path] = text;
		Disk.WriteOverride = ( path, text ) => Disk.Data.Add( path, text );
		Disk.PropertyRoster = () => Disk.Data.Keys.Where( p => p.StartsWith( "drn_profiles/" ) ).Select( p => p.Split( '/' )[1] ).Distinct();
		Profiles = new Profiles( Disk );
		Titles = new Titles( s => sessions.GetValueOrDefault( s ), Rows );
		Titles.Recover();
	}

	internal bool Repair() => new Host( Profiles ).Start( Titles );
}

static class Log
{
	internal static void Info( string text ) { }
	internal static void Warning( string text ) => Console.WriteLine( "  log: " + text );
}

internal sealed partial class Host( Profiles profiles )
{
	private double nextMarketRetry;
	private bool marketRepaired;
	internal bool Start( PropertyJournal journal ) => RepairPropertyMarket( journal, 1 );
	internal void Convert( PropertyJournal journal ) => ConvertUnitTitles( journal );
}

namespace Sandbox { }

namespace DarkRPNext
{
	internal static class RpConfig { internal static string NormalizeMapId( string map ) => map; }
	// What the copied ConvertUnitTitles reads: the real list from retired.tsv.
	internal static class DowntownOpenings { internal const string MapId = "thieves.rpdowntown3t"; }
	internal static class DowntownBuildings
	{
		internal sealed record RetiredUnit( string Id, string Building, int Price );
		internal static readonly RetiredUnit[] Retired = File.ReadAllLines( Path.Combine( AppContext.BaseDirectory, "retired.tsv" ) )
			.Select( line => line.Split( '\t' ) ).Select( f => new RetiredUnit( f[0], f[1], int.Parse( f[2] ) ) ).ToArray();
	}
	internal static class NamespacedId { internal static bool IsValid( string id ) => id is { Length: > 0 }; }
}
