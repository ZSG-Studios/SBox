using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what ) { if ( !ok ) throw new Exception( "FAILED: " + what ); checks++; }

	const long mayor = 76561198000000001, ceo = 76561198000000002, doctor = 76561198000000003;
	var policy = BusinessPolicy.Parse( "{}" );
	var files = new Dictionary<string, byte[]>();
	var store = new BusinessStore(
		root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
		dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
		path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
		( path, bytes ) => { if ( files.ContainsKey( path ) ) throw new IOException(); files[path] = bytes; } );
	var book = new BusinessBook( store, () => RealTime.NowDouble ) { GroupOf = id => policy.Type( id )?.Group };
	book.Load();
	var type = policy.Type( "medical.hospital" );
	Check( type is { CityFundable: true }, "the hospital can be funded by the city" );
	Check( book.Ensure( "drn.hospital", "City Hospital", type, "", policy, 1000 ) == DrnBusinessRefusal.None
		&& book.SetOwner( "drn.hospital", ceo, "Cee", policy, 1000 ) == DrnBusinessRefusal.None, "a hospital with a CEO" );
	Check( book.Invite( "drn.hospital", ceo, "Cee", 0, doctor, "doctor", policy, 1000 ) == DrnBusinessRefusal.None
		&& book.Accept( "drn.hospital", doctor, "Dee", 0, policy, 1001 ) == DrnBusinessRefusal.None
		&& book.SetDuty( "drn.hospital", doctor, true, RealTime.NowDouble, 1002 ), "a doctor on duty" );
	var hospital = book.Get( "drn.hospital" );
	var wage = hospital.Role( "doctor" ).Wage;
	Check( wage > 0, "the doctor role has a wage" );

	var game = new GameManager( book, policy, CityBudgetPolicy.Parse( "{}" ) );
	Connection.All.Add( new() { SteamId = new( doctor ), DisplayName = "Dee" } );
	var money = game.Money;
	money.Balances[BusinessAccounts.Treasury] = 10000;
	var interval = game.PayInterval;
	long Hospital() => money.Balances.GetValueOrDefault( hospital.Account );
	long Treasury() => money.Balances[BusinessAccounts.Treasury];
	long Doctor() => money.Players.GetValueOrDefault( doctor );
	var line = new (string, int)[] { ("drn.hospital", wage * 3) };

	Check( game.Budget( mayor, line ) == DrnBusinessRefusal.NotMayor, "only the sitting Mayor sets the budget" );
	game.CityHead = mayor;
	Check( game.Budget( mayor, line ) == DrnBusinessRefusal.None, "the Mayor funds the hospital" );
	game.Pay( interval * 10 );
	Check( money.Posted.Count == 0, "no back pay on the first tick" );
	game.Pay( interval * 11 );
	Check( Treasury() == 10000 - wage * 3, "funding leaves the treasury" );
	Check( Hospital() == wage * 2 && Doctor() == wage, "it reaches the hospital, and the doctor's wage is paid from it" );
	game.Pay( interval * 11 + 1 );
	Check( money.Posted.Count == 2, "once per interval" );

	// Funding stops: the account pays wages while it lasts, then skips and warns the owner.
	Check( game.Budget( mayor, Array.Empty<(string, int)>() ) == DrnBusinessRefusal.None, "the line removed" );
	game.Pay( interval * 12 );
	game.Pay( interval * 13 );
	Check( Hospital() == 0 && Doctor() == wage * 3 && Treasury() == 10000 - wage * 3, "the doctor is paid from what was funded" );
	game.Pay( interval * 14 );
	Check( Doctor() == wage * 3 && game.Replies.Any( r => r.Contains( "couldn't pay every wage" ) ) == false, "an offline owner gets no message and nothing is overdrawn" );
	Connection.All.Add( new() { SteamId = new( ceo ), DisplayName = "Cee" } );
	game.Pay( interval * 15 );
	Check( game.Replies.Any( r => r.Contains( "couldn't pay every wage" ) ), "an online owner is told" );

	// An empty treasury funds nothing.
	money.Balances[BusinessAccounts.Treasury] = 0;
	Check( game.Budget( mayor, line ) == DrnBusinessRefusal.None, "funded again" );
	var posted = money.Posted.Count;
	game.Pay( interval * 16 );
	Check( money.Posted.Count == posted && Treasury() == 0 && Hospital() == 0, "nothing is funded from an empty treasury" );

	// The journal can't answer: the whole tick waits, then pays once.
	money.Balances[BusinessAccounts.Treasury] = 10000;
	money.Busy = true;
	game.Pay( interval * 17 );
	Check( money.Posted.Count == posted && Doctor() == wage * 3, "nothing moves while the journal is busy" );
	money.Busy = false;
	RealTime.NowDouble += 10;
	game.Pay( interval * 17 + 5 );
	Check( Treasury() == 10000 - wage * 3 && Doctor() == wage * 4 && Hospital() == wage * 2, "then funding and wage land" );

	// A funding write that commits but throws is kept, resent by its receipt and not paid twice.
	money.ThrowAfterWrite = 1;
	game.Pay( interval * 18 );
	posted = money.Posted.Count;
	Check( Treasury() == 10000 - wage * 6 && Doctor() == wage * 5, "the funding landed and the wage still went out" );
	RealTime.NowDouble += 3600;
	game.RetryPay( interval * 18 + 10 );
	RealTime.NowDouble += 3600;
	game.RetryPay( interval * 18 + 20 );
	Check( money.Posted.Count == posted && Treasury() == 10000 - wage * 6 && Hospital() == wage * 4, "the retry moves no more money" );

	Console.WriteLine( $"B-31: {checks} checks passed." );
} );

