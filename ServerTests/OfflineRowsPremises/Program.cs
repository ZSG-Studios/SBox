using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what ) { if ( !ok ) throw new Exception( "FAILED: " + what ); checks++; }

	const long ann = 76561198000000001, bob = 76561198000000002, clerk = 76561198000000003;
	var policy = BusinessPolicy.Parse( "{}" );
	var files = new Dictionary<string, byte[]>();
	BusinessBook Open()
	{
		var store = new BusinessStore(
			root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
			dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
			path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
			( path, bytes ) => { if ( files.ContainsKey( path ) ) throw new IOException(); files[path] = bytes; } );
		var b = new BusinessBook( store, () => RealTime.NowDouble ) { GroupOf = id => policy.Type( id )?.Group };
		b.Load();
		return b;
	}
	var book = Open();
	Check( book.Ensure( "site.guns", "Gun Store", policy.Type( "store.gun" ), "downtown.guns", policy, 1000 ) == DrnBusinessRefusal.None
		&& book.Ensure( "drn.police", "Police Department", policy.Type( "gov.police" ), "downtown.station", policy, 1000 ) == DrnBusinessRefusal.None, "a built-in store and a department on property groups" );

	var game = new GameManager( book, policy );
	GameManager.Current = game;
	Connection.All.Add( new() { SteamId = new( ann ), DisplayName = "Ann" } );
	var lookup = new PropertyTitleLookup();
	var groups = new[] { "downtown.guns", "downtown.station", "downtown.flat" }.Select( g => (new PropertyKey( "map", g ), new GameObject(), (int?)500) ).ToArray();
	BusinessRecord Store() => book.Get( "site.guns" );

	game.Sync( lookup, groups );
	Check( Store().Owner == 0, "no title owner: the store stays the city's" );
	var cityMarkup = Store().MarkupPercent;
	lookup.Owners["downtown.guns"] = ann;
	game.Sync( lookup, groups );
	Check( Store().Owner == ann && Store().OwnerName == "Ann", "buying the building makes the buyer the owner, by name" );
	Check( Store().MarkupPercent == policy.OwnerMarkupDefault && cityMarkup == policy.CityMarkupPercent, "the markup becomes the owner's default" );
	var log = book.Get( "site.guns" );
	game.Sync( lookup, groups );
	Check( ReferenceEquals( log, Store() ), "nothing is rewritten while the owner stays the same" );
	Check( Open().Get( "site.guns" ).Owner == ann, "ownership survives a reload" );

	Check( book.Invite( "site.guns", ann, "Ann", 0, clerk, "clerk", policy, 1000 ) == DrnBusinessRefusal.None
		&& book.Accept( "site.guns", clerk, "Cal", 0, policy, 1001 ) == DrnBusinessRefusal.None, "the owner hires" );
	Check( book.SetDuty( "site.guns", clerk, true, RealTime.NowDouble, 1002 ), "the clerk goes on duty" );
	lookup.Owners["downtown.guns"] = bob;
	game.Sync( lookup, groups );
	Check( Store().Owner == bob && Store().OwnerName == "Owner" && !Store().Members.Any(), "a new owner (offline: unnamed) starts with no staff" );
	Check( !book.OnDuty( "site.guns", clerk ) && GameManager.DutyEnded.Single() == ("site.guns", clerk, false), "the old staff's shift ends and is announced" );
	lookup.Owners["downtown.guns"] = 0;
	game.Sync( lookup, groups );
	Check( Store().Owner == 0 && Store().OwnerName == "" && Store().MarkupPercent == policy.CityMarkupPercent, "releasing the title gives the store back to the city" );

	lookup.Owners["downtown.station"] = ann;
	game.Sync( lookup, groups );
	Check( book.Get( "drn.police" ).Owner == 0, "a government department never becomes private" );
	lookup.Owners["downtown.flat"] = ann;
	lookup.Owners["downtown.guns"] = ann;
	DarkRPNext.Businesses.Available = false;
	game.Sync( lookup, groups );
	Check( Store().Owner == 0, "nothing moves while businesses are unavailable" );
	DarkRPNext.Businesses.Available = true;
	game.Sync( lookup, groups );
	Check( Store().Owner == ann && book.All.Count() == 2, "a group with no business creates none" );

	Console.WriteLine( $"B-05: {checks} checks passed." );
} );

public static class Log { public static void Info( string s ) { } public static void Warning( string s ) { } }
public static class RealTime { public static double NowDouble = 100; }
public readonly record struct SteamId( long Value ) { public static implicit operator long( SteamId id ) => id.Value; }
public sealed class Connection { public static readonly List<Connection> All = new(); public SteamId SteamId; public string DisplayName = ""; }
public sealed class GameObject { }
internal readonly record struct PropertyKey( string MapId, string GroupId );
internal static class PropertyJournal { public static bool IsRetiredHatch( PropertyKey key ) => false; }
internal sealed class PropertyTitleLookup
{
	public readonly Dictionary<string, long> Owners = new();
	public bool TryGetOwner( string map, string group, out long owner ) { owner = Owners.GetValueOrDefault( group ); return true; }
}

namespace DarkRPNext
{
	internal static class NamespacedId { public static bool IsValid( string id ) => true; }
	internal static partial class Businesses
	{
		public static bool Available = true;
		private static GameManager Host => GameManager.Current;
		private static void RaiseDuty( string id, long account, bool on ) => GameManager.DutyEnded.Add( (id, account, on) );
	}
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public static readonly List<(string, long, bool)> DutyEnded = new();
	public static long BusinessNow => 2000;
	private readonly Dictionary<string, long> premisesAttempts = new( StringComparer.Ordinal );
	internal BusinessBook LoadedBusinessBook { get; }
	internal BusinessPolicy BusinessSettings { get; }
	internal GameManager( BusinessBook book, BusinessPolicy policy ) { LoadedBusinessBook = book; BusinessSettings = policy; }
	internal void Sync( PropertyTitleLookup lookup, IReadOnlyList<(PropertyKey Key, GameObject Target, int? Price)> groups ) => SyncBusinessPremises( lookup, groups );
}
