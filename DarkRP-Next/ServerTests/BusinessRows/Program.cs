using DarkRPNext;

var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }

BusinessBook NewBook( BusinessPolicy policy )
{
	var files = new Dictionary<string, byte[]>();
	var store = new BusinessStore(
		root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
		dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
		path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
		( path, bytes ) => { if ( files.ContainsKey( path ) ) throw new IOException(); files[path] = bytes; } );
	var book = new BusinessBook( store, () => 0d ) { GroupOf = id => policy.Type( id )?.Group };
	book.Load();
	return book;
}

GameManager Game()
{
	var policy = BusinessPolicy.Parse( "{}" );
	var game = new GameManager { businessBook = NewBook( policy ) };
	game.businessConfig.Current = policy;
	game.cityBudgetConfig.Current = CityBudgetPolicy.Parse( "{}" );
	return game;
}

// ---- B-06: found a custom business: registration fee, own building, per-player cap
{
	const long ann = 76561198000000001, bob = 76561198000000002;
	var game = Game();
	var policy = game.businessConfig.Current;
	var titles = PropertyTitleLookup.Value;
	GameObject Door( string group, long owner ) { var door = new GameObject(); titles.Doors[door] = new( new( owner ), new( new( group ) ) ); return door; }
	var caller = new Connection { DisplayName = "Ann" };
	game.Banks[ann] = 100000;
	var fee = policy.RegistrationFee;
	var cap = policy.MaxFoundedPerPlayer;
	Check( fee > 0 && cap > 0, $"B-06 the default config has a registration fee (${fee}) and a per-player cap ({cap})" );

	game.Scene.LookedAt = Door( "downtown.bobs", bob );
	Check( game.Found( caller, ann, "store.general", "Ann Mart" ) == DrnBusinessRefusal.NotPropertyOwner && game.Banks[ann] == 100000, "B-06 another player's building is refused, no fee" );
	game.Scene.LookedAt = null;
	Check( game.Found( caller, ann, "store.general", "Ann Mart" ) == DrnBusinessRefusal.NotPropertyOwner, "B-06 no building in view is refused" );

	for ( var i = 1; i <= cap; i++ )
	{
		game.Scene.LookedAt = Door( $"downtown.ann{i}", ann );
		Check( game.Found( caller, ann, "store.general", $"Ann Mart {i}" ) == DrnBusinessRefusal.None && game.Banks[ann] == 100000 - fee * i,
			$"B-06 founding {i} in an owned building takes the fee once from the bank" );
	}
	Check( game.BusinessLedger.Balance( BusinessAccounts.Treasury ) == fee * cap, "B-06 the fees went to the city treasury" );
	Check( game.businessBook.All.Count( b => b.Founded && b.Owner == ann ) == cap, "B-06 the founder owns each founded business" );
	var bank = game.Banks[ann];
	game.Scene.LookedAt = Door( "downtown.ann_last", ann );
	Check( game.Found( caller, ann, "store.general", "One Too Many" ) != DrnBusinessRefusal.None && game.Banks[ann] == bank, "B-06 the cap refuses the next one, no fee" );
	game.Scene.LookedAt = Door( "downtown.ann1", ann );
	Check( game.Found( caller, ann, "store.general", "Twice" ) != DrnBusinessRefusal.None && game.Banks[ann] == bank, "B-06 a building that is already a business is refused" );

	var poor = Game();
	poor.Banks[ann] = fee - 1;
	poor.Scene.LookedAt = Door( "downtown.poor", ann );
	Check( poor.Found( caller, ann, "store.general", "No Money" ) == DrnBusinessRefusal.NotEnoughMoney && !poor.businessBook.All.Any(), "B-06 too little money founds nothing" );
}

// ---- D-24: every store type can be founded as a custom business, and a type can be founded many times
{
	var game = Game();
	var titles = PropertyTitleLookup.Value;
	var types = new[] { "store.gun", "store.car", "store.general", "store.hardware", "store.armour" };
	var account = 76561198000000100L;
	foreach ( var type in types )
		for ( var i = 1; i <= 2; i++ )
		{
			account++;
			var door = new GameObject();
			titles.Doors[door] = new( new( account ), new( new( $"downtown.d24_{account}" ) ) );
			game.Scene.LookedAt = door;
			game.Banks[account] = 100000;
			var made = game.Found( new Connection { DisplayName = "Founder" }, account, type, $"{type} own {i}" );
			Check( made == DrnBusinessRefusal.None, $"D-24 founding {type} number {i} ({made})" );
		}
	Check( types.All( t => game.businessBook.All.Count( b => b.Founded && b.Type == t ) == 2 ), "D-24 two founded businesses of each of the five store types" );
}

