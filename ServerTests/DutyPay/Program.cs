using DarkRPNext;

var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool ok, string what ) { if ( !ok ) throw new Exception( "FAILED: " + what ); checks++; }

	const long mayor = 76561198000000001, chief = 76561198000000002, officer = 76561198000000003, clerk = 76561198000000004;
	var policy = BusinessPolicy.Parse( "{}" );
	var files = new Dictionary<string, byte[]>();
	var store = new BusinessStore(
		root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
		dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
		path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
		( path, bytes ) => { if ( files.ContainsKey( path ) ) throw new IOException(); files[path] = bytes; } );
	var book = new BusinessBook( store, () => RealTime.NowDouble ) { GroupOf = id => policy.Type( id )?.Group };
	book.Load();
	var game = new GameManager( book, policy );

	Check( book.Ensure( "drn.police", "Police Department", policy.Type( "gov.police" ), "", policy, 1000 ) == DrnBusinessRefusal.None, "the police department" );
	Check( book.Appoint( "drn.police", mayor, mayor, chief, "Chief", policy, 1000 ) == DrnBusinessRefusal.None, "a chief" );
	Check( book.Invite( "drn.police", chief, "Chief", mayor, officer, "officer", policy, 1000 ) == DrnBusinessRefusal.None
		&& book.Accept( "drn.police", officer, "Officer", mayor, policy, 1001 ) == DrnBusinessRefusal.None, "an officer" );

	// B-08: on duty needs the premises, or the type's own check.
	var cop = game.Player( officer );
	DrnBusinessRefusal On( long account ) => game.Duty( game.Player( account ), account, "drn.police", true );
	Check( On( officer ) == DrnBusinessRefusal.NoPremises && !book.OnDuty( "drn.police", officer ), "no premises and no other check: no duty" );
	book.Ensure( "site.shop", "Shop", policy.Type( "store.general" ), "downtown.shop", policy, 1000 );
	DarkRPNext.Businesses.Check = ( c, id ) => c.SteamId.Value == officer && DarkRPNext.Businesses.InVehicle;
	Check( On( officer ) == DrnBusinessRefusal.NotAtPremises, "with a type check that fails: not at the premises" );
	DarkRPNext.Businesses.InVehicle = true;
	Check( On( officer ) == DrnBusinessRefusal.None && book.OnDuty( "drn.police", officer ), "the type's own check (a service vehicle) allows duty anywhere" );
	Check( DarkRPNext.Businesses.Raised.Single() == ("drn.police", officer, true), "and the shift is announced once" );
	DarkRPNext.Businesses.InVehicle = false;
	DarkRPNext.Businesses.Check = null;
	Check( game.Duty( game.Player( officer ), officer, "drn.police", false ) == DrnBusinessRefusal.None && !book.OnDuty( "drn.police", officer ), "off duty from anywhere" );
	Check( game.Duty( game.Player( officer ), officer, "drn.police", false ) == DrnBusinessRefusal.NotOnDuty, "not twice" );

	book.SetSite( "drn.police", 100, 0, 0, 200 );
	game.Player( officer ).At = new Vector3( 301, 0, 0 );
	Check( On( officer ) == DrnBusinessRefusal.NotAtPremises, "just outside the radius" );
	game.Player( officer ).At = new Vector3( 300, 0, 0 );
	Check( On( officer ) == DrnBusinessRefusal.None, "at the premises" );
	Check( On( clerk ) != DrnBusinessRefusal.None && !book.OnDuty( "drn.police", clerk ), "a stranger can't go on duty" );
	game.Player( chief ).At = new Vector3( 100, 0, 0 );
	Check( On( chief ) == DrnBusinessRefusal.None, "the chief too" );

	// R-01: wages come from the department account, to on-duty members; the job itself has no salary.
	Check( !SalaryPolicy.Defaults.TryGetAmount( "drn.police", new HashSet<string> { "drn.police" }, out _ ), "no police job salary by default" );
	var account = book.Get( "drn.police" ).Account;
	game.Balance[account] = 100000;
	var interval = game.PayInterval;
	game.Pay( interval * 10 );
	Check( game.Posted.Count == 0, "the first tick after start-up pays nothing back" );
	var officerWage = book.Get( "drn.police" ).Role( "officer" ).Wage;
	Check( officerWage > 0, "the officer role has a wage" );
	game.Salaries[("drn.police", "chief")] = 250;
	game.Pay( interval * 11 );
	Check( game.Posted.Count == 2 && game.Posted.All( e => e.Kind == BusinessEntryKind.Wage && BusinessPayouts.DeltaFor( e, account ) < 0 ), "one wage each, out of the department account" );
	Check( BusinessPayouts.PlayerBankDelta( game.Posted.Single( e => BusinessPayouts.PlayerBankDelta( e, officer ) != 0 ), officer ) == officerWage, "the officer gets the role's wage" );
	Check( BusinessPayouts.PlayerBankDelta( game.Posted.Single( e => BusinessPayouts.PlayerBankDelta( e, chief ) != 0 ), chief ) == 250, "the Mayor's budget line replaces the chief's" );
	game.Pay( interval * 11 + 1 );
	Check( game.Posted.Count == 2, "once per interval" );
	game.Duty( game.Player( officer ), officer, "drn.police", false );
	game.Duty( game.Player( chief ), chief, "drn.police", false );
	game.Pay( interval * 12 );
	Check( game.Posted.Count == 2, "off duty earns nothing" );
	On( officer ); game.Balance[account] = 0;
	game.Pay( interval * 13 );
	Check( game.Posted.Count == 2 && game.Warnings == 1, "an empty department account pays nothing and warns" );

	Console.WriteLine( $"Passed {checks} duty and pay checks." );
} );

