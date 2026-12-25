using System.Text.RegularExpressions;
using DarkRPNext;

var failures = 0;
void Check( bool ok, string what ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + what ); if ( !ok ) failures++; }

var policy = BusinessPolicy.Parse( "{}" );
var files = new Dictionary<string, byte[]>();
var store = new BusinessStore(
	root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
	dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
	path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
	( path, bytes ) => files[path] = bytes );
var book = new BusinessBook( store, () => 0d ) { GroupOf = id => policy.Type( id )?.Group };
book.Load();
foreach ( var seed in policy.Seeds ) book.Ensure( seed.Id, seed.Name, policy.Type( seed.Type ), seed.Premises, policy, 1 );
var game = new GameManager { businessBook = book };
var player = new Connection { SteamId = new( 700 ) };
var departments = book.All.Where( b => policy.Type( b.Type )?.Group == DrnBusinessGroup.Government ).ToArray();
Check( departments.Select( d => d.Id ).Order().SequenceEqual( new[] { "drn.cityhall", "drn.police" } ), "the departments are Police and City Hall" );

foreach ( var department in departments )
{
	var before = game.Posted.Count;
	Check( game.BusinessDonate( player, department.Id, 100, Guid.NewGuid(), false ) == DrnBusinessRefusal.CityOwned && game.Posted.Count == before,
		$"{department.Id}: a gift from a player is refused and nothing is written" );
	Check( game.BusinessPay( BusinessEntryKind.Service, department.Id, null, player, 100, Guid.NewGuid() ) == DrnBusinessRefusal.CityOwned && game.Posted.Count == before,
		$"{department.Id}: it can't charge anybody" );

	var funding = BusinessPayouts.Funding( department, 300, Guid.NewGuid(), 2 );
	Check( BusinessPayouts.DeltaFor( funding, department.Account ) == 300 && BusinessPayouts.DeltaFor( funding, BusinessAccounts.Treasury ) == -300,
		$"{department.Id}: the budget moves money from the treasury to it" );
}

var gift = game.BusinessDonate( player, "", 50, Guid.NewGuid(), false );
Check( gift == DrnBusinessRefusal.None && BusinessPayouts.DeltaFor( game.Posted[^1], BusinessAccounts.Treasury ) == 50, "a gift to the city still reaches the treasury" );
var fine = BusinessPayouts.Fine( 700, 120, 1, Guid.NewGuid(), 2 );
Check( BusinessPayouts.DeltaFor( fine, BusinessAccounts.Treasury ) == 120 && departments.All( d => BusinessPayouts.DeltaFor( fine, d.Account ) == 0 ),
	"a fine goes to the treasury, not to the police" );

// Every other way in: money legs are only built by the payouts and the store markup, and only these call them.
var root = Directory.GetCurrentDirectory();
while ( root is not null && !Directory.Exists( Path.Combine( root, "Code", "Roleplay" ) ) ) root = Path.GetDirectoryName( root );
var code = Directory.GetFiles( Path.Combine( root, "Code", "Roleplay" ), "*.cs", SearchOption.AllDirectories )
	.ToDictionary( f => Path.GetFileName( f ) + "|" + f, File.ReadAllText );
string[] With( string pattern ) => code.Where( f => Regex.IsMatch( f.Value, pattern ) ).Select( f => f.Key.Split( '|' )[0] ).Order().ToArray();
var builders = With( @"new(\s+BusinessLeg)?\s*\(\s*BusinessLegKind\.Business" );
Check( builders.ToHashSet().SetEquals( new[] { "BusinessPayouts.Server.cs", "Businesses.Server.cs" } ), "only the payouts and the store markup build account money: " + string.Join( ", ", builders ) );
var chargers = With( @"Businesses\.(PayService|PaySale)\(" );
Check( chargers.SequenceEqual( new[] { "GameManager.Services.Server.cs", "MedicalBackend.Server.cs", "StoreBusinessAdapter.Server.cs" } ),
	"only services, medical and stores charge customers: " + string.Join( ", ", chargers ) );
var host = code.First( f => f.Key.StartsWith( "GameManager.Business.Server.cs|" ) ).Value;
Check( host.IndexOf( "if ( record.CityOwned ) return DrnBusinessRefusal.CityOwned;" ) is var guard and > 0
	&& guard < host.IndexOf( "BusinessPayouts.Deposit(" ), "nobody deposits into or withdraws from a city account" );
var api = code.First( f => f.Key.StartsWith( "Businesses.Server.cs|" ) ).Value;
Check( api.Contains( "record is null || record.CityOwned ? BusinessAccounts.Treasury : record.Account" ), "a city business's store markup goes to the treasury" );

Console.WriteLine( failures == 0 ? "GovernmentFunding passed" : $"GovernmentFunding: {failures} failed" );
return failures == 0 ? 0 : 1;
