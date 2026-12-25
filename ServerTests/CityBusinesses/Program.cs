// D-27: Services and Government run as businesses. Each of the five is a business with its own account, a head,
// employees in roles with a cut and wage, a shift, and the host's pay tick paying them from that account.
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); checks++; }
	var policy = BusinessPolicy.Parse( "{}" );
	var book = new BusinessBook( new BusinessStore( _ => Array.Empty<string>(), _ => Array.Empty<string>(), _ => null, ( _, _ ) => { } ), () => 0d ) { GroupOf = id => policy.Type( id )?.Group };
	book.Load();
	foreach ( var seed in policy.Seeds ) book.Ensure( seed.Id, seed.Name, policy.Type( seed.Type ), seed.Premises, policy, 1 );
	const long mayor = 100;
	var ids = new[] { "drn.police", "drn.cityhall", "drn.mechanic", "drn.taxi", "drn.courier" };
	var host = new PayHost( book, policy, mayor );
	var staff = new Dictionary<string, (long Account, string Role, int Wage)>();
	long next = 200;

	foreach ( var id in ids )
	{
		var record = book.Get( id );
		Check( record is { CityOwned: true } && policy.Type( record.Type ).Group is DrnBusinessGroup.Service or DrnBusinessGroup.Government, id + " is a city-run business" );
		Check( book.RoleOf( record, mayor, mayor )?.Rank == DrnBusinessRules.OwnerRank, id + " is headed by the Mayor" );
		if ( id != "drn.cityhall" )
		{
			var head = next++;
			Check( book.Appoint( id, mayor, mayor, head, "Head", policy, 2 ) == DrnBusinessRefusal.None && book.Get( id ).Head?.Account == head, id + " takes an appointed head" );
		}
		var role = book.Get( id ).Roles.First( r => r.Rank != DrnBusinessRules.OwnerRank );
		var wage = 40 + checks;
		Check( book.EditRole( id, mayor, mayor, role.Id, role.CutPercent, wage, role.Seats, 3 ) == DrnBusinessRefusal.None && book.Get( id ).Role( role.Id ).Wage == wage, id + ": a role's wage is set" );
		var employee = next++;
		Check( book.Invite( id, mayor, "Mayor", mayor, employee, role.Id, policy, 4 ) == DrnBusinessRefusal.None
			&& book.Accept( id, employee, "Staff", mayor, policy, 5 ) == DrnBusinessRefusal.None && book.Get( id ).Member( employee )?.RoleId == role.Id, id + " hires into a role" );
		Check( book.SetDuty( id, employee, true, 0, 6 ) && book.OnDuty( id, employee ), id + ": the employee goes on duty" );
		staff[id] = (employee, role.Id, wage);
	}
	var accounts = ids.Select( id => book.Get( id ).Account ).ToArray();
	Check( accounts.Distinct().Count() == ids.Length && !accounts.Contains( BusinessAccounts.Treasury ), "each has its own account" );

	// The pay tick: the city's budget lines reach the accounts, then each account pays its on-duty member.
	var funded = ids.Where( id => policy.Type( book.Get( id ).Type ).CityFundable ).ToArray();
	host.Lines = funded.Select( id => (id, 1000) ).ToList();
	host.Ledger.Set( BusinessAccounts.Treasury, 100_000 );
	Check( funded.Length == ids.Length, "the city budget can fund all five" );
	host.Tick( 300 ); // the first tick after start-up pays nothing
	Check( host.Ledger.Banks.Count == 0, "no back pay at start-up" );
	host.Tick( 600 );
	foreach ( var id in ids )
	{
		var (employee, role, wage) = staff[id];
		const int opening = 1000;
		Check( host.Ledger.Banks.GetValueOrDefault( employee ) == wage && host.Ledger.Balance( book.Get( id ).Account ) == opening - wage, id + " pays its on-duty employee from its own account" );
	}
	Check( host.Ledger.Balance( BusinessAccounts.Treasury ) == 100_000 - funded.Length * 1000, "the treasury pays exactly the budget lines" );

	// An empty account pays nothing and says so; a shift that ended is not paid.
	host.Lines = new();
	host.Ledger.Set( book.Get( "drn.taxi" ).Account, 0 );
	book.SetDuty( "drn.police", staff["drn.police"].Account, false, 0, 7 );
	var before = new Dictionary<long, long>( host.Ledger.Banks );
	host.Tick( 900 );
	Check( host.Ledger.Banks.GetValueOrDefault( staff["drn.taxi"].Account ) == before[staff["drn.taxi"].Account] && host.Warned( "drn.taxi" ), "an empty account skips the wage and warns" );
	Check( host.Ledger.Banks.GetValueOrDefault( staff["drn.police"].Account ) == before[staff["drn.police"].Account], "no pay off duty" );
	Check( host.Ledger.Banks.GetValueOrDefault( staff["drn.mechanic"].Account ) == 2 * staff["drn.mechanic"].Wage, "the others are paid again" );
	Console.WriteLine( $"CityBusinesses passed {checks} checks; city-funded: {string.Join( ", ", funded )}" );
} );

static class Log { public static void Warning( string text ) => throw new Exception( text ); }

sealed class FakeLedger
{
	readonly Dictionary<long, long> balances = new();
	public readonly Dictionary<long, long> Banks = new();
	public void Set( long account, long value ) => balances[account] = value;
	public long? Balance( long account ) => balances.GetValueOrDefault( account );
	public BankPostResult Post( BusinessEntry entry )
	{
		if ( entry?.Valid != true || entry.Legs.Any( l => l.Kind == BusinessLegKind.Business && Balance( l.Account ) + l.Delta < 0 ) ) return BankPostResult.Refused;
		foreach ( var leg in entry.Legs )
			if ( leg.Kind == BusinessLegKind.Business ) balances[leg.Account] = Balance( leg.Account ).Value + leg.Delta;
			else Banks[leg.Account] = Banks.GetValueOrDefault( leg.Account ) + leg.Delta;
		return BankPostResult.Applied;
	}
}

// What the copied pay tick reaches for on the host.
internal sealed partial class PayHost( BusinessBook businessBook, BusinessPolicy policy, long mayor )
{
	public readonly FakeLedger Ledger = new();
	public List<(string Target, int PerTick)> Lines = new();
	FakeLedger BusinessLedger => Ledger;
	long CityHead => mayor;
	int PayInterval => 300;
	long businessPaidTick = -1;
	double businessPayRetry;
	readonly HashSet<string> wageWarnings = new();
	(BusinessPolicy Current, int _) businessConfig => (policy, 0);
	public bool Warned( string id ) => wageWarnings.Contains( id );
	public void Tick( long unix ) => AdvanceBusinessPay( unix, unix );
	(int Tax, IReadOnlyList<(string Target, int PerTick)> Lines, bool IsDefault, long Mayor) EffectiveBudget() => (0, Lines, false, mayor);
	BankPostResult PostBusiness( BusinessEntry entry ) => Ledger.Post( entry );
	void RetryUnsettledPay( long unix, double real ) { }
	sealed record UnsettledPay( BusinessEntry Entry, string Business, int Amount, long Account, string Name );
	void KeepPay( UnsettledPay pay, double real ) => throw new Exception( "a payment was left unsettled" );
	void RecordPay( UnsettledPay pay, long unix ) { }
	object WageWarningRecipient( BusinessRecord business ) => null;
	void Reply( object to, string text ) { }
}
