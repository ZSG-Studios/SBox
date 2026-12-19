using DarkRPNext;
using System.Text.Json;

// Job applications (Business 894ef938) and public salaries as Mayor budget lines (1de1aea6, B-29). The application book,
// the wage-line rules and the budget policy run as they are; the host paths that use them are pinned as source.
static class HireChecks
{
	static string Source( string file ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", file ) ).ReplaceLineEndings( "\n" );

	static string Body( string source, string signature )
	{
		var start = source.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var end = source.IndexOf( "\n\t}", start, StringComparison.Ordinal );
		return end < 0 ? source[start..] : source[start..end];
	}

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var i = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + part.Length;
		}
		return true;
	}

	static bool Throws( Action a )
	{
		try { a(); return false; }
		catch ( JsonException ) { return true; }
	}

	internal static void Run( Action<bool, string> check )
	{
		Applications( check );
		Salaries( check );
		StartupAndLog( check );
		OffSwitch( check );
	}

	static void Applications( Action<bool, string> check )
	{
		const long T = 1_800_000_000, A = 11, B = 12;
		var book = new BusinessApplicationBook();
		check( book.Apply( "", A, "Ann", "clerk", "", T, out _ ) == DrnBusinessRefusal.InvalidRole && book.Apply( "site.gun1", 0, "Ann", "clerk", "", T, out _ ) == DrnBusinessRefusal.InvalidRole
			&& book.Apply( "site.gun1", A, "Ann", "", "", T, out _ ) == DrnBusinessRefusal.InvalidRole, "apply: business, applicant and role required" );
		check( book.Apply( "site.gun1", A, "Ann", "clerk", new string( 'n', 121 ), T, out _ ) == DrnBusinessRefusal.InvalidName, "apply: a note over 120 characters is refused" );
		check( DrnApplicationRules.CleanNote( "  hi\u0007 there \n" ) == "hi there" && DrnApplicationRules.CleanNote( null ) == "" && DrnApplicationRules.CleanNote( new string( 'n', 120 ) )?.Length == 120,
			"note: control characters dropped, trimmed, empty allowed, 120 allowed" );
		check( book.Apply( "site.gun1", A, "Ann\tx", "clerk", "pick me", T, out var first ) == DrnBusinessRefusal.None && first != Guid.Empty, "apply: recorded" );
		var a = book.Pending( first, T );
		check( a is { State: DrnApplicationState.Pending, RoleId: "clerk", Note: "pick me", Applied: T } && !a.ApplicantName.Contains( '\t' ), "apply: pending, name cleaned" );
		check( book.Apply( "site.gun1", A, "Ann", "clerk", "again", T + 59, out _ ) == DrnBusinessRefusal.Busy, "apply: the same role again within a minute is Busy" );
		check( book.Apply( "site.gun1", A, "Ann", "guard", "other", T + 10, out var second ) == DrnBusinessRefusal.None && book.Get( first ) is null
			&& book.OfBusiness( "site.gun1" ).Count() == 1 && book.Pending( second, T + 10 ) is { RoleId: "guard" }, "apply: a new role replaces the pending one (one per business)" );
		check( book.Apply( "site.gun1", A, "Ann", "guard", "later", T + 71, out var third ) == DrnBusinessRefusal.None && book.Get( second ) is null && book.PendingIn( "site.gun1" ) == 1,
			"apply: the same role after a minute replaces it too" );
		for ( var i = 2; i <= 5; i++ ) check( book.Apply( $"site.s{i}", A, "Ann", "clerk", "", T + 80, out _ ) == DrnBusinessRefusal.None, $"apply: pending {i} of 5" );
		check( book.Apply( "site.s6", A, "Ann", "clerk", "", T + 80, out _ ) == DrnBusinessRefusal.OverCap, "apply: a sixth pending application is OverCap" );
		check( book.Apply( "site.s2", A, "Ann", "guard", "", T + 80, out _ ) == DrnBusinessRefusal.None, "apply: replacing one at the cap is still allowed" );
		var busy = new BusinessApplicationBook();
		for ( var i = 1; i <= 50; i++ ) busy.Apply( "site.big", 100 + i, $"P{i}", "clerk", "", T, out _ );
		check( busy.PendingIn( "site.big" ) == 50 && busy.Apply( "site.big", 999, "Late", "clerk", "", T, out _ ) == DrnBusinessRefusal.OverCap, "apply: 50 pending per business" );

		check( book.Close( third, DrnApplicationState.Pending, T + 90 ) == false, "close: never back to pending" );
		check( book.Close( third, DrnApplicationState.Declined, T + 90 ) && book.Get( third ).State == DrnApplicationState.Declined && book.Pending( third, T + 90 ) is null,
			"close: declined, no longer pending" );
		check( !book.Close( third, DrnApplicationState.Accepted, T + 91 ), "close: a closed application can't be answered twice" );
		check( book.Apply( "site.gun1", A, "Ann", "clerk", "", T + 100, out var again ) == DrnBusinessRefusal.None, "apply: may apply again after a decline" );
		book.Hired( "site.gun1", A, T + 110 );
		check( book.Get( again ).State == DrnApplicationState.Accepted && book.Get( again ).Closed == T + 110, "hired another way: the pending application closes as accepted" );

		var expiring = new BusinessApplicationBook();
		expiring.Apply( "site.gun1", B, "Bob", "clerk", "", T, out var old );
		check( expiring.Pending( old, T + BusinessApplicationBook.ExpireSeconds - 1 ) is not null, "expiry: pending for a day" );
		check( expiring.Pending( old, T + BusinessApplicationBook.ExpireSeconds ) is null && expiring.Get( old ).State == DrnApplicationState.Expired, "expiry: expired after a day" );
		expiring.Expire( T + BusinessApplicationBook.ExpireSeconds * 2 );
		check( expiring.Get( old ) is null, "expiry: closed ones are dropped a day later" );
		check( BusinessApplicationBook.ExpireSeconds == 86400 && BusinessApplicationBook.MaxPendingPerApplicant == 5 && BusinessApplicationBook.MaxPendingPerBusiness == 50,
			"application limits as documented" );

		// Host: who may apply and who may answer.
		var host = Source( "BusinessOpenings.Server.cs" );
		check( InOrder( Body( host, "private DrnBusinessRefusal ApplyForRole(" ), "is not { } record ) return DrnBusinessRefusal.NoBusiness;",
			"if ( !record.Open ) return DrnBusinessRefusal.Closed;", "role.Rank == DrnBusinessRules.OwnerRank ) return DrnBusinessRefusal.InvalidRole;",
			"is not null ) return DrnBusinessRefusal.AlreadyEmployed;", ">= role.Seats ) return DrnBusinessRefusal.RoleFull;", "businessApplications.Apply( record.Id, account, name, role.Id, note, unix, out _ );",
			"DrnBusinessRules.Has( r.Permissions, DrnBusinessPermission.Hire ) && DrnBusinessRules.Outranks( r.Rank, role.Rank )" ),
			"apply (host): an open business, a real non-owner role, not already employed, a free seat; only hirers who outrank the role are told" );
		var answer = Body( host, "private DrnBusinessRefusal AnswerApplication(" );
		check( InOrder( answer, "businessApplications.Pending( appId, unix ) is not { } app ) return DrnBusinessRefusal.NoInvite;",
			"if ( kind == DrnBusinessAction.ApplicationWithdraw )", "if ( app.Applicant != account ) return DrnBusinessRefusal.NoPermission;",
			"book.Check( app.Business, account, head, DrnBusinessPermission.Hire, out var record, out _ );", "if ( refusal != DrnBusinessRefusal.None ) return refusal;",
			"if ( kind == DrnBusinessAction.ApplicationDecline )", "book.Invite( record.Id, account, name, head, app.Applicant, app.RoleId, policy, unix );",
			"book.Accept( record.Id, app.Applicant, app.ApplicantName, head, policy, unix );", "book.Decline( record.Id, app.Applicant, unix );",
			"businessApplications.Close( appId, DrnApplicationState.Accepted, unix );" ),
			"answer: only the applicant withdraws; decline and accept need Hire; accept hires through Invite then Accept (seat, rank and cap checks) and closes only after" );
	}

	static void Salaries( Action<bool, string> check )
	{
		var line = DrnBusinessRules.WageLine( "drn.police", "officer" );
		check( line == "wage:drn.police/officer" && DrnBusinessRules.TryWageLine( line, out var dept, out var role ) && dept == "drn.police" && role == "officer", "wage line round trip" );
		foreach ( var bad in new[] { null, "drn.police", "wage:", "wage:drn.police", "wage:/officer", "wage:drn.police/", "wage:a/b/c", "Wage:drn.police/officer" } )
			check( !DrnBusinessRules.TryWageLine( bad, out _, out _ ), $"not a wage line: {bad ?? "null"}" );
		check( !DrnBusinessRules.IsFundingLine( line ) && !DrnBusinessRules.IsFundingLine( DrnBusinessRules.RewardsLine ) && DrnBusinessRules.IsFundingLine( "drn.police" )
			&& DrnBusinessRules.IsFundingLine( "group:medical" ), "salary and rewards lines fund nothing" );

		var d = CityBudgetPolicy.Defaults;
		check( d.MaxSalary == 1000 && d.MaxSalaryLines == 48 && d.LineMax( line ) == 1000 && d.LineMax( "drn.police" ) == d.MaxLinePerTick, "salary defaults: 1000 per pay, 48 lines" );
		check( CityBudgetPolicy.FundingCount( new[] { (line, 5), ("drn.police", 5), (DrnBusinessRules.RewardsLine, 5) } ) == 2, "salary lines don't count toward MaxLines" );
		check( CityBudgetPolicy.ValidTarget( line ) && !CityBudgetPolicy.ValidTarget( "wage:Police/officer" ) && !CityBudgetPolicy.ValidTarget( "wage:drn.police/Officer" )
			&& !CityBudgetPolicy.ValidTarget( "wage:drn.police/1x" ), "a wage line needs a valid department and role id" );
		check( CityBudgetPolicy.Parse( "{\"MaxSalary\":0,\"MaxSalaryLines\":0,\"DefaultLines\":{}}" ).MaxSalary == 0 && !Throws( () => CityBudgetPolicy.Parse( "{\"MaxSalary\":100000}" ) )
			&& Throws( () => CityBudgetPolicy.Parse( "{\"MaxSalary\":100001}" ) ) && Throws( () => CityBudgetPolicy.Parse( "{\"MaxSalary\":-1}" ) )
			&& !Throws( () => CityBudgetPolicy.Parse( "{\"MaxSalaryLines\":256}" ) ) && Throws( () => CityBudgetPolicy.Parse( "{\"MaxSalaryLines\":257}" ) ),
			"MaxSalary 0..100000, MaxSalaryLines 0..256" );
		check( !Throws( () => CityBudgetPolicy.Parse( "{\"DefaultLines\":{\"wage:drn.police/officer\":1000}}" ) )
			&& Throws( () => CityBudgetPolicy.Parse( "{\"DefaultLines\":{\"wage:drn.police/officer\":1001}}" ) ), "a default salary line can't exceed MaxSalary" );
		check( Throws( () => CityBudgetPolicy.Parse( "{\"MaxSalaryLines\":1,\"DefaultLines\":{\"wage:drn.police/a\":1,\"wage:drn.police/b\":1}}" ) )
			&& !Throws( () => CityBudgetPolicy.Parse( "{\"MaxSalaryLines\":2,\"MaxLines\":1,\"DefaultLines\":{\"drn.police\":1,\"wage:drn.police/a\":1,\"wage:drn.police/b\":1}}" ) ),
			"default salary lines count against MaxSalaryLines, not MaxLines" );

		var gm = Source( "GameManager.Business.Server.cs" );
		var set = Body( gm, "private DrnBusinessRefusal SetCityBudget(" );
		check( InOrder( set, "if ( mayor == 0 || mayor != CityHead ) return DrnBusinessRefusal.NotMayor;",
			"lines.Count - CityBudgetPolicy.FundingCount( lines ) > rules.MaxSalaryLines", "l.PerTick > rules.LineMax( l.Target )",
			"if ( !DrnBusinessRules.TryWageLine( target, out var department, out var roleId ) ) continue;",
			"!businessBook.IsGovernmentHeaded( dept ) ) return DrnBusinessRefusal.NoBusiness;", "if ( dept.Role( roleId ) is null ) return DrnBusinessRefusal.InvalidRole;",
			"var record = new CityBudgetRecord(" ),
			"set budget: the Mayor only; salary lines capped in count and amount, only for a city department's existing role, before anything is saved" );
		check( InOrder( Body( gm, "Lines, bool IsDefault, long Mayor) EffectiveBudget()" ), "Math.Min( l.PerTick, rules.LineMax( l.Target ) )" ), "budget in force: every line clamped to its max again (MaxSalary lowered later)" );
		var appoint = Source( "CityAppointments.Server.cs" );
		check( Body( appoint, "internal static Dictionary<(string, string), int> SalaryLines(" ).Contains( "map[(b, r)] = Math.Max( 0, perTick );" ), "salary lines: never negative" );
		check( Body( appoint, "internal int PublicWage(" ).Contains( "return businessBook.IsGovernmentHeaded( b ) && salaries.TryGetValue( (b.Id, role.Id), out var wage ) ? wage : role.Wage;" ),
			"public wage: the Mayor's line only at a city department, else the role's own wage" );
		check( InOrder( gm, "var paid = onDuty.Where( a => business.Member( a ) is not null )", "Wage: PublicWage( business, businessBook.RoleOf( business, a, CityHead ), salaries )",
			".Where( x => x.Wage > 0 && x.Account != business.Owner )" ), "payroll pays the public wage to on-duty members only, never the owner or a non-member Mayor" );
	}

	// Business's own harness checks, made permanent (Release Audit): the built-in policy (97ac24f0, the "Businesses
	// unavailable" start-up null on a fresh dedicated server) and the log across restarts (1ba2f47e, R-12).
	static void StartupAndLog( Action<bool, string> check )
	{
		check( BusinessPolicy.Defaults.Types is { Count: > 0 } && BusinessPolicy.Defaults.Seeds is { Count: > 0 }
			&& BusinessPolicy.Defaults.Seeds.All( s => BusinessPolicy.Defaults.Type( s.Type ) is not null ), "built-in policy has its types and seeds (no business.json)" );
		var live = new[] { new DrnBusinessLogRow( DrnBusinessLogKind.Hired, 0, 9, "Ann", "Clerk", 2000 ) };
		var hist = new[]
		{
			new BusinessLedgerRow( Guid.NewGuid(), BusinessEntryKind.Sale, 300, 9, 2001 ),
			new BusinessLedgerRow( Guid.NewGuid(), BusinessEntryKind.Withdraw, -50, 7, 1500 ),
			new BusinessLedgerRow( Guid.NewGuid(), BusinessEntryKind.Funding, 600, 0, 1700 ),
			new BusinessLedgerRow( Guid.NewGuid(), BusinessEntryKind.Fee, 5, 0, 1200 )
		};
		var merged = BusinessLogMerge.Merge( live, hist, 2000, 10, a => a == 7 ? "Owner" : "?" );
		check( merged.Count == 4 && merged[0].Kind == DrnBusinessLogKind.Hired
			&& merged[1] is { Kind: DrnBusinessLogKind.Funding, Amount: 600, ActorName: "City", UnixSeconds: 1700 }
			&& merged[2] is { Kind: DrnBusinessLogKind.Withdraw, Amount: 50, ActorName: "Owner" }
			&& merged[3].Kind == DrnBusinessLogKind.Other, "log merge: memory first, then pre-restart ledger rows newest first" );
		check( BusinessLogMerge.Merge( live, hist, 2000, 2, null ).Count == 2 && BusinessLogMerge.Merge( live, null, 2000, 10, null ).Count == 1
			&& BusinessLogMerge.Merge( null, hist, 2000, 10, null ).Count == 3 && BusinessLogMerge.Merge( live, hist, 2000, 0, null ).Count == 0
			&& Enum.GetValues<BusinessEntryKind>().All( k => Enum.IsDefined( BusinessLogMerge.LogKindOf( k ) ) ), "log merge bounds, every entry kind maps" );
	}

	// H1-14 (Docs/Configuration/ModuleChecks.md): Businesses are on by default; Enabled false in darkrp/business.json turns them off.
	static void OffSwitch( Action<bool, string> check )
	{
		check( BusinessPolicy.Defaults.Enabled && BusinessPolicy.Parse( "{}" ).Enabled && !BusinessPolicy.Parse( "{\"Enabled\":false}" ).Enabled,
			"off switch: businesses are on by default; Enabled false turns them off" );
		var businesses = Source( "Businesses.Server.cs" );
		var manager = Source( "GameManager.Business.Server.cs" );
		var appointments = Source( "CityAppointments.Server.cs" );
		check( businesses.Contains( "internal static bool Available => Host?.LoadedBusinessBook is not null && Host.BusinessSettings.Enabled;" )
			&& System.Text.RegularExpressions.Regex.Matches( businesses + manager + appointments, @"if \( !businessConfig\.Current\.Enabled \) return DrnBusinessRefusal\.Disabled;" ).Count >= 5
			&& manager.Contains( "if ( !EnsureBusinesses() || !businessConfig.Current.Enabled ) return;" ),
			"off switch: with Enabled false, Businesses is unavailable to other modules, business actions answer Disabled, and the tick does nothing" );
	}
}