// ---- B-29: the Mayor sets budget lines, salaries and tax within bounds; next tick; logged publicly
{
	const long mayor = 76561198000000010, citizen = 76561198000000011, officer = 76561198000000012;
	var game = Game();
	var policy = game.businessConfig.Current;
	var rules = game.cityBudgetConfig.Current;
	var book = game.businessBook;
	book.Ensure( "drn.hospital", "City Hospital", policy.Type( "medical.hospital" ), "", policy, 1 );
	book.Ensure( "drn.police", "Police Department", policy.Type( "gov.police" ), "", policy, 1 );
	Check( book.Get( "drn.hospital" ) is not null && book.Get( "drn.police" ) is not null, "B-29 a hospital and a city department" );
	var role = book.Get( "drn.police" ).Roles.First( r => r.Rank > 0 );
	var salary = DrnBusinessRules.WageLine( "drn.police", role.Id );
	game.CityHead = mayor;

	Check( game.Budget( citizen, rules.TaxMin, ("drn.hospital", 100) ) == DrnBusinessRefusal.NotMayor, "B-29 only the Mayor sets it" );
	Check( game.Budget( mayor, rules.TaxMax + 1, ("drn.hospital", 100) ) == DrnBusinessRefusal.OutOfBounds, "B-29 tax above the bound is refused" );
	Check( game.Budget( mayor, rules.TaxMin, ("drn.hospital", rules.LineMax( "drn.hospital" ) + 1) ) == DrnBusinessRefusal.OutOfBounds, "B-29 a line above its bound is refused" );
	Check( game.Budget( mayor, rules.TaxMin, (salary, rules.LineMax( salary ) + 1) ) == DrnBusinessRefusal.OutOfBounds, "B-29 a salary above its bound is refused" );
	Check( game.cityBudgetChanges.Count == 0 && Sandbox.FileSystem.Data.Files.Count == 0, "B-29 refused budgets change and write nothing" );

	var joined = book.Invite( "drn.police", mayor, "Mayor", mayor, officer, role.Id, policy, 1 );
	if ( joined == DrnBusinessRefusal.None ) joined = book.Accept( "drn.police", officer, "Officer Kim", mayor, policy, 1 );
	Check( joined == DrnBusinessRefusal.None, $"B-29 a citizen holds the department role ({joined})" );
	Check( book.SetDuty( "drn.police", officer, true, 0, 1 ), "B-29 and is on duty" );
	game.BusinessLedger.Accounts[BusinessAccounts.Treasury] = 10000;
	var interval = game.Interval;
	game.Tick( interval ); // the first tick after start-up pays nothing

	var tax = rules.TaxMax;
	Check( game.Budget( mayor, tax, ("drn.hospital", 300), ("drn.police", 100), (salary, 40) ) == DrnBusinessRefusal.None, "B-29 a budget inside the bounds is accepted" );
	Check( game.SalesTaxPercent == tax, "B-29 the tax is in force" );
	var before = game.Posted.Count;
	game.Tick( interval + 1 );
	Check( game.Posted.Count == before, "B-29 nothing is paid before the next tick" );
	game.Tick( interval * 2 );
	var hospital = book.Get( "drn.hospital" );
	var police = book.Get( "drn.police" );
	Check( game.Posted.Any( e => e.Kind == BusinessEntryKind.Funding && BusinessPayouts.DeltaFor( e, hospital.Account ) == 300 ), "B-29 at the next tick the line funds the hospital" );
	Check( game.Posted.Any( e => e.Kind == BusinessEntryKind.Wage && BusinessPayouts.PlayerBankDelta( e, officer ) == 40 && BusinessPayouts.DeltaFor( e, police.Account ) == -40 ),
		"B-29 and the officer on duty is paid the Mayor's salary line from the funded department" );
	Check( game.cityBudgetChanges.Count == 1 && game.cityBudgetChanges[0].Mayor == mayor && game.cityBudgetChanges[0].MayorName == "Mayor May",
		"B-29 the change is on the public budget log with the Mayor's name" );
	foreach ( var (who, account) in new[] { ("a citizen", citizen), ("a department officer", officer), ("the Mayor", mayor) } )
	{
		var reader = new Connection { SteamId = new( account ) };
		game.ReadLog( reader );
		Check( game.ReadRefused is null && game.LogSent.To == reader && DrnBusinessWire.UnpackBudgetLog( game.LogSent.Rows ) is { Count: 1 } sent && sent[0].Mayor == mayor,
			$"B-29 the host answers {who} with the budget log" );
	}
	Check( game.Budget( mayor, rules.TaxMin - 1, ("drn.hospital", 100) ) == DrnBusinessRefusal.OutOfBounds, "B-29 tax below the bound is refused" );

	// The Mayor leaves office: the configured default budget applies from the next pay, and that reset is on the public log.
	game.CityHead = 0;
	var fallback = game.EffectiveBudget();
	Check( fallback.IsDefault && fallback.Tax == rules.SalesTaxPercent && game.SalesTaxPercent == rules.SalesTaxPercent, "B-29 with no Mayor the default tax applies" );
	Check( game.Budget( mayor, rules.TaxMin, ("drn.hospital", 100) ) == DrnBusinessRefusal.NotMayor, "B-29 a former Mayor cannot set it" );
	game.Watch( interval * 2 + 1 );
	game.Watch( interval * 2 + 2 );
	Check( game.cityBudgetChanges.Count == 2 && game.cityBudgetChanges.Any( c => c.Mayor == 0 ), "B-29 the fall back to the default is logged publicly, once" );
}


