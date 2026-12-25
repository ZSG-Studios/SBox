using DarkRPNext;

// Status rows proved by running the business rules: one block per row. Host calls (who asked, money journal) are
// not run here.
static class RowChecks
{
	internal static void Run( Action<bool, string> check )
	{
		NamesAndCommands( check );
		BusinessShapes( check );
		CutsAndFallbacks( check );
		DevToggles( check );
		Rules( check );
		Pacing( check );
	}

	// B-42: every business phrase the code asks for is in Localization/en, and the rp_business_ commands are declared.
	static void NamesAndCommands( Action<bool, string> check )
	{
		var lang = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "lang", "drn_business.json" ) ) );
		var asked = new HashSet<string>();
		DrnBusinessText.Phrase = key => { asked.Add( key ); return lang.TryGetValue( key, out var text ) ? text : key; };
		foreach ( var method in typeof( DrnBusinessText ).GetMethods( System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static ) )
			if ( method.GetParameters() is [var one] && one.ParameterType.IsEnum && method.ReturnType == typeof( string ) )
				foreach ( var value in Enum.GetValues( one.ParameterType ) ) method.Invoke( null, new[] { value } );
		DrnBusinessText.Phrase = null;
		var missing = asked.Where( k => !lang.TryGetValue( k, out var text ) || text.Length == 0 ).ToArray();
		check( asked.Count >= 60 && missing.Length == 0, $"B-42 every drn.business key asked for is in Localization/en ({asked.Count} asked; missing: {string.Join( ", ", missing )})" );

		var source = string.Concat( new[] { "GameManager.Business.Server.cs", "GameManager.Business.cs" }.Select( f => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", f ) ) ) );
		var commands = System.Text.RegularExpressions.Regex.Matches( source, "ConCmd\\( *\"(rp_business_[a-z_]+)\"" ).Select( m => m.Groups[1].Value ).Distinct().ToArray();
		check( commands.Length >= 6, $"B-42 the rp_business_ commands are declared ({commands.Length})" );
	}

	// D-23, D-26, D-27, B-22: what the built-in types and city businesses are made of.
	static void BusinessShapes( Action<bool, string> check )
	{
		var policy = BusinessPolicy.Parse( "{}" );
		check( policy.Types.All( t => t.Roles.Count( r => r.Rank == DrnBusinessRules.OwnerRank ) == 1 && t.Roles.All( r => r.CutPercent is >= 0 and <= 100 && r.Wage >= 0 && r.Seats > 0 ) )
			&& policy.Types.Where( t => t.Group == DrnBusinessGroup.Store ).All( t => t.Foundable && t.NpcFallback ), "D-23 every type has one owner role, roles with a cut, wage and seats; stores can be founded and have an NPC" );
		var hospital = policy.Type( "medical.hospital" );
		check( hospital.Roles.Select( r => r.Name ).SequenceEqual( new[] { "CEO", "Doctor", "Nurse", "Receptionist" } ) && hospital.Roles.Skip( 1 ).All( r => r.CutPercent > 0 )
			&& hospital.NpcFallback && hospital.Services.All( s => s.MinFee < s.MaxFee && s.Fee >= s.MinFee && s.Fee <= s.MaxFee ), "B-22 hospital roles, staff cuts, bounded fees and an NPC doctor" );
		check( policy.Type( "medical.ems" ) is { NpcFallback: true, Group: DrnBusinessGroup.Medical } && hospital.Group == DrnBusinessGroup.Medical
			&& new[] { "drn.hospital", "drn.ems" }.All( id => policy.Seeds.Any( s => s.Id == id ) ), "D-26 the hospital and EMS exist as businesses with NPC fallbacks" );
		check( new[] { "drn.police", "drn.cityhall", "drn.mechanic", "drn.taxi", "drn.courier" }.All( id => policy.Seeds.Any( s => s.Id == id && policy.Type( s.Type ) is { Group: DrnBusinessGroup.Service or DrnBusinessGroup.Government } ) ),
			"D-27 services and government run as businesses" );
	}

	// B-23 fee split and B-24 cut model: a paid service is split into tax, the worker's cut and the business's share.
	static void CutsAndFallbacks( Action<bool, string> check )
	{
		var policy = BusinessPolicy.Parse( "{}" );
		var book = new BusinessBook( new BusinessStore( _ => Array.Empty<string>(), _ => Array.Empty<string>(), _ => null, ( _, _ ) => { } ), () => 0d ) { GroupOf = id => policy.Type( id )?.Group };
		book.Load();
		foreach ( var seed in policy.Seeds ) book.Ensure( seed.Id, seed.Name, policy.Type( seed.Type ), seed.Premises, policy, 1 );
		bool Splits( string type, string role, int fee, int cut, int share )
		{
			var record = book.Get( policy.Seeds.First( s => s.Type == type ).Id );
			var percent = policy.Type( type ).Roles.First( r => r.Id == role ).CutPercent;
			var entry = BusinessPayouts.Sale( record, BusinessEntryKind.Service, 2, percent, 3, fee, 0, 10, Guid.NewGuid(), 1 );
			return entry?.Valid == true && BusinessPayouts.PlayerBankDelta( entry, 3 ) == -fee && BusinessPayouts.DeltaFor( entry, BusinessAccounts.Treasury ) == fee / 10
				&& BusinessPayouts.PlayerBankDelta( entry, 2 ) == cut && BusinessPayouts.DeltaFor( entry, record.Account ) == share;
		}
		check( Splits( "medical.ems", "paramedic", 250, 90, 135 ), "B-23 a revive fee splits into tax, the paramedic's 40% and EMS" );
		check( Splits( "service.mechanic", "mechanic", 200, 63, 117 ) && Splits( "service.taxi", "driver", 50, 27, 18 ) && Splits( "service.courier", "courier", 70, 31, 32 ),
			"B-24 mechanic, taxi and courier work splits into tax, the worker's cut and the company" );
		check( policy.Type( "service.mechanic" ).NpcFallback && policy.Type( "service.courier" ).NpcFallback && !policy.Type( "service.taxi" ).NpcFallback,
			"B-24 the mechanic and the courier dispatcher have NPC fallbacks; a taxi ride needs a driver" );
	}

	// B-45: the dev session's business toggles.
	static void DevToggles( Action<bool, string> check )
	{
		var source = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "GameManager.Business.Dev.cs" ) );
		check( new[] { "owner", "employee", "duty", "mayor", "funded" }.All( t => source.Contains( $"case \"{t}\":" ) ) && source.Contains( "if ( !DrnDevSession.Active )" ),
			"B-45 rp_dev_business toggles owner, employee, duty, Mayor and funded, only in the dev session" );
	}

	// A page asks for several things at once, so reads are paced by kind; acts share one slot. Read as source.
	static void Pacing( Action<bool, string> check )
	{
		var host = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "GameManager.Business.Server.cs" ) ).ReplaceLineEndings( "\n" );
		check( host.Contains( "businessNextRequest.TryGetValue( (caller.Id, read), out var next ) && now < next" )
			&& host.Contains( "BusinessActor( caller, out var account, (int)kind * 4 + (request == Guid.Empty ? 1 : 0) + (string.IsNullOrEmpty( business ) ? 2 : 0) );" ),
			"B-06 one kind of read does not use up another's turn" );
		check( host.Contains( "out long account, int read = -1 )" ) && host.Split( "BusinessActor( caller, out var account );" ).Length == 2
			&& host.Contains( "BusinessActor( actor, out var account );" ), "acts stay paced per player" );
	}

	static void Rules( Action<bool, string> check )
	{
		var policy = BusinessPolicy.Parse( "{}" );
		var files = new Dictionary<string, byte[]>();
		var book = new BusinessBook( new BusinessStore(
			root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
			dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
			path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
			( path, bytes ) => files.Add( path, bytes ) ), () => 0d ) { GroupOf = id => policy.Type( id )?.Group };
		book.Load();
		foreach ( var seed in policy.Seeds ) book.Ensure( seed.Id, seed.Name, policy.Type( seed.Type ), seed.Premises, policy, 1 );
		const long founder = 76561198000000001, clerk = 76561198000000002, stranger = 76561198000000003, mayor = 76561198000000009;
		var gun = policy.Type( "store.gun" );

		// B-06: founding needs a foundable type, an own building, a free name and room under the cap; the fee goes to the city.
		check( book.CanFound( founder, "Kim's Guns", gun, "", policy ) == DrnBusinessRefusal.NotPropertyOwner, "B-06 no building, no business" );
		check( book.Found( founder, "Kim", "Kim's Guns", gun, "downtown.flat1", policy, 2, out var mine ) == DrnBusinessRefusal.None
			&& book.Get( mine ) is { Founded: true, Owner: founder, Premises: "downtown.flat1" }, "B-06 found in an own building" );
		check( book.CanFound( stranger, "Other", gun, "downtown.flat1", policy ) == DrnBusinessRefusal.NotPropertyOwner
			&& book.CanFound( stranger, "kim's guns", gun, "downtown.flat2", policy ) == DrnBusinessRefusal.InvalidName
			&& book.CanFound( stranger, "Police Two", policy.Type( "gov.police" ), "downtown.flat2", policy ) == DrnBusinessRefusal.NotAllowedType,
			"B-06 a used building, a taken name and a government type are refused" );
		for ( var i = 1; i < policy.MaxFoundedPerPlayer; i++ )
			book.Found( founder, "Kim", "Shop " + i, gun, "downtown.more" + i, policy, 2, out _ );
		check( book.CanFound( founder, "One More", gun, "downtown.last", policy ) == DrnBusinessRefusal.OverCap, "B-06 per-player cap" );
		var fee = BusinessPayouts.Registration( "", founder, policy.RegistrationFee, Guid.NewGuid(), 3 );
		check( policy.RegistrationFee > 0 && fee?.Valid == true && BusinessPayouts.PlayerBankDelta( fee, founder ) == -policy.RegistrationFee
			&& BusinessPayouts.DeltaFor( fee, BusinessAccounts.Treasury ) == policy.RegistrationFee, "B-06 registration fee: founder's bank to the city" );

		// B-10: a wage comes from the business account; one it can't afford is skipped and smaller ones still paid.
		var record = book.Get( mine );
		var wage = BusinessPayouts.Wage( record, clerk, 40, Guid.NewGuid(), 3 );
		check( wage?.Valid == true && BusinessPayouts.DeltaFor( wage, record.Account ) == -40 && BusinessPayouts.PlayerBankDelta( wage, clerk ) == 40
			&& DrnBusinessRules.PlanWages( 50, new[] { 40, 40, 10 } ) is [true, false, true], "B-10 wage from the account, unaffordable skipped" );

		// B-19: the owner and a role with Build may build in the business; others may not.
		book.Invite( mine, founder, "Kim", 0, clerk, "clerk", policy, 3 );
		book.Accept( mine, clerk, "Clerk", 0, policy, 4 );
		bool Build( long who ) => book.Check( mine, who, 0, DrnBusinessPermission.Build, out _, out _ ) == DrnBusinessRefusal.None;
		var clerkBuilds = (book.Get( mine ).Role( "clerk" ).Permissions & DrnBusinessPermission.Build) != 0;
		check( Build( founder ) && Build( clerk ) == clerkBuilds && !Build( stranger ), "B-19 building follows the role's Build permission" );

		// B-25: police and City Hall are city-owned; the Mayor alone appoints and dismisses the police head.
		check( book.Get( "drn.police" ) is { CityOwned: true } && book.Get( "drn.cityhall" ) is { CityOwned: true }
			&& book.SetOwner( "drn.police", founder, "Kim", policy, 5 ) == DrnBusinessRefusal.NotAllowedType, "B-25 departments stay the city's" );
		check( book.Appoint( "drn.police", stranger, mayor, clerk, "Chief", policy, 5 ) == DrnBusinessRefusal.NotMayor
			&& book.Appoint( "drn.police", mayor, mayor, clerk, "Chief", policy, 5 ) == DrnBusinessRefusal.None
			&& book.Get( "drn.police" ).Head?.Account == clerk
			&& book.Appoint( "drn.cityhall", mayor, mayor, clerk, "Clerk", policy, 5 ) == DrnBusinessRefusal.NotAllowedType
			&& book.Dismiss( "drn.police", stranger, mayor, 6 ) == DrnBusinessRefusal.NotMayor
			&& book.Dismiss( "drn.police", mayor, mayor, 6 ) == DrnBusinessRefusal.None && book.Get( "drn.police" ).Head is null,
			"B-25 only the Mayor appoints and dismisses; City Hall's head is the Mayor" );

		// B-26 and B-28: a department is funded from the treasury, fines and fees go into it, and a budget can fund a
		// business or a public salary.
		var police = book.Get( "drn.police" );
		var funding = BusinessPayouts.Funding( police, 300, Guid.NewGuid(), 6 );
		var fine = BusinessPayouts.Fine( stranger, 120, mayor, Guid.NewGuid(), 6 );
		check( funding?.Valid == true && BusinessPayouts.DeltaFor( funding, BusinessAccounts.Treasury ) == -300
			&& BusinessPayouts.DeltaFor( funding, police.Account ) == 300 && !policy.Type( "gov.police" ).Foundable
			&& fine?.Valid == true && BusinessPayouts.DeltaFor( fine, BusinessAccounts.Treasury ) == 120
			&& BusinessPayouts.PlayerBankDelta( fine, stranger ) == -120, "B-26 budget funds the department, fines go to the treasury" );
		var budget = CityBudgetPolicy.Parse( "{\"DefaultLines\":{\"drn.police\":200,\"group:medical\":150,\"wage:drn.police/officer\":80}}" );
		check( budget.DefaultLines.Count == 3 && DrnBusinessRules.TryWageLine( "wage:drn.police/officer", out var dept, out var role )
			&& dept == "drn.police" && role == "officer" && DrnBusinessRules.PlanFunding( 300, new[] { 200, 150 } ) is [true, false],
			"B-28 grants and public salaries are budget lines, paid only when the treasury can" );

		// B-29: tax and lines stay in the policy's bounds.
		var bounds = CityBudgetPolicy.Defaults;
		check( bounds.ClampTax( -5 ) == bounds.TaxMin && bounds.ClampTax( 99 ) == bounds.TaxMax && bounds.ClampTax( 7 ) == 7
			&& bounds.LineMax( "drn.police" ) == bounds.MaxLinePerTick && bounds.LineMax( "wage:drn.police/officer" ) == bounds.MaxSalary,
			"B-29 tax and line bounds" );

		// R-76: a fee needs Prices and stays inside the service's bounds.
		var type = policy.Types.First( t => t.Foundable && t.Services is { Count: > 0 } );
		book.Found( stranger, "Sam", "Sam's Service", type, "downtown.svc", policy, 7, out var svc );
		var service = type.Services[0];
		var target = service.MinFee == book.Get( svc ).FeeFor( service ) ? service.MaxFee : service.MinFee;
		check( book.SetFee( svc, clerk, 0, type, service.Id, target, 8 ) != DrnBusinessRefusal.None
			&& book.SetFee( svc, stranger, 0, type, service.Id, service.MaxFee + 1, 8 ) == DrnBusinessRefusal.OutOfBounds
			&& book.SetFee( svc, stranger, 0, type, "nope", target, 8 ) == DrnBusinessRefusal.NotAllowedType
			&& book.SetFee( svc, stranger, 0, type, service.Id, target, 8 ) == DrnBusinessRefusal.None
			&& book.Get( svc ).FeeFor( service ) == target, "R-76 the owner sets a fee within bounds; others can't" );
	}
}