public static class Log { public static void Info( object s ) { } public static void Warning( object s ) { } public static void Error( object s ) { } }
public static class RealTime { public static double NowDouble = 100; }
public readonly record struct SteamId( long Value );
public sealed class Connection { public static readonly List<Connection> All = new(); public SteamId SteamId; public string DisplayName = ""; }

namespace Sandbox
{
	public static partial class Writes
	{
		public static Stream OpenWrite( this Mem disk, string path, FileMode mode ) => new MemoryStream();
		public static bool DirectoryExists( this Mem disk, string path ) => true;
		public static void CreateDirectory( this Mem disk, string path ) { }
	}
}

namespace DarkRPNext
{
	internal static class NamespacedId { public static bool IsValid( string id ) => true; }
}

public sealed partial class GameManager
{
	// Applies an entry's legs once per receipt and never overdraws.
	internal sealed class Ledger
	{
		public readonly Dictionary<long, long> Balances = new(), Players = new();
		public readonly List<BusinessEntry> Posted = new();
		private readonly HashSet<Guid> receipts = new();
		public bool Busy;
		public int ThrowAfterWrite;
		public long? Balance( long account ) => Busy ? null : Balances.GetValueOrDefault( account );
		public BankPostResult Post( BusinessEntry entry )
		{
			if ( Busy ) return BankPostResult.Unavailable;
			if ( receipts.Contains( entry.Receipt ) ) return BankPostResult.Repeated;
			var accounts = entry.Legs.Select( l => l.Account ).Distinct().ToArray();
			var moves = accounts.Where( a => BusinessPayouts.DeltaFor( entry, a ) != 0 ).ToDictionary( a => a, a => (long)BusinessPayouts.DeltaFor( entry, a ) );
			if ( moves.Any( m => Balances.GetValueOrDefault( m.Key ) + m.Value < 0 ) ) return BankPostResult.Refused;
			foreach ( var (account, delta) in moves ) Balances[account] = Balances.GetValueOrDefault( account ) + delta;
			foreach ( var account in accounts )
				if ( BusinessPayouts.PlayerBankDelta( entry, account ) is var pay && pay != 0 ) Players[account] = Players.GetValueOrDefault( account ) + pay;
			receipts.Add( entry.Receipt );
			Posted.Add( entry );
			if ( ThrowAfterWrite-- > 0 ) throw new IOException( "no acknowledgement" );
			return BankPostResult.Applied;
		}
	}
	internal sealed record Config<T>( T Current );

	private readonly BusinessBook businessBook;
	private readonly Config<BusinessPolicy> businessConfig;
	private readonly Config<CityBudgetPolicy> cityBudgetConfig;
	private CityBudgetRecord cityBudgetRecord;
	private (int Tax, IReadOnlyList<(string Target, int PerTick)> Lines, bool IsDefault, long Mayor)? cityBudgetSeen;
	internal readonly Ledger Money = new();
	public readonly List<string> Replies = new();
	private long businessPaidTick = -1;
	private double businessPayRetry, unsettledPayRetry;
	private const int UnsettledPaySeconds = 15, UnsettledPayTries = 20;
	private readonly List<UnsettledPay> unsettledPay = new();
	private readonly Dictionary<Guid, BusinessEntry> uncertainEntries = new();
	private readonly HashSet<string> wageWarnings = new();
	public long CityHead;

	internal GameManager( BusinessBook book, BusinessPolicy policy, CityBudgetPolicy budget ) { businessBook = book; businessConfig = new( policy ); cityBudgetConfig = new( budget ); }
	internal DrnBusinessRefusal Budget( long mayor, IReadOnlyList<(string, int)> lines ) => SetCityBudget( mayor, 5, lines );
	public void Pay( long unix ) { RealTime.NowDouble += 1; AdvanceBusinessPay( unix, RealTime.NowDouble ); }
	public void RetryPay( long unix ) => RetryUnsettledPay( unix, RealTime.NowDouble );

	public int PayInterval => 300;
	private Ledger BusinessLedger => Money;
	private long BusinessUnix => 2000;
	private Connection OnlineAccount( long account ) => Connection.All.FirstOrDefault( c => c.SteamId.Value == account );
	private Connection WageWarningRecipient( BusinessRecord b ) => OnlineAccount( b.Owner );
	private void Reply( Connection to, string text ) => Replies.Add( text );
	private void PushBankBalances( Connection c ) { }
	private void ProfileUnavailable( Connection c ) { }
	private void AddBudgetChange( DrnCityBudgetChange change ) { }
	private string BudgetLineName( string target ) => target;
}