// ---- B-31: the Mayor funds the Hospital, and its doctors are paid each tick
{
	const long mayor = 76561198000000010, doctor = 76561198000000013;
	var game = Game();
	var policy = game.businessConfig.Current;
	var book = game.businessBook;
	book.Ensure( "drn.hospital", "City Hospital", policy.Type( "medical.hospital" ), "", policy, 1 );
	var hospital = book.Get( "drn.hospital" );
	var role = hospital.Roles.First( r => r.Id == "doctor" );
	game.CityHead = mayor;
	var joined = book.Invite( "drn.hospital", mayor, "Mayor", mayor, doctor, role.Id, policy, 1 );
	if ( joined == DrnBusinessRefusal.None ) joined = book.Accept( "drn.hospital", doctor, "Doctor Lee", mayor, policy, 1 );
	Check( joined == DrnBusinessRefusal.None && book.SetDuty( "drn.hospital", doctor, true, 0, 1 ) && role.Wage > 0, $"B-31 a doctor on duty with a ${role.Wage} wage ({joined})" );
	game.BusinessLedger.Accounts[BusinessAccounts.Treasury] = 10000;
	var interval = game.Interval;
	int Paid() => game.Posted.Count( e => e.Kind == BusinessEntryKind.Wage && BusinessPayouts.PlayerBankDelta( e, doctor ) == role.Wage );
	// The configured default budget already funds the Hospital: the Mayor first cuts it, then restores it.
	Check( game.Budget( mayor, game.cityBudgetConfig.Current.TaxMin ) == DrnBusinessRefusal.None, "B-31 the Mayor cuts every line" );
	game.Tick( interval );
	game.Tick( interval * 2 );
	Check( Paid() == 0, "B-31 with the Hospital cut to nothing and no money, no wage is paid" );
	Check( game.Budget( mayor, game.cityBudgetConfig.Current.TaxMin, ("drn.hospital", role.Wage) ) == DrnBusinessRefusal.None, "B-31 the Mayor funds the Hospital" );
	for ( var tick = 3; tick <= 5; tick++ )
	{
		game.Tick( interval * tick );
		Check( Paid() == tick - 2, $"B-31 tick {tick - 2} after funding pays the doctor once" );
		game.Tick( interval * tick + 1 );
		Check( Paid() == tick - 2, "B-31 and only once in that tick" );
	}
	Check( game.BusinessLedger.Balance( BusinessAccounts.Treasury ) == 10000 - 3 * role.Wage, "B-31 the city treasury paid for it" );
}

