using DarkRPNext;

// Doubles for what BusinessInterior.Server.cs reads from the host.
public struct Vector3 { public float x, y, z; public Vector3( float x, float y, float z ) { this.x = x; this.y = y; this.z = z; } }
public struct SteamIdDouble { public long Value; }
public sealed class Connection
{
	public bool IsActive = true;
	public SteamIdDouble SteamId;
	public Connection( long account ) => SteamId = new SteamIdDouble { Value = account };
}
internal sealed class BusinessConfigDouble { internal BusinessPolicy Current; }
public sealed partial class GameManager
{
	internal BusinessBook businessBook;
	internal readonly BusinessConfigDouble businessConfig = new();
	internal long CityHead;
	private IDisposable cityAppointments, dutyJobChanges;
}

static class P
{
	static int failures;
	static void Check( bool ok, string what ) { if ( !ok ) failures++; Console.WriteLine( (ok ? "ok   " : "FAIL ") + what ); }

	static int Main()
	{
		var policy = BusinessPolicy.Parse( "{}" );
		var files = new Dictionary<string, byte[]>();
		var store = new BusinessStore(
			root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
			dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
			path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
			( path, bytes ) => files.Add( path, bytes ) );
		var book = new BusinessBook( store, () => 120d ) { GroupOf = id => policy.Type( id )?.Group };
		var game = new GameManager { businessBook = book };
		game.businessConfig.Current = policy;

		const long owner = 76561198000000001, clerk = 76561198000000002, manager = 76561198000000003, outsider = 76561198000000004,
			mayor = 76561198000000009;
		var inside = new Vector3( 100, 0, 0 );
		bool Allows( long propOwner, long actor, Vector3 at ) => game.BusinessInteriorAllows( propOwner, new Connection( actor ), at );

		Check( !Allows( owner, manager, inside ), "nothing is allowed before the book is loaded" );
		book.Load();
		Check( book.Ensure( "site.gun1", "Gun One", policy.Type( "store.gun" ), "downtown.gun", policy, 1000 ) == DrnBusinessRefusal.None
			&& book.SetOwner( "site.gun1", owner, "Owner", policy, 1000 ) == DrnBusinessRefusal.None, "a store with an owner" );
		foreach ( var (who, role) in new[] { (clerk, "clerk"), (manager, "manager") } )
			Check( book.Invite( "site.gun1", owner, "Owner", 0, who, role, policy, 1000 ) == DrnBusinessRefusal.None
				&& book.Accept( "site.gun1", who, role, 0, policy, 1001 ) == DrnBusinessRefusal.None, $"hire a {role}" );

		Check( !Allows( owner, manager, inside ), "a business with no placed site allows nothing" );
		book.SetSite( "site.gun1", 0, 0, 0, 0 );
		Check( !Allows( owner, manager, inside ), "a site with no radius allows nothing" );
		book.SetSite( "site.gun1", 0, 0, 0, 200 );

		Check( Allows( owner, manager, inside ), "a manager (Build) may work on the owner's prop inside the site" );
		Check( Allows( manager, owner, inside ), "the owner may always work on a member's prop inside the site" );
		Check( !Allows( owner, clerk, inside ), "a clerk has no Build permission" );
		Check( Allows( clerk, manager, inside ), "a manager may work on a clerk's prop" );
		Check( !Allows( owner, outsider, inside ), "an outsider may not" );
		Check( !Allows( outsider, manager, inside ), "an outsider's prop is never opened to staff" );
		Check( !Allows( owner, owner, inside ), "your own prop is not this rule's business" );
		Check( Allows( owner, manager, new Vector3( 200, 0, 0 ) ) && !Allows( owner, manager, new Vector3( 201, 0, 0 ) )
			&& !Allows( owner, manager, new Vector3( 0, 0, 201 ) ), "the edge of the radius is inside, one unit further is not" );
		Check( !Allows( owner, manager, new Vector3( float.NaN, 0, 0 ) ) && !Allows( 0, manager, inside ), "bad position or prop owner" );
		Check( !game.BusinessInteriorAllows( owner, null, inside )
			&& !game.BusinessInteriorAllows( owner, new Connection( manager ) { IsActive = false }, inside ), "no actor, or one who left" );
		game.businessConfig.Current = BusinessPolicy.Parse( "{\"Enabled\":false}" );
		Check( !Allows( owner, manager, inside ), "Businesses off: nothing is allowed" );
		game.businessConfig.Current = policy;

		Check( book.Fire( "site.gun1", owner, 0, manager, 1002 ) == DrnBusinessRefusal.None && !Allows( owner, manager, inside ),
			"firing takes the permission away" );

		// A city department: the Mayor heads it; a store gives the Mayor nothing.
		Check( book.Ensure( "drn.hospital", "City Hospital", policy.Type( "medical.hospital" ), "", policy, 1000 ) == DrnBusinessRefusal.None, "the Hospital" );
		book.SetSite( "drn.hospital", 5000, 0, 0, 200 );
		Check( book.Invite( "drn.hospital", mayor, "Mayor", mayor, clerk, "doctor", policy, 1003 ) == DrnBusinessRefusal.None
			&& book.Accept( "drn.hospital", clerk, "Doc", mayor, policy, 1004 ) == DrnBusinessRefusal.None, "the Mayor hires a doctor" );
		var ward = new Vector3( 5050, 0, 0 );
		game.CityHead = mayor;
		Check( Allows( clerk, mayor, ward ) && !Allows( mayor, clerk, ward ), "the Mayor may work in the Hospital; a doctor has no Build" );
		Check( !Allows( clerk, mayor, inside ), "the Mayor is nobody in a store" );
		game.CityHead = 0;
		Check( !Allows( clerk, mayor, ward ), "no Mayor, no head" );

		var bridge = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "DrnSafeguardBridge.Server.cs" ) );
		Check( bridge.Contains( "game.BusinessInteriorAllows( owner.SteamId.Value, actor, target.WorldPosition )" ),
			"the prop access rule asks the interior rule with the prop owner, the actor and the prop's position" );

		Console.WriteLine( failures == 0 ? "BuildInterior: all passed" : $"BuildInterior: {failures} failed" );
		return failures == 0 ? 0 : 1;
	}
}