public static class Log { public static void Info( string s ) { } public static void Warning( string s ) { } }
public static class RealTime { public static double NowDouble = 100; }

namespace DarkRPNext
{
	internal static class NamespacedId { public static bool IsValid( string id ) => true; }
	public static class Businesses
	{
		public static Func<Connection, string, bool> Check;
		public static bool InVehicle;
		public static readonly List<(string, long, bool)> Raised = new();
		public static Func<Connection, string, bool> DutyCheck( string type ) => Check;
		public static void RaiseDuty( string id, long account, bool on ) => Raised.Add( (id, account, on) );
	}
}

public readonly record struct SteamId( long Value );
public sealed class Connection { public SteamId SteamId; }
public sealed class Pawn { public Vector3 At; public Vector3 WorldPosition => At; }
public readonly record struct Vector3( float x, float y, float z ) { public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) ); }

public sealed partial class GameManager
{
	private readonly BusinessBook businessBook;
	private readonly Config businessConfig;
	private readonly Dictionary<long, Pawn> pawns = new();
	private readonly BusinessAbsenceStand businessAbsence = new();
	private readonly Ledger ledger = new();
	private long businessPaidTick = -1;
	private double businessPayRetry;
	private readonly HashSet<string> wageWarnings = new();
	private long CityHead => 76561198000000001;
	public readonly Dictionary<(string, string), int> Salaries = new();
	internal readonly List<BusinessEntry> Posted = new();
	public Dictionary<long, long> Balance => ledger.Balances;
	public int Warnings;

	internal GameManager( BusinessBook book, BusinessPolicy policy ) { businessBook = book; businessConfig = new( policy ); }
	public Pawn Player( long account ) => pawns.TryGetValue( account, out var p ) ? p : pawns[account] = new();
	public DrnBusinessRefusal Duty( Pawn pawn, long account, string id, bool on ) =>
		SetBusinessDuty( new Connection { SteamId = new( account ) }, account, id, on, 2000 );
	public void Pay( long unix ) { RealTime.NowDouble += 1; AdvanceBusinessPay( unix, RealTime.NowDouble ); }

	public int PayInterval => 300;
	private Ledger BusinessLedger => ledger;
	private Pawn BusinessPawn( Connection c ) => Player( c.SteamId.Value );
	private (IReadOnlyList<(string, int)> Lines, int Unused) EffectiveBudget() => (Array.Empty<(string, int)>(), 0);
	private IEnumerable<(BusinessRecord Business, int Amount)> BudgetTargets( IReadOnlyList<(string, int)> lines ) => Array.Empty<(BusinessRecord, int)>();
	private Dictionary<(string, string), int> SalaryLines( IReadOnlyList<(string, int)> lines ) => Salaries;
	private void RetryUnsettledPay( long unix, double real ) { }
	private BankPostResult PostBusiness( BusinessEntry entry ) { Posted.Add( entry ); return BankPostResult.Applied; }
	private void RecordPay( UnsettledPay pay, long unix ) { }
	private void KeepPay( UnsettledPay pay, double real ) { }
	private Connection WageWarningRecipient( BusinessRecord b ) => new();
	private void Reply( Connection to, string text ) => Warnings++;

	private sealed record Config( BusinessPolicy Current );
	private sealed class BusinessAbsenceStand { public void Forget( string id, long account ) { } }
	private sealed class Ledger
	{
		public readonly Dictionary<long, long> Balances = new();
		public long? Balance( long account ) => Balances.TryGetValue( account, out var v ) ? v : 0;
	}
}