// ---- B-28: the treasury pays grants to businesses and public salaries, never more than it has
{
	const long mayor = 76561198000000010, officer = 76561198000000022;
	var game = Game();
	var policy = game.businessConfig.Current;
	var book = game.businessBook;
	book.Ensure( "drn.hospital", "City Hospital", policy.Type( "medical.hospital" ), "", policy, 1 );
	book.Ensure( "drn.ems", "City EMS", policy.Type( "medical.ems" ), "", policy, 1 );
	book.Ensure( "drn.police", "Police Department", policy.Type( "gov.police" ), "", policy, 1 );
	book.Ensure( "drn.store", "Corner Shop", policy.Type( "store.general" ), "", policy, 1 );
	BusinessRecord hospital = book.Get( "drn.hospital" ), ems = book.Get( "drn.ems" ), police = book.Get( "drn.police" ), store = book.Get( "drn.store" );
	game.CityHead = mayor;
	var role = police.Roles.First( r => r.Rank > 0 );
	var salary = DrnBusinessRules.WageLine( "drn.police", role.Id );
	var joined = book.Invite( "drn.police", mayor, "Mayor", mayor, officer, role.Id, policy, 1 );
	if ( joined == DrnBusinessRefusal.None ) joined = book.Accept( "drn.police", officer, "Officer Kim", mayor, policy, 1 );
	Check( joined == DrnBusinessRefusal.None && book.SetDuty( "drn.police", officer, true, 0, 1 ), "B-28 an officer on duty" );
	long Balance( BusinessRecord b ) => game.BusinessLedger.Balance( b.Account ) ?? 0;
	long Treasury() => game.BusinessLedger.Balance( BusinessAccounts.Treasury ) ?? 0;
	game.BusinessLedger.Accounts[BusinessAccounts.Treasury] = 1000;
	var interval = game.Interval;
	game.Tick( interval ); // the first tick after start-up pays nothing
	var tax = game.cityBudgetConfig.Current.TaxMin;

	Check( game.Budget( mayor, tax, ("group:medical", 200), ("drn.police", 100), (salary, 40) ) == DrnBusinessRefusal.None, "B-28 the Mayor budgets a group grant, a named grant and a salary" );
	game.Tick( interval * 2 );
	Check( Balance( hospital ) == 100 && Balance( ems ) == 100, "B-28 a group grant is split between its businesses" );
	Check( Balance( police ) == 100 - 40 && game.Posted.Count( e => e.Kind == BusinessEntryKind.Wage && BusinessPayouts.PlayerBankDelta( e, officer ) == 40 ) == 1,
		"B-28 the named grant arrives and the public salary is paid from it" );
	Check( Treasury() == 1000 - 300, "B-28 the treasury paid exactly the grants" );
	game.Tick( interval * 2 + 1 );
	Check( Treasury() == 700, "B-28 once per pay tick" );

	// A player's store is not city-fundable: whatever the budget says, it gets nothing.
	game.Budget( mayor, tax, ("drn.store", 50) );
	game.Tick( interval * 3 );
	Check( Balance( store ) == 0 && Treasury() == 700, "B-28 a business that is not city-fundable gets no grant" );

	// Short of money: a line that cannot be paid in full is skipped and logged, and nothing is overdrawn.
	game.BusinessLedger.Accounts[BusinessAccounts.Treasury] = 150;
	game.BusinessLedger.Accounts[police.Account] = 0;
	Check( game.Budget( mayor, tax, ("drn.hospital", 100), ("drn.police", 100), (salary, 40) ) == DrnBusinessRefusal.None, "B-28 a budget larger than the treasury is set" );
	var wages = game.Posted.Count( e => e.Kind == BusinessEntryKind.Wage );
	var hospitalBefore = Balance( hospital );
	game.Tick( interval * 4 );
	Check( Balance( hospital ) == hospitalBefore + 100 && Balance( police ) == 0 && Treasury() == 50, "B-28 only what fits is paid, the treasury is not overdrawn" );
	Check( book.LogOf( "drn.police", BusinessBook.LogRows ).Any( r => r.Kind == DrnBusinessLogKind.FundingSkipped ), "B-28 the skipped grant is logged" );
	Check( game.Posted.Count( e => e.Kind == BusinessEntryKind.Wage ) == wages && book.LogOf( "drn.police", BusinessBook.LogRows ).Any( r => r.Kind == DrnBusinessLogKind.WageSkipped ),
		"B-28 a salary the department cannot pay is skipped and logged" );
}

Console.WriteLine( failures == 0 ? "BusinessRows passed" : $"BusinessRows: {failures} failed" );
return failures == 0 ? 0 : 1;
